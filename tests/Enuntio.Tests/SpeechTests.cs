using Enuntio;

namespace Enuntio.Tests;

public class SpeechTests
{
    private static readonly int Second = Microphone.Rate;

    [Fact]
    public void Long_speech_is_cut_where_it_is_quiet_and_nothing_is_lost()
    {
        var sound = new float[70 * Second];
        for (int i = 0; i < sound.Length; i++) sound[i] = i % 2 == 0 ? 0.1f : -0.1f;
        Array.Clear(sound, 24 * Second, Second / 2);   // a pause at 24 s
        Array.Clear(sound, 45 * Second, Second / 2);   // and at 45 s

        var pieces = Dictation.Pieces(sound).ToList();

        Assert.Equal(3, pieces.Count);
        Assert.InRange(pieces[1].From, 24 * Second, 24.5 * Second);
        Assert.InRange(pieces[2].From, 45 * Second, 45.5 * Second);
        Assert.Equal(sound.Length, pieces.Sum(p => p.Length));
        Assert.All(pieces, p => Assert.InRange(p.Length, 1, Dictation.LongestPiece));
    }

    [Fact]
    public void Silence_is_not_speech()
    {
        var sound = new float[2 * Second];
        for (int i = 0; i < sound.Length; i++) sound[i] = i % 2 == 0 ? 0.001f : -0.001f;   // what a microphone hums
        Assert.False(Dictation.HasSpeech(sound));
        for (int i = Second; i < Second + Second / 4; i++) sound[i] *= 30;
        Assert.True(Dictation.HasSpeech(sound));
    }

    [Fact]
    public void Sentences_end_at_their_marks_and_at_line_breaks_but_not_in_a_time_of_day()
    {
        Assert.Equal(["Møtet er kl. 14.35 i dag.", "Kommer du?", "Ja", "Fint."], Reading.Sentences("Møtet er kl. 14.35 i dag. Kommer du?\r\nJa\n\n***\nFint."));
    }

    [Fact]
    public void Text_without_an_end_is_read_in_pieces()
    {
        var pieces = Reading.Sentences(string.Join(' ', Enumerable.Repeat("bergen", 200))).ToList();
        Assert.All(pieces, p => Assert.InRange(p.Length, 1, Reading.LongestPiece));
        Assert.Equal(200, pieces.Sum(p => p.Split(' ').Length));
    }

    [Fact]
    public void Each_clause_keeps_its_mark()
    {
        Assert.Equal([("First this", ","), ("then \"that", "."), ("Good", "!")], Reading.Clauses("First this, then \"that.\"").Concat(Reading.Clauses("Good!")));
    }

    [Theory]
    [InlineData("Dette er en liten prøve.", "en", "no")]
    [InlineData("This is a small test of the voice.", "no", "en")]
    [InlineData("Bergen 2026", "no", "no")]
    [InlineData("Bergen 2026", "en", "en")]
    public void The_language_is_told_by_the_small_words(string text, string otherwise, string language) => Assert.Equal(language, Language.Of(text, otherwise));

    [Fact]
    public void Captions_cut_at_pauses_and_silence_is_no_phrase()
    {
        const float loud = 0.1f;
        var phrases = new Phrases(IsLoud);
        phrases.Add(new float[5 * Second]);
        Assert.Equal(0, phrases.SoFar);
        phrases.Add(Tone(2 * Second, loud));
        Assert.InRange(phrases.SoFar, 2 * Second, 2.5 * Second);
        phrases.Add([.. new float[Second], .. Tone(3 * Second, loud), .. new float[5 * Second]]);
        Assert.Equal(0, phrases.SoFar);
        Assert.Equal([2, 3], phrases.Finished.Select(f => f.Length / Second));
    }

    [Fact]
    public void Captions_of_speech_without_pauses_lose_nothing()
    {
        var phrases = new Phrases(IsLoud);
        phrases.Add(Tone(20 * Second, 0.1f));
        Assert.All(phrases.Finished, f => Assert.InRange(f.Length, 1, Phrases.Longest));
        Assert.Equal(20 * Second, phrases.Finished.Sum(f => f.Length) + phrases.SoFar);
    }

    [Theory]
    [InlineData("Teksting av Nicolai Winther", "")]
    [InlineData("*Dramatic music*", "")]
    [InlineData("[Applause] Good evening.", "Good evening.")]
    [InlineData("Hun jobber med teksting av filmer.", "Hun jobber med teksting av filmer.")]
    public void Captions_leave_out_what_the_model_makes_up(string written, string shown) => Assert.Equal(shown, Captions.WithoutMadeUp(written));

    [Theory]
    [InlineData(0.0, "00:00:00,000")]
    [InlineData(65.432, "00:01:05,432")]
    [InlineData(3661.5, "01:01:01,500")]
    public void Srt_timestamps_use_comma_milliseconds(double sec, string expected) => Assert.Equal(expected, SrtTranscriber.FormatSrtTime(sec));

