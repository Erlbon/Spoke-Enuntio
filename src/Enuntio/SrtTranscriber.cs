// Offline SRT subtitle generation from a 16 kHz mono 16-bit PCM WAV file using Silero VAD + Whisper Turbo.
// Roda extracts the movie's audio track to a temporary WAV with ffmpeg and asks Enuntio to write the .srt beside the film.

using System.Globalization;
using System.Text;

namespace Enuntio;

internal sealed record TimedCue(double StartSeconds, double EndSeconds, float[] Audio);

internal static class SrtTranscriber
{
    private const int Rate = PlayedSound.Rate; // 16000 Hz
    private const int Step = Rate / 20;        // 50 ms VAD step
    private const int MinSpeechSamples = Rate * 35 / 100;   // 0.35 s
    private const int MaxCueSamples = Rate * 10;            // 10 s max cue length
    private const int PauseSamples = Rate * 45 / 100;       // 0.45 s pause closes a cue
    private const int PreRollSamples = Rate * 15 / 100;     // 0.15 s before first speech frame

    /// <summary>Transcribes a 16 kHz mono 16-bit PCM WAV file to an SRT file, returning the number of cues written.</summary>
    public static async Task<int> TranscribeWavToSrtAsync(
        Dictation dictation,
        string wavPath,
        string srtPath,
        string language,
        bool translate,
        Action<int>? onProgress,
        CancellationToken stop)
    {
        float[] samples = await Task.Run(() => ReadWav16Mono(wavPath), stop).ConfigureAwait(false);
        stop.ThrowIfCancellationRequested();

        List<TimedCue> cues = await Task.Run(() =>
        {
            using var vad = new SpeechDetector();
            return SegmentSpeech(samples, vad.IsSpeech);
        }, stop).ConfigureAwait(false);

        onProgress?.Invoke(cues.Count == 0 ? 100 : 5);
        var sb = new StringBuilder();
        int written = 0;

        for (int i = 0; i < cues.Count; i++)
        {
            stop.ThrowIfCancellationRequested();
            TimedCue cue = cues[i];
            float[] norm = NormalizeLoudness(cue.Audio);
            string raw = await dictation.Write(norm, language, stop, translate).ConfigureAwait(false);
            string text = Captions.WithoutMadeUp(raw);
            if (text.Length > 0)
            {
                written++;
                sb.Append(written).AppendLine();
                sb.Append(FormatSrtTime(cue.StartSeconds)).Append(" --> ").Append(FormatSrtTime(cue.EndSeconds)).AppendLine();
                sb.AppendLine(WrapSubtitle(text, 44));
                sb.AppendLine();
            }
            int pct = 5 + (int)Math.Round(95.0 * (i + 1) / cues.Count);
            onProgress?.Invoke(Math.Clamp(pct, 5, 100));
        }

        string? dir = Path.GetDirectoryName(srtPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(srtPath, sb.ToString(), new UTF8Encoding(false), stop).ConfigureAwait(false);
        onProgress?.Invoke(100);
        return written;
    }

    /// <summary>Reads a 16-bit PCM WAV file (mono or stereo; stereo is averaged to mono) into normalized [-1, 1] floats.</summary>
    internal static float[] ReadWav16Mono(string path)
    {
        using var fs = File.OpenRead(path);
        using var br = new BinaryReader(fs);
        if (fs.Length < 44) throw new InvalidDataException("WAV file is too short.");
        string riff = Encoding.ASCII.GetString(br.ReadBytes(4));
        br.ReadInt32(); // file size
        string wave = Encoding.ASCII.GetString(br.ReadBytes(4));
        if (riff != "RIFF" || wave != "WAVE") throw new InvalidDataException("Not a RIFF/WAVE file.");

        short channels = 1;
        short bitsPerSample = 16;
        int sampleRate = Rate;
        byte[]? data = null;

        while (fs.Position + 8 <= fs.Length)
        {
            string id = Encoding.ASCII.GetString(br.ReadBytes(4));
            int size = br.ReadInt32();
            if (size < 0 || fs.Position + size > fs.Length) break;
            if (id == "fmt " && size >= 16)
            {
                long start = fs.Position;
                short fmtTag = br.ReadInt16();
                if (fmtTag != 1) throw new InvalidDataException($"Unsupported WAV format tag {fmtTag} (expected PCM).");
                channels = br.ReadInt16();
                sampleRate = br.ReadInt32();
                br.ReadInt32(); // byte rate
                br.ReadInt16(); // block align
                bitsPerSample = br.ReadInt16();
                fs.Position = start + size;
            }
            else if (id == "data")
            {
                data = br.ReadBytes(size);
                break;
            }
            else
            {
                fs.Position += size;
            }
            if ((size & 1) == 1 && fs.Position < fs.Length) fs.Position++;
        }

        if (data == null) throw new InvalidDataException("WAV file has no data chunk.");
        if (bitsPerSample != 16) throw new InvalidDataException($"Expected 16-bit PCM WAV, got {bitsPerSample}-bit.");
        if (channels < 1) throw new InvalidDataException("Invalid channel count.");

        int frameBytes = channels * 2;
        int frameCount = data.Length / frameBytes;
        var mono = new float[frameCount];
        for (int i = 0; i < frameCount; i++)
        {
            int sum = 0;
            int offset = i * frameBytes;
            for (int c = 0; c < channels; c++)
                sum += BitConverter.ToInt16(data, offset + c * 2);
            mono[i] = sum / (channels * 32768f);
        }

        if (sampleRate == Rate || sampleRate <= 0) return mono;
        int outLen = Math.Max(1, (int)((long)mono.Length * Rate / sampleRate));
        var resampled = new float[outLen];
        for (int i = 0; i < outLen; i++)
        {
            double pos = (double)i * sampleRate / Rate;
            int idx = Math.Min((int)pos, mono.Length - 1);
            int next = Math.Min(idx + 1, mono.Length - 1);
            double frac = pos - idx;
            resampled[i] = (float)(mono[idx] + (mono[next] - mono[idx]) * frac);
        }
        return resampled;
    }

    /// <summary>Splits 16 kHz audio into timestamped speech cues using a 50 ms frame VAD callback.</summary>
    internal static List<TimedCue> SegmentSpeech(float[] samples, Func<float[], bool> isSpeech)
    {
        var cues = new List<TimedCue>();
        bool active = false;
        int cueStart = 0;
        int lastSpeechEnd = 0;
        int quietSamples = 0;
        var stepBuf = new float[Step];

        for (int pos = 0; pos + Step <= samples.Length; pos += Step)
        {
            Array.Copy(samples, pos, stepBuf, 0, Step);
            bool speech = isSpeech(stepBuf);
            if (!active)
            {
                if (speech)
                {
                    active = true;
                    cueStart = Math.Max(0, pos - PreRollSamples);
                    lastSpeechEnd = pos + Step;
                    quietSamples = 0;
                }
                continue;
            }

            if (speech)
            {
                lastSpeechEnd = pos + Step;
                quietSamples = 0;
            }
            else
            {
                quietSamples += Step;
            }

            int span = (pos + Step) - cueStart;
            if (quietSamples >= PauseSamples)
            {
                int end = Math.Min(samples.Length, lastSpeechEnd + PreRollSamples);
                EmitCue(samples, cueStart, end, cues);
                active = false;
                quietSamples = 0;
            }
            else if (span >= MaxCueSamples)
            {
                int cut = FindQuietestCut(samples, cueStart + MaxCueSamples - 2 * Rate, cueStart + MaxCueSamples);
                EmitCue(samples, cueStart, cut, cues);
                cueStart = cut;
                lastSpeechEnd = Math.Max(lastSpeechEnd, cut);
                quietSamples = 0;
            }
        }

        if (active)
        {
            int end = Math.Min(samples.Length, lastSpeechEnd + PreRollSamples);
            EmitCue(samples, cueStart, end, cues);
        }

        return cues;
    }

    private static void EmitCue(float[] samples, int start, int end, List<TimedCue> cues)
    {
        int len = end - start;
        if (len < MinSpeechSamples) return;
        var clip = new float[len];
        Array.Copy(samples, start, clip, 0, len);
        cues.Add(new TimedCue((double)start / Rate, (double)end / Rate, clip));
    }

    private static int FindQuietestCut(float[] samples, int from, int to)
    {
        from = Math.Clamp(from, 0, samples.Length);
        to = Math.Clamp(to, from, samples.Length);
        int bestPos = to;
        double bestRms = double.MaxValue;
        for (int p = from; p + Step <= to; p += Step)
        {
            double sum = 0;
            for (int i = 0; i < Step; i++) { double v = samples[p + i]; sum += v * v; }
            double rms = Math.Sqrt(sum / Step);
            if (rms < bestRms) { bestRms = rms; bestPos = p + Step / 2; }
        }
        return bestPos;
    }

    private static float[] NormalizeLoudness(float[] sound)
    {
        double sum = 0;
        float max = 0;
        foreach (float s in sound) { sum += (double)s * s; float a = Math.Abs(s); if (a > max) max = a; }
        if (max < 1e-6f) return sound;
        float rms = (float)Math.Sqrt(sum / sound.Length);
        float gain = Math.Min(0.06f / Math.Max(rms, 1e-5f), 0.95f / max);
        if (gain <= 1.05f) return sound;
        var boosted = new float[sound.Length];
        for (int i = 0; i < sound.Length; i++) boosted[i] = Math.Clamp(sound[i] * gain, -1f, 1f);
        return boosted;
    }

    /// <summary>Formats seconds as SRT timestamp HH:MM:SS,mmm.</summary>
    internal static string FormatSrtTime(double seconds)
    {
        if (seconds < 0) seconds = 0;
        var ts = TimeSpan.FromSeconds(seconds);
        int totalHours = (int)ts.TotalHours;
        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00},{3:000}", totalHours, ts.Minutes, ts.Seconds, ts.Milliseconds);
    }

    /// <summary>Wraps subtitle text cleanly onto up to 2 balanced lines for TV readability.</summary>
    internal static string WrapSubtitle(string text, int maxLineLength = 44)
    {
        string clean = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length <= maxLineLength) return clean;
        int mid = clean.Length / 2;
        int bestSplit = -1;
        int bestDist = int.MaxValue;
        for (int i = 0; i < clean.Length; i++)
        {
            if (clean[i] != ' ') continue;
            int dist = Math.Abs(i - mid);
            if (dist < bestDist) { bestDist = dist; bestSplit = i; }
        }
        if (bestSplit <= 0) return clean;
        return clean[..bestSplit] + Environment.NewLine + clean[(bestSplit + 1)..];
    }
}
