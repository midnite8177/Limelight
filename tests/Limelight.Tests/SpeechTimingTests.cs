using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class SpeechTimingTests
{
    /// <summary>A speech engine for tests: a command that writes a tone of 1.5 seconds.</summary>
    private static readonly string Engine = JsonSerializer.Serialize("ffmpeg -v error -y -f lavfi -i sine=frequency=300:duration=1.5 {out}");

    private static Timeline Record(string body, string? engine = null) => ScriptHost.Record(
        $"presentation({{ width: 400, height: 200, fps: 10, speech: {engine ?? Engine} }});\nscene('one', s => {{\n{body}\n}});");

    /// <summary>A sound at 1000 samples for each second: a tone in each of the time spans, and silence between them.</summary>
    private static short[] Sound(double duration, params (double From, double To)[] tones)
    {
        var samples = new short[(int)(duration * 1000)];
        foreach (var (from, to) in tones)
            for (var i = (int)(from * 1000); i < (int)(to * 1000); i++) samples[i] = (short)(i % 2 == 0 ? 9000 : -9000);
        return samples;
    }

    [Fact]
    public void A_cue_is_at_its_word_and_the_sentence_has_no_braces()
    {
        var (sentence, cues) = SpeechTiming.Parse("First the {box} comes in, then {arrow|the long arrow} points.");

        Assert.Equal("First the box comes in, then the long arrow points.", sentence);
        Assert.Equal([new SpeechCue("box", 2), new SpeechCue("arrow", 6)], cues);
    }

    [Fact]
    public void A_pause_in_the_sound_is_the_place_of_the_punctuation_in_the_sentence()
    {
        var starts = SpeechTiming.WordStarts("One two, three four.", Sound(2.3, (0.2, 1.0), (1.4, 2.0)), 1000, 1);

        Assert.Equal(0.2, starts[0], 2);
        Assert.InRange(starts[1], 0.5, 0.9);
        Assert.Equal(1.4, starts[2], 2);
        Assert.InRange(starts[3], 1.6, 1.9);
    }

    [Fact]
    public void A_long_word_gets_more_time_than_a_short_word()
    {
        var starts = SpeechTiming.WordStarts("a presentation of it", Sound(2, (0, 2)), 1000, 1);

        Assert.True(starts[2] - starts[1] > (starts[1] - starts[0]) * 2, string.Join(", ", starts));
    }

    [Fact]
    public void A_sound_with_less_pauses_than_the_sentence_has_punctuation_gives_each_word_a_time_in_its_sequence()
    {
        var starts = SpeechTiming.WordStarts("One, two, three, four.", Sound(2.4, (0.2, 1.0), (1.4, 2.2)), 1000, 1);

        Assert.Equal(0.2, starts[0], 2);
        Assert.Equal(starts.Order(), starts);
        Assert.True(starts[3] < 2.2);
    }

    [Fact]
    public void A_fast_list_with_short_silences_and_a_weak_noise_after_the_speech_has_each_word_at_its_sound()
    {
        // The voice says the first part, then three numbers with only short silences between them. After the
        // last number, the sound has a weak noise that is not speech.
        var samples = Sound(3.8, (0.1, 2.44), (2.52, 2.74), (2.80, 2.9), (2.96, 3.06));
        for (var i = 3060; i < 3700; i++) samples[i] = (short)(i % 2 == 0 ? 600 : -600);

        var starts = SpeechTiming.WordStarts("Each box comes in when I say its number: one, two, three.", samples, 1000, 1);

        Assert.Equal(2.52, starts[9], 2);
        Assert.Equal(2.80, starts[10], 2);
        Assert.Equal(2.96, starts[11], 2);
        Assert.True(starts.Zip(starts.Skip(1)).All(pair => pair.First < pair.Second));
    }

    [Fact]
    public void A_sentence_with_no_sound_gives_each_word_a_part_of_its_duration()
    {
        var starts = SpeechTiming.WordStarts("One two three four", 4);

        Assert.Equal(0, starts[0]);
        Assert.Equal(starts.Order(), starts);
        Assert.InRange(starts[3], 2.5, 3.5);
    }

    [Fact]
    public void The_function_of_a_cue_runs_with_the_cursor_at_the_time_of_its_word()
    {
        var timeline = Record("""
            s.wait(1);
            s.say("One two {three} four five {six} seven.", {
              three: () => { s.rect({ x: 50, y: 50 }); },
              six: () => { s.rect({ x: 150, y: 50 }); s.wait(0.2); },
            });
            s.rect({ x: 250, y: 50 });
            """);

        var starts = timeline.Scenes[0].Nodes.Select(n => n.Start).ToArray();
        Assert.Equal("One two three four five six seven.", Assert.Single(timeline.Captions).Text);
        Assert.InRange(starts[0], 1.2, 1.8);
        Assert.InRange(starts[1], starts[0] + 0.3, 2.4);
        // The cursor after the sentence is at the end of the speech and the pause.
        Assert.Equal(1 + 1.5 + 0.3, starts[2], 3);
    }

    [Fact]
    public void A_cue_that_is_longer_than_the_sentence_moves_the_cursor_to_its_end()
    {
        var timeline = Record("s.say('One {two} three.', { two: () => { s.wait(5); } }); s.rect({ x: 50, y: 50 });");

        Assert.InRange(timeline.Scenes[0].Nodes[0].Start, 5.2, 6.4);
    }

    [Fact]
    public void A_cue_with_no_speech_has_a_time_from_the_number_of_words()
    {
        var timeline = Record("s.say('One two three four {five} six seven eight nine ten.', { five: () => { s.rect({ x: 50, y: 50 }); } });", "'none'");

        Assert.Empty(timeline.Audio);
        Assert.InRange(timeline.Scenes[0].Nodes[0].Start, 1, 2.5);
    }

    [Fact]
    public void An_animation_of_a_cue_before_an_animation_of_the_body_keeps_the_sequence_of_time()
    {
        var timeline = Record("""
            const box = s.rect({ x: 50, y: 50, opacity: 0 });
            s.say("One {two} three four five six.", { two: () => { s.play(box.to({ opacity: 0.5 }, 0.1)); } }, () => {
              s.wait(1.4);
              s.play(box.to({ opacity: 1 }, 0.1));
            });
            """);

        var box = timeline.Scenes[0].Nodes[0];
        Assert.Equal(0, box.Value(Node.Opacity, 0.1));
        Assert.Equal(0.5, box.Value(Node.Opacity, 1.2), 3);
        Assert.Equal(1, box.Value(Node.Opacity, 1.6), 3);
    }

    [Fact]
    public void A_cue_with_no_function_and_a_function_with_no_cue_are_errors()
    {
        var missing = Assert.Throws<ScriptException>(() => Record("s.say('One {two} three.');"));
        var unused = Assert.Throws<ScriptException>(() => Record("s.say('One two three.', { two: () => {} });"));

        Assert.Contains("has the cue {two} in its sentence, but its options have no function with the name \"two\"", missing.Message);
        Assert.Contains("has the function \"two\" in its options, but its sentence has no cue {two}", unused.Message);
    }
}
