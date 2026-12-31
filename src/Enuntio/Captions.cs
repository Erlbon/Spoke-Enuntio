// What the PC plays, written down while it plays. Whisper needs a phrase to work on, so a first version is written while the
// phrase is still going, again and again as it grows, and the last one when it ends.

using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace Enuntio;

internal sealed partial class Captions : IDisposable
{
    private const int Rate = PlayedSound.Rate;
    private const int ShownLetters = 400;   // more than the box has room for
    private static readonly TimeSpan GoneAfter = TimeSpan.FromSeconds(6);

    private readonly Dictation _dictation;
    private readonly Action<string> _show;
    private readonly Channel<float[]> _sound = Channel.CreateUnbounded<float[]>();
    private readonly CancellationTokenSource _stop = new();
    private readonly SpeechDetector _detector = new();
    private readonly Phrases _phrases;
    private string _said = "";

    /// <param name="show">Called with all the text there is room for, on any thread; with none when nobody has spoken for a while.</param>
    public Captions(Dictation dictation, string language, Action<string> show, bool translate = false)
    {
        _dictation = dictation;
        Language = language;
        Translate = translate;
        _show = show;
        _phrases = new Phrases(_detector.IsSpeech);
        Work = Task.Run(Follow);
    }

    public string Language { get; }
    public bool Translate { get; }

    /// <summary>Ends when the captions are stopped, or fails when the speech model does.</summary>
    public Task Work { get; }

    public void Hear(float[] sound) => _sound.Writer.TryWrite(sound);

    public void Dispose() => _stop.Cancel();

    private async Task Follow()
    {
        int heard = 0;
        bool shown = false;
        long lastWords = 0;
        try
        {
            while (await _sound.Reader.WaitToReadAsync(_stop.Token))
            {
                while (_sound.Reader.TryRead(out float[]? part)) _phrases.Add(part);
                if (_phrases.SkipWhatIsTooLate()) _said += " …";
                if (_phrases.Finished.TryDequeue(out float[]? phrase))
                {
                    heard = 0;
                    string text = await Write(phrase);
                    _said = $"{_said} {text}".Trim();
                    if (_said.Length > ShownLetters) _said = _said[(_said.IndexOf(' ', _said.Length - ShownLetters) + 1)..];
                    if (text.Length == 0 && shown) _show(_said);   // the first version was no words after all
                    Show(text);
                }
                else if (_phrases.SoFar - heard >= Rate && _phrases.SoFar >= 3 * Rate / 2)
                {
                    float[] soFar = _phrases.Current();
                    heard = soFar.Length;
                    string text = await Write(soFar);
                    Show(text, soFar: true);
                }
                if (shown && Environment.TickCount64 - lastWords > GoneAfter.TotalMilliseconds)
                {
                    shown = false;
                    _show(_said = "");
                }
            }
        }
        catch (OperationCanceledException) { }
        finally { _detector.Dispose(); }

        void Show(string text, bool soFar = false)
        {
            if (_stop.IsCancellationRequested || text.Length == 0) return;
            lastWords = Environment.TickCount64;
            shown = true;
            _show(soFar ? $"{_said} {text}".Trim() : _said);
        }
    }

    private async Task<string> Write(float[] phrase) => WithoutMadeUp(await _dictation.Write(Louder(phrase), Language, _stop.Token, Translate));

    /// <summary>The model learned from subtitles, and writes their credits and signs (*music*) for a sound that is no speech.</summary>
    internal static string WithoutMadeUp(string text) => MadeUp().Replace(text, "").Trim();

    [GeneratedRegex(@"\*[^*]*\*|\[[^\]]*\]|\([^)]*\)|♪|(?<=^|[.!?…] ?)(Teksting|Undertekst(er|ing)?|Tekstet|Subtitles|Captions|Transcription) (av|by) [A-ZÆØÅ][^.!?]*[.!?]?")]
    private static partial Regex MadeUp();

    /// <summary>The model hears quiet speech badly, and a program may play as quietly as it likes.</summary>
    private static float[] Louder(float[] sound)
    {
        float by = Math.Min(0.06f / (float)Math.Sqrt(sound.Average(s => (double)s * s)), 0.95f / sound.Max(Math.Abs));
        return by > 1 ? [.. sound.Select(s => s * by)] : sound;
    }
}

/// <summary>Cuts sound into phrases. One ends at a short pause; speech without pauses is cut where it is quietest.</summary>
internal sealed class Phrases(Func<float[], bool> isSpeech)
{
    private const int Rate = PlayedSound.Rate, Step = Rate / 20;
    internal const int Longest = 8 * Rate;
    private const int Shortest = 3 * Rate / 2, Pause = 8 * Step, Before = 8 * Step, TooLate = 20 * Rate;

    private readonly List<float> _sound = [];   // the phrase that is going, or the last moment before one
    private readonly List<float> _rest = [];    // less than a step
    private bool _going;
    private int _quiet;

    public Queue<float[]> Finished { get; } = new();

    /// <summary>How long the phrase that is going is; 0 when nobody speaks.</summary>
    public int SoFar => _going ? _sound.Count : 0;

    public float[] Current() => [.. _sound];

    public void Add(float[] sound)
    {
        _rest.AddRange(sound);
        int at = 0;
        for (; at + Step <= _rest.Count; at += Step) AddStep([.. _rest.GetRange(at, Step)]);
        _rest.RemoveRange(0, at);
    }

    /// <summary>A PC that cannot keep up leaves out what is old, so the captions stay near what is heard.</summary>
    public bool SkipWhatIsTooLate()
    {
        bool skipped = false;
        while (Finished.Count > 1 && Finished.Sum(f => f.Length) > TooLate) { Finished.Dequeue(); skipped = true; }
        return skipped;
    }

    private void AddStep(float[] step)
    {
        bool speech = isSpeech(step);
        _sound.AddRange(step);
        if (!_going)
        {
            if (speech) { _going = true; _quiet = 0; }
            else if (_sound.Count > Before) _sound.RemoveRange(0, _sound.Count - Before);
            return;
        }
        _quiet = speech ? 0 : _quiet + Step;
        if (_quiet >= Pause && _sound.Count >= Shortest) End(_sound.Count, going: false);
        else if (_sound.Count >= Longest)
        {
            int from = _sound.Count - 3 * Rate;
            End(Enumerable.Range(0, 3 * Rate / Step).Select(i => from + i * Step).MinBy(at => Loudness(_sound.GetRange(at, Step))) + Step / 2, going: true);
        }
    }

    private void End(int length, bool going)
    {
        Finished.Enqueue([.. _sound.GetRange(0, length)]);
        _sound.RemoveRange(0, length);
        _going = going;
        _quiet = 0;
    }

    private static double Loudness(List<float> part) => Math.Sqrt(part.Sum(s => (double)s * s) / part.Count);
}
