// The microphone and the loudspeaker, through Windows' own wave functions: Windows turns the sound into the rate that is
// asked for, and uses the devices chosen in its sound settings.

using System.Runtime.InteropServices;

namespace Enuntio;

/// <summary>Windows would not open the microphone or the loudspeaker.</summary>
internal sealed class SoundException(string what, int code) : Exception($"{what}: error {code}")
{
    /// <summary>There is no such device in this PC.</summary>
    public bool NoDevice => code == 2;   // MMSYSERR_BADDEVICEID
}

internal static class Wave
{
    internal const uint Mapper = uint.MaxValue, CallbackEvent = 0x50000;
    internal const uint Done = 1;   // WHDR_DONE

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct Format
    {
        public short Tag, Channels;
        public int Rate, BytesASecond;
        public short BlockAlign, Bits, Extra;

        public static Format Mono16(int rate) => new() { Tag = 1, Channels = 1, Rate = rate, BytesASecond = rate * 2, BlockAlign = 2, Bits = 16 };
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Header
    {
        public IntPtr Data;
        public int Length, Recorded;
        public IntPtr User;
        public uint Flags;
        public int Loops;
        public IntPtr Next, Reserved;
    }

    [DllImport("winmm.dll")] internal static extern int waveInOpen(out IntPtr handle, uint device, ref Format format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] internal static extern int waveInPrepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] internal static extern int waveInUnprepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] internal static extern int waveInAddBuffer(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] internal static extern int waveInStart(IntPtr handle);
    [DllImport("winmm.dll")] internal static extern int waveInReset(IntPtr handle);
    [DllImport("winmm.dll")] internal static extern int waveInClose(IntPtr handle);
    [DllImport("winmm.dll")] internal static extern int waveOutOpen(out IntPtr handle, uint device, ref Format format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] internal static extern int waveOutPrepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] internal static extern int waveOutUnprepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] internal static extern int waveOutWrite(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] internal static extern int waveOutReset(IntPtr handle);
    [DllImport("winmm.dll")] internal static extern int waveOutClose(IntPtr handle);

    internal static readonly int HeaderSize = Marshal.SizeOf<Header>();

    /// <summary>A header with its sound behind it, in one piece of memory that stays where it is.</summary>
    internal static IntPtr NewBuffer(int bytes)
    {
        IntPtr p = Marshal.AllocHGlobal(HeaderSize + bytes);
        Marshal.StructureToPtr(new Header { Data = p + HeaderSize, Length = bytes }, p, false);
        return p;
    }

    internal static Header Read(IntPtr header) => Marshal.PtrToStructure<Header>(header);
}

/// <summary>Records from the microphone until <see cref="Stop"/>.</summary>
internal sealed class Microphone
{
    public const int Rate = 16000;   // what the speech model hears
    private const int Buffers = 4, BufferBytes = Rate / 10 * 2;

    private readonly IntPtr _in;
    private readonly AutoResetEvent _filled = new(false);
    private readonly List<short> _heard = [];
    private readonly Thread _reader;
    private volatile bool _stopping;

    public Microphone()
    {
        var format = Wave.Format.Mono16(Rate);
        int error = Wave.waveInOpen(out _in, Wave.Mapper, ref format, _filled.SafeWaitHandle.DangerousGetHandle(), 0, Wave.CallbackEvent);
        if (error != 0) throw new SoundException("the microphone", error);
        var buffers = new Queue<IntPtr>();
        for (int i = 0; i < Buffers; i++)
        {
            IntPtr b = Wave.NewBuffer(BufferBytes);
            Wave.waveInPrepareHeader(_in, b, Wave.HeaderSize);
            Wave.waveInAddBuffer(_in, b, Wave.HeaderSize);
            buffers.Enqueue(b);
        }
        Wave.waveInStart(_in);
        _reader = new Thread(() => Read(buffers)) { IsBackground = true, Name = "Microphone" };
        _reader.Start();
    }

    private void Read(Queue<IntPtr> buffers)
    {
        while (buffers.Count > 0)
        {
            _filled.WaitOne(500);
            if (_stopping) Wave.waveInReset(_in);   // again, for a buffer that was added just after Stop's own reset
            while (buffers.Count > 0 && Wave.Read(buffers.Peek()) is var h && (h.Flags & Wave.Done) != 0)
            {
                IntPtr b = buffers.Dequeue();
                var part = new short[h.Recorded / 2];
                Marshal.Copy(h.Data, part, 0, part.Length);
                _heard.AddRange(part);
                if (!_stopping && Wave.waveInAddBuffer(_in, b, Wave.HeaderSize) == 0) buffers.Enqueue(b);
                else
                {
                    Wave.waveInUnprepareHeader(_in, b, Wave.HeaderSize);
                    Marshal.FreeHGlobal(b);
                }
            }
        }
    }

    /// <summary>Ends the recording and gives all of it, from -1 to 1.</summary>
    public float[] Stop()
    {
        _stopping = true;
        Wave.waveInReset(_in);   // hands every buffer back, the half-full one too
        _filled.Set();
        _reader.Join();
        Wave.waveInClose(_in);
        _filled.Dispose();
        return _heard.Select(s => s / 32768f).ToArray();
    }
}

/// <summary>Plays pieces of sound one after the other, without a gap.</summary>
internal sealed class Loudspeaker : IDisposable
{
    private readonly IntPtr _out;
    private readonly AutoResetEvent _played = new(false);
    private readonly Queue<IntPtr> _waiting = new();

    public Loudspeaker(int rate)
    {
        var format = Wave.Format.Mono16(rate);
        int error = Wave.waveOutOpen(out _out, Wave.Mapper, ref format, _played.SafeWaitHandle.DangerousGetHandle(), 0, Wave.CallbackEvent);
        if (error != 0) throw new SoundException("the loudspeaker", error);
    }

    /// <summary>Puts a piece in the queue, and waits while more than one is there already, so the reading stays just ahead.</summary>
    public void Play(float[] sound, CancellationToken stop)
    {
        IntPtr b = Wave.NewBuffer(sound.Length * 2);
        Marshal.Copy(sound.Select(s => (short)(Math.Clamp(s, -1f, 1f) * 32767)).ToArray(), 0, b + Wave.HeaderSize, sound.Length);
        Wave.waveOutPrepareHeader(_out, b, Wave.HeaderSize);
        Wave.waveOutWrite(_out, b, Wave.HeaderSize);
        _waiting.Enqueue(b);
        WaitUntilLeft(1, stop);
    }

    public void PlayOut(CancellationToken stop) => WaitUntilLeft(0, stop);

    /// <summary>Silent at once.</summary>
    public void Silence() => Wave.waveOutReset(_out);

    private void WaitUntilLeft(int count, CancellationToken stop)
    {
        while (true)
        {
            while (_waiting.TryPeek(out IntPtr b) && (Wave.Read(b).Flags & Wave.Done) != 0) Free(_waiting.Dequeue());
            if (_waiting.Count <= count) return;
            WaitHandle.WaitAny([_played, stop.WaitHandle], 500);
            stop.ThrowIfCancellationRequested();
        }
    }

    private void Free(IntPtr b)
    {
        Wave.waveOutUnprepareHeader(_out, b, Wave.HeaderSize);
        Marshal.FreeHGlobal(b);
    }

    public void Dispose()
    {
        Silence();
        while (_waiting.Count > 0) Free(_waiting.Dequeue());
        Wave.waveOutClose(_out);
        _played.Dispose();
    }
}
