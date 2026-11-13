using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ICSharpCode.SharpZipLib.GZip;
using ICSharpCode.SharpZipLib.Tar;
using Jint;

namespace Limelight.Core;

/// <summary>
/// Changes a TypeScript script to JavaScript, which the script engine runs. The TypeScript compiler does the work.
/// It is a JavaScript program, and Limelight runs it inside a script engine of its own. Limelight downloads the
/// compiler on the first use and keeps it in the cache folder.
///
/// The compiler only removes the types. It does not check them. An editor with the declarations from the types
/// command does that check.
/// </summary>
public static class TypeScript
{
    /// <summary>The last version of the compiler that is a JavaScript program. Later versions are a native program.</summary>
    private const string Version = "5.9.3";

    private const string Url = $"https://registry.npmjs.org/typescript/-/typescript-{Version}.tgz";
    private const string Sha256 = "10e108c9cf7d5f2879053dff18515fb405abf2ccef63eaaf017d9c571687a1d3";
    private const string CompilerEntry = "package/lib/typescript.js";

    private static readonly Lock Gate = new();
    private static Engine? _compiler;

    /// <summary>True for a path of a TypeScript file.</summary>
    public static bool IsTypeScript(string path) => path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".mts", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Changes a TypeScript text to JavaScript. The result has, for each line of the JavaScript, the line of the
    /// TypeScript that it came from, thus a fault in the script gives the line that the author sees.
    /// </summary>
    public static (string Code, int[] Lines) ToJavaScript(string source)
    {
        // The result of a text that did not change comes from a cache, thus the compiler does not load again.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Version + "\n" + source)))[..24];
        var folder = Path.Combine(Path.GetTempPath(), "limelight", "typescript");
        string codePath = Path.Combine(folder, key + ".js"), linesPath = Path.Combine(folder, key + ".lines");
        if (File.Exists(codePath) && File.Exists(linesPath))
            return (File.ReadAllText(codePath), [.. File.ReadAllLines(linesPath).Select(int.Parse)]);

        string json;
        lock (Gate)
        {
            _compiler ??= Load();
            _compiler.SetValue("source", source);
            json = _compiler.Evaluate("""
                (() => {
                  const out = ts.transpileModule(source, {
                    compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.ESNext, sourceMap: true, newLine: ts.NewLineKind.LineFeed },
                    fileName: "script.ts",
                    reportDiagnostics: true,
                  });
                  return JSON.stringify({
                    code: out.outputText,
                    map: JSON.parse(out.sourceMapText).mappings,
                    errors: (out.diagnostics || []).map(d => ({ message: ts.flattenDiagnosticMessageText(d.messageText, " "), start: d.start || 0 })),
                  });
                })()
                """).AsString();
        }

        using var result = JsonDocument.Parse(json);
        if (result.RootElement.GetProperty("errors").EnumerateArray().FirstOrDefault() is { ValueKind: JsonValueKind.Object } error)
        {
            var line = source.AsSpan(0, Math.Min(source.Length, error.GetProperty("start").GetInt32())).Count('\n') + 1;
            throw new ScriptException($"The script failed at line {line}: {error.GetProperty("message").GetString()}");
        }
        var code = result.RootElement.GetProperty("code").GetString()!;
        var lines = Lines(result.RootElement.GetProperty("map").GetString()!, code.Count(c => c == '\n') + 1);

        Directory.CreateDirectory(folder);
        var partial = $"{codePath}.{Environment.ProcessId}";
        File.WriteAllText(partial, code);
        File.Move(partial, codePath, overwrite: true);
        File.WriteAllLines(partial, lines.Select(l => l.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        File.Move(partial, linesPath, overwrite: true);
        return (code, lines);
    }

    /// <summary>
    /// Reads the mappings of a source map: for each line of the result, the line of the source of its first part.
    /// A line of the result with no part of the source gets the line of the line before it.
    /// </summary>
    public static int[] Lines(string mappings, int count)
    {
        const string digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        var lines = new int[count];
        var sourceLine = 0;
        var index = 0;
        var last = 1;
        foreach (var line in mappings.Split(';'))
        {
            var first = true;
            foreach (var part in line.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                // A part is a list of numbers, each as a sequence of digits of 6 bits. The third number is the change of the source line.
                var values = new List<int>();
                int value = 0, shift = 0;
                foreach (var character in part)
                {
                    var digit = digits.IndexOf(character);
                    value |= (digit & 31) << shift;
                    if ((digit & 32) != 0)
                    {
                        shift += 5;
                        continue;
                    }
                    values.Add((value & 1) != 0 ? -(value >> 1) : value >> 1);
                    (value, shift) = (0, 0);
                }
                if (values.Count < 4) continue;
                sourceLine += values[2];
                if (first && index < count) last = lines[index] = sourceLine + 1;
                first = false;
            }
            if (index < count && lines[index] == 0) lines[index] = last;
            index++;
        }
        for (; index < count; index++) lines[index] = last;
        return lines;
    }

    /// <summary>Makes a script engine with the compiler in it. Downloads the compiler into the cache folder if necessary.</summary>
    private static Engine Load()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Limelight", $"typescript-{Version}");
        var file = Path.Combine(folder, "typescript.js");
        if (!File.Exists(file)) Download(folder, file);
        var engine = new Engine(options => options.LimitRecursion(4000));
        // The compiler gives its functions to a module object, as a program for Node does.
        engine.Execute("var module = { exports: {} }; var exports = module.exports;");
        engine.Execute(File.ReadAllText(file));
        engine.Execute("var ts = module.exports;");
        return engine;
    }

    private static void Download(string folder, string file)
    {
        Console.Error.WriteLine($"Limelight downloads the TypeScript compiler from {Url}. It does this one time.");
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            var archive = client.GetByteArrayAsync(Url).GetAwaiter().GetResult();
            var hash = Convert.ToHexStringLower(SHA256.HashData(archive));
            if (hash != Sha256)
                throw new ScriptException($"The file from {Url} has the hash {hash}, but the hash must be {Sha256}. Limelight did not keep the file.");

            using var tar = new TarInputStream(new GZipInputStream(new MemoryStream(archive)), Encoding.UTF8);
            while (tar.GetNextEntry() is { } entry)
            {
                if (entry.Name != CompilerEntry) continue;
                Directory.CreateDirectory(folder);
                var partial = $"{file}.{Environment.ProcessId}";
                using (var output = File.Create(partial)) tar.CopyEntryContents(output);
                File.Move(partial, file, overwrite: true);
                return;
            }
            throw new ScriptException($"The file from {Url} does not hold {CompilerEntry}.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or GZipException or TarException)
        {
            throw new ScriptException($"Limelight cannot download the TypeScript compiler from {Url}: {e.Message} A script in JavaScript needs no compiler.", e);
        }
    }
}
