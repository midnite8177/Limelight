namespace Limelight.Core;

/// <summary>
/// The speech engine "kokoro": it makes the speech with the Kokoro model, which is a neural network that runs on
/// the processor and sounds more natural than a Piper voice. One model holds all the voices. The speech program
/// of sherpa-onnx makes the audio as a separate process, as it does for the piper engine. Limelight downloads
/// the model on its first use and keeps it in the cache folder.
/// </summary>
public static class Kokoro
{
    public const string Engine = "kokoro";

    /// <summary>The voice of a presentation that names no voice.</summary>
    public const string DefaultVoice = "af_heart";

    private const string Model = "kokoro-multi-lang-v1_0";
    private const string ModelFile = $"https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/{Model}.tar.bz2";

    /// <summary>
    /// The voices of the model. The place of a name in the list is the number of the voice in the model. The first
    /// letter of a name is the language, and the second letter is f for a female voice or m for a male voice.
    /// </summary>
    public static readonly IReadOnlyList<string> Voices =
    [
        "af_alloy", "af_aoede", "af_bella", "af_heart", "af_jessica", "af_kore", "af_nicole", "af_nova", "af_river", "af_sarah", "af_sky",
        "am_adam", "am_echo", "am_eric", "am_fenrir", "am_liam", "am_michael", "am_onyx", "am_puck", "am_santa",
        "bf_alice", "bf_emma", "bf_isabella", "bf_lily", "bm_daniel", "bm_fable", "bm_george", "bm_lewis",
        "ef_dora", "em_alex", "ff_siwis", "hf_alpha", "hf_beta", "hm_omega", "hm_psi", "if_sara", "im_nicola",
        "jf_alpha", "jf_gongitsune", "jf_nezumi", "jf_tebukuro", "jm_kumo", "pf_dora", "pm_alex", "pm_santa",
        "zf_xiaobei", "zf_xiaoni", "zf_xiaoxiao", "zf_xiaoyi", "zm_yunjian", "zm_yunxi", "zm_yunxia", "zm_yunyang", "em_santa",
    ];

    private static readonly Dictionary<char, string> Languages = new()
    {
        ['a'] = "English of the United States", ['b'] = "English of Great Britain", ['e'] = "Spanish", ['f'] = "French", ['h'] = "Hindi",
        ['i'] = "Italian", ['j'] = "Japanese", ['p'] = "Portuguese of Brazil", ['z'] = "Chinese",
    };

    /// <summary>The folder that holds the model.</summary>
    public static string Folder => Path.Combine(Piper.Cache, Model);

    /// <summary>The number of a voice in the model. A name that the model does not have is an error.</summary>
    public static int Speaker(string voice)
    {
        for (var i = 0; i < Voices.Count; i++)
            if (Voices[i] == voice) return i;
        throw new ScriptException($"\"{voice}\" is not the name of a Kokoro voice. A name is as {DefaultVoice}. The command \"limelight voices kokoro\" shows the names.");
    }

    /// <summary>
    /// The arguments that tell the speech program how to say the language of a voice. English and Chinese have a
    /// list of words in the model. The program finds the sounds of the other languages itself.
    /// </summary>
    public static string[] LanguageArguments(string voice, string folder)
    {
        string Lexicon(string name) => Path.Combine(folder, $"lexicon-{name}.txt");
        return voice[0] switch
        {
            'a' => [$"--kokoro-lexicon={Lexicon("us-en")}"],
            'b' => [$"--kokoro-lexicon={Lexicon("gb-en")}"],
            'z' => [$"--kokoro-lexicon={Lexicon("us-en")},{Lexicon("zh")}"],
            'e' => ["--kokoro-lang=es"],
            'f' => ["--kokoro-lang=fr"],
            'h' => ["--kokoro-lang=hi"],
            'i' => ["--kokoro-lang=it"],
            'j' => ["--kokoro-lang=ja"],
            _ => ["--kokoro-lang=pt-br"],
        };
    }

    /// <summary>Writes the audio of a sentence to a WAV file.</summary>
    public static void Say(string text, SpeechSettings settings, string output)
    {
        var voice = settings.Voice.Length > 0 ? settings.Voice : DefaultVoice;
        var speaker = Speaker(voice);
        string program, folder;
        lock (Piper.Gate)
        {
            folder = FindModel();
            program = Piper.FindProgram();
        }

        var model = Path.Combine(folder, "model.onnx");
        if (!File.Exists(model) || !File.Exists(Path.Combine(folder, "voices.bin")))
            throw new ScriptException($"The folder {folder} does not hold the Kokoro model. Delete the folder, then Limelight downloads the model again.");

        Piper.Run(program, [
            $"--kokoro-model={model}", $"--kokoro-voices={Path.Combine(folder, "voices.bin")}", $"--kokoro-tokens={Path.Combine(folder, "tokens.txt")}",
            $"--kokoro-data-dir={Path.Combine(folder, "espeak-ng-data")}", .. LanguageArguments(voice, folder), $"--sid={speaker}",
        ], voice, text, settings, output);
    }

    /// <summary>Returns the folder of the model. Downloads the model into the cache folder if necessary.</summary>
    private static string FindModel()
    {
        if (!Directory.Exists(Folder))
            Piper.Download(ModelFile, Folder, "the Kokoro speech model (350 MB)", null, _ => true);
        return Folder;
    }

    /// <summary>The voices as lines of text for a person or an LLM. A filter keeps the names that contain it.</summary>
    public static string Format(string filter = "")
    {
        var lines = Voices.Order(StringComparer.Ordinal)
            .Where(voice => voice.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Select(voice => $"{voice,-14}  {(voice[1] == 'f' ? "female" : "male  ")}  {Languages[voice[0]]}")
            .ToArray();
        if (lines.Length == 0) return "No Kokoro voice has that text in its name.";
        return string.Join("\n", lines) + $"""

            {lines.Length} voices of the Kokoro model. The model has the Apache 2.0 license.
            To use a voice: presentation({"{"} speech: "kokoro", voice: "{DefaultVoice}" {"}"}). Limelight downloads the model (350 MB) on its first use into {Folder}{(Directory.Exists(Folder) ? ", and the cache holds it now" : "")}.
            To hear the voices: https://huggingface.co/spaces/hexgrad/Kokoro-TTS
            """;
    }
}
