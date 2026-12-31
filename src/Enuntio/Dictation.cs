// Speech to words, with OpenAI's Whisper "turbo" model. The model takes 1.5 to 2 GB of memory while it is loaded, so it is
// loaded when it is needed and let go when it has not been used for a while.

using SherpaOnnx;

namespace Enuntio;

/// <summary>Loads from the moment it is made, so that happens while the person speaks.</summary>
internal sealed class Dictation(string folder) : IDisposable
{
    /// <summary>The model hears 30 seconds at a time; a little less leaves room for the silence it adds itself.</summary>
    internal const int LongestPiece = 28 * Microphone.Rate;

    private readonly Task<OfflineRecognizer> _model = Task.Run(() => Load(folder));
    private readonly SemaphoreSlim _one = new(1);   // speaking and captions at the same time: each piece waits for its turn

    /// <summary>Ends when the model is loaded.</summary>
    public Task Loaded => _model;

    public static bool IsIn(string? folder) => folder != null && File.Exists(Path.Combine(folder, "turbo-encoder.int8.onnx"));

    private static OfflineRecognizer Load(string folder)
    {
        var c = new OfflineRecognizerConfig();
        c.FeatConfig.SampleRate = Microphone.Rate;
        c.FeatConfig.FeatureDim = 80;
        c.ModelConfig.Whisper.Encoder = Path.Combine(folder, "turbo-encoder.int8.onnx");
        c.ModelConfig.Whisper.Decoder = Path.Combine(folder, "turbo-decoder.int8.onnx");
        c.ModelConfig.Whisper.Task = "transcribe";
        c.ModelConfig.Tokens = Path.Combine(folder, "turbo-tokens.txt");
        c.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        c.ModelConfig.Provider = "cpu";
        c.DecodingMethod = "greedy_search";
        return new OfflineRecognizer(c);
    }

    /// <param name="language">"no", "en", or "auto"/empty to let Whisper detect the spoken language.</param>
    /// <param name="translate">When true, asks Whisper to translate spoken audio directly into English.</param>
    public async Task<string> Write(float[] sound, string language, CancellationToken stop = default, bool translate = false)
    {
        OfflineRecognizer model = await _model.ConfigureAwait(false);
        var words = new List<string>();
        foreach (var (from, length) in Pieces(sound))
        {
            await _one.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                using var s = model.CreateStream();
                if (!string.IsNullOrWhiteSpace(language) && !string.Equals(language, "auto", StringComparison.OrdinalIgnoreCase))
                    s.SetOption("language", language);
                s.SetOption("task", translate ? "translate" : "transcribe");
                s.SetOption("max_tokens_per_second", "20");   // the engine's own 6 cuts quick Norwegian short
                s.AcceptWaveform(Microphone.Rate, sound.AsSpan(from, length).ToArray());
                model.Decode(s);
                string text = s.Result.Text.Trim();
                if (text.Length > 0) words.Add(text);
            }
            finally { _one.Release(); }
        }
        return string.Join(' ', words);
    }

    /// <summary>Long speech in pieces the model can hear, each cut where it is quietest in the last ten seconds.</summary>
    internal static IEnumerable<(int From, int Length)> Pieces(float[] sound)
    {
        const int look = 10 * Microphone.Rate, step = Microphone.Rate / 10;
        int from = 0;
        while (sound.Length - from > LongestPiece)
        {
            int cut = Enumerable.Range(0, look / step)
                .Select(i => from + LongestPiece - look + i * step)
                .MinBy(at => Loudness(sound.AsSpan(at, step))) + step / 2;
            yield return (from, cut - from);
            from = cut;
        }
        yield return (from, sound.Length - from);
    }

    /// <summary>Whether anyone speaks in it. The model makes words up when it hears nothing.</summary>
    internal static bool HasSpeech(float[] sound)
    {
        const int step = Microphone.Rate / 20;
        for (int at = 0; at + step <= sound.Length; at += step)
            if (Loudness(sound.AsSpan(at, step)) > 0.003) return true;
        return false;
    }

    private static double Loudness(ReadOnlySpan<float> part)
    {
        double sum = 0;
        foreach (float s in part) sum += s * s;
        return Math.Sqrt(sum / part.Length);
    }

    public void Dispose() => _model.ContinueWith(m =>
    {
        _one.Wait();   // for the captions' last piece; never released, so nothing reaches a model that is gone
        m.Result.Dispose();
    }, TaskContinuationOptions.OnlyOnRanToCompletion);
}
