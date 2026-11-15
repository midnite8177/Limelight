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

    private readonly int _frameWidth;
    private readonly TimeSpan _frameInterval;
    private readonly bool _viewer;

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

    /// <param name="port">The port, or zero for a port that the system selects.</param>
    /// <param name="viewer">
    /// True for a person who looks at the presentation in a page, with no window. The frames are then larger and
    /// more frequent, the page is the page of a viewer, and a page from a different address can use the server,
    /// because the page in a chat has its own address. The code in each address stays the key.
    /// </param>
    public RemoteServer(int port = DefaultPort, bool viewer = false)
    {
        _viewer = viewer;
        (_frameWidth, _frameInterval) = viewer ? (1280, TimeSpan.FromMilliseconds(30)) : (640, TimeSpan.FromMilliseconds(300));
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

    /// <summary>The size of the frame, for the shape of the picture in the page of a viewer.</summary>
    public (int Width, int Height) Shape { get; set; } = (16, 9);

    /// <summary>The path of each address, with the code.</summary>
    public string Code => _code;

    /// <summary>Each IPv4 address and the name of this computer on a network, for a page that looks for the server.</summary>
    public static IReadOnlyList<string> Hosts()
    {
        var hosts = new List<string>();
        try
        {
            hosts.AddRange(NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                .Select(a => a.Address.ToString())
                .Where(a => !a.StartsWith("169.254.", StringComparison.Ordinal)));
        }
        catch (NetworkInformationException)
        {
            // The page then tries its own address and the address of the computer itself.
        }
        return hosts;
    }

    /// <summary>True after a phone asked for the page or sent a command.</summary>
    public bool Used { get; private set; }

    /// <summary>Gives the server the state that the page shows.</summary>
    /// <param name="ended">True if the playback is at the end of the presentation.</param>
    /// <param name="question">The question that the playback waits at, or null.</param>
    /// <param name="pending">True if the playback is at the end and the script told that more scenes come.</param>
    /// <param name="added">The count of the new scenes that the page offers to the viewer, and the index of the first of them, or null.</param>
    /// <param name="sound">True if the presentation has audio that the page can play.</param>
    /// <param name="ready">True if the playback waits for the start command of the page.</param>
    public void Publish(RemoteState state, bool ended = false, Question? question = null, bool pending = false, (int Count, int First)? added = null, bool sound = false, bool ready = false)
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
            ended,
            pending,
            sound,
            ready,
            added = added is { } scenes ? new { count = scenes.Count, first = scenes.First } : null,
            question = question is null ? null : new { name = question.Name, prompt = question.Prompt, kind = question.Kind, options = question.Options, many = question.Many, scale = question.Scale, html = question.Html.Length > 0 ? question.Html : null },
            frame = _version,
        });
    }

    /// <summary>
    /// Gives the server the current frame. The server keeps a small JPEG of it. It makes a new JPEG only some
    /// times in each second and only if the frame changed, thus it uses little time of the window thread.
    /// </summary>
    /// <returns>False if the server did not look at the frame, because the time since the last frame is too short.</returns>
    public bool PublishFrame(ReadOnlySpan<byte> rgba, int width, int height)
    {
        if (_clock.Elapsed - _lastFrame < _frameInterval) return false;
        _lastFrame = _clock.Elapsed;
        // A sum of some pixels tells if the frame changed.
        ulong hash = 14695981039346656037;
        for (var i = 0; i < rgba.Length; i += 4 * 97) hash = (hash ^ rgba[i] ^ ((ulong)rgba[i + 1] << 8) ^ ((ulong)rgba[i + 2] << 16)) * 1099511628211;
        if (hash == _lastHash && _frame.Length > 0) return true;
        _lastHash = hash;

        using var full = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        rgba.CopyTo(full.GetPixelSpan());
        var target = _viewer ? Math.Min(_frameWidth, width) : _frameWidth;
        using var small = full.Resize(new SKImageInfo(target, Math.Max(1, target * height / width)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var data = small.Encode(SKEncodedImageFormat.Jpeg, _viewer ? 82 : 70);
        _frame = data.ToArray();
        Interlocked.Increment(ref _version);
        return true;
    }

    /// <summary>The sample rate of the audio for a page. It is half of the rate of the mix, thus the stream is small.</summary>
    public const int PageSampleRate = AudioMix.SampleRate / 2;

    // The audio that each page did not get yet. A page that does not read loses the oldest audio.
    private readonly List<BlockingCollection<byte[]>> _listeners = [];
    private short _left, _right;
    private bool _half;

    /// <summary>True if a page plays the audio now. The show mixes the audio only then.</summary>
    public bool Listening
    {
        get { lock (_listeners) return _listeners.Count > 0; }
    }

    /// <summary>
    /// Gives the audio of the presentation to each page that plays it: stereo samples at the rate of the mix. The
    /// server sends them at half of that rate, as signed 16 bits, little endian. It does not send silence, and the
    /// page fills that time with silence.
    /// </summary>
    public void PublishAudio(ReadOnlySpan<short> samples)
    {
        var bytes = new byte[(samples.Length / 2 + 1) / 2 * 4 + 4];
        var length = 0;
        var sound = false;
        for (var i = 0; i + 1 < samples.Length; i += 2)
        {
            // Two frames of the mix become one frame for the page.
            if (!_half)
            {
                (_left, _right, _half) = (samples[i], samples[i + 1], true);
                continue;
            }
            short left = (short)((_left + samples[i]) / 2), right = (short)((_right + samples[i + 1]) / 2);
            _half = false;
            sound |= left != 0 || right != 0;
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(length), left);
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(length + 2), right);
            length += 4;
        }
        if (!sound) return;
        var part = bytes.AsSpan(0, length).ToArray();
        lock (_listeners)
            foreach (var listener in _listeners)
            {
                while (listener.Count > 60) listener.TryTake(out _);
                listener.Add(part);
            }
    }

    /// <summary>Sends the audio to one page on one connection, until the page or the server closes it.</summary>
    private void Audio(NetworkStream stream)
    {
        Used = true;
        using var mine = new BlockingCollection<byte[]>();
        lock (_listeners) _listeners.Add(mine);
        try
        {
            stream.Write(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nCache-Control: no-store\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n"));
            stream.Flush();
            var quiet = 0;
            while (!_closed)
            {
                if (mine.TryTake(out var part, 250))
                {
                    stream.Write(part);
                    stream.Flush();
                    quiet = 0;
                }
                // Some silence from time to time tells the server if the page closed the connection.
                else if (++quiet >= 8)
                {
                    stream.Write(new byte[4]);
                    stream.Flush();
                    quiet = 0;
                }
            }
        }
        finally
        {
            lock (_listeners) _listeners.Remove(mine);
        }
    }

    private readonly List<string> _events = [];

    /// <summary>Adds an event of the viewer, as one line of JSON, for a program that asks for the events.</summary>
    public void AddEvent(string json)
    {
        lock (_events)
        {
            _events.Add(json);
            Monitor.PulseAll(_events);
        }
    }

    /// <summary>
    /// The events after a number of events, as JSON with the new count. If there is no such event, the answer
    /// waits for one, for the given seconds at most.
    /// </summary>
    private string Events(int after, double seconds)
    {
        lock (_events)
        {
            var end = _clock.Elapsed + TimeSpan.FromSeconds(Math.Clamp(seconds, 0, 25));
            while (_events.Count <= after && !_closed && _clock.Elapsed < end) Monitor.Wait(_events, TimeSpan.FromMilliseconds(200));
            return $"{{\"next\":{_events.Count},\"events\":[{string.Join(",", _events.Skip(Math.Max(0, after)))}]}}";
        }
    }

    /// <summary>The value of a name in the query of an address, or an empty text.</summary>
    private static string Query(string query, string name) =>
        query.Split('&').Select(part => part.Split('=', 2)).Where(pair => pair.Length == 2 && pair[0] == name).Select(pair => pair[1]).FirstOrDefault() ?? "";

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
                if (_viewer && first.Length >= 2 && first[0] == "GET" && first[1].Split('?')[0] == $"/{_code}/stream")
                {
                    Stream(stream);
                    return;
                }
                if (_viewer && first.Length >= 2 && first[0] == "GET" && first[1].Split('?')[0] == $"/{_code}/next")
                {
                    Next(stream, int.TryParse(Query(first[1].Contains('?') ? first[1][(first[1].IndexOf('?') + 1)..] : "", "after"), out var seen) ? seen : -1);
                    return;
                }
                if (_viewer && first.Length >= 2 && first[0] == "GET" && first[1].Split('?')[0] == $"/{_code}/audio")
                {
                    Audio(stream);
                    return;
                }
                var (status, type, body) = first.Length >= 2 ? Answer(first[0], first[1].Split('?')[0], first[1].Contains('?') ? first[1][(first[1].IndexOf('?') + 1)..] : "") : ("400 Bad Request", "text/plain", "Not a request."u8.ToArray());
                // A chat shows its pages in a frame with no origin, and a frame inside that frame has no origin
                // also. Thus each request of the page of a viewer is a request from a different address for the
                // browser, and the server must permit it. The code in the address is the key.
                var open = _viewer ? "Access-Control-Allow-Origin: *\r\n" : "";
                var head = $"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\n{open}Connection: close\r\n\r\n";
                stream.Write(Encoding.ASCII.GetBytes(head));
                stream.Write(body);
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
        {
            // The phone closed the connection.
        }
    }

    /// <summary>
    /// Sends the frame that follows a frame number, with its number in a header. If there is no such frame yet, the
    /// answer waits for it. A page asks for the next frame only after it showed the frame before, thus no frame
    /// waits in the network, and the picture stays in step with the sound.
    /// </summary>
    private void Next(NetworkStream stream, int after)
    {
        Used = true;
        var end = _clock.Elapsed + TimeSpan.FromSeconds(10);
        while (!_closed && (Volatile.Read(ref _version) <= after || _frame.Length == 0) && _clock.Elapsed < end) Thread.Sleep(2);
        var version = Volatile.Read(ref _version);
        var frame = _frame;
        var none = version <= after || frame.Length == 0;
        stream.Write(Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {(none ? "204 No Content" : "200 OK")}\r\nContent-Type: image/jpeg\r\nContent-Length: {(none ? 0 : frame.Length)}\r\nX-Frame: {version}\r\n"
            + "Access-Control-Expose-Headers: X-Frame\r\nCache-Control: no-store\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n"));
        if (!none) stream.Write(frame);
    }

    /// <summary>The text between two pictures of the stream.</summary>
    private const string Boundary = "limelightframe";

    /// <summary>
    /// Sends each new frame on one connection, as a sequence of JPEG pictures that a browser shows in an image
    /// element. The page thus gets each frame at the moment that the server has it, with no request for each one.
    /// </summary>
    private void Stream(NetworkStream stream)
    {
        Used = true;
        stream.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary={Boundary}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"));
        var sent = -1;
        var last = _clock.Elapsed;
        while (!_closed)
        {
            var version = Volatile.Read(ref _version);
            var frame = _frame;
            // A picture that does not change goes again after a second, thus a connection that the browser closed ends.
            if ((version == sent && _clock.Elapsed - last < TimeSpan.FromSeconds(1)) || frame.Length == 0)
            {
                Thread.Sleep(5);
                continue;
            }
            (sent, last) = (version, _clock.Elapsed);
            stream.Write(Encoding.ASCII.GetBytes($"--{Boundary}\r\nContent-Type: image/jpeg\r\nContent-Length: {frame.Length}\r\n\r\n"));
            stream.Write(frame);
            stream.Write("\r\n"u8);
            stream.Flush();
        }
    }

    /// <summary>The longest answer to a question, in characters of the address.</summary>
    private const int LongestAnswer = 3000;

    private (string Status, string Type, byte[] Body) Answer(string method, string path, string query)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(parts[0]), Encoding.ASCII.GetBytes(_code)))
            return ("404 Not Found", "text/plain", "Not found."u8.ToArray());
        Used = true;
        switch (method, parts.Length > 1 ? parts[1] : "")
        {
            case ("GET", "") when _viewer:
                return ("200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(ViewerPage(Shape.Width, Shape.Height)));
            case ("GET", ""):
                return ("200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page));
            // The answer to a question is JSON in the address, because the server reads only the first line of a request.
            case ("POST", "answer") when _viewer && query.StartsWith("v=", StringComparison.Ordinal) && query.Length <= LongestAnswer:
                _commands.Enqueue(new RemoteCommand(parts[1], Uri.UnescapeDataString(query[2..])));
                return ("200 OK", "text/plain", "ok"u8.ToArray());
            case ("POST", "question") when _viewer && query.StartsWith("v=", StringComparison.Ordinal) && query.Length <= LongestAnswer:
                _commands.Enqueue(new RemoteCommand(parts[1], Uri.UnescapeDataString(query[2..])));
                return ("200 OK", "text/plain", "ok"u8.ToArray());
            case ("GET", "events") when _viewer:
                return ("200 OK", "application/json", Encoding.UTF8.GetBytes(Events(
                    int.TryParse(Query(query, "after"), out var after) ? after : 0,
                    double.TryParse(Query(query, "wait"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wait) ? wait : 0)));
            case ("GET", "ping") when _viewer:
                return ("200 OK", "text/plain", "limelight"u8.ToArray());
            case ("POST", "start") when _viewer:
                _commands.Enqueue(new RemoteCommand(parts[1]));
                return ("200 OK", "text/plain", "ok"u8.ToArray());
            case ("POST", "done") when _viewer:
                _commands.Enqueue(new RemoteCommand(parts[1]));
                return ("200 OK", "text/plain", "ok"u8.ToArray());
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

    /// <summary>
    /// The page of a viewer: the picture, and the buttons for back, next, each key of a choice, and the end. The
    /// page has no address of its own in a chat, thus it tries its own host and each address of this computer, and
    /// it uses the first that answers. It uses the colors of the page around it, if that page gives them.
    /// </summary>
    /// <param name="width">The width of the frame, for the shape of the picture.</param>
    /// <param name="height">The height of the frame.</param>
    public string ViewerPage(int width, int height) => ViewerTemplate
        .Replace("__SHAPE__", $"{width} / {height}")
        .Replace("__RATE__", PageSampleRate.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// A small page for a chat that shows HTML. It has no address of its own there, thus it tries its own host and
    /// each address of this computer, and it loads the page of the viewer from the first that answers, into a
    /// frame. It gives that page the colors of the chat, and it gets the height of the frame from that page.
    /// </summary>
    public string ShellPage() => ShellTemplate
        .Replace("__HOSTS__", JsonSerializer.Serialize(Hosts()))
        .Replace("__PORT__", Port.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .Replace("__CODE__", _code)
        .Replace("__WIDTH__", Shape.Width.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .Replace("__HEIGHT__", Shape.Height.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private const string ShellTemplate = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <style>
          /* The first height has space for the controls below the picture. The page in the frame then gives its height. */
          #limelight { width: 100%; border: 0; display: block; height: calc(100vw * __HEIGHT__ / __WIDTH__ + 300px); }
          #lost { font: 13px var(--font-sans, system-ui, sans-serif); color: var(--muted-foreground, #8b97a8); }
        </style>
        </head>
        <body>
        <div id="lost">Looking for Limelight on the computer...</div>
        <iframe id="limelight" title="Limelight"></iframe>
        <script>
        const frame = document.getElementById("limelight"), lost = document.getElementById("lost");
        const hosts = [...new Set([location.hostname, ...__HOSTS__, "127.0.0.1"].filter(Boolean))];
        function reach(host) {
          const address = "http://" + host + ":__PORT__/__CODE__/";
          const stop = new AbortController();
          setTimeout(() => stop.abort(), 4000);
          return fetch(address + "ping", { signal: stop.signal }).then(r => { if (!r.ok) throw new Error(); return address; });
        }
        // The page of the viewer gets the colors and the font of the chat in its address.
        const style = getComputedStyle(document.documentElement);
        const theme = {};
        for (const name of ["foreground", "background", "muted-foreground", "border", "secondary", "secondary-foreground", "font-sans"]) {
          const value = style.getPropertyValue("--" + name).trim();
          if (value) theme[name] = value;
        }
        // The scheme tells the browser if the controls of a form are dark or light. A chat with light text is dark.
        function bright(color) {
          const numbers = (color.match(/[\d.]+/g) || []).map(Number);
          if (numbers.length < 3) return null;
          if (color.startsWith("rgb")) return (numbers[0] + numbers[1] + numbers[2]) / 765;
          if (color.startsWith("color(")) return (numbers[0] + numbers[1] + numbers[2]) / 3;
          return /^(lab|lch)/.test(color) ? numbers[0] / 100 : numbers[0];
        }
        const text = bright(getComputedStyle(document.body).color);
        theme.scheme = text === null ? (matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light") : text > 0.5 ? "dark" : "light";
        frame.style.colorScheme = theme.scheme;
        addEventListener("message", event => {
          if (event.source === frame.contentWindow && event.data && event.data.limelightHeight > 0) {
            frame.style.height = Math.ceil(event.data.limelightHeight) + "px";
          }
        });
        Promise.any(hosts.map(reach)).then(address => {
          lost.style.display = "none";
          frame.src = address + "?theme=" + encodeURIComponent(JSON.stringify(theme));
        }).catch(() => { lost.textContent = "This page cannot find Limelight on the computer."; });
        </script>
        </body>
        </html>
        """;

    private const string ViewerTemplate = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Limelight</title>
        <style>
          /* A browser draws a white area behind a frame whose color scheme is not the scheme of the page around
             it. Thus the page has the background and the scheme of the chat, which come in its address. */
          html, body { margin: 0; background: var(--background, #0e1116); }
          /* A page that a browser opens directly has no colors from a chat: it is dark, with space around its content. */
          html { color-scheme: dark; }
          html.alone body { padding: 20px; }
          html.alone #ll { max-width: 1200px; margin: 0 auto; }
          #ll, #ll * { box-sizing: border-box; }
          #ll { font: 14px var(--font-sans, -apple-system, system-ui, sans-serif); color: var(--foreground, #e8eefc); }
          #ll canvas { width: 100%; aspect-ratio: __SHAPE__; border-radius: 8px; background: #000; display: block; cursor: pointer; }
          #ll .row { display: flex; gap: 8px; margin-top: 8px; align-items: center; flex-wrap: wrap; }
          #ll button { border: 1px solid var(--border, #3a4660); background: var(--secondary, #1c2433); color: var(--secondary-foreground, #e8eefc); border-radius: 8px; padding: 9px 16px; font: inherit; font-weight: 600; cursor: pointer; touch-action: manipulation; }
          #ll button:disabled { opacity: 0.4; cursor: default; }
          #ll #next, #ll #done.end { background: #b7f04a; color: #10160a; border-color: #b7f04a; }
          #ll #choices button { background: #ffb000; color: #1a1200; border-color: #ffb000; }
          #ll #status { margin-top: 8px; font-size: 13.5px; }
          #ll #notice { display: none; margin-top: 8px; padding: 10px 12px; border-radius: 8px; background: #b7f04a; color: #10160a; font-weight: 600; align-items: center; gap: 10px; }
          #ll #notice.busy { background: var(--secondary, #1c2433); color: var(--secondary-foreground, #e8eefc); border: 1px solid var(--border, #3a4660); }
          #ll #notice button { margin-left: auto; background: #10160a; color: #b7f04a; border-color: #10160a; }
          #ll #dot { width: 9px; height: 9px; border-radius: 50%; background: #ffb000; animation: llpulse 1s ease-in-out infinite alternate; }
          @keyframes llpulse { from { opacity: 0.25; } to { opacity: 1; } }
          #ll #ask { display: none; margin-top: 10px; padding: 12px; border: 1px solid var(--border, #3a4660); border-radius: 8px; }
          #ll #prompt { font-weight: 600; margin-bottom: 8px; }
          #ll #ask button.on { background: #ffb000; color: #1a1200; border-color: #ffb000; }
          #ll #ask textarea { width: 100%; min-height: 70px; border: 1px solid var(--border, #3a4660); border-radius: 8px; padding: 8px; font: inherit; background: var(--background, #0e1116); color: inherit; }
          #ll #send { background: #b7f04a; color: #10160a; border-color: #b7f04a; }
          #ll #form { width: 100%; display: grid; gap: 10px; }
          #ll #form label { display: grid; gap: 4px; }
          #ll #form label:has(input[type=checkbox]), #ll #form label:has(input[type=radio]) { display: flex; gap: 8px; align-items: center; }
          #ll #form input:not([type=checkbox]):not([type=radio]):not([type=range]), #ll #form select, #ll #form textarea { width: 100%; border: 1px solid var(--border, #3a4660); border-radius: 8px; padding: 8px; font: inherit; background: var(--background, #0e1116); color: inherit; }
          #ll #form input[type=range] { width: 100%; }
          #ll #form input[type=checkbox], #ll #form input[type=radio] { width: 20px; height: 20px; }
          #ll #form output { font-weight: 600; }
          #ll #form fieldset { border: 1px solid var(--border, #3a4660); border-radius: 8px; display: grid; gap: 6px; }
          #ll #sound { display: none; }
          #ll #view { position: relative; }
          #ll #start { display: none; position: absolute; inset: 0; align-items: center; justify-content: center; gap: 12px; flex-wrap: wrap; background: rgba(8, 12, 22, 0.72); border-radius: 8px; }
          #ll #start button { font-size: 17px; padding: 14px 22px; }
          #ll #loud { background: #b7f04a; color: #10160a; border-color: #b7f04a; }
          #ll #words { flex: 1; min-width: 120px; border: 1px solid var(--border, #3a4660); border-radius: 8px; padding: 9px 10px; font: inherit; background: var(--background, #0e1116); color: inherit; }
        </style>
        </head>
        <body>
        <div id="ll">
        <div id="view">
        <canvas id="frame" role="img" aria-label="The current frame of the presentation"></canvas>
        <div id="start"><button id="loud">Start with sound</button><button id="silent">Start with no sound</button></div>
        </div>
        <div id="status">Looking for Limelight on the computer...</div>
        <div id="notice"><span id="dot"></span><span id="told"></span><button id="go">Show</button></div>
        <div class="row" id="choices"></div>
        <div id="ask"><div id="prompt"></div><div class="row" id="controls"></div><div class="row"><button id="send">Send</button></div></div>
        <div class="row"><button id="back">Back</button><button id="next">Next</button><button id="sound">Turn the sound on</button></div>
        <div class="row"><input id="words" maxlength="500" placeholder="Ask a question about this scene"><button id="question">Ask</button><button id="done">Done</button></div>
        </div>
        <script>
        const $ = id => document.getElementById(id);
        // The server sends this page, thus each address is relative to the address of the page.
        const base = location.pathname.replace(/[^/]*$/, "");
        let closed = false, lost = 0, tall = 0;
        if (parent === window) document.documentElement.classList.add("alone");
        // A page that shows this page in a frame gives its colors, and gets the height of the content.
        try {
          const theme = JSON.parse(new URLSearchParams(location.search).get("theme") || "{}");
          for (const name in theme) if (/^[a-z-]+$/.test(name)) document.documentElement.style.setProperty("--" + name, String(theme[name]));
          if (theme.scheme) document.documentElement.style.colorScheme = String(theme.scheme);
        } catch {}
        function size() {
          const height = document.documentElement.scrollHeight;
          if (height !== tall && parent !== window) { tall = height; parent.postMessage({ limelightHeight: height }, "*"); }
        }
        // The page asks for the next frame only after it drew the frame before. Thus no frame waits in the
        // network, and the picture is not later than the sound.
        async function pictures() {
          const canvas = $("frame"), draw = canvas.getContext("2d");
          let after = -1;
          while (!closed) {
            try {
              const answer = await fetch(base + "next?after=" + after);
              if (answer.status !== 200) { if (!answer.ok) await new Promise(wait => setTimeout(wait, 300)); continue; }
              after = Number(answer.headers.get("X-Frame"));
              const picture = await createImageBitmap(await answer.blob());
              if (canvas.width !== picture.width || canvas.height !== picture.height) { canvas.width = picture.width; canvas.height = picture.height; }
              draw.drawImage(picture, 0, 0);
              picture.close();
            } catch {
              await new Promise(wait => setTimeout(wait, 500));
            }
          }
        }
        pictures();
        const send = path => fetch(base + path, { method: "POST" }).catch(() => {});
        let asked = "", value = null, sent = 0;
        // Shows the controls of a question: a button for each option or each number, or a field for a text.
        function ask(question) {
          asked = question ? question.name : "";
          $("ask").style.display = question ? "block" : "none";
          if (!question) return;
          $("prompt").textContent = question.prompt;
          $("prompt").style.display = question.prompt ? "block" : "none";
          value = question.many ? [] : null;
          $("send").disabled = question.kind !== "text" && question.kind !== "html";
          if (question.kind === "html") {
            // The form of the script. A script and an event attribute in it have no effect.
            const form = document.createElement("form");
            form.id = "form";
            form.onsubmit = event => event.preventDefault();
            form.innerHTML = question.html;
            for (const bad of form.querySelectorAll("script, iframe, object, embed, link, style")) bad.remove();
            for (const element of form.querySelectorAll("*"))
              for (const attribute of [...element.attributes])
                if (/^on/i.test(attribute.name) || /^\s*javascript:/i.test(attribute.value)) element.removeAttribute(attribute.name);
            // A range shows its number, because a person cannot read the number from the place of the handle.
            for (const range of form.querySelectorAll("input[type=range]")) {
              const number = document.createElement("output");
              number.textContent = range.value;
              range.addEventListener("input", () => { number.textContent = range.value; });
              range.after(number);
            }
            $("controls").replaceChildren(form);
            return;
          }
          if (question.kind === "text") {
            const field = document.createElement("textarea");
            field.maxLength = 500;
            field.oninput = () => { value = field.value; };
            value = "";
            $("controls").replaceChildren(field);
            return;
          }
          const items = question.kind === "scale" ? Array.from({ length: question.scale }, (_, i) => i + 1) : question.options;
          $("controls").replaceChildren(...items.map(item => {
            const button = document.createElement("button");
            button.textContent = item;
            button.onclick = () => {
              if (question.many) {
                value = value.includes(item) ? value.filter(v => v !== item) : [...value, item];
                button.classList.toggle("on");
              } else {
                value = item;
                for (const other of $("controls").children) other.classList.toggle("on", other === button);
              }
              $("send").disabled = question.many && value.length === 0;
            };
            return button;
          }));
        }
        // The value of each control of a form that has a name.
        function values(form) {
          const result = {};
          for (const control of form.querySelectorAll("[name]")) {
            const name = control.name;
            if (!name || control.disabled) continue;
            if (control.type === "checkbox") {
              const group = form.querySelectorAll('input[type=checkbox][name="' + CSS.escape(name) + '"]');
              if (group.length > 1) result[name] = [...group].filter(box => box.checked).map(box => box.value);
              else result[name] = control.checked;
            } else if (control.type === "radio") {
              if (control.checked) result[name] = control.value; else if (!(name in result)) result[name] = "";
            } else if (control.tagName === "SELECT" && control.multiple) {
              result[name] = [...control.selectedOptions].map(option => option.value);
            } else if (control.type === "number" || control.type === "range") {
              result[name] = control.value === "" ? null : Number(control.value);
            } else if (control.tagName !== "BUTTON" && control.tagName !== "OUTPUT" && control.tagName !== "FIELDSET") {
              result[name] = String(control.value).slice(0, 500);
            }
          }
          return result;
        }
        $("send").onclick = () => {
          const form = document.getElementById("form");
          if (form && $("ask").contains(form)) {
            if (!form.reportValidity()) return;
            value = values(form);
          }
          send("answer?v=" + encodeURIComponent(JSON.stringify(value)));
          $("send").disabled = true;
        };
        $("back").onclick = () => send("back");
        $("next").onclick = () => send("next");
        $("frame").onclick = () => { if (!asked) send("next"); };
        // The sound is a stream of samples. The page puts each part directly after the part before it. A browser
        // plays sound only after an action of the person, thus a button or a tap starts it.
        let audio = null, wanted = false;
        async function sound() {
          if (audio || !wanted) return;
          const Context = window.AudioContext || window.webkitAudioContext;
          if (!Context) return;
          audio = new Context();
          $("sound").style.display = "none";
          try {
            await audio.resume();
            const reader = (await fetch(base + "audio")).body.getReader();
            let next = 0, rest = new Uint8Array(0);
            for (;;) {
              const { done, value } = await reader.read();
              if (done || closed) break;
              const data = new Uint8Array(rest.length + value.length);
              data.set(rest);
              data.set(value, rest.length);
              const count = data.length >> 2;
              rest = data.slice(count * 4);
              if (count === 0) continue;
              const buffer = audio.createBuffer(2, count, __RATE__), view = new DataView(data.buffer, 0, count * 4);
              const left = buffer.getChannelData(0), right = buffer.getChannelData(1);
              for (let i = 0; i < count; i++) { left[i] = view.getInt16(i * 4, true) / 32768; right[i] = view.getInt16(i * 4 + 2, true) / 32768; }
              const now = audio.currentTime;
              // A part that is late starts a short time from now. Sound that is far ahead of the picture is lost.
              if (next > now + 0.5) continue;
              if (next < now + 0.02) next = now + 0.1;
              const source = audio.createBufferSource();
              source.buffer = buffer;
              source.connect(audio.destination);
              source.start(next);
              next += count / __RATE__;
            }
          } catch {}
        }
        $("sound").onclick = sound;
        // A presentation with sound waits for one of the two start buttons.
        $("loud").onclick = () => { sound(); send("start"); };
        $("silent").onclick = () => send("start");
        let first = -1;
        $("go").onclick = () => { if (first >= 0) send("scene/" + first); };
        $("question").onclick = () => {
          const words = $("words").value.trim();
          if (!words) return;
          send("question?v=" + encodeURIComponent(JSON.stringify(words)));
          $("words").value = "";
          $("words").placeholder = "Ask a question about this scene";
          sent = Date.now();
        };
        $("done").onclick = () => {
          send("done");
          closed = true;
          for (const button of document.querySelectorAll("#ll button")) button.disabled = true;
          $("status").textContent = "The answers are with Limelight.";
        };
        async function update() {
          if (closed) return;
          try {
            const state = await (await fetch(base + "state")).json();
            lost = 0;
            const keys = Object.keys(state.choices);
            if ((state.question ? state.question.name : "") !== asked) ask(state.question);
            $("next").textContent = state.question ? "Skip" : "Next";
            $("next").disabled = keys.length > 0 || state.ended || state.pending;
            $("done").className = state.ended && !state.pending ? "end" : "";
            $("status").textContent = (state.scene >= 0 ? "Scene " + (state.scene + 1) + " of " + state.scenes.length : "")
              + (keys.length > 0 || state.question ? " · select an answer" : state.pending ? " · the next scene is not ready" : state.ended ? " · the end" : state.waits ? " · Next continues" : "");
            wanted = state.sound;
            $("start").style.display = state.ready ? "flex" : "none";
            $("sound").style.display = state.sound && !audio && !state.ready ? "block" : "none";
            // The notice tells that new scenes are ready, or that the next scene or an answer is on its way.
            if (state.added) sent = 0;
            first = state.added ? state.added.first : -1;
            const busy = !state.added && (state.pending || Date.now() - sent < 120000);
            $("notice").style.display = state.added || busy ? "flex" : "none";
            $("notice").className = busy ? "busy" : "";
            $("dot").style.display = busy ? "block" : "none";
            $("go").style.display = state.added ? "block" : "none";
            $("told").textContent = state.added ? (state.added.count === 1 ? "1 new scene is ready." : state.added.count + " new scenes are ready.")
              : state.pending ? "The next scene is not ready. Wait a moment." : "Your question is with Claude. New scenes come here.";
            if ($("choices").dataset.keys !== keys.join(",")) {
              $("choices").dataset.keys = keys.join(",");
              $("choices").replaceChildren(...keys.map(key => {
                const button = document.createElement("button");
                button.textContent = key.toUpperCase();
                button.onclick = () => send("choose/" + key);
                return button;
              }));
            }
          } catch {
            if (++lost > 4) $("status").textContent = "The presentation does not answer.";
          }
          size();
        }
        setInterval(update, 150);
        update();
        </script>
        </body>
        </html>
        """;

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
