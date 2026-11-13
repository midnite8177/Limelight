using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ICSharpCode.SharpZipLib.GZip;
using ICSharpCode.SharpZipLib.Tar;
using Jint;
using Jint.Native;

namespace Limelight.Core;

/// <summary>
/// Changes a formula in the LaTeX language into an SVG picture. The MathJax library does the work. It is a
/// JavaScript program, and Limelight runs it inside a script engine of its own. Limelight downloads MathJax on the
/// first formula and keeps it in the cache folder.
/// </summary>
public static partial class Formula
{
    private const string Version = "3.2.2";
    private const string Url = $"https://registry.npmjs.org/mathjax-full/-/mathjax-full-{Version}.tgz";
    private const string Sha256 = "d8f080d2e4bdfb75284aac34d5eff155002eca47798b1d4e4bde31453e653f87";
    private const string CodePrefix = "package/js/";

    private static readonly Lock Gate = new();
    private static Engine? _engine;

    /// <summary>
    /// Writes the SVG file of a formula and returns its path. The file of a formula that did not change comes from
    /// a cache.
    /// </summary>
    /// <param name="tex">The formula, such as E = mc^2 or \frac{a}{b}.</param>
    /// <param name="size">The size of the text of the formula in pixels.</param>
    /// <param name="color">The hex color of the formula.</param>
    /// <param name="inline">True for the small form of a formula in a line of text.</param>
    public static string ToSvgFile(string tex, double size, string color, bool inline = false)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Version}|{size.ToString(CultureInfo.InvariantCulture)}|{color}|{inline}|{tex}")))[..24];
        var folder = Path.Combine(Path.GetTempPath(), "limelight", "formula");
        var file = Path.Combine(folder, key + ".svg");
        if (File.Exists(file)) return file;

        string svg;
        lock (Gate)
        {
            _engine ??= Load();
            try
            {
                svg = _engine.Invoke("formula", tex, !inline).AsString();
            }
            catch (Jint.Runtime.JavaScriptException e)
            {
                throw new ScriptException($"The formula \"{tex}\" is not correct: {e.Message}", e);
            }
        }
        if (FormulaError().Match(svg) is { Success: true } error)
            throw new ScriptException($"The formula \"{tex}\" is not correct: {System.Net.WebUtility.HtmlDecode(error.Groups[1].Value)}");

        // MathJax gives the size in units of the text height. One unit of its picture is 1/1000 of the text size.
        var box = ViewBox().Match(svg);
        if (!box.Success) throw new ScriptException($"Limelight cannot read the picture of the formula \"{tex}\".");
        double width = Number(box.Groups[1].Value) / 1000 * size, height = Number(box.Groups[2].Value) / 1000 * size;
        svg = SizeAttributes().Replace(svg, "", 3);
        svg = svg.Replace("<svg ", string.Create(CultureInfo.InvariantCulture, $"<svg width=\"{width:0.###}\" height=\"{height:0.###}\" "), StringComparison.Ordinal)
            .Replace("currentColor", color, StringComparison.Ordinal);

        Directory.CreateDirectory(folder);
        var partial = $"{file}.{Environment.ProcessId}";
        File.WriteAllText(partial, svg);
        File.Move(partial, file, overwrite: true);
        return file;
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>Makes a script engine with MathJax in it. Downloads MathJax into the cache folder if necessary.</summary>
    private static Engine Load()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Limelight", $"mathjax-{Version}");
        var root = Path.Combine(folder, "js");
        if (!File.Exists(Path.Combine(root, "mathjax.js"))) Download(folder);

        var engine = new Engine(options => options.LimitRecursion(4000));
        var modules = new Dictionary<string, JsValue>();

        // MathJax is many files that load each other with a require function, as a program for Node does.
        JsValue Require(string from, string name)
        {
            // A module of a different package is for chemistry, which a formula does not need. It is an empty object.
            if (!name.StartsWith('.')) return new JsObject(engine);
            var path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(from)!, name));
            if (!path.EndsWith(".js", StringComparison.Ordinal)) path += ".js";
            if (modules.TryGetValue(path, out var loaded)) return loaded;
            var module = new JsObject(engine);
            var exports = new JsObject(engine);
            module.Set("exports", exports);
            modules[path] = exports;
            var function = engine.Evaluate("(function (exports, require, module) {" + File.ReadAllText(path) + "\n})", path);
            engine.Invoke(function, exports, new Func<string, JsValue>(next => Require(path, next)), module);
            return modules[path] = module.Get("exports");
        }

        engine.SetValue("load", new Func<string, JsValue>(name => Require(Path.Combine(root, "main.js"), name)));
        engine.Execute("""
            var mathjax = load("./mathjax.js").mathjax;
            var TeX = load("./input/tex.js").TeX;
            var SVG = load("./output/svg.js").SVG;
            var adaptor = load("./adaptors/liteAdaptor.js").liteAdaptor();
            load("./handlers/html.js").RegisterHTMLHandler(adaptor);
            var packages = load("./input/tex/AllPackages.js").AllPackages;
            var page = mathjax.document("", { InputJax: new TeX({ packages: packages }), OutputJax: new SVG({ fontCache: "none" }) });
            function formula(tex, display) {
              return adaptor.innerHTML(page.convert(tex, { display: display, em: 16, ex: 8, containerWidth: 1280 }));
            }
            """);
        return engine;
    }

    private static void Download(string folder)
    {
        Console.Error.WriteLine($"Limelight downloads the MathJax library from {Url}. It does this one time.");
        var partial = $"{folder}.{Environment.ProcessId}.partial";
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            var archive = client.GetByteArrayAsync(Url).GetAwaiter().GetResult();
            var hash = Convert.ToHexStringLower(SHA256.HashData(archive));
            if (hash != Sha256)
                throw new ScriptException($"The file from {Url} has the hash {hash}, but the hash must be {Sha256}. Limelight did not keep the file.");

            var root = Path.GetFullPath(partial) + Path.DirectorySeparatorChar;
            using var tar = new TarInputStream(new GZipInputStream(new MemoryStream(archive)), Encoding.UTF8);
            while (tar.GetNextEntry() is { } entry)
            {
                // Only the JavaScript code of the package is necessary.
                if (entry.IsDirectory || !entry.Name.StartsWith(CodePrefix, StringComparison.Ordinal) || !entry.Name.EndsWith(".js", StringComparison.Ordinal)) continue;
                var path = Path.GetFullPath(Path.Combine(partial, "js", entry.Name[CodePrefix.Length..]));
                if (!path.StartsWith(root, StringComparison.Ordinal)) throw new TarException($"The entry {entry.Name} is outside the folder.");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var output = File.Create(path);
                tar.CopyEntryContents(output);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            Directory.Move(partial, folder);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or GZipException or TarException)
        {
            if (File.Exists(Path.Combine(folder, "js", "mathjax.js"))) return;
            throw new ScriptException($"Limelight cannot download the MathJax library from {Url}: {e.Message}", e);
        }
        finally
        {
            if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true);
        }
    }

    [GeneratedRegex(@"viewBox=""\S+ \S+ (\S+) (\S+)""")]
    private static partial Regex ViewBox();

    [GeneratedRegex(@" (?:style|width|height)=""[^""]*""")]
    private static partial Regex SizeAttributes();

    [GeneratedRegex(@"data-mjx-error=""([^""]*)""")]
    private static partial Regex FormulaError();
}
