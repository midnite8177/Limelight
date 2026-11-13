using Limelight.Core;

namespace Limelight.Tests;

public class VoiceRecordingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-voice").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Voice => Path.Combine(_folder, "voice");

    /// <summary>A recording: silence, a tone as the voice, and silence again.</summary>
    private static short[] Recording(double before, double voice, double after, short loud = 9000)
    {
        var samples = new short[(int)((before + voice + after) * VoiceRecordings.SampleRate)];
        for (var i = (int)(before * VoiceRecordings.SampleRate); i < (int)((before + voice) * VoiceRecordings.SampleRate); i++)
            samples[i] = (short)(Math.Sin(i * 2 * Math.PI * 220 / VoiceRecordings.SampleRate) * loud);
        return samples;
    }

    private Timeline Record(string body, string settings = "speech: 'recorded'") => ScriptHost.Record(
        $"presentation({{ width: 400, height: 200, fps: 10, {settings} }});\nscene('one', s => {{\n{body}\n}});", _folder);

    [Fact]
    public void A_recording_keeps_the_voice_and_a_short_silence_around_it()
    {
        var seconds = VoiceRecordings.Save(Voice, "One sentence.", Recording(1.5, 2, 0.8));

        Assert.Equal(2.24, seconds, 1);
        var samples = Wav.Read(VoiceRecordings.File(Voice, "One sentence."));
        Assert.Equal(seconds, (double)samples.Length / VoiceRecordings.SampleRate, 3);
        Assert.True(Math.Abs((int)samples[samples.Length / 2]) + Math.Abs((int)samples[samples.Length / 2 + 50]) > 1000);
    }

    [Fact]
    public void A_quiet_voice_becomes_loud_and_the_gain_has_a_limit()
    {
        VoiceRecordings.Save(Voice, "A quiet sentence.", Recording(0.3, 1, 0.3, loud: 4000));
        VoiceRecordings.Save(Voice, "A very quiet sentence.", Recording(0.3, 1, 0.3, loud: 1000));

        int Peak(string sentence) => Wav.Read(VoiceRecordings.File(Voice, sentence)).Max(sample => Math.Abs((int)sample));
        Assert.InRange(Peak("A quiet sentence."), 22000, 23000);
        // The gain is not more than eight times, because a larger gain makes the noise of the room loud.
        Assert.InRange(Peak("A very quiet sentence."), 7900, 8100);
    }

    [Fact]
    public void A_speech_engine_from_the_command_replaces_the_speech_engine_of_the_script()
    {
        VoiceRecordings.Save(Voice, "One sentence.", Recording(0.2, 1, 0.2));
        var script = "presentation({ width: 400, height: 200, fps: 10, speech: 'none' });\nscene('one', s => { s.say('One sentence.'); });";

        Assert.Empty(ScriptHost.Record(script, _folder).Audio);
        Assert.Single(ScriptHost.Record(script, _folder, speech: "recorded").Audio);
    }

    [Fact]
    public void A_recording_with_no_voice_writes_no_file()
    {
        Assert.Equal(0, VoiceRecordings.Save(Voice, "One sentence.", Recording(1, 1, 1, loud: 40)));
        Assert.False(File.Exists(VoiceRecordings.File(Voice, "One sentence.")));
    }

    [Fact]
    public void The_file_of_a_sentence_does_not_change_with_its_spaces_and_its_letter_case()
    {
        Assert.Equal(VoiceRecordings.File(Voice, "One sentence."), VoiceRecordings.File(Voice, "  one   Sentence.\n"));
        Assert.NotEqual(VoiceRecordings.File(Voice, "One sentence."), VoiceRecordings.File(Voice, "One sentence!"));
    }

    [Fact]
    public void The_folder_has_a_list_that_tells_which_file_has_which_sentence()
    {
        VoiceRecordings.Save(Voice, "The first sentence.", Recording(0.2, 1, 0.2));
        VoiceRecordings.Save(Voice, "The second sentence.", Recording(0.2, 1, 0.2));

        var list = File.ReadAllText(Path.Combine(Voice, "sentences.json"));

        Assert.Contains($"\"{Path.GetFileName(VoiceRecordings.File(Voice, "The first sentence."))}\": \"The first sentence.\"", list);
        Assert.Contains("The second sentence.", list);
        Assert.Equal(["A third sentence."], VoiceRecordings.Missing(Voice, ["The first sentence.", "A third sentence.", "A third sentence.", "The second sentence."]));
    }

    [Fact]
    public void A_say_call_uses_the_recording_of_its_sentence()
    {
        VoiceRecordings.Save(Voice, "This sentence has a recording.", Recording(0.5, 2, 0.5));

        var timeline = Record("s.say('This sentence has a recording.'); s.say('This sentence has no recording, and it is longer.');");

        var clip = Assert.Single(timeline.Audio);
        Assert.Equal((0.0, 2.24, true), (clip.Time, Math.Round(clip.Duration, 2), clip.Speech));
        Assert.Equal(["This sentence has a recording.", "This sentence has no recording, and it is longer."], timeline.Sentences);
        // The sentence with no recording has a caption, and a duration from the number of its words.
        Assert.Equal(2, timeline.Captions.Count);
        Assert.Equal(timeline.Captions[1].Start + 3.6, timeline.Captions[1].End, 3);
        Assert.Equal(Voice, timeline.Recordings);
    }

    [Fact]
    public void The_recordings_option_gives_the_folder()
    {
        VoiceRecordings.Save(Path.Combine(_folder, "takes", "final"), "One sentence.", Recording(0.2, 1, 0.2));

        var timeline = Record("s.say('One sentence.');", "speech: 'recorded', recordings: 'takes/final'");

        Assert.Single(timeline.Audio);
        Assert.Equal(Path.Combine(_folder, "takes", "final"), timeline.Recordings);
    }

    [Fact]
    public void A_cue_finds_its_word_in_the_recording_of_the_author()
    {
        // The voice has two parts with a pause between them, as the sentence has a comma.
        var samples = Recording(0.3, 1, 0.5).Concat(Recording(0, 1.5, 0.3)).ToArray();
        VoiceRecordings.Save(Voice, "First the box, then the arrow.", samples);

        var timeline = Record("s.say('First the box, then the {arrow}.', { arrow: () => { s.rect({ x: 50, y: 50 }); } });");

        // The second part of the voice starts 1.62 seconds after the start of the trimmed recording.
        Assert.InRange(timeline.Scenes[0].Nodes[0].Start, 2.0, 2.9);
    }

    [Fact]
    public void The_view_of_the_record_command_shows_the_sentence_and_the_phase()
    {
        using var view = new RecordView();
        var ready = view.Draw(new RecordState(0, 3, "Say this sentence.", RecordPhase.Ready, 0, 0)).ToArray();
        var recording = view.Draw(new RecordState(0, 3, "Say this sentence.", RecordPhase.Recording, 1.2, 0.5)).ToArray();
        var other = view.Draw(new RecordState(1, 3, "Say a different sentence.", RecordPhase.Ready, 0, 0)).ToArray();

        Assert.Equal(RecordView.Width * RecordView.Height * 4, ready.Length);
        Assert.False(ready.SequenceEqual(recording));
        Assert.False(ready.SequenceEqual(other));
        Assert.Contains("Press Space, then say the sentence.", RecordView.Instruction(new RecordState(0, 3, "", RecordPhase.Ready, 0, 0)));
        Assert.Contains("Recorded 2.5 seconds.", RecordView.Instruction(new RecordState(0, 3, "", RecordPhase.Recorded, 2.5, 0)));
        Assert.Contains("has no voice", RecordView.Instruction(new RecordState(0, 3, "", RecordPhase.NoVoice, 0, 0)));

    }

    [Fact]
    public void The_record_command_tells_that_each_sentence_has_a_recording_and_that_a_script_has_no_sentence()
    {
        var script = Path.Combine(_folder, "talk.js");
        File.WriteAllText(script, "presentation({ width: 400, height: 200, speech: 'recorded' }); scene('one', s => { s.say('One sentence.'); });");
        VoiceRecordings.Save(Voice, "One sentence.", Recording(0.2, 1, 0.2));
        var output = new StringWriter();
        var error = new StringWriter();

        Assert.Equal(0, Cli.Run(["record", script], output, error));
        File.WriteAllText(script, "scene('one', s => { s.wait(1); });");
        Assert.Equal(1, Cli.Run(["record", script], output, error));

        Assert.Contains("Each of the 1 sentences has a recording", output.ToString());
        Assert.Contains("has no say() call", error.ToString());
    }
}
