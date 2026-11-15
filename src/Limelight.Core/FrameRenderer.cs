using System.Numerics;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>Draws the frame of a timeline at a given time. The pixels are RGBA, 8 bits for each channel.</summary>
public sealed class FrameRenderer : IDisposable, IDrawHost
{
    private readonly Timeline _timeline;
    private readonly SKBitmap _bitmap;
    /// <summary>The canvas that the nodes draw on: the canvas of the frame, or the canvas of a picture for an effect.</summary>
    private SKCanvas _canvas;
    private readonly SKCanvas _frame;
    /// <summary>The pictures that the nodes with an effect draw into. An effect in an effect uses the next picture.</summary>
    private readonly List<SKSurface> _effectSurfaces = [];
    private int _effectDepth;
    private readonly Dictionary<Node, SKImage> _images = [];
    private readonly Dictionary<Node, IReadOnlyList<Node>> _children = [];
    private readonly Dictionary<Node, IFrameSource> _videos = [];
    private readonly Dictionary<Node, SkiaSharp.Skottie.Animation> _lotties = [];
    private readonly Dictionary<Node, FrameRenderer> _embeds = [];
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public FrameRenderer(Timeline timeline)
    {
        _timeline = timeline;
        _bitmap = new SKBitmap(new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        _canvas = _frame = new SKCanvas(_bitmap);
    }

    /// <summary>Draws the frame and returns its pixels. The next call to Render overwrites the returned memory.</summary>
    /// <param name="time">The time of the timeline.</param>
    /// <param name="drift">The time that the playback spent at marks. Ambient nodes add it to the time.</param>
    /// <summary>The longest source part, in seconds, that <see cref="FastVideo"/> keeps in the cache.</summary>
    private const double LongestCachedPart = 120;

    /// <summary>
    /// True to play the video of a script through a prepared copy in a cache folder, as a bundle does. A loop, a
    /// seek and a step back then have no delay, but the picture passes through one more encode. The preview uses
    /// this. The render does not, because it must keep the full quality of the source.
    /// </summary>
    public bool FastVideo { get; init; }

    /// <summary>
    /// True to draw the frames as the live player shows them. If false, the frames are as in the linear MP4. A node
    /// can show in only one of the two.
    /// </summary>
    public bool Live { get; init; }

    /// <summary>The values of the state variables that the frames show, or null for the start values of the timeline.</summary>
    public IReadOnlyDictionary<string, double>? State { get; set; }

    string IDrawHost.Text(Node node) => Timeline.StateText(node.Text, State ?? _timeline.State);

    (string Text, IReadOnlyList<TextSpan> Spans) IDrawHost.Spans(Node node) => Timeline.StateText(node.Text, node.Spans, State ?? _timeline.State);

    /// <summary>True to draw the caption of the frame time at the bottom of each frame.</summary>
    public bool ShowCaptions { get; set; }

    public ReadOnlySpan<byte> Render(double time, double drift = 0)
    {
        Draw(time, drift);
        return _bitmap.GetPixelSpan();
    }

    public void WritePng(double time, string path)
    {
        Draw(time);
        using var data = _bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }

    /// <summary>Draws the frame into a rectangle of another canvas.</summary>
    public void DrawTo(SKCanvas canvas, double time, SKRect destination)
    {
        Draw(time);
        using var image = SKImage.FromBitmap(_bitmap);
        canvas.DrawImage(image, destination, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    /// <summary>The largest number of pictures that one frame with motion blur is the average of.</summary>
    private const int MostBlurSamples = 16;

    /// <summary>The distance in pixels between two pictures of one frame with motion blur. A smaller distance gives a smooth blur.</summary>
    private const double BlurStep = 2;

    private int[]? _sum;

    /// <summary>
    /// Draws the frame. With motion blur, a frame in which a node moves is the average of some pictures from the
    /// time that the shutter of a camera is open: the start of the frame, and a part of the time to the next frame.
    /// The MP4 has the motion blur. The live player and the preview do not, because they must keep the frame rate.
    /// </summary>
    private void Draw(double time, double drift = 0)
    {
        var open = _timeline.MotionBlur / _timeline.Fps;
        var scene = open > 0 && !Live && !FastVideo ? _timeline.SceneAt(time) : null;
        // A transition moves full scenes, and the estimate of the distance knows only the nodes. Some pictures of a
        // transition at different times show as two scenes one on the other, thus a transition has no motion blur.
        if (scene is not null && scene.Transition.Length > 0 && time - scene.Start < scene.TransitionTime) scene = null;
        var distance = scene is null ? 0 : Distance(scene, time, Math.Min(time + open, scene.End - 1e-6));
        // A move of less than one pixel gives no blur that a person sees.
        if (scene is null || distance < 1)
        {
            DrawOnce(time, drift);
            return;
        }
        var samples = (int)Math.Clamp(Math.Ceiling(distance / BlurStep), 2, MostBlurSamples);

        var pixels = _bitmap.GetPixelSpan();
        _sum ??= new int[pixels.Length];
        Array.Clear(_sum);
        for (var sample = 0; sample < samples; sample++)
        {
            DrawOnce(Math.Min(time + open * sample / samples, scene.End - 1e-6), drift);
            for (var i = 0; i < pixels.Length; i++) _sum[i] += pixels[i];
        }
        var result = System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref System.Runtime.InteropServices.MemoryMarshal.GetReference(pixels), pixels.Length);
        for (var i = 0; i < result.Length; i++) result[i] = (byte)((_sum[i] + samples / 2) / samples);
    }

    /// <summary>
    /// An estimate of the largest distance in pixels that a point of a node of the scene moves between two times.
    /// Zero if no node and no camera moves. The estimate uses a radius of 300 pixels for a turn and a change of size.
    /// </summary>
    private static double Distance(Scene scene, double from, double to)
    {
        const double radius = 300;
        static double Change(Node node, string track, double from, double to) =>
            node.Tracks.TryGetValue(track, out var values) && values.Segments.Count > 0 ? Math.Abs(node.Value(track, from) - node.Value(track, to)) : 0;
        static double Of(Node node, double from, double to) =>
            Math.Sqrt(Math.Pow(Change(node, Node.X, from, to), 2) + Math.Pow(Change(node, Node.Y, from, to), 2))
            + Change(node, Node.Z, from, to)
            + (Change(node, Node.Rotation, from, to) + Change(node, Node.RotationX, from, to) + Change(node, Node.RotationY, from, to)) * Math.PI / 180 * radius
            + Change(node, Node.Scale, from, to) * radius
            + (Change(node, Node.WidthTrack, from, to) + Change(node, Node.HeightTrack, from, to)) / 2
            + Change(node, Node.Progress, from, to) * radius;
        var most = scene.Nodes.Count == 0 ? 0 : scene.Nodes.Max(node => Of(node, from, to));
        if (scene.Camera is { } camera)
        {
            // A zoom makes each move of the camera larger in the picture. A turn and a change of the zoom move the
            // nodes at the edge of the frame much more than the radius of one node, thus the estimate is three times larger.
            most = Math.Max(most, Of(camera, from, to) * Math.Max(1, camera.Value(Node.Scale, from)) * 3);
        }
        return most;
    }

    private void DrawOnce(double time, double drift)
    {
        DrawBackground();
        var scene = _timeline.SceneAt(time);
        if (scene is null) return;
        var part = scene.TransitionTime > 0 ? (time - scene.Start) / scene.TransitionTime : 1;
        if (scene.Transition.Length > 0 && part < 1 && Before(scene) is { } before)
            DrawTransition(before, scene, time, drift, Easing.Named("easeInOutCubic")(Math.Max(0, part)));
        else
            DrawScene(scene, time, drift, 1);
        if (ShowCaptions && _timeline.CaptionAt(time) is { } caption) DrawCaption(caption);
        _canvas.Flush();
    }

    /// <summary>
    /// The mark at which the live presentation waits now, and the seconds since that wait started. With a value, the
    /// nodes of the scene of the mark show the loop that a character made for that wait. Null with no wait.
    /// </summary>
    public (double Mark, double Held)? Wait { get; set; }

    /// <summary>The time of the presentation of the scene that draws now. The nodes of a wait loop have a different time for their values.</summary>
    private double _mediaTime;

    private void DrawBackground()
    {
        _canvas.Clear(_timeline.Clear ? SKColors.Transparent : Color(_timeline.Background));
        if (_timeline.Clear || _timeline.BackgroundGradient.Count <= 1) return;
        var full = new SKRect(0, 0, _timeline.Width, _timeline.Height);
        using var back = new SKPaint { Shader = Gradient(_timeline.BackgroundGradient, _timeline.BackgroundAngle, radial: false, full) };
        _canvas.DrawRect(full, back);
    }

    /// <summary>
    /// Draws a transition that a shader makes from the pictures of the two scenes. Each scene draws on the
    /// background as a full frame, then the shader gives the color of each pixel of the frame.
    /// </summary>
    private void DrawShaderTransition(Scene before, Scene scene, double last, double time, double drift, float part, string code)
    {
        var effect = ShaderTransitions.Compile(code);
        DrawScene(before, last, drift, 1);
        _canvas.Flush();
        using var first = SKImage.FromPixelCopy(_bitmap.Info, _bitmap.GetPixels(), _bitmap.RowBytes);
        DrawBackground();
        DrawScene(scene, time, drift, 1);
        _canvas.Flush();
        using var second = SKImage.FromPixelCopy(_bitmap.Info, _bitmap.GetPixels(), _bitmap.RowBytes);

        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
        using var from = first.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, sampling);
        using var to = second.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, sampling);
        using var uniforms = new SKRuntimeEffectUniforms(effect);
        if (effect.Uniforms.Contains(ShaderTransitions.Progress)) uniforms[ShaderTransitions.Progress] = part;
        if (effect.Uniforms.Contains(ShaderTransitions.Resolution)) uniforms[ShaderTransitions.Resolution] = new[] { (float)_timeline.Width, _timeline.Height };
        using var children = new SKRuntimeEffectChildren(effect);
        children[ShaderTransitions.From] = from;
        children[ShaderTransitions.To] = to;
        using var shader = effect.ToShader(uniforms, children);
        DrawShaderFrame(shader, SKBlendMode.Src);
    }

