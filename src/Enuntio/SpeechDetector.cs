// Whether anyone speaks in what the PC plays, with the small Silero model. Whisper makes words up when it hears music, so only
// speech reaches it.

using SherpaOnnx;

namespace Enuntio;

internal sealed class SpeechDetector : IDisposable
{
    private readonly VoiceActivityDetector _model;
    private double _loudest;

    public SpeechDetector()
    {
        var c = new VadModelConfig { SampleRate = PlayedSound.Rate };
        // the engine takes the path in Windows' own code page, and the folder may have other letters in it
        Environment.CurrentDirectory = AppContext.BaseDirectory;
        c.SileroVad.Model = "silero_vad.onnx";
        c.SileroVad.MinSpeechDuration = 0.1f;
        c.SileroVad.MinSilenceDuration = 0.1f;
        c.SileroVad.Threshold = 0.85f;   // its own 0.5 takes a good deal of music for speech, and this loses no words
        c.SileroVad.MaxSpeechDuration = 20;
        _model = new VoiceActivityDetector(c, 30);
    }

    /// <summary>Asked about each piece of the sound, in order.</summary>
    public bool IsSpeech(float[] sound)
    {
        // a program may play as quietly as it likes, and the model wants it at the loudness of ordinary speech
        _loudest = Math.Max(Math.Sqrt(sound.Average(s => (double)s * s)), _loudest * 0.9965);   // at 20 pieces a second, half after ten seconds
        if (_loudest < 0.0002) return false;
        float by = (float)Math.Max(1, 0.15 / _loudest);
        _model.AcceptWaveform([.. sound.Select(s => Math.Clamp(s * by, -1, 1))]);
        bool speech = _model.IsSpeechDetected();
        // it keeps the speech it finds, which nobody asks for here
        _model.Clear();
        return speech;
    }

    public void Dispose() => _model.Dispose();
}
