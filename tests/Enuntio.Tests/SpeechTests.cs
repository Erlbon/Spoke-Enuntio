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

    private static string[] Words(string text) => new string(text.ToLowerInvariant().Where(c => char.IsLetter(c) || c == ' ').ToArray()).Split(' ');

    private static float[] To16000(float[] sound, int rate) => Enumerable.Range(0, (int)((long)sound.Length * Microphone.Rate / rate) - 1).Select(i =>
    {
        double at = (double)i * rate / Microphone.Rate;
        return (float)(sound[(int)at] + (sound[(int)at + 1] - sound[(int)at]) * (at - (int)at));
    }).ToArray();
}
