// Holding Win+H speaks, Win+Shift+H reads the marked text. Windows has Win+H for its own voice typing and gives it to nobody
// else, so a low-level keyboard hook takes the key before Windows sees it. When Enuntio ends, Windows has it back.
//
// The hook has a thread of its own, so a busy program never delays typing. It looks only at H, holds back only the presses it
// acts on (and their release), and passes on everything else.

using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Enuntio;

internal enum Key { SpeakDown, SpeakUp, Read }

internal sealed class Keys : IDisposable
{
    private const int KeyboardHook = 13, H = 0x48;
    private const int LongestRepeat = 2500;   // milliseconds; Windows' slowest first repeat comes after one second, Filter Keys' after two
    private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105, WM_QUIT = 0x0012;

    [StructLayout(LayoutKind.Sequential)] private struct KeyInfo { public int Vk, Scan, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct Message { public IntPtr Window; public uint Id; public IntPtr W, L; public uint Time; public int X, Y; }
    private delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern int GetMessage(out Message m, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, int message, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string? name);

    private readonly Action<Key> _pressed;
    private readonly Dispatcher _ui;
    private readonly HookProc _proc;   // kept, or it is collected while Windows still calls it
    private readonly Thread _thread;
    private IntPtr _hook;
    private uint _threadId;
    private Key? _down;
    private int _downAt;

    private Keys(Action<Key> pressed, Dispatcher ui, ManualResetEventSlim ready, Action<int> failed)
    {
        _pressed = pressed;
        _ui = ui;
        _proc = Hook;
        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            _hook = SetWindowsHookEx(KeyboardHook, _proc, GetModuleHandle(null), 0);
            if (_hook == 0) failed(Marshal.GetLastWin32Error());
            ready.Set();
            if (_hook == 0) return;
            while (GetMessage(out _, 0, 0, 0) > 0) { }
            UnhookWindowsHookEx(_hook);
        }) { IsBackground = true, Name = "Keys" };
        _thread.Start();
    }

    /// <summary>Null, with the reason in the log, when Windows does not take the hook; the buttons in Roda still work then.</summary>
    public static Keys? Start(Action<Key> pressed, Dispatcher ui, Action<string> log)
    {
        using var ready = new ManualResetEventSlim();
        int error = 0;
        var keys = new Keys(pressed, ui, ready, e => error = e);
        ready.Wait();
        if (error == 0) return keys;
        log($"the keys could not be taken (error {error})");
        return null;
    }

    private IntPtr Hook(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && Marshal.PtrToStructure<KeyInfo>(l) is { Vk: H } k && k.Extra != Input.OwnMark)
        {
            if (w is WM_KEYUP or WM_SYSKEYUP)
            {
                if (_down is { } was)
                {
                    _down = null;
                    if (was == Key.SpeakDown) Tell(Key.SpeakUp);
                    return 1;
                }
            }
            else if (w is WM_KEYDOWN or WM_SYSKEYDOWN)
            {
                bool repeat = k.Time - _downAt < LongestRepeat;
                _downAt = k.Time;
                if (_down is { } held)
                {
                    if (repeat) return 1;
                    // it was let go where no hook hears it: the lock screen, or a question from Windows
                    _down = null;
                    if (held == Key.SpeakDown) Tell(Key.SpeakUp);
                }
                if ((Input.IsDown(Input.LeftWin) || Input.IsDown(Input.RightWin)) && !Input.IsDown(Input.Ctrl) && !Input.IsDown(Input.Alt))
                {
                    _down = Input.IsDown(Input.Shift) ? Key.Read : Key.SpeakDown;
                    Input.PressNothing();   // or letting go of Win opens Start: Windows saw no other key
                    Tell(_down.Value);
                    return 1;
                }
            }
        }
        return CallNextHookEx(_hook, code, w, l);
    }

    private void Tell(Key key) => _ui.BeginInvoke(() => _pressed(key));

    public void Dispose()
    {
        PostThreadMessage(_threadId, WM_QUIT, 0, 0);
        _thread.Join(1000);
    }
}
