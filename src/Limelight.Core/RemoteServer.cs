using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using QRCoder;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>One command from the remote: next, back, scene, choose or clock, with its argument.</summary>
public sealed record RemoteCommand(string Name, string Argument = "");

/// <summary>The data that the remote shows.</summary>
/// <param name="Scenes">The names of all scenes.</param>
/// <param name="Choices">The keys of the choice mark where the playback waits, each with its scene. Empty if the playback does not wait at a choice mark.</param>
public sealed record RemoteState(PresenterState Presenter, IReadOnlyList<string> Scenes, IReadOnlyDictionary<string, string> Choices)
{
    public static RemoteState From(PreviewSession session, TimeSpan elapsed, DateTime now, TimeSpan inScene = default) => new(
        PresenterState.From(session, elapsed, now, inScene),
        [.. session.Timeline.Scenes.Select(s => s.Label)],
        session.Choice?.Choices ?? new Dictionary<string, string>());
}

/// <summary>
/// A small web server that makes a phone the remote of a live presentation. The page shows the current frame, the
/// note and the state of the playback, and it has buttons for the keys of the presenter.
///
/// The server listens on the local network. Each address has a random code, and a request with no code gets no
/// answer with content. The commands only move the playback. The server reads no file and writes no file.
/// The window thread gives the server the state and the frames, and takes the commands from it, thus only that
/// thread uses the session.
/// </summary>
public sealed class RemoteServer : IDisposable
{
    /// <summary>The first port that the server tries. If a different program uses it, the system selects a port.</summary>
    public const int DefaultPort = 8765;

    private const int FrameWidth = 640;
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(300);

    private readonly TcpListener _listener;
    private readonly string _code;
    private readonly ConcurrentQueue<RemoteCommand> _commands = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private volatile string _state = "{}";
    private volatile byte[] _frame = [];
    private int _version;
    private TimeSpan _lastFrame = TimeSpan.FromSeconds(-1);
    private ulong _lastHash;
    private volatile bool _closed;

    public RemoteServer(int port = DefaultPort)
    {
        _code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        try
        {
            _listener = new TcpListener(IPAddress.Any, port);
            _listener.Start();
        }
        catch (SocketException)
        {
            _listener = new TcpListener(IPAddress.Any, 0);
            _listener.Start();
        }
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        new Thread(Accept) { IsBackground = true, Name = "Limelight remote" }.Start();
    }

    public int Port { get; }

    /// <summary>The address of the remote page for a phone on the same network.</summary>
    public string Url => $"http://{LocalAddress()}:{Port}/{_code}/";

    /// <summary>The address of the remote page for this computer.</summary>
    public string LocalUrl => $"http://127.0.0.1:{Port}/{_code}/";

    /// <summary>True after a phone asked for the page or sent a command.</summary>
    public bool Used { get; private set; }

    /// <summary>Gives the server the state that the page shows.</summary>
    public void Publish(RemoteState state)
    {
        var presenter = state.Presenter;
        _state = JsonSerializer.Serialize(new
        {
            scene = presenter.Scene,
            scenes = state.Scenes,
            note = presenter.Note,
            status = presenter.Status,
            waits = presenter.Waits,
            seconds = presenter.Seconds,
            clock = presenter.Clock,
            sceneSeconds = presenter.SceneSeconds,
            target = presenter.Target,
            late = presenter.Late,
            choices = state.Choices,
            frame = _version,
        });
    }

