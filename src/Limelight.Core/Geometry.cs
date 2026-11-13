using System.Numerics;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>Calculates where a node is in the frame at a time, with no picture.</summary>
public static class Geometry
{
    /// <summary>The distance from the viewer to the plane of the frame.</summary>
    public static float Distance(Timeline timeline) =>
        (float)(timeline.Perspective > 0 ? timeline.Perspective : 2.0 * timeline.Height);

    /// <summary>
    /// The transform of a node relative to its parent: the scale, then the rotation in the plane, then the rotation
    /// around the Y axis, then the rotation around the X axis, then the position.
    /// </summary>
    public static Matrix4x4 Local(Node node, double time)
    {
        static float Radians(double degrees) => (float)(degrees * Math.PI / 180);
        var scale = (float)node.Value(Node.Scale, time);
        return Matrix4x4.CreateScale(scale)
            * Matrix4x4.CreateRotationZ(Radians(node.Value(Node.Rotation, time)))
            * Matrix4x4.CreateRotationY(Radians(node.Value(Node.RotationY, time)))
            * Matrix4x4.CreateRotationX(Radians(node.Value(Node.RotationX, time)))
            * Matrix4x4.CreateTranslation((float)node.Value(Node.X, time), (float)node.Value(Node.Y, time), (float)node.Value(Node.Z, time));
    }

    /// <summary>The transform of a node relative to the frame, through all its groups.</summary>
    public static Matrix4x4 World(Node node, double time) =>
        node.Parent is null ? Local(node, time) * Camera(node.Camera, time) : Local(node, time) * World(node.Parent, time);

    /// <summary>
    /// The transform of a camera: the point of the scene that the camera looks at goes to the center of the frame,
    /// and the scene gets the zoom and the opposite of the rotation of the camera around that point.
    /// </summary>
    public static Matrix4x4 Camera(Node? camera, double time)
    {
        if (camera is null || IsAtRest(camera, time)) return Matrix4x4.Identity;
        return Matrix4x4.CreateTranslation(-(float)camera.Value(Node.X, time), -(float)camera.Value(Node.Y, time), 0)
            * Matrix4x4.CreateRotationZ(-(float)(camera.Value(Node.Rotation, time) * Math.PI / 180))
            * Matrix4x4.CreateScale((float)camera.Value(Node.Scale, time))
            * Matrix4x4.CreateTranslation((float)camera.Width / 2, (float)camera.Height / 2, 0);
    }

    /// <summary>True if a camera looks at the center of the frame with no zoom and no rotation.</summary>
    public static bool IsAtRest(Node camera, double time) =>
        camera.Value(Node.X, time) == camera.Width / 2 && camera.Value(Node.Y, time) == camera.Height / 2
        && camera.Value(Node.Scale, time) == 1 && camera.Value(Node.Rotation, time) == 0;

    /// <summary>
    /// Makes the matrix that draws the flat picture of a node at its place in space. The viewer is in front of the
    /// center of the frame at the perspective distance, thus a near point is large and a far point is small.
    /// Returns null if the node is behind the viewer.
    /// </summary>
    public static SKMatrix? Projection(Timeline timeline, Matrix4x4 world)
    {
        var distance = Distance(timeline);
        float centerX = timeline.Width / 2f, centerY = timeline.Height / 2f;
        if (1 - world.M43 / distance <= 0.01f) return null;

        // A point of the picture (u, v) is at u * row 1 + v * row 2 + row 4 of the world matrix.
        return new SKMatrix
        {
            ScaleX = world.M11 - centerX * world.M13 / distance,
            SkewX = world.M21 - centerX * world.M23 / distance,
            TransX = world.M41 - centerX * world.M43 / distance,
            SkewY = world.M12 - centerY * world.M13 / distance,
            ScaleY = world.M22 - centerY * world.M23 / distance,
            TransY = world.M42 - centerY * world.M43 / distance,
            Persp0 = -world.M13 / distance,
            Persp1 = -world.M23 / distance,
            Persp2 = 1 - world.M43 / distance,
        };
    }

    /// <summary>
    /// The box of the content of a node in its own space, before its transform. A group has no content, thus it has
    /// no box.
    /// </summary>
    public static SKRect? LocalBox(Node node, double time)
    {
        switch (node.Kind)
        {
            case NodeKind.Group:
                return null;
            case NodeKind.Text:
                using (var font = Fonts.For(node))
                {
                    var block = TextLayout.Of(node, font);
                    var left = node.Align switch { TextAlign.Left => 0, TextAlign.Right => -block.Width, _ => -block.Width / 2 };
                    return new SKRect(left, -block.Height / 2, left + block.Width, block.Height / 2);
                }
            case NodeKind.Line:
                float minX = 0, minY = 0, maxX = 0, maxY = 0;
                foreach (var (x, y) in node.Points)
                {
                    minX = Math.Min(minX, (float)x);
                    maxX = Math.Max(maxX, (float)x);
                    minY = Math.Min(minY, (float)y);
                    maxY = Math.Max(maxY, (float)y);
                }
                var half = (float)node.StrokeWidth / 2;
                return new SKRect(minX - half, minY - half, maxX + half, maxY + half);
            default:
                float halfWidth = (float)node.Value(Node.WidthTrack, time) / 2, halfHeight = (float)node.Value(Node.HeightTrack, time) / 2;
                float centerX = -node.AnchorX * halfWidth, centerY = -node.AnchorY * halfHeight;
                return new SKRect(centerX - halfWidth, centerY - halfHeight, centerX + halfWidth, centerY + halfHeight);
        }
    }

    /// <summary>
    /// The smallest box in the frame, with sides parallel to the frame, that holds the content of a node at a time.
    /// Returns null for a group and for a node behind the viewer.
    /// </summary>
    public static SKRect? Bounds(Timeline timeline, Node node, double time)
    {
        if (LocalBox(node, time) is not { } box || Projection(timeline, World(node, time)) is not { } matrix) return null;
        SKPoint[] corners = [new(box.Left, box.Top), new(box.Right, box.Top), new(box.Right, box.Bottom), new(box.Left, box.Bottom)];
        var mapped = corners.Select(matrix.MapPoint).ToArray();
        return new SKRect(mapped.Min(p => p.X), mapped.Min(p => p.Y), mapped.Max(p => p.X), mapped.Max(p => p.Y));
    }

    /// <summary>The size in the frame of one unit of the height of a node. A text of size 40 with a value of 0.5 shows at 20 pixels.</summary>
    public static float VerticalScale(Timeline timeline, Node node, double time)
    {
        if (Projection(timeline, World(node, time)) is not { } matrix) return 0;
        return SKPoint.Distance(matrix.MapPoint(new SKPoint(0, 0)), matrix.MapPoint(new SKPoint(0, 1)));
    }

    /// <summary>The opacity that a node shows with: its own opacity, times that of each of its groups, times the fade of its scene.</summary>
    public static double Opacity(Scene scene, Node node, double time)
    {
        var opacity = scene.Opacity(time);
        for (var current = node; current is not null; current = current.Parent)
            opacity *= Math.Clamp(current.Value(Node.Opacity, time), 0, 1);
        return opacity;
    }
}
