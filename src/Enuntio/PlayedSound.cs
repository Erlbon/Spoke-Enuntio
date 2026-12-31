// What the PC plays, from every program except Enuntio itself, or the captions would write down what Enuntio reads aloud.
// Windows calls this process loopback; it has it from Windows 10 version 2004. No microphone is opened.

using System.Runtime.InteropServices;

namespace Enuntio;

internal sealed class PlayedSound : IDisposable
{
    public const int Rate = Microphone.Rate;

    private const int Shared = 0;
    private const uint Loopback = 0x00020000, ByEvent = 0x00040000, Convert = 0x80000000;
    private const int TimedOut = unchecked((int)0x800705B4);
    private const uint Silent = 2;   // AUDCLNT_BUFFERFLAGS_SILENT

    private readonly AutoResetEvent _filled = new(false);
    private readonly Action<float[]> _heard;
    private readonly Action<Exception> _broke;
    private readonly int? _targetPid;
    private readonly Thread _listener;
    private volatile bool _stopping;

    /// <summary>Opens it and listens from then on, or fails. When <paramref name="targetPid"/> is set, captures only that process tree.</summary>
    /// <param name="heard">Called on a thread of its own, about ten times a second, also while nothing plays.</param>
    /// <param name="broke">Called once, on that thread, when Windows takes the sound away.</param>
    public PlayedSound(Action<float[]> heard, Action<Exception> broke, int? targetPid = null)
    {
        _heard = heard;
        _broke = broke;
        _targetPid = targetPid;
        var opened = new TaskCompletionSource();
        // all of it on this one thread: Windows' objects for sound work only where they were made
        _listener = new Thread(() => Listen(opened)) { IsBackground = true, Name = "What the PC plays" };
        _listener.Start();
        opened.Task.GetAwaiter().GetResult();
    }

    private void Listen(TaskCompletionSource opened)
    {
        IAudioClient? client = null;
        IAudioCaptureClient? capture = null;
        try
        {
            client = Activate(_targetPid);
            var format = Wave.Format.Mono16(Rate);
            Check(client.Initialize(Shared, Loopback | ByEvent | Convert, 2_000_000, 0, ref format, 0));
            Check(client.SetEventHandle(_filled.SafeWaitHandle.DangerousGetHandle()));
            Guid kind = typeof(IAudioCaptureClient).GUID;
            Check(client.GetService(ref kind, out object service));
            capture = (IAudioCaptureClient)service;
            Check(client.Start());
            opened.SetResult();
            Read(capture);
            client.Stop();
        }
        catch (Exception e)
        {
            if (!opened.TrySetException(e) && !_stopping) _broke(e);
        }
        finally
        {
            if (capture != null) Marshal.ReleaseComObject(capture);
            if (client != null) Marshal.ReleaseComObject(client);
        }
    }

    private void Read(IAudioCaptureClient capture)
    {
        const int part = Rate / 10;
        var waiting = new List<float>();
        while (!_stopping)
        {
            // some programs leave Windows with nothing to give when they stop playing; that is silence too
            if (!_filled.WaitOne(200)) waiting.AddRange(new float[Rate / 5]);
            Check(capture.GetNextPacketSize(out uint next));
            while (next > 0)
            {
                Check(capture.GetBuffer(out IntPtr data, out uint frames, out uint flags, out _, out _));
                var sound = new short[frames];
                if ((flags & Silent) == 0) Marshal.Copy(data, sound, 0, sound.Length);
                Check(capture.ReleaseBuffer(frames));
                waiting.AddRange(sound.Select(s => s / 32768f));
                Check(capture.GetNextPacketSize(out next));
            }
            if (waiting.Count < part) continue;
            _heard([.. waiting]);
            waiting.Clear();
        }
    }

    public void Dispose()
    {
        _stopping = true;
        _filled.Set();
        _listener.Join();
        _filled.Dispose();
    }

    private static void Check(int result)
    {
        if (result < 0) throw new SoundException("what the PC plays", result);
    }

    private static IAudioClient Activate(int? targetPid)
    {
        IntPtr parameters = Marshal.AllocHGlobal(12), variant = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.WriteInt32(parameters, 0, 1);                       // process loopback
            Marshal.WriteInt32(parameters, 4, targetPid ?? Environment.ProcessId);
            Marshal.WriteInt32(parameters, 8, targetPid.HasValue ? 0 : 1); // 0: only that process tree; 1: everything except Enuntio
            Marshal.WriteInt64(variant, 0, 65);                         // VT_BLOB
            Marshal.WriteInt64(variant, 8, 12);
            Marshal.WriteIntPtr(variant, 16, parameters);
            var done = new Activation();
            Guid client = typeof(IAudioClient).GUID;
            Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref client, variant, done, out IActivateAudioInterfaceAsyncOperation operation));
            if (!done.Done.WaitOne(5000)) throw new SoundException("what the PC plays", TimedOut);
            Check(operation.GetActivateResult(out int result, out object made));
            Check(result);
            return (IAudioClient)made;
        }
        finally
        {
            Marshal.FreeHGlobal(variant);
            Marshal.FreeHGlobal(parameters);
        }
    }

    private sealed class Activation : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEvent Done = new(false);
        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation) => Done.Set();
    }

    [DllImport("mmdevapi.dll", CharSet = CharSet.Unicode)]
    private static extern int ActivateAudioInterfaceAsync(string device, ref Guid kind, IntPtr parameters, IActivateAudioInterfaceCompletionHandler done, out IActivateAudioInterfaceAsyncOperation operation);

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceCompletionHandler
    {
        void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation);
    }

    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject;

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceAsyncOperation
    {
        [PreserveSig] int GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object made);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int share, uint flags, long length, long period, ref Wave.Format format, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int share, ref Wave.Format format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long usual, out long shortest);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid kind, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong position, out ulong time);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
}
