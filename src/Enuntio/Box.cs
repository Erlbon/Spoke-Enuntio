// The small box low in the middle of the screen: that Enuntio listens, in which language and for how long; the wheel and the time
// while it works; and a short note when something is wrong. It never takes the cursor from the program in front, and clicks go
// through it.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace Enuntio;

internal sealed class Box : Window
{
    private static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xE8, 0xA3, 0x3D));

    private readonly FrameworkElement _wheel = new Wheel { Margin = new Thickness(0, 0, 10, 0) };
    private readonly Path _microphone = new()
    {
        Data = Geometry.Parse("M12 3a3 3 0 0 1 3 3v6a3 3 0 0 1 -6 0V6a3 3 0 0 1 3 -3z M5.5 11.5a6.5 6.5 0 0 0 13 0 M12 18v3 M8.5 21h7"),
        Stroke = Amber, StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        Width = 24, Height = 24, Stretch = Stretch.None, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _words = new() { FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
    private readonly TextBlock _time = new() { FontSize = 22, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly Stopwatch _since = new();
    private IntPtr _screen = MonitorFromPoint(0, 1);   // 1: the main screen

    public Box()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 9, 18, 9),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _microphone, _wheel, _words, _time } },
        };
        SourceInitialized += (_, _) =>
        {
            IntPtr me = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(me, ExStyle, GetWindowLongPtr(me, ExStyle) | NoActivate | ToolWindow | ClickThrough);
        };
        SizeChanged += (_, _) => Place();
        _tick.Tick += (_, _) => ShowTime();
        _hide.Tick += (_, _) => Away();
    }

    /// <param name="near">The box shows on this window's screen.</param>
    public void Listening(string words, IntPtr near) => Show(words, near, _microphone);

    public void Working(string words, IntPtr near) => Show(words, near, _wheel);

    public void Note(string words, IntPtr near)
    {
        Show(words, near, null);
        _hide.Start();
    }

    public void Away()
    {
        _tick.Stop();
        _hide.Stop();
        Hide();
    }

    private void Show(string words, IntPtr near, FrameworkElement? sign)
    {
        _hide.Stop();
        IntPtr screen = MonitorFromWindow(near, 1);
        if (screen != 0) _screen = screen;   // none: that window is gone, so the box stays on its screen
        _words.Text = words;
        _microphone.Visibility = sign == _microphone ? Visibility.Visible : Visibility.Collapsed;
        _wheel.Visibility = sign == _wheel ? Visibility.Visible : Visibility.Collapsed;
        _time.Visibility = sign == null ? Visibility.Collapsed : Visibility.Visible;
        _since.Restart();
        _tick.IsEnabled = sign != null;
        ShowTime();
        Show();
        UpdateLayout();
        Place();
    }

    private void ShowTime() => _time.Text = _since.Elapsed.ToString("m':'ss");

    // in screen pixels, so it lands right on any screen whatever its scale
    private void Place()
    {
        IntPtr me = new WindowInteropHelper(this).Handle;
        if (me == 0) return;
        var screen = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(_screen, ref screen);
        GetDpiForMonitor(_screen, 0, out uint dpi, out _);
        double scale = dpi / 96.0;
        int width = (int)Math.Ceiling(ActualWidth * scale), height = (int)Math.Ceiling(ActualHeight * scale);
        SetWindowPos(me, 0, (screen.Work.Left + screen.Work.Right - width) / 2, screen.Work.Bottom - height - (int)(48 * scale), 0, 0, NoSize | NoZOrder | NoActivatePos);
    }

    private const int ExStyle = -20;
    private const long ClickThrough = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
    private const uint NoSize = 1, NoZOrder = 4, NoActivatePos = 0x10;

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern long GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern long SetWindowLongPtr(IntPtr window, int index, long value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint otherwise);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(long point, uint otherwise);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint x, out uint y);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    // Roda's wheel (src/Roda.Common/Loading/WheelArt.cs), on the same grid
    private sealed class Wheel : FrameworkElement
    {
        public Wheel()
        {
            Width = Height = 28;
            RenderTransformOrigin = new Point(0.5, 0.5);
            var turn = new RotateTransform();
            RenderTransform = turn;
            IsVisibleChanged += (_, _) => turn.BeginAnimation(RotateTransform.AngleProperty,
                IsVisible ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(4)) { RepeatBehavior = RepeatBehavior.Forever } : null);
        }

        protected override void OnRender(DrawingContext dc)
        {
            const double grid = 34.5;
            dc.PushTransform(new MatrixTransform(Width / 2 / grid, 0, 0, Width / 2 / grid, Width / 2, Width / 2));
            dc.DrawEllipse(null, new Pen(Amber, 7), new Point(), 31, 31);
            for (int i = 0; i < 8; i++)
            {
                double a = (i + 0.5) * Math.PI / 4;
                dc.DrawLine(new Pen(Amber, 4.2), new Point(), new Point(29 * Math.Cos(a), 29 * Math.Sin(a)));
            }
            dc.DrawEllipse(Amber, null, new Point(), 8, 8);
            dc.Pop();
        }
    }
}