    /// <summary>
    /// Gives the server the current frame. The server keeps a small JPEG of it. It makes a new JPEG only some
    /// times in each second and only if the frame changed, thus it uses little time of the window thread.
    /// </summary>
    public void PublishFrame(ReadOnlySpan<byte> rgba, int width, int height)
    {
        if (_clock.Elapsed - _lastFrame < FrameInterval) return;
        _lastFrame = _clock.Elapsed;
        // A sum of some pixels tells if the frame changed.
        ulong hash = 14695981039346656037;
        for (var i = 0; i < rgba.Length; i += 4 * 97) hash = (hash ^ rgba[i] ^ ((ulong)rgba[i + 1] << 8) ^ ((ulong)rgba[i + 2] << 16)) * 1099511628211;
        if (hash == _lastHash && _frame.Length > 0) return;
        _lastHash = hash;

        using var full = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        rgba.CopyTo(full.GetPixelSpan());
        using var small = full.Resize(new SKImageInfo(FrameWidth, Math.Max(1, FrameWidth * height / width)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var data = small.Encode(SKEncodedImageFormat.Jpeg, 70);
        _frame = data.ToArray();
        Interlocked.Increment(ref _version);
    }

    /// <summary>Takes the next command from a phone, if there is one.</summary>
    public bool TryRead(out RemoteCommand command) => _commands.TryDequeue(out command!);

    /// <summary>A picture with a QR code of the address and the address as text, for the window of the presentation. The pixels are RGBA.</summary>
    public (byte[] Pixels, int Width, int Height) Overlay()
    {
        using var generator = new QRCodeGenerator();
        using var code = generator.CreateQrCode(Url, QRCodeGenerator.ECCLevel.M);
        var modules = code.ModuleMatrix;
        const int cell = 12, margin = 40, text = 110;
        int size = modules.Count * cell + margin * 2, height = size + text;
        using var bitmap = new SKBitmap(new SKImageInfo(size, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        for (var y = 0; y < modules.Count; y++)
            for (var x = 0; x < modules.Count; x++)
                if (modules[y][x]) canvas.DrawRect(margin + x * cell, margin + y * cell, cell, cell, paint);
        using var bold = new SKFont(Fonts.Default(bold: true), 26);
        using var small = new SKFont(Fonts.Default(), 20);
        canvas.DrawText("Scan with a phone on the same network", size / 2f, size + 18, SKTextAlign.Center, bold, paint);
        canvas.DrawText(Url, size / 2f, size + 52, SKTextAlign.Center, small, paint);
        canvas.DrawText("Q hides this code.", size / 2f, size + 84, SKTextAlign.Center, small, paint);
        return (bitmap.GetPixelSpan().ToArray(), size, height);
    }

    /// <summary>An IPv4 address of this computer on a network that is not the computer itself.</summary>
    private static string LocalAddress()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                .Select(a => a.Address.ToString())
                // An address that the computer gave to itself has no network behind it.
                .OrderBy(a => a.StartsWith("169.254.", StringComparison.Ordinal))
                .FirstOrDefault() ?? "127.0.0.1";
        }
        catch (NetworkInformationException)
        {
            return "127.0.0.1";
        }
    }

    private void Accept()
    {
        while (!_closed)
        {
            try
            {
                var client = _listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(_ => Serve(client));
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }
        }
    }

    /// <summary>Reads one request and writes one response. Each connection has one request.</summary>
    private void Serve(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.ReceiveTimeout = client.SendTimeout = 5000;
                var stream = client.GetStream();
                var buffer = new byte[4096];
                var length = 0;
                // The request ends at an empty line. The server needs only its first line.
                while (length < buffer.Length && !Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n"))
                {
                    var read = stream.Read(buffer, length, buffer.Length - length);
                    if (read <= 0) break;
                    length += read;
                }
                var first = Encoding.ASCII.GetString(buffer, 0, length).Split("\r\n")[0].Split(' ');
                var (status, type, body) = first.Length >= 2 ? Answer(first[0], first[1].Split('?')[0]) : ("400 Bad Request", "text/plain", "Not a request."u8.ToArray());
                var head = $"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
                stream.Write(Encoding.ASCII.GetBytes(head));
                stream.Write(body);
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
        {
            // The phone closed the connection.
        }
    }

    private (string Status, string Type, byte[] Body) Answer(string method, string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(parts[0]), Encoding.ASCII.GetBytes(_code)))
            return ("404 Not Found", "text/plain", "Not found."u8.ToArray());
        Used = true;
        switch (method, parts.Length > 1 ? parts[1] : "")
        {
            case ("GET", ""):
                return ("200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page));
            case ("GET", "state"):
                return ("200 OK", "application/json", Encoding.UTF8.GetBytes(_state));
            case ("GET", "frame"):
                return _frame.Length > 0 ? ("200 OK", "image/jpeg", _frame) : ("404 Not Found", "text/plain", "No frame."u8.ToArray());
            case ("POST", "next" or "back" or "clock"):
                _commands.Enqueue(new RemoteCommand(parts[1]));
                return ("200 OK", "text/plain", "ok"u8.ToArray());
            case ("POST", "scene" or "choose") when parts.Length > 2 && parts[2].Length <= 8 && parts[2].All(char.IsAsciiLetterOrDigit):
                _commands.Enqueue(new RemoteCommand(parts[1], parts[2]));
                return ("200 OK", "text/plain", "ok"u8.ToArray());
            default:
                return ("404 Not Found", "text/plain", "Not found."u8.ToArray());
        }
    }

    public void Dispose()
    {
        _closed = true;
        _listener.Stop();
    }

    /// <summary>The page of the remote. It asks for the state some times in each second.</summary>
    private const string Page = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1, user-scalable=no">
        <title>Limelight remote</title>
        <style>
          * { box-sizing: border-box; }
          body { margin: 0; padding: 12px; background: #0e1116; color: #f2f5f9; font: 17px -apple-system, system-ui, sans-serif; }
          img { width: 100%; border-radius: 8px; background: #000; display: block; }
          .row { display: flex; gap: 10px; margin: 10px 0; align-items: baseline; }
          #time { font-size: 44px; font-weight: 700; }
          #clock, #scene { color: #8b97a8; }
          #clock { margin-left: auto; font-size: 22px; }
          #status { font-weight: 700; color: #8b97a8; }
          #status.waits { color: #ffb000; }
          #note { font-size: 22px; line-height: 1.35; min-height: 90px; white-space: pre-wrap; }
          button { flex: 1; border: 0; border-radius: 12px; padding: 22px 8px; font-size: 22px; font-weight: 700; color: #0e1116; background: #8b97a8; touch-action: manipulation; }
          #next { flex: 2.5; background: #b7f04a; }
          #choices button { background: #ffb000; }
          select { width: 100%; padding: 12px; font-size: 18px; border-radius: 10px; background: #1a1f29; color: #f2f5f9; border: 1px solid #333; }
          #lost { display: none; color: #ff5a5f; font-weight: 700; }
        </style>
        </head>
        <body>
        <img id="frame" alt="The current frame">
        <div class="row"><span id="time">00:00</span><span id="scene"></span><span id="clock"></span></div>
        <div id="status"></div>
        <div id="lost">The presentation does not answer.</div>
        <p id="note"></p>
        <div class="row" id="choices"></div>
        <div class="row"><button id="back">Back</button><button id="next">Next</button></div>
        <div class="row"><select id="scenes" aria-label="Go to a scene"></select></div>
        <div class="row"><button id="zero">Set the clock to zero</button></div>
        <script>
        const $ = id => document.getElementById(id);
        const send = path => fetch(path, { method: "POST" }).catch(() => {});
        let frame = -1, names = "";
        $("back").onclick = () => send("back");
        $("next").onclick = () => send("next");
        $("zero").onclick = () => send("clock");
        $("scenes").onchange = e => send("scene/" + e.target.value);
        async function update() {
          try {
            const state = await (await fetch("state")).json();
            $("lost").style.display = "none";
            const s = state.seconds;
            $("time").textContent = (s >= 3600 ? Math.floor(s / 3600) + ":" : "") + String(Math.floor(s / 60) % 60).padStart(2, "0") + ":" + String(s % 60).padStart(2, "0");
            $("clock").textContent = state.clock;
            const minutes = n => Math.floor(n / 60) + ":" + String(n % 60).padStart(2, "0");
            const plan = state.late == null ? "" : state.late >= 5 ? ", " + minutes(state.late) + " behind" : state.late <= -5 ? ", " + minutes(-state.late) + " ahead" : ", on time";
            $("scene").textContent = (state.scene >= 0 ? (state.scene + 1) + " of " + state.scenes.length : "")
              + (state.target > 0 ? ", " + minutes(state.sceneSeconds) + " of " + minutes(state.target) : "") + plan;
            $("status").textContent = state.status;
            $("status").className = state.waits ? "waits" : "";
            $("note").textContent = state.note || "";
            if (state.frame !== frame) { frame = state.frame; $("frame").src = "frame?v=" + frame; }
            if (state.scenes.join("|") !== names) {
              names = state.scenes.join("|");
              $("scenes").replaceChildren(...state.scenes.map((name, i) => new Option((i + 1) + ". " + name, i)));
            }
            if (document.activeElement !== $("scenes")) $("scenes").value = state.scene;
            const keys = Object.keys(state.choices);
            if ($("choices").dataset.keys !== keys.join(",")) {
              $("choices").dataset.keys = keys.join(",");
              $("choices").replaceChildren(...keys.map(key => {
                const button = document.createElement("button");
                button.textContent = key + ": " + state.choices[key];
                button.onclick = () => send("choose/" + key);
                return button;
              }));
            }
          } catch {
            $("lost").style.display = "block";
          }
        }
        setInterval(update, 400);
        update();
        </script>
        </body>
        </html>
        """;
}
