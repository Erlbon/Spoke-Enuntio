// The small box low in the middle of the screen: that Enuntio listens, in which language and for how long; the wheel and the time
// while it works; and a short note when something is wrong. It never takes the cursor from the program in front, and clicks go
// through it.

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Roda.Common;
using Path = System.Windows.Shapes.Path;

namespace Enuntio;

internal sealed class Box : OnTop
{
    private readonly FrameworkElement _wheel = new Wheel { Margin = new Thickness(0, 0, 10, 0) };
    private readonly Path _microphone = new()
    {
        Data = Geometry.Parse("M12 3a3 3 0 0 1 3 3v6a3 3 0 0 1 -6 0V6a3 3 0 0 1 3 -3z M5.5 11.5a6.5 6.5 0 0 0 13 0 M12 18v3 M8.5 21h7"),
        Stroke = Wheel.Amber, StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        Width = 24, Height = 24, Stretch = Stretch.None, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _words = new() { FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
    private readonly TextBlock _time = new() { FontSize = 22, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly Stopwatch _since = new();
    private IntPtr _screen = MainScreen;

    public Box() : base(clickThrough: true)
    {
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = new DecoBorder
        {
            Background = Dark,
            BorderBrush = Edge,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(16, 9, 18, 9),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _microphone, _wheel, _words, _time } },
        };
        SizeChanged += (_, _) => PlaceLow(_screen, 48);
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
        IntPtr screen = ScreenOf(near);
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
        PlaceLow(_screen, 48);
    }

    private void ShowTime() => _time.Text = _since.Elapsed.ToString("m':'ss");
}
