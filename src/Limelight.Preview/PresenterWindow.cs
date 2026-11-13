using Limelight.Core;
using SDL;
using static SDL.SDL3;

namespace Limelight.Preview;

/// <summary>
/// The window of the presenter view. It shows the picture of a <see cref="PresenterView"/>, with the current frame
/// of the presentation in the box that the view keeps for it.
/// </summary>
internal sealed unsafe class PresenterWindow : IDisposable
{
    private readonly SDL_Renderer* _renderer;
    private readonly SDL_Texture* _panel;
    private SDL_Texture* _frame;
    private PresenterView? _view;
    private PresenterState? _state;
    private Timeline? _timeline;

    public PresenterWindow()
    {
        Window = SDL_CreateWindow("Presenter view", 1280, 720, SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY);
        if (Window == null) throw Failure("open the window of the presenter view");
        Id = SDL_GetWindowID(Window);
        _renderer = SDL_CreateRenderer(Window, (byte*)null);
        if (_renderer == null) throw Failure("make the renderer of the presenter view");
        // The window of the presentation sets the frame rate. A second wait for the display makes the playback slow.
        SDL_SetRenderVSync(_renderer, 0);
        SDL_SetRenderLogicalPresentation(_renderer, PresenterView.Width, PresenterView.Height, SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_LETTERBOX);
        _panel = SDL_CreateTexture(_renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888, SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, PresenterView.Width, PresenterView.Height);
        if (_panel == null) throw Failure("make the texture of the presenter view");
    }

    public SDL_Window* Window { get; }

    public SDL_WindowID Id { get; }

    /// <summary>Sets the timeline that the view shows.</summary>
    public void Load(Timeline timeline)
    {
        _view?.Dispose();
        _view = new PresenterView(timeline);
        _state = null;
        if (_frame != null && (_timeline!.Width != timeline.Width || _timeline.Height != timeline.Height))
        {
            SDL_DestroyTexture(_frame);
            _frame = null;
        }
        _timeline = timeline;
        if (_frame == null)
            _frame = SDL_CreateTexture(_renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888, SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, timeline.Width, timeline.Height);
        if (_frame == null) throw Failure("make the frame texture of the presenter view");
    }

    /// <summary>The box of the frame in the window: the box that the view keeps for it, or the largest box in the window.</summary>
    private SDL_FRect FrameBox(bool full)
    {
        if (!full)
        {
            var box = _view!.FrameBox;
            return new SDL_FRect { x = box.Left, y = box.Top, w = box.Width, h = box.Height };
        }
        var scale = Math.Min((float)PresenterView.Width / _timeline!.Width, (float)PresenterView.Height / _timeline.Height);
        float width = _timeline.Width * scale, height = _timeline.Height * scale;
        return new SDL_FRect { x = (PresenterView.Width - width) / 2, y = (PresenterView.Height - height) / 2, w = width, h = height };
    }

    /// <summary>The point of the frame at the place of a mouse event in this window, or null if the place is not on the frame.</summary>
    public (float X, float Y)? FramePoint(SDL_Event* e, bool full)
    {
        if (_view is null || _timeline is null) return null;
        SDL_ConvertEventToRenderCoordinates(_renderer, e);
        var box = FrameBox(full);
        float x = (e->button.x - box.x) / box.w, y = (e->button.y - box.y) / box.h;
        return x is >= 0 and < 1 && y is >= 0 and < 1 ? (x * _timeline.Width, y * _timeline.Height) : null;
    }

    /// <summary>Shows a frame of the presentation and the state of the playback.</summary>
    /// <param name="full">True to show only the frame, as large as possible. The scene overview for the presenter uses this.</param>
    public void Show(ReadOnlySpan<byte> frame, PresenterState state, bool full)
    {
        if (_view is null || _timeline is null) return;
        fixed (byte* pixels = frame)
            SDL_UpdateTexture(_frame, null, (nint)pixels, _timeline.Width * 4);
        // The view draws again only when its data changes, which is one time for each second while nothing occurs.
        if (state != _state)
        {
            _state = state;
            fixed (byte* pixels = _view.Draw(state))
                SDL_UpdateTexture(_panel, null, (nint)pixels, PresenterView.Width * 4);
        }

        var target = FrameBox(full);
        SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 255);
        SDL_RenderClear(_renderer);
        if (!full) SDL_RenderTexture(_renderer, _panel, null, null);
        SDL_RenderTexture(_renderer, _frame, null, &target);
        SDL_RenderPresent(_renderer);
    }

    public void Dispose()
    {
        _view?.Dispose();
        if (_frame != null) SDL_DestroyTexture(_frame);
        SDL_DestroyTexture(_panel);
        SDL_DestroyRenderer(_renderer);
        SDL_DestroyWindow(Window);
    }

    private static InvalidOperationException Failure(string action) =>
        new($"The preview cannot {action}: {SDL_GetError()}");
}