    /// <summary>The matrix of the canvas at the start of the scene that draws now. A transition moves or scales a scene with it.</summary>
    private SKMatrix _sceneMatrix = SKMatrix.Identity;

    private Scene? Before(Scene scene)
    {
        for (var i = 1; i < _timeline.Scenes.Count; i++)
            if (ReferenceEquals(_timeline.Scenes[i], scene)) return _timeline.Scenes[i - 1];
        return null;
    }

    /// <summary>Draws the nodes of a scene, with the fades of the scene and one more opacity.</summary>
    private void DrawScene(Scene scene, double time, double drift, double opacity)
    {
        _sceneMatrix = _canvas.TotalMatrix;
        _mediaTime = time;
        var presentationTime = time;
        // In a wait, the tracks of the nodes give the values of the loop of that wait. The fade of the scene, a
        // video and a shader stay at the time of the presentation.
        if (Wait is { } wait && _timeline.WaitAt(wait.Mark) is { } loop && ReferenceEquals(scene, _timeline.SceneAt(time)))
            time = loop.Base + wait.Held % loop.Length;
        var roots = scene.Nodes.Where(n => n.Parent is null);
        var fade = scene.Opacity(presentationTime, 1.0 / _timeline.Fps) * opacity;
        // The effect of a scene is for the full picture: the background and the nodes. The picture for the effect
        // thus starts as a copy of the frame, and the result replaces the frame.
        SKCanvas? effect = null;
        if (scene.Effect.Length > 0 && ReferenceEquals(_canvas, _frame))
        {
            _frame.Flush();
            using var below = SKImage.FromPixelCopy(_bitmap.Info, _bitmap.GetPixels(), _bitmap.RowBytes);
            effect = BeginEffect();
            _canvas.Save();
            _canvas.ResetMatrix();
            _canvas.DrawImage(below, new SKRect(0, 0, _timeline.Width, _timeline.Height), new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None));
            _canvas.Restore();
        }
        if (fade >= 1)
        {
            DrawNodes(roots, time, drift, Matrix4x4.Identity, 1, sort: false);
        }
        else if (fade > 0)
        {
            // The scene draws into one layer, and the layer gets the opacity of the fade.
            using var layer = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(fade * 255)) };
            _canvas.SaveLayer(layer);
            DrawNodes(roots, time, drift, Matrix4x4.Identity, 1, sort: false);
            _canvas.Restore();
        }
        if (effect is not null) EndEffect(effect, scene.Effect, 1, (float)(presentationTime - scene.Start + drift), SKBlendMode.Src);
    }

    /// <summary>
    /// Draws the transition between two scenes: the last frame of the scene before, together with the scene at the
    /// time. The background is the same for the two, thus only the nodes move.
    /// </summary>
    /// <param name="part">The part of the transition that is complete, from 0 to 1.</param>
    private void DrawTransition(Scene before, Scene scene, double time, double drift, double part)
    {
        var last = Math.Max(before.Start, before.End - 1.0 / _timeline.Fps);
        float width = _timeline.Width, height = _timeline.Height, done = (float)part;
        if (ShaderTransitions.Native.Contains(scene.Transition))
        {
            DrawNativeTransition(before, scene, last, time, drift, done);
            return;
        }
        if (ShaderTransitions.CodeOf(scene.Transition) is { } code)
        {
            DrawShaderTransition(before, scene, last, time, drift, done, code);
            return;
        }
        switch (scene.Transition)
        {
            case "push":
                // The scene before goes out to the left, and the scene comes in from the right.
                _canvas.Save();
                _canvas.Translate(-done * width, 0);
                DrawScene(before, last, drift, 1);
                _canvas.Translate(width, 0);
                DrawScene(scene, time, drift, 1);
                _canvas.Restore();
                break;
            case "wipe":
                // An edge moves from the left to the right. The scene shows on the left of the edge.
                _canvas.Save();
                _canvas.ClipRect(new SKRect(done * width, 0, width, height));
                DrawScene(before, last, drift, 1);
                _canvas.Restore();
                _canvas.Save();
                _canvas.ClipRect(new SKRect(0, 0, done * width, height));
                DrawScene(scene, time, drift, 1);
                _canvas.Restore();
                break;
            case "zoom":
                // The scene before becomes larger and goes out, and the scene comes in from a smaller size.
                Scaled(1 + 0.25f * done, () => DrawScene(before, last, drift, 1 - part));
                Scaled(0.8f + 0.2f * done, () => DrawScene(scene, time, drift, part));
                break;
            default:
                DrawScene(before, last, drift, 1 - part);
                DrawScene(scene, time, drift, part);
                break;
        }

        void Scaled(float scale, Action draw)
        {
            _canvas.Save();
            _canvas.Scale(scale, scale, width / 2, height / 2);
            draw();
            _canvas.Restore();
        }
    }

    /// <summary>Draws a caption at the bottom center, as white text on a dark box.</summary>
    private void DrawCaption(Caption caption)
    {
        var size = Captions.TextSize(_timeline);
        using var font = new SKFont(Fonts.Default(), size);
        using var text = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var box = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 170) };

        var (block, area) = Captions.Layout(_timeline, caption, font);
        var lines = block.Lines;
        var lineHeight = block.LineHeight;
        float padding = size * 0.5f, top = area.Top, center = _timeline.Width / 2f;
        BlurBelow(area, size * 0.3f, size * 0.5f);
        _canvas.DrawRoundRect(area, size * 0.3f, size * 0.3f, box);
        for (var i = 0; i < lines.Count; i++)
            _canvas.DrawText(lines[i], center, top + padding / 2 + (i + 0.78f) * lineHeight, SKTextAlign.Center, font, text);
    }

    /// <summary>
    /// Draws nodes that have the same parent. The nodes of a group go from the farthest to the nearest, thus a near
    /// node covers a far node. The nodes of the scene keep the sequence of the script.
    /// </summary>
    private void DrawNodes(IEnumerable<Node> nodes, double time, double drift, Matrix4x4 parent, double parentOpacity, bool sort)
    {
        // A node of the scene that follows the camera gets the transform of the camera as its parent.
        var placed = nodes.Select(node => (Node: node, World: Geometry.Local(node, time) * (node.Parent is null ? Geometry.Camera(node.Camera, time) : parent)));
        if (sort)
        {
            // The sequence is by the distance from the viewer to the center of each node. For the faces of a box, this
            // puts each face that looks away from the viewer before each face that looks at the viewer.
            var viewer = new Vector3(_timeline.Width / 2f, _timeline.Height / 2f, Geometry.Distance(_timeline));
            placed = placed.OrderByDescending(p => Vector3.DistanceSquared(viewer, p.World.Translation)).ToArray();
        }
        // The layer comes before the depth and before the sequence of the script.
        placed = Geometry.ByLayer(placed, p => p.Node, time);

        foreach (var (node, world) in placed)
        {
            var opacity = parentOpacity * Math.Clamp(node.Value(Node.Opacity, time), 0, 1);
            if (opacity <= 0) continue;
            if (node.Only == (Live ? NodeOnly.Video : NodeOnly.Live)) continue;
            // A node with a condition shows only for a state that passes it. The MP4 has the start values of the state.
            if (node.When is { } tests && !tests.All(test => test.Passes((State ?? _timeline.State).GetValueOrDefault(test.Name)))) continue;
            // A node with an effect draws into a picture of its own, then a shader draws the frame from that picture.
            var effect = node.Effect.Length > 0 ? BeginEffect() : null;
            // A node with a blend mode draws into a layer, and the layer mixes with the picture below it.
            using var blend = node.Blend.Length > 0 && effect is null ? new SKPaint { BlendMode = BlendMode(node.Blend) } : null;
            if (blend is not null) _canvas.SaveLayer(blend);
            if (node.Kind == NodeKind.Group)
            {
                // A group with a clip cuts its nodes at the edge of a shape. The shape turns and moves with the group.
                var clipped = node.Clip is not null && Clip(node, time, world);
                // Nodes that are all flat in the plane of their group have no depth sequence, thus they keep the
                // sequence of the script. A sort is necessary only if a node has a depth or a turn out of that plane.
                var children = Children(node);
                // A sprite shows one of its pictures. A frame value between two pictures shows the nearer one.
                if (node.Sprite && children.Count > 0)
                    children = [children[Math.Clamp((int)Math.Round(node.Value(Node.Frame, time)), 0, children.Count - 1)]];
                var deep = children.Any(c => c.Value(Node.Z, time) != 0 || c.Value(Node.RotationX, time) != 0 || c.Value(Node.RotationY, time) != 0);
                var own = Math.Clamp(node.Value(Node.Opacity, time), 0, 1);
                if (own >= 1)
                {
                    DrawNodes(children, time, drift, world, parentOpacity, sort: deep);
                }
                else
                {
                    // A group that is not opaque draws its nodes into one layer, then the layer gets the opacity.
                    // If each node got the opacity, a node of the group showed through the node above it.
                    using var layer = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(own * 255)) };
                    _canvas.SaveLayer(layer);
                    DrawNodes(children, time, drift, world, parentOpacity, sort: deep);
                    _canvas.Restore();
                }
                if (clipped) _canvas.Restore();
            }
            else
                DrawNode(node, time, drift, world, opacity);
            if (blend is not null) _canvas.Restore();
            if (effect is not null)
                EndEffect(effect, node.Effect, (float)node.Value(Effects.Track, time), (float)(_mediaTime - node.Start + drift), BlendMode(node.Blend), Area(node, time));
        }
    }

    /// <summary>Draws an effect that Skia has a fast function for, from the picture of the nodes.</summary>
    private void DrawNativeEffect(SKImage picture, string effect, float strength, SKBlendMode blend)
    {
        var frame = new SKRect(0, 0, _timeline.Width, _timeline.Height);
        var sampling = new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None);
        _canvas.Save();
        _canvas.ResetMatrix();
        if (effect == "gray")
        {
            // The color goes to the brightness of the picture by the strength of the effect.
            float keep = 1 - strength, r = 0.299f * strength, g = 0.587f * strength, b = 0.114f * strength;
            using var filter = SKColorFilter.CreateColorMatrix(
            [
                r + keep, g, b, 0, 0,
                r, g + keep, b, 0, 0,
                r, g, b + keep, 0, 0,
                0, 0, 0, 1, 0,
            ]);
            using var paint = new SKPaint { ColorFilter = filter, BlendMode = blend };
            _canvas.DrawImage(picture, frame, sampling, paint);
        }
        else
        {
            // The glow is light around the picture: a wide copy and a narrow copy of the picture with a blur, below
            // the picture. A weak copy adds light on the picture, thus the shape is bright but keeps its colors.
            // All go into one layer, thus a blend mode of the node mixes the full result with the picture below it.
            using var layer = new SKPaint { BlendMode = blend };
            _canvas.SaveLayer(layer);
            var amount = Math.Clamp(strength, 0, 1);
            float wide = _timeline.Height * 0.026f, narrow = _timeline.Height * 0.008f;
            // A paint with an image filter does not use the alpha of its color, thus the strength is a filter.
            static SKImageFilter Light(float sigma, float part)
            {
                using var blur = SKImageFilter.CreateBlur(sigma, sigma);
                using var weak = SKColorFilter.CreateColorMatrix([1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, part, 0]);
                return SKImageFilter.CreateColorFilter(weak, blur);
            }
            using var far = Light(wide, amount);
            using var near = Light(narrow, amount);
            using var soft = Light(narrow, amount * 0.2f);
            using (var light = new SKPaint { ImageFilter = far })
            {
                _canvas.DrawImage(picture, frame, sampling, light);
                light.ImageFilter = near;
                _canvas.DrawImage(picture, frame, sampling, light);
            }
            using (var own = new SKPaint()) _canvas.DrawImage(picture, frame, sampling, own);
            using (var shine = new SKPaint { ImageFilter = soft, BlendMode = SKBlendMode.Plus })
                _canvas.DrawImage(picture, frame, sampling, shine);
            _canvas.Restore();
        }
        _canvas.Restore();
    }

    /// <summary>
    /// Draws a transition that Skia has a fast function for. The background is on the canvas, and the two scenes
    /// draw on it.
    /// </summary>
    private void DrawNativeTransition(Scene before, Scene scene, double last, double time, double drift, float done)
    {
        float width = _timeline.Width, height = _timeline.Height;
        var frame = new SKRect(0, 0, width, height);
        void Moved(float x, float y, Action draw)
        {
            _canvas.Save();
            _canvas.Translate(x, y);
            draw();
            _canvas.Restore();
        }

        switch (scene.Transition)
        {
            // The scene pushes the scene before it out of the frame: to the top, to the bottom or to the right.
            case "slideUp":
                Moved(0, -done * height, () => DrawScene(before, last, drift, 1));
                Moved(0, height - done * height, () => DrawScene(scene, time, drift, 1));
                break;
            case "slideDown":
                Moved(0, done * height, () => DrawScene(before, last, drift, 1));
                Moved(0, done * height - height, () => DrawScene(scene, time, drift, 1));
                break;
            case "slideRight":
                Moved(done * width, 0, () => DrawScene(before, last, drift, 1));
                Moved(done * width - width, 0, () => DrawScene(scene, time, drift, 1));
                break;
            case "iris":
            {
                // A circle opens from the center of the frame, and the scene shows in it.
                DrawScene(before, last, drift, 1);
                var radius = done * (MathF.Sqrt(width * width + height * height) / 2 + 8);
                if (radius < 0.5f) break;
                _canvas.Save();
                using (var circle = new SKRoundRect(new SKRect(width / 2 - radius, height / 2 - radius, width / 2 + radius, height / 2 + radius), radius, radius))
                    _canvas.ClipRoundRect(circle, antialias: true);
                DrawBackground();
                DrawScene(scene, time, drift, 1);
                _canvas.Restore();
                break;
            }
            case "fadeBlack":
            {
                // The scene before goes to black, then the scene comes out of the black.
                if (done < 0.5f) DrawScene(before, last, drift, 1);
                else DrawScene(scene, time, drift, 1);
                using var black = new SKPaint { Color = SKColors.Black.WithAlpha((byte)Math.Round(Math.Clamp(1 - Math.Abs(done * 2 - 1), 0, 1) * 255)) };
                _canvas.Save();
                _canvas.ResetMatrix();
                _canvas.DrawRect(frame, black);
                _canvas.Restore();
                break;
            }
            case "blur":
            {
                // The two scenes go out of focus while one changes into the other. A blur of a large picture is
                // slow. A blur hides small details, thus the blur runs on a smaller copy of the picture: the more
                // blur, the smaller the copy.
                DrawScene(before, last, drift, 1 - done);
                DrawScene(scene, time, drift, done);
                var sigma = MathF.Sin(done * MathF.PI) * height * 0.03f;
                if (sigma < 0.3f || !ReferenceEquals(_canvas, _frame)) break;
                var smaller = Math.Clamp(sigma / 3, 1, 6);
                _canvas.Flush();
                using var full = SKImage.FromPixelCopy(_bitmap.Info, _bitmap.GetPixels(), _bitmap.RowBytes);
                var info = new SKImageInfo(Math.Max(1, (int)MathF.Ceiling(width / smaller)), Math.Max(1, (int)MathF.Ceiling(height / smaller)), SKColorType.Rgba8888, SKAlphaType.Premul);
                using var small = SKSurface.Create(info);
                var linear = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
                using (var blur = SKImageFilter.CreateBlur(sigma / smaller, sigma / smaller, SKShaderTileMode.Clamp))
                using (var soft = new SKPaint { ImageFilter = blur })
                    small.Canvas.DrawImage(full, new SKRect(0, 0, info.Width, info.Height), linear, soft);
                using var blurred = small.Snapshot();
                using var replace = new SKPaint { BlendMode = SKBlendMode.Src };
                _canvas.Save();
                _canvas.ResetMatrix();
                _canvas.DrawImage(blurred, frame, linear, replace);
                _canvas.Restore();
                break;
            }
            case "glitch":
            {
                // Rows of the picture jump to the side and the colors divide, as a fault of a video signal. Each
                // row draws three times, one time for each color part, and the three parts add.
                if (done < 0.5f) DrawScene(before, last, drift, 1);
                else DrawScene(scene, time, drift, 1);
                if (!ReferenceEquals(_canvas, _frame)) break;
                _canvas.Flush();
                using var full = SKImage.FromPixelCopy(_bitmap.Info, _bitmap.GetPixels(), _bitmap.RowBytes);
                // A number from 0 to 1 that is a function of a row and of a step of the transition.
                static float Hash(float n) => (float)(Math.Sin(n * 91.3458) * 47453.5453 - Math.Floor(Math.Sin(n * 91.3458) * 47453.5453));
                float strength = MathF.Sin(done * MathF.PI), band = height * 0.045f, step = MathF.Floor(done * 12), split = width * 0.012f * strength;
                var nearest = new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None);
                using var red = SKColorFilter.CreateColorMatrix([1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0]);
                using var green = SKColorFilter.CreateColorMatrix([0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0]);
                using var blue = SKColorFilter.CreateColorMatrix([0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0]);
                _canvas.Save();
                _canvas.ResetMatrix();
                _canvas.Clear(SKColors.Black);
                using var part = new SKPaint { BlendMode = SKBlendMode.Plus };
                for (var row = 0; row * band < height; row++)
                {
                    var shift = Hash(row * 3 + step) >= 0.55f ? (Hash(row + step * 17) - 0.5f) * width * 0.18f * strength : 0;
                    var source = new SKRect(0, row * band, width, Math.Min(height, (row + 1) * band));
                    foreach (var (filter, offset) in ((SKColorFilter, float)[])[(red, -split), (green, 0), (blue, split)])
                    {
                        part.ColorFilter = filter;
                        var target = source;
                        target.Offset(-shift + offset, 0);
                        _canvas.DrawImage(full, source, target, nearest, part);
                    }
                }
                _canvas.Restore();
                break;
            }
            default:
            {
                // The picture becomes large blocks, changes, and becomes sharp again. A small copy of the picture,
                // drawn large with no smooth change between two pixels, gives the blocks.
                if (done < 0.5f) DrawScene(before, last, drift, 1);
                else DrawScene(scene, time, drift, 1);
                var size = 1 + MathF.Sin(done * MathF.PI) * height * 0.06f;
                if (size < 1.5f || !ReferenceEquals(_canvas, _frame)) break;
                _canvas.Flush();
                using var full = SKImage.FromPixelCopy(_bitmap.Info, _bitmap.GetPixels(), _bitmap.RowBytes);
                var info = new SKImageInfo(Math.Max(1, (int)(width / size)), Math.Max(1, (int)(height / size)), SKColorType.Rgba8888, SKAlphaType.Premul);
                using var small = SKSurface.Create(info);
                small.Canvas.DrawImage(full, new SKRect(0, 0, info.Width, info.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
                using var blocks = small.Snapshot();
                using var replace = new SKPaint { BlendMode = SKBlendMode.Src };
                _canvas.Save();
                _canvas.ResetMatrix();
                _canvas.DrawImage(blocks, frame, new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None), replace);
                _canvas.Restore();
                break;
            }
        }
    }

    private SKSurface? _smallSurface;

    /// <summary>
    /// Draws a shader over the full frame. A shader runs on the processor for each pixel. The live player and the
    /// preview thus draw it at half of the size in each direction, which is four times faster and a little less sharp.
    /// </summary>
    private void DrawShaderFrame(SKShader shader, SKBlendMode blend, SKRect? area = null)
    {
        // With an area, the shader draws only that part of the frame. The area has full pixels at half of the size.
        var frame = area is { } part ? SKRect.Create(MathF.Floor(part.Left / 2) * 2, MathF.Floor(part.Top / 2) * 2, MathF.Ceiling(part.Width / 2 + 1) * 2, MathF.Ceiling(part.Height / 2 + 1) * 2)
            : new SKRect(0, 0, _timeline.Width, _timeline.Height);
        if (frame.Width < 1 || frame.Height < 1) return;
        _canvas.Save();
        _canvas.ResetMatrix();
        // The window of the live player and of the preview sets FastVideo. The MP4 of a talk does not, thus it keeps the full size.
        if (!FastVideo)
        {
            using var fill = new SKPaint { Shader = shader, BlendMode = blend };
            _canvas.DrawRect(frame, fill);
        }
        else
        {
            _smallSurface ??= SKSurface.Create(new SKImageInfo((_timeline.Width + 1) / 2, (_timeline.Height + 1) / 2, SKColorType.Rgba8888, SKAlphaType.Premul));
            var small = _smallSurface.Canvas;
            small.RestoreToCount(1);
            small.Save();
            small.Scale(0.5f);
            using (var fill = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src })
                small.DrawRect(frame, fill);
            small.Restore();
            using var picture = _smallSurface.Snapshot();
            using var paint = new SKPaint { BlendMode = blend };
            // Only the part of the small picture that the shader drew goes into the frame.
            var source = new SKRect(frame.Left / 2, frame.Top / 2, frame.Right / 2, frame.Bottom / 2);
            _canvas.Save();
            _canvas.ClipRect(frame);
            _canvas.DrawImage(picture, source, frame, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
            _canvas.Restore();
        }
        _canvas.Restore();
    }

    /// <summary>
    /// Starts an effect: the nodes that draw after this call draw into a clear picture and not into the frame.
    /// Returns the canvas that the nodes did draw on before.
    /// </summary>
    private SKCanvas BeginEffect()
    {
        if (_effectDepth == _effectSurfaces.Count)
            _effectSurfaces.Add(SKSurface.Create(new SKImageInfo(_timeline.Width, _timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul)));
        var before = _canvas;
        var canvas = _effectSurfaces[_effectDepth++].Canvas;
        canvas.RestoreToCount(1);
        canvas.Clear(SKColors.Transparent);
        canvas.SetMatrix(before.TotalMatrix);
        _canvas = canvas;
        return before;
    }

    /// <summary>Ends an effect: the shader of the effect draws the picture of the nodes on the canvas from before.</summary>
    /// <summary>
    /// The part of the frame that the shader of an effect of a node must draw: the box of the node, or of all the
    /// nodes of a group, with a margin for the pixels that the effect moves. A shader runs for each pixel, thus a
    /// small part is much faster than the full frame. Null for a node with no box, which gets the full frame.
    /// </summary>
    private SKRect? Area(Node node, double time)
    {
        SKRect? Box(Node part) => part.Kind == NodeKind.Group
            ? Children(part).Select(Box).Aggregate((SKRect?)null, (all, box) => all is null ? box : box is null ? all : SKRect.Union(all.Value, box.Value))
            : Geometry.Bounds(_timeline, part, time);
        if (Box(node) is not { } box) return null;
        // The glitch effect moves a row by a part of the width of the frame.
        var margin = MathF.Max(40, _timeline.Width * 0.1f);
        box.Inflate(margin, margin);
        // The box is in the space of the scene, and the matrix of the scene puts it into the frame.
        box = _sceneMatrix.MapRect(box);
        return box.IntersectsWith(new SKRect(0, 0, _timeline.Width, _timeline.Height)) ? SKRect.Intersect(box, new SKRect(0, 0, _timeline.Width, _timeline.Height)) : SKRect.Empty;
    }

    private void EndEffect(SKCanvas before, string effect, float strength, float seconds, SKBlendMode blend, SKRect? area = null)
    {
        _canvas.Flush();
        _canvas = before;
        using var picture = _effectSurfaces[--_effectDepth].Snapshot();
        if (Effects.Native.Contains(effect))
        {
            DrawNativeEffect(picture, effect, strength, blend);
            return;
        }
        var compiled = Effects.Compile(effect);
        using var content = picture.ToShader(SKShaderTileMode.Decal, SKShaderTileMode.Decal, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
        using var uniforms = new SKRuntimeEffectUniforms(compiled);
        if (compiled.Uniforms.Contains(Effects.Resolution)) uniforms[Effects.Resolution] = new[] { (float)_timeline.Width, _timeline.Height };
        if (compiled.Uniforms.Contains(Effects.Time)) uniforms[Effects.Time] = seconds;
        if (compiled.Uniforms.Contains(Effects.Value)) uniforms[Effects.Value] = strength;
        using var children = new SKRuntimeEffectChildren(compiled);
        children[Effects.Content] = content;
        using var shader = compiled.ToShader(uniforms, children);
        DrawShaderFrame(shader, blend, area);
    }

    private static SKBlendMode BlendMode(string name) => name switch
    {
        "add" => SKBlendMode.Plus,
        "screen" => SKBlendMode.Screen,
        "multiply" => SKBlendMode.Multiply,
        "overlay" => SKBlendMode.Overlay,
        "lighten" => SKBlendMode.Lighten,
        "darken" => SKBlendMode.Darken,
        _ => SKBlendMode.SrcOver,
    };

    /// <summary>
    /// Sets the clip of a group on the canvas and returns true. The caller restores the canvas after it draws the
    /// nodes of the group. Returns false, with no change, if the group has no projection into the frame.
    /// </summary>
    private bool Clip(Node group, double time, Matrix4x4 world)
    {
        if (Geometry.Projection(_timeline, world) is not { } projection) return false;
        float width = (float)group.Value(Node.ClipWidth, time), height = (float)group.Value(Node.ClipHeight, time);
        float x = (float)group.Value(Node.ClipX, time), y = (float)group.Value(Node.ClipY, time);
        var box = new SKRect(x - width / 2, y - height / 2, x + width / 2, y + height / 2);
        var before = _canvas.TotalMatrix;
        _canvas.Save();
        _canvas.SetMatrix(_sceneMatrix);
        _canvas.Concat(projection);
        // An ellipse is a rectangle whose corners have half of its width and half of its height as their radius.
        using var shape = group.Clip!.Ellipse ? new SKRoundRect(box, width / 2, height / 2) : new SKRoundRect(box, (float)group.Clip.Radius);
        _canvas.ClipRoundRect(shape, antialias: true);
        // The clip stays on the canvas. The matrix goes back, because each node sets its own matrix.
        _canvas.SetMatrix(before);
        return true;
    }

    private IReadOnlyList<Node> Children(Node group)
    {
        if (_children.TryGetValue(group, out var children)) return children;
        return _children[group] = [.. _timeline.Scenes.SelectMany(s => s.Nodes).Where(n => n.Parent == group)];
    }

    private void DrawNode(Node node, double time, double drift, Matrix4x4 world, double opacity)
    {
        var alpha = (byte)Math.Round(opacity * 255);
        static byte Part(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
        var type = NodeType.For(node.Kind);
        var fill = !type.HasFill
            ? SKColors.White
            : new SKColor(Part(node.Value(Node.FillRed, time)), Part(node.Value(Node.FillGreen, time)), Part(node.Value(Node.FillBlue, time)));
        using var paint = new SKPaint { IsAntialias = true, Color = fill.WithAlpha(alpha) };
        using var outline = type.HasSize && node.Stroke.Length > 0 && node.StrokeWidth > 0
            ? new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(Part(node.Value(Node.StrokeRed, time)), Part(node.Value(Node.StrokeGreen, time)), Part(node.Value(Node.StrokeBlue, time))).WithAlpha(alpha),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = (float)node.StrokeWidth,
            }
            : null;
        var filled = node.Fill != Node.NoFill;

        _canvas.Save();
        var flat = node.Parent is null && (node.Camera is null || Geometry.IsAtRest(node.Camera, time)) && node.Value(Node.Z, time) == 0 && node.Value(Node.RotationX, time) == 0 && node.Value(Node.RotationY, time) == 0;
        if (flat)
        {
            var scale = (float)node.Value(Node.Scale, time);
            _canvas.Translate((float)node.Value(Node.X, time), (float)node.Value(Node.Y, time));
            _canvas.RotateDegrees((float)node.Value(Node.Rotation, time));
            _canvas.Scale(scale);
        }
        else if (Geometry.Projection(_timeline, world) is { } projection)
        {
            // The projection is for the full frame. The matrix of the scene comes first, thus a node in a group
            // follows a transition that moves or scales its scene.
            _canvas.SetMatrix(_sceneMatrix);
            _canvas.Concat(projection);
        }
        else
        {
            _canvas.Restore();
            return;
        }

        float width = type.HasSize ? (float)node.Value(Node.WidthTrack, time) : 0, height = type.HasSize ? (float)node.Value(Node.HeightTrack, time) : 0;
        float halfWidth = width / 2, halfHeight = height / 2;
        // The anchor is the point of the node that is at its position. The default is the center.
        if (type.HasSize)
            _canvas.Translate(-node.AnchorX * halfWidth, -node.AnchorY * halfHeight);
        var box = new SKRect(-halfWidth, -halfHeight, halfWidth, halfHeight);
        var radius = (float)node.Radius;

        // A panel of frosted glass: the picture below the rectangle gets a blur before the rectangle draws.
        if (node.Kind == NodeKind.Rect && node.BackdropBlur > 0) BlurBelow(box, radius, (float)node.BackdropBlur);

        using var gradient = node.Gradient.Count > 1 && node.Kind is NodeKind.Rect or NodeKind.Ellipse or NodeKind.Text or NodeKind.Line
            ? Gradient(node.Gradient, node.GradientAngle, node.Radial, type.HasSize ? box : Geometry.LocalBox(node, time) ?? box)
            : null;
        if (gradient is not null)
        {
            paint.Color = SKColors.White.WithAlpha(alpha);
            paint.Shader = gradient;
        }

        // The shadow and the blur are filters of the paint that draws the content of the node.
        using var filter = Filter(node, time);
        if (filter is not null) (filled || outline is null ? paint : outline).ImageFilter = filter;

        type.Draw(this, new Shape(node, time, drift, paint, outline, filled, box, radius, flat, _mediaTime));
        _canvas.Restore();
    }

    /// <summary>
    /// Draws an image into a rectangle. A node that is not flat gets the image as the fill of a rectangle, because
    /// Skia then makes the edges of the rectangle smooth.
    /// </summary>
    private void DrawPicture(SKImage image, SKRect rect, float radius, SKPaint paint, SKPaint? outline, bool flat)
    {
        if (radius > 0)
        {
            _canvas.Save();
            using var corners = new SKRoundRect(rect, radius);
            _canvas.ClipRoundRect(corners, SKClipOperation.Intersect, antialias: true);
        }

        if (flat)
        {
            _canvas.DrawImage(image, rect, Sampling, paint);
        }
        else
        {
            var fit = SKMatrix.CreateScaleTranslation(rect.Width / image.Width, rect.Height / image.Height, rect.Left, rect.Top);
            using var shader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, Sampling, fit);
            paint.Shader = shader;
            _canvas.DrawRect(rect, paint);
            paint.Shader = null;
        }

        if (radius > 0) _canvas.Restore();
        if (outline is not null) _canvas.DrawRoundRect(rect, radius, radius, outline);
    }

    private static SKShader Gradient(IReadOnlyList<string> colors, double angle, bool radial, SKRect box)
    {
        var stops = colors.Select(Color).ToArray();
        var center = new SKPoint(box.MidX, box.MidY);
        if (radial) return SKShader.CreateRadialGradient(center, Math.Max(box.Width, box.Height) / 2, stops, SKShaderTileMode.Clamp);

        // The gradient goes through the center of the box in the direction of the angle, from edge to edge.
        var direction = new SKPoint(MathF.Cos((float)(angle * Math.PI / 180)), MathF.Sin((float)(angle * Math.PI / 180)));
        var reach = Math.Abs(direction.X) * box.Width / 2 + Math.Abs(direction.Y) * box.Height / 2;
        return SKShader.CreateLinearGradient(
            new SKPoint(center.X - direction.X * reach, center.Y - direction.Y * reach),
            new SKPoint(center.X + direction.X * reach, center.Y + direction.Y * reach),
            stops, SKShaderTileMode.Clamp);
    }

    /// <summary>The image filter for the blur and the shadow of a node, or null if the node has neither.</summary>
    private static SKImageFilter? Filter(Node node, double time)
    {
        var blur = (float)node.Value(Node.Blur, time) / 2;
        SKImageFilter? filter = blur > 0 ? SKImageFilter.CreateBlur(blur, blur) : null;
        if (node.Shadow is not { } shadow) return filter;

        var color = Color(shadow.Color).WithAlpha((byte)Math.Round(shadow.Opacity * 255));
        var sigma = (float)shadow.Blur / 2;
        var result = SKImageFilter.CreateDropShadow((float)shadow.X, (float)shadow.Y, sigma, sigma, color, filter);
        filter?.Dispose();
        return result;
    }

    /// <summary>Gives the picture below a box a blur, inside the box only.</summary>
    private void BlurBelow(SKRect box, float radius, float blur)
    {
        using var corners = new SKRoundRect(box, radius);
        using var filter = SKImageFilter.CreateBlur(blur / 2, blur / 2, SKShaderTileMode.Clamp);
        _canvas.Save();
        _canvas.ClipRoundRect(corners, SKClipOperation.Intersect, antialias: true);
        // A layer that starts with the blurred picture below it, and that draws nothing more, puts that picture back.
        _canvas.SaveLayer(new SKCanvasSaveLayerRec { Bounds = box, Backdrop = filter });
        _canvas.Restore();
        _canvas.Restore();
    }

    SKCanvas IDrawHost.Canvas => _canvas;

    Timeline IDrawHost.Timeline => _timeline;

    SKImage IDrawHost.Image(Node node)
    {
        if (_images.TryGetValue(node, out var image)) return image;
        // The picture comes from a copy of the bytes of the file. A picture from a path keeps the file open, and
        // Windows then does not let a different program write that file while a preview shows it.
        using var data = File.Exists(node.Source) ? SKData.CreateCopy(File.ReadAllBytes(node.Source)) : null;
        return _images[node] = (data is null ? null : SKImage.FromEncodedData(data))
            ?? throw new ScriptException($"Limelight cannot read the image \"{node.Source}\".");
    }

    IFrameSource IDrawHost.Video(Node node) => Video(node);

    SKImage IDrawHost.Embed(Node node, double time)
    {
        // The scene of an embed node has its own renderer, which draws its frame as the renderer of a presentation does.
        if (!_embeds.TryGetValue(node, out var inner)) _embeds[node] = inner = new FrameRenderer(node.Inner!) { Live = Live, FastVideo = FastVideo };
        // The embedded scene shows the state that this renderer shows.
        inner.State = State;
        inner.Draw(time);
        return SKImage.FromPixelCopy(inner._bitmap.Info, inner._bitmap.GetPixels(), inner._bitmap.RowBytes);
    }

    SkiaSharp.Skottie.Animation IDrawHost.Lottie(Node node)
    {
        if (_lotties.TryGetValue(node, out var animation)) return animation;
        return _lotties[node] = Limelight.Core.Lottie.Open(node.Source);
    }

    void IDrawHost.Picture(SKImage image, SKRect rect, float radius, SKPaint paint, SKPaint? outline, bool flat) =>
        DrawPicture(image, rect, radius, paint, outline, flat);

    private IFrameSource Video(Node node)
    {
        if (_videos.TryGetValue(node, out var video)) return video;
        var (width, height) = VideoSource.FrameSize(node);
        var fps = _timeline.Fps;
        if (node.Source.EndsWith(H264Video.Extension, StringComparison.OrdinalIgnoreCase))
            return _videos[node] = new H264Video(node.Source);
        if (FastVideo && node.SourceEnd - node.SourceStart <= LongestCachedPart)
            return _videos[node] = new H264Video(H264Video.Cached(node, fps));
        return _videos[node] = new VideoSource(node.Source, node.SourceStart, width, height, fps);
    }

    /// <summary>
    /// Opens each video before the first frame, thus the first frame of a video node has no delay. A window calls
    /// this one time before the playback starts.
    /// </summary>
    public void Prepare()
    {
        foreach (var node in _timeline.Scenes.SelectMany(s => s.Nodes).Where(n => n.Kind == NodeKind.Video)) Video(node);
    }

    private static SKColor Color(string text) =>
        SKColor.TryParse(text, out var color)
            ? color
            : throw new ScriptException($"The color \"{text}\" is not valid. Use a hex color such as #ff8800.");

    public void Dispose()
    {
        foreach (var image in _images.Values) image.Dispose();
        foreach (var video in _videos.Values) video.Dispose();
        foreach (var animation in _lotties.Values) animation.Dispose();
        foreach (var inner in _embeds.Values) inner.Dispose();
        foreach (var surface in _effectSurfaces) surface.Dispose();
        _smallSurface?.Dispose();
        _frame.Dispose();
        _bitmap.Dispose();
    }
}
