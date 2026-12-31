// The running enuntio.exe: it reads Roda's requests from its input, one line of JSON each, and writes what happens to its
// output. It ends when its input does, so it never outlives the Roda that started it. docs/DEVELOPING.md names every message.

using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Enuntio;

/// <summary>A message from Roda; which fields are there depends on <see cref="Op"/>.</summary>
internal sealed record Request(string Op, string? Language, string? Voice, string? Speech,
    Dictionary<string, string>? Voices, Dictionary<string, string>? Texts, string? Captions, string? Place,
    int? Pid = null, bool? Embed = null, bool? Translate = null, string? Audio = null, string? Output = null);

internal sealed class Server
{
    /// <summary>The voice that reads Norwegian; the others read English.</summary>
    private const string NorwegianVoice = "norwegian";
    private static readonly TimeSpan LongestSpeech = TimeSpan.FromMinutes(5), LetGoAfter = TimeSpan.FromMinutes(5);

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly StreamWriter _out = new(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
    private readonly StreamWriter _log = new(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
    private readonly Box _box = new();
    private readonly DispatcherTimer _tooLong = new() { Interval = LongestSpeech };
    private readonly DispatcherTimer _letGo = new() { Interval = LetGoAfter };
    private Keys? _keys;

    private string _language = "en", _voice = "";
    private string? _speechFolder;
    private Dictionary<string, string> _voices = [];

    private Dictation? _dictation;
    private Reading? _reading;
    private Microphone? _microphone;
    private IntPtr _speakingTo;
    private Task _writes = Task.CompletedTask;
    private int _writing;
    private CancellationTokenSource? _reads;

    private readonly CaptionBox _captionBox = new();
    private string? _captionLanguage;   // the one used last
    private int? _captionPid;
    private bool _captionEmbed;
    private Captions? _captions;
    private PlayedSound? _played;
    private long _playedSince;
    private CancellationTokenSource? _transcribeCts;

    public Server()
    {
        _captionBox.TurnedOff += StopCaptions;
        _captionBox.Dragged += place => Tell(new { Event = "place", Place = place });
        _tooLong.Tick += (_, _) => StopSpeaking();
        _letGo.Tick += (_, _) => LetGo();
        // the key is let go on the lock screen, which tells nobody
        SystemEvents.SessionSwitch += (_, e) => { if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect) _ui.BeginInvoke(StopSpeaking); };
    }

    public void Start(bool keys)
    {
        if (keys) _keys = Keys.Start(Pressed, _ui, Log);
        Tell(new { Event = "ready", Keys = _keys != null, CanCaption = true, CanTranscribe = true, Texts = Texts.All });
        Task.Run(Listen);
    }

    private async Task Listen()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        try
        {
            while (await input.ReadLineAsync() is { } line)
            {
                try
                {
                    if (JsonSerializer.Deserialize<Request>(line, JsonSerializerOptions.Web) is { } r) _ = _ui.BeginInvoke(() => Do(r));
                }
                catch (JsonException e) { Log($"a request was not understood: {e.Message}"); }
            }
        }
        catch (IOException e) { Log($"the input broke: {e.Message}"); }
        _keys?.Dispose();
        Environment.Exit(0);   // at once: Roda may be waiting to replace this file
    }

    private void Do(Request r)
    {
        switch (r.Op)
        {
            case "settings":
                _language = r.Language ?? _language;
                _voice = r.Voice ?? _voice;
                if (r.Speech != _speechFolder)
                {
                    StopCaptions();
                    if (_microphone == null && _writing == 0) DropDictation();
                }
                _speechFolder = r.Speech;
                _voices = r.Voices ?? [];
                _captionLanguage = r.Captions ?? _captionLanguage;
                if (_captions == null) _captionBox.PlaceBefore = r.Place;
                break;
            case "speak": StartSpeaking(); break;
            case "write": StopSpeaking(); break;
            case "read": Read(); break;
            case "quiet": _reads?.Cancel(); break;
            case "captions" when r.Language != null: StartCaptions(r.Language, r.Pid, r.Embed ?? false, r.Translate ?? false); break;
            case "captions": StopCaptions(); break;
            case "transcribe" when !string.IsNullOrWhiteSpace(r.Audio) && !string.IsNullOrWhiteSpace(r.Output):
                StartTranscribe(r.Audio, r.Output, r.Language ?? "auto", r.Translate ?? false);
                break;
            case "transcribe": _transcribeCts?.Cancel(); break;
            case "letGo": StopCaptions(); _transcribeCts?.Cancel(); LetGo(); break;
            case "texts": Texts.Shown = r.Texts ?? []; break;
            default: Log($"\"{r.Op}\" is not known to this Enuntio"); break;
        }
    }

