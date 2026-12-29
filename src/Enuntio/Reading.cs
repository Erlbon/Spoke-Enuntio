// Text to speech: a Piper voice, read by the same engine as the speech model. espeak-ng, a program of its own beside this one,
// says how each word sounds.

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SherpaOnnx;

namespace Enuntio;

/// <summary>voice.json in a voice's folder.</summary>
/// <param name="Espeak">espeak-ng's name for how this voice speaks.</param>
/// <param name="Noise">How much the voice varies, as its makers set it.</param>
/// <param name="NoiseW">The same for the length of the sounds.</param>
/// <param name="Speaker">Which of the voice's speakers, for a voice that has several.</param>
internal sealed record VoiceFacts(string Espeak, float Noise, float NoiseW, int Speaker)
{
    public static VoiceFacts Read(string folder) =>
        JsonSerializer.Deserialize<VoiceFacts>(File.ReadAllText(Path.Combine(folder, "voice.json")), JsonSerializerOptions.Web)!;
}

internal sealed partial class Reading : IDisposable
{
    internal const int LongestPiece = 400;

    private readonly OfflineTts _voice;
    private readonly VoiceFacts _facts;
    private readonly string[] _doubles;

    public static bool IsIn(string? folder) => folder != null && File.Exists(Path.Combine(folder, "voice.onnx"));

    public Reading(string folder)
    {
        Folder = folder;
        _facts = VoiceFacts.Read(folder);
        _doubles = File.ReadAllLines(Path.Combine(folder, "pairs.txt"));
        var c = new OfflineTtsConfig();
        c.Model.Vits.Model = Path.Combine(folder, "voice.onnx");
        c.Model.Vits.Tokens = Path.Combine(folder, "tokens.txt");
        c.Model.Vits.NoiseScale = _facts.Noise;
        c.Model.Vits.NoiseScaleW = _facts.NoiseW;
        c.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        c.Model.Provider = "cpu";
        _voice = new OfflineTts(c);
    }

    public string Folder { get; }

    public int Rate => _voice.SampleRate;

    public float[] Say(string sentence)
    {
        string sounds = Sounds(sentence);
        if (sounds.Length == 0) return [];
        var how = new OfflineTtsGenerationConfig { PhonemeCodepoints = [sounds.EnumerateRunes().Select(r => r.Value).ToArray()], SilenceScale = 0.2f, Speed = 1, Sid = _facts.Speaker };
        return _voice.GenerateWithConfig("", how, null).Samples;
    }

    /// <summary>The sentences of a text. A line break ends one too; a full stop before a small letter or a digit does not
    /// ("kl. 14.35").</summary>
    internal static IEnumerable<string> Sentences(string text) =>
        LineBreaks().Split(text).SelectMany(l => SentenceEnds().Split(l)).SelectMany(Short).Select(s => s.Trim()).Where(s => s.Any(char.IsLetterOrDigit));

    /// <summary>A sentence without an end (a table, a list of names) in pieces: the voice says one piece in one go, and the time and
    /// memory that takes grow with it.</summary>
    private static IEnumerable<string> Short(string sentence)
    {
        while (sentence.Length > LongestPiece)
        {
            int cut = sentence.LastIndexOf(' ', LongestPiece);
            if (cut <= 0) cut = LongestPiece;
            yield return sentence[..cut];
            sentence = sentence[cut..].TrimStart();
        }
        yield return sentence;
    }

    /// <summary>espeak-ng leaves the punctuation out, and the voice needs it for its tune and its pauses. So each clause is asked
    /// for by itself and gets its mark back.</summary>
    internal static IEnumerable<(string Words, string Mark)> Clauses(string sentence)
    {
        foreach (string clause in ClauseEnds().Split(sentence))
        {
            string words = clause.TrimEnd(' ', ',', ';', ':', '.', '!', '?', '"', '»', '”', ')');
            if (words.Any(char.IsLetterOrDigit)) yield return (words, clause[words.Length..].FirstOrDefault(",;:.!?".Contains) is var m && m != 0 ? m.ToString() : "");
        }
    }

    private string Sounds(string sentence)
    {
        var all = new StringBuilder();
        foreach (var (words, mark) in Clauses(sentence))
        {
            if (all.Length > 0) all.Append(' ');
            all.Append(LanguageMark().Replace(AskEspeak(words), "")).Append(mark);
        }
        // the engine reads one sign for each sound, so a double sound has a sign of its own (tokens.txt knows it)
        string joined = all.ToString().Normalize(NormalizationForm.FormD);
        for (int i = 0; i < _doubles.Length; i++) joined = joined.Replace(_doubles[i], ((char)(0xe001 + i)).ToString());
        return joined;
    }

    private string AskEspeak(string words)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "espeak-ng");
        var start = new ProcessStartInfo(Path.Combine(folder, "espeak-ng.exe"), ["-q", "--ipa", "-v", _facts.Espeak, "-b", "1", "--stdin"])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
        };
        start.Environment["ESPEAK_DATA_PATH"] = folder;
        using Process p = Process.Start(start)!;
        p.StandardInput.WriteLine(words);   // without the line break it leaves out the last letter
        p.StandardInput.Close();
        string sounds = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"espeak-ng ended with code {p.ExitCode}");
        return Spaces().Replace(sounds.Trim(), " ");
    }

    [GeneratedRegex(@"[\r\n]+")] private static partial Regex LineBreaks();
    [GeneratedRegex(@"(?<=[.!?][""»”)]?)\s+(?=[^\p{Ll}\d])")] private static partial Regex SentenceEnds();
    [GeneratedRegex(@"(?<=[,;:])\s+")] private static partial Regex ClauseEnds();
    [GeneratedRegex(@"\([a-z-]+\)")] private static partial Regex LanguageMark();   // "(en)", where espeak-ng changes language
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    public void Dispose() => _voice.Dispose();
}

internal static partial class Language
{
    private static readonly HashSet<string> Norwegian = ["og", "det", "er", "som", "på", "til", "av", "ikke", "med", "har", "jeg", "en", "et", "den", "de", "vi", "å", "fra", "om", "ble", "kan", "skal", "var"];
    private static readonly HashSet<string> English = ["the", "and", "of", "to", "is", "that", "it", "with", "a", "are", "was", "you", "from", "this", "be", "on", "by", "not", "have", "i", "we", "can", "will"];

    /// <summary>"no" or "en", by the small words and the letters æ, ø and å; <paramref name="otherwise"/> when nothing tells.</summary>
    public static string Of(string text, string otherwise)
    {
        int no = 0, en = 0;
        foreach (Match m in Word().Matches(text.ToLowerInvariant()))
        {
            if (Norwegian.Contains(m.Value) || m.Value.AsSpan().IndexOfAny('æ', 'ø', 'å') >= 0) no++;
            if (English.Contains(m.Value)) en++;
        }
        return no > en ? "no" : en > no ? "en" : otherwise;
    }

    [GeneratedRegex(@"\p{L}+")] private static partial Regex Word();
}
