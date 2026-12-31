// What the small box and the captions share: a dark window over all others that never takes the cursor, and its place on a screen.

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using Roda.Common;

namespace Enuntio;

internal abstract class OnTop : Window
{
    protected static readonly Brush Dark = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)), Edge = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50));

    protected OnTop(bool clickThrough)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        FontFamily = RodaFonts.Text;
        Typography.SetNumeralAlignment(this, FontNumeralAlignment.Tabular);   // a running clock keeps its width
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        SourceInitialized += (_, _) => SetWindowLongPtr(Handle, ExStyle, GetWindowLongPtr(Handle, ExStyle) | NoActivate | ToolWindow | (clickThrough ? ClickThrough : 0));
    }

    private IntPtr Handle => new WindowInteropHelper(this).Handle;

    protected static IntPtr MainScreen => MonitorFromPoint(0, 1);

    /// <summary>The screen this window is on, or 0 when the window is gone.</summary>
    protected static IntPtr ScreenOf(IntPtr window) => MonitorFromWindow(window, 1);

    /// <summary>Low in the middle of a screen, in screen pixels, so it lands right whatever the screen's scale.</summary>
    protected void PlaceLow(IntPtr screen, double above)
    {
        if (Handle == 0) return;
        Rect work = WorkArea(screen);
        GetDpiForMonitor(screen, 0, out uint dpi, out _);
        double scale = dpi / 96.0;
        int width = (int)Math.Ceiling(ActualWidth * scale), height = (int)Math.Ceiling(ActualHeight * scale);
        Move((work.Left + work.Right - width) / 2, work.Bottom - height - (int)(above * scale));
    }

    protected (int Left, int Top) Place
    {
        get
        {
            GetWindowRect(Handle, out Rect r);
            return (r.Left, r.Top);
        }
    }

    /// <summary>Whether the middle of the window would be on a screen there.</summary>
    protected bool IsOnAScreen((int Left, int Top) place)
    {
        GetWindowRect(Handle, out Rect now);
        int x = place.Left + (now.Right - now.Left) / 2, y = place.Top + (now.Bottom - now.Top) / 2;
        return MonitorFromPoint((long)y << 32 | (uint)x, 0) != 0;
    }

    protected void Move(int left, int top) => SetWindowPos(Handle, 0, left, top, 0, 0, NoSize | NoZOrder | NoActivatePos);

    private static Rect WorkArea(IntPtr screen)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(screen, ref info);
        return info.Work;
    }

    private const int ExStyle = -20;
    private const long ClickThrough = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
    private const uint NoSize = 1, NoZOrder = 4, NoActivatePos = 0x10;

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern long GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern long SetWindowLongPtr(IntPtr window, int index, long value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect place);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint otherwise);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(long point, uint otherwise);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint x, out uint y);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