    private void Pressed(Key key)
    {
        if (key == Key.SpeakDown) StartSpeaking();
        else if (key == Key.SpeakUp) StopSpeaking();
        else if (key == Key.Captions && _captions != null) StopCaptions();
        else if (key == Key.Captions) StartCaptions(_captionLanguage ?? _language);
        else if (_reads != null) _reads.Cancel();
        else Read();
    }

    // Speaking

    private void StartSpeaking()
    {
        if (_microphone != null) return;
        if (!Dictation.IsIn(_speechFolder)) { Tell(new { Event = "missing", Part = "speech" }); return; }
        _reads?.Cancel();   // or it would write down what it reads aloud
        _speakingTo = GetForegroundWindow();
        try { _microphone = new Microphone(); }
        catch (SoundException e)
        {
            Log(e.Message);
            _box.Note(Texts.Of(e.NoDevice ? Texts.NoMicrophone : Texts.MicrophoneFailed), _speakingTo);
            return;
        }
        _tooLong.Start();
        _letGo.Stop();
        _box.Listening(Texts.Of(_language == "no" ? Texts.ListeningNorwegian : Texts.ListeningEnglish), _speakingTo);
        _dictation ??= new Dictation(_speechFolder!);
        TellState();
    }

    private void StopSpeaking()
    {
        if (_microphone == null) return;
        _tooLong.Stop();
        float[] sound = _microphone.Stop();
        _microphone = null;
        IntPtr to = _speakingTo;
        if (sound.Length < Microphone.Rate / 3 || !Dictation.HasSpeech(sound))
        {
            _box.Note(Texts.Of(sound.Length < Microphone.Rate / 3 ? Texts.HoldIt : Texts.NothingHeard), to);
            Settle(keepBox: true);
            return;
        }
        // the next speech may start while this one is written, so they wait in line
        _writing++;
        _box.Working(Texts.Of(Texts.Writing), to);
        TellState();
        _writes = WriteAfter(_writes, _dictation!, sound, _language, to);
    }

    private async Task WriteAfter(Task before, Dictation dictation, float[] sound, string language, IntPtr to)
    {
        await before;
        string? note = null, words = null;
        try
        {
            words = await Task.Run(() => dictation.Write(sound, language));
            if (words.Length > 0) note = await Hand(words, to);
            else note = Texts.NothingHeard;
        }
        catch (Exception e)
        {
            Log($"writing: {e}");
            note = Texts.CouldNotWrite;
        }
        _writing--;
        if (words == null && _writing == 0 && _microphone == null && _captions == null) DropDictation();   // the next try loads it anew
        if (note != null && _microphone == null) _box.Note(Texts.Of(note), to);
        Settle(keepBox: note != null);
    }

    /// <summary>Types the words where the person was when they began to speak. Null when that went well, else what to say.</summary>
    private static async Task<string?> Hand(string words, IntPtr to)
    {
        await Input.WaitForLetGo();
        if (GetForegroundWindow() == to && Input.Reaches(to) && Input.Type(words + " ")) return null;
        Clipboard.SetDataObject(words, true);
        return Texts.OnTheClipboard;
    }

    // Reading aloud

