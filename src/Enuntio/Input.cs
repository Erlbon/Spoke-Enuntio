// Keys sent to the program in front: the words as characters, and the copy key for the marked text.

using System.Runtime.InteropServices;

namespace Enuntio;

internal static class Input
{
    public const int Shift = 0x10, Ctrl = 0x11, Alt = 0x12, LeftWin = 0x5B, RightWin = 0x5C;
    private const ushort Insert = 0x2D, NoKey = 0xFF;   // 0xFF: a key no keyboard has
    private const uint QueryInformation = 0x400;
    private const uint KeyUp = 2, Unicode = 4, Extended = 1;

    /// <summary>On every key sent from here, so that the hook leaves it alone.</summary>
    public static readonly IntPtr OwnMark = 0x4F4E4E45;

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Event
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Vk;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(24)] public IntPtr Extra;
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Event[] events, int size);

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    public static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public static void PressNothing() => Send([Key(NoKey, 0), Key(NoKey, KeyUp)]);

    /// <summary>Ctrl+Insert copies as Ctrl+C does, but in a terminal with nothing marked it does not stop what is running.</summary>
    public static void PressCopy() => Send([Key(Ctrl, 0), Key(Insert, Extended), Key(Insert, Extended | KeyUp), Key(Ctrl, KeyUp)]);

    public static bool Type(string text) => Send(text.SelectMany(c => new[] { Character(c, 0), Character(c, KeyUp) }).ToArray());

    /// <summary>Whether that window takes keys from here. One that runs as administrator does not, and Windows does not say so
    /// when they are sent; but it does not let its process be looked into either.</summary>
    public static bool Reaches(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint process);
        IntPtr p = OpenProcess(QueryInformation, false, process);
        if (p != 0) CloseHandle(p);
        return p != 0;
    }

    /// <summary>Waits until no Win, Ctrl, Shift or Alt is held: with one of them down, what is sent would be a shortcut.</summary>
    public static async Task WaitForLetGo()
    {
        while (new[] { Shift, Ctrl, Alt, LeftWin, RightWin }.Any(IsDown)) await Task.Delay(20);
    }

    private static bool Send(Event[] events) => SendInput((uint)events.Length, events, Marshal.SizeOf<Event>()) == events.Length;

    private static Event Key(int vk, uint flags) => new() { Type = 1, Vk = (ushort)vk, Flags = flags, Extra = OwnMark };

    private static Event Character(char c, uint flags) => new() { Type = 1, Scan = c, Flags = Unicode | flags, Extra = OwnMark };
}