    [Fact]
    public void Srt_wrapping_balances_two_lines_and_keeps_short_lines_single()
    {
        Assert.Equal("Short line.", SrtTranscriber.WrapSubtitle("Short line.", 44));
        string wrapped = SrtTranscriber.WrapSubtitle("This is a longer subtitle line that should split neatly across two balanced lines.", 44);
        string[] lines = wrapped.Split(Environment.NewLine);
        Assert.Equal(2, lines.Length);
        Assert.InRange(Math.Abs(lines[0].Length - lines[1].Length), 0, 12);
    }

    [Fact]
    public void Srt_segmenter_tracks_start_and_end_timestamps()
    {
        const float loud = 0.12f;
        float[] audio = [.. new float[2 * Second], .. Tone(2 * Second, loud), .. new float[2 * Second], .. Tone(3 * Second, loud), .. new float[Second]];
        var cues = SrtTranscriber.SegmentSpeech(audio, IsLoud);
        Assert.Equal(2, cues.Count);
        Assert.InRange(cues[0].StartSeconds, 1.7, 2.1);
        Assert.InRange(cues[0].EndSeconds, 3.9, 4.3);
        Assert.InRange(cues[1].StartSeconds, 5.7, 6.1);
        Assert.InRange(cues[1].EndSeconds, 8.9, 9.3);
    }

    [Fact]
    public void Wav_reader_parses_16bit_pcm_wav()
    {
        string path = Path.Combine(Path.GetTempPath(), $"enuntio-test-{Guid.NewGuid():N}.wav");
        try
        {
            short[] pcm = [0, 16384, -16384, 32767];
            using (var bw = new BinaryWriter(File.Create(path)))
            {
                bw.Write("RIFF"u8);
                bw.Write(36 + pcm.Length * 2);
                bw.Write("WAVE"u8);
                bw.Write("fmt "u8);
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // mono
                bw.Write(16000);
                bw.Write(32000);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write("data"u8);
                bw.Write(pcm.Length * 2);
                foreach (short s in pcm) bw.Write(s);
            }
            float[] samples = SrtTranscriber.ReadWav16Mono(path);
            Assert.Equal(4, samples.Length);
            Assert.InRange(samples[1], 0.49f, 0.51f);
            Assert.InRange(samples[2], -0.51f, -0.49f);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static bool IsLoud(float[] sound) => sound.Max() > 0.05f;

    private static float[] Tone(int length, float loud) => [.. Enumerable.Range(0, length).Select(i => i % 2 == 0 ? loud : -loud)];

    /// <summary>What a voice reads aloud, the speech model writes down. Needs the parts (docs/DEVELOPING.md), so it runs only
    /// where ENUNTIO_PARTS names their folder.</summary>
    [Theory]
    [InlineData("alba", "en", "The weather is nice today, and we will walk to the harbour.")]
    [InlineData("jenny", "en", "The weather is nice today, and we will walk to the harbour.")]
    [InlineData("aru", "en", "The weather is nice today, and we will walk to the harbour.")]
    [InlineData("norwegian", "no", "Vi skal gå en tur til havnen i morgen, og det blir fint vær.")]
    public async Task What_is_read_aloud_can_be_written_down(string voice, string language, string text)
    {
        if (Environment.GetEnvironmentVariable("ENUNTIO_PARTS") is not { } parts) return;
        float[] spoken;
        using (var reading = new Reading(Path.Combine(parts, voice))) spoken = To16000(reading.Say(text), reading.Rate);
        using var dictation = new Dictation(Path.Combine(parts, "speech"));

        string written = await dictation.Write(spoken, language);

        // a voice says it a little differently each time, so one word may be heard wrong
        Assert.True(Words(text).Except(Words(written)).Count() <= 1, written);
    }

    [Fact]
    public async Task What_is_read_aloud_gets_captions_and_they_go_away()
    {
        if (Environment.GetEnvironmentVariable("ENUNTIO_PARTS") is not { } parts) return;
        const string text = "The weather is nice today, and we will walk to the harbour.";
        float[] spoken;
        using (var reading = new Reading(Path.Combine(parts, "alba"))) spoken = To16000(reading.Say(text), reading.Rate);
        using var dictation = new Dictation(Path.Combine(parts, "speech"));
        await dictation.Loaded;
        var shown = new List<string>();
        using var captions = new Captions(dictation, "en", shown.Add);

        foreach (float[] part in spoken.Select(s => s / 50).Concat(new float[12 * Second]).Chunk(Second / 10))   // quiet, and at the pace it is heard
        {
            captions.Hear(part);
            await Task.Delay(100);
        }

        Assert.True(shown.Count > 2, string.Join(" | ", shown));   // a first version came while it was still read
        Assert.True(Words(text).Except(Words(shown[^2])).Count() <= 1, shown[^2]);
        Assert.Equal("", shown[^1]);
    }

    private static string[] Words(string text) => new string(text.ToLowerInvariant().Where(c => char.IsLetter(c) || c == ' ').ToArray()).Split(' ');

    private static float[] To16000(float[] sound, int rate) => Enumerable.Range(0, (int)((long)sound.Length * Microphone.Rate / rate) - 1).Select(i =>
    {
        double at = (double)i * rate / Microphone.Rate;
        return (float)(sound[(int)at] + (sound[(int)at + 1] - sound[(int)at]) * (at - (int)at));
    }).ToArray();
}