    private async void Read()
    {
        if (_reads != null || _microphone != null) return;
        using var stop = _reads = new CancellationTokenSource();
        IntPtr front = GetForegroundWindow();
        _letGo.Stop();
        TellState();
        string? note = null;
        try
        {
            string text = await MarkedText.Get(stop.Token);
            stop.Token.ThrowIfCancellationRequested();
            if (text.Trim().Length == 0) note = Texts.NothingMarked;
            else
            {
                string voice = Language.Of(text, _language) == "no" ? NorwegianVoice : _voice;
                string? folder = _voices.GetValueOrDefault(voice);
                if (!Reading.IsIn(folder)) Tell(new { Event = "missing", Part = voice });
                else
                {
                    if (_reading?.Folder != folder)
                    {
                        _box.Working(Texts.Of(Texts.GettingTheVoice), front);
                        _reading?.Dispose();
                        _reading = null;
                        _reading = await Task.Run(() => new Reading(folder!));
                    }
                    Reading r = _reading!;
                    await Task.Run(() => ReadAloud(r, text, stop.Token));
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (SoundException e) { Log(e.Message); note = Texts.NoLoudspeaker; }
        catch (Exception e) { Log($"reading: {e}"); note = Texts.CouldNotRead; }
        _reads = null;
        if (note != null && _microphone == null) _box.Note(Texts.Of(note), front);
        Settle(keepBox: note != null);
    }

    private void ReadAloud(Reading voice, string text, CancellationToken stop)
    {
        using var loudspeaker = new Loudspeaker(voice.Rate);
        using var silence = stop.Register(loudspeaker.Silence);   // before the microphone opens, or it would hear the end
        bool first = true;
        foreach (string sentence in Reading.Sentences(text))
        {
            stop.ThrowIfCancellationRequested();
            float[] sound = voice.Say(sentence);
            stop.ThrowIfCancellationRequested();
            if (first) _ui.BeginInvoke(() => { if (_microphone == null && _writing == 0) _box.Away(); });
            first = false;
            if (sound.Length > 0) loudspeaker.Play([.. sound, .. new float[voice.Rate / 4]], stop);
        }
        loudspeaker.PlayOut(stop);
    }

    // Captions

    private void StartCaptions(string language, int? pid = null, bool embed = false, bool translate = false)
    {
        if (!Dictation.IsIn(_speechFolder)) { Tell(new { Event = "missing", Part = "speech" }); return; }
        StopCaptions();
        _letGo.Stop();
        Dictation dictation = _dictation ??= new Dictation(_speechFolder!);
        _captionPid = pid;
        _captionEmbed = embed;
        Captions? mine = null;
        mine = _captions = new Captions(dictation, language, text => _ui.BeginInvoke(() =>
        {
            if (_captions != mine) return;
            if (_captionEmbed) Tell(new { Event = "caption", Text = text });
            else _captionBox.Say(text);
        }), translate);
        if (!OpenPlayed(Texts.CannotHear, pid)) { StopCaptions(); return; }
        _captionLanguage = language;
        if (!embed) _captionBox.Starting(Texts.Of(language == "no" ? Texts.CaptionsNorwegian : Texts.CaptionsEnglish));
        TellState();
        Follow(mine, dictation);
    }

    private async void Follow(Captions captions, Dictation dictation)
    {
        try
        {
            await dictation.Loaded;
            if (_captions == captions && !_captionEmbed) _captionBox.Ready();
            await captions.Work;
        }
        catch (Exception e)
        {
            Log($"captions: {e}");
            if (_captions != captions) return;
            bool wasEmbed = _captionEmbed;
            StopCaptions();
            if (_microphone == null && _writing == 0 && _transcribeCts == null) DropDictation();   // the next try loads it anew
            if (!wasEmbed) _box.Note(Texts.Of(Texts.CaptionsStopped), GetForegroundWindow());
        }
    }

    private void StopCaptions()
    {
        if (_captions == null) return;
        bool wasEmbed = _captionEmbed;
        _played?.Dispose();
        _played = null;
        _captions.Dispose();
        _captions = null;
        _captionPid = null;
        _captionEmbed = false;
        _captionBox.Away();
        if (wasEmbed) Tell(new { Event = "caption", Text = "" });
        Settle(keepBox: true);
    }

    // Offline SRT file transcription

    private async void StartTranscribe(string wavPath, string srtPath, string language, bool translate)
    {
        if (!Dictation.IsIn(_speechFolder))
        {
            Tell(new { Event = "missing", Part = "speech" });
            Tell(new { Event = "transcribeDone", Output = srtPath, Cues = 0, Error = "Speech model is not installed." });
            return;
        }
        _transcribeCts?.Cancel();
        using var cts = _transcribeCts = new CancellationTokenSource();
        _letGo.Stop();
        Dictation dictation = _dictation ??= new Dictation(_speechFolder!);
        int lastPct = -1;
        try
        {
            int cues = await SrtTranscriber.TranscribeWavToSrtAsync(dictation, wavPath, srtPath, language, translate, pct =>
            {
                if (pct == lastPct) return;
                lastPct = pct;
                Tell(new { Event = "transcribeProgress", Percent = pct, Output = srtPath });
            }, cts.Token);
            Tell(new { Event = "transcribeDone", Output = srtPath, Cues = cues, Error = (string?)null });
        }
        catch (OperationCanceledException)
        {
            Tell(new { Event = "transcribeDone", Output = srtPath, Cues = 0, Error = "Cancelled." });
        }
        catch (Exception e)
        {
            Log($"transcribe: {e}");
            Tell(new { Event = "transcribeDone", Output = srtPath, Cues = 0, Error = e.Message });
        }
        finally
        {
            if (_transcribeCts == cts) _transcribeCts = null;
            Settle(keepBox: true);
        }
    }

    /// <summary>Opens what the PC plays (or a single target process tree), or says why not.</summary>
    private bool OpenPlayed(string otherwise, int? pid)
    {
        try
        {
            PlayedSound? mine = null;
            mine = _played = new PlayedSound(sound => _captions?.Hear(sound), e => _ui.BeginInvoke(() => { if (_played == mine) Reopen(e); }), pid);
            _playedSince = Environment.TickCount64;
            return true;
        }
        catch (Exception e)
        {
            Log($"what the PC plays: {e.Message}");
            if (!_captionEmbed) _box.Note(Texts.Of(otherwise), GetForegroundWindow());
            return false;
        }
    }

    /// <summary>Windows takes the sound away when its loudspeaker changes; it can be opened again at once.</summary>
    private void Reopen(Exception why)
    {
        Log($"what the PC plays: {why.Message}");
        bool atOnce = Environment.TickCount64 - _playedSince < 2000;
        int? pid = _captionPid;
        _played?.Dispose();
        _played = null;
        if (atOnce && !_captionEmbed) _box.Note(Texts.Of(Texts.CaptionsStopped), GetForegroundWindow());
        if (atOnce || !OpenPlayed(Texts.CaptionsStopped, pid)) StopCaptions();
    }

    // All of them

    /// <summary>After something ended: the box goes unless it says something, and the models go when nobody has used them for a while.</summary>
    private void Settle(bool keepBox)
    {
        bool busy = _microphone != null || _writing > 0 || _reads != null || _transcribeCts != null;
        if (!busy && !keepBox) _box.Away();
        _letGo.Stop();
        if (!busy && _captions == null) _letGo.Start();
        TellState();
    }

    private void LetGo()
    {
        if (_microphone != null || _writing > 0 || _reads != null || _captions != null || _transcribeCts != null) return;
        _letGo.Stop();
        DropDictation();
        _reading?.Dispose();
        _reading = null;
    }

    private void DropDictation()
    {
        _dictation?.Dispose();
        _dictation = null;
    }

    private void TellState() => Tell(new { Event = "state", Speaking = _microphone != null, Writing = _writing > 0, Reading = _reads != null, Captions = _captions?.Language });

    private void Tell(object message) => WriteLine(_out, JsonSerializer.Serialize(message, JsonSerializerOptions.Web));

    private void Log(string line) => WriteLine(_log, line.ReplaceLineEndings(" | "));

    private static void WriteLine(StreamWriter to, string line)
    {
        try { lock (to) to.WriteLine(line); }
        catch (IOException) { }   // Roda is gone; the end of the input ends this program
    }
}
