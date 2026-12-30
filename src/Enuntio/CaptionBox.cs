// The captions on the screen: the last two lines, in a box that is dragged where it is wanted and stays there. Its cross turns
// the captions off. It is away while nobody speaks.

using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Roda.Common;
using Path = System.Windows.Shapes.Path;

namespace Enuntio;

internal sealed class CaptionBox : OnTop
{
    private const double Line = 30, Side = 22, AboveTheBottom = 112;   // the small box has its place under it

    private readonly TextBlock _text = new() { FontSize = 22, LineHeight = Line, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
    private readonly Canvas _lines = new() { Height = 2 * Line, ClipToBounds = true, Margin = new Thickness(Side, 8, Side + 14, 10) };
    private readonly TextBlock _what = new() { FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly TextBlock _time = new() { FontSize = 22, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
    private readonly Wheel _wheel = new();
    private readonly StackPanel _start;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Stopwatch _since = new();
    private readonly Button _cross;
    private (int Left, int Top)? _place;

    /// <summary>The cross was clicked.</summary>
    public event Action? TurnedOff;

    /// <summary>It was dragged to a new place.</summary>
    public event Action<string>? Dragged;

    public CaptionBox() : base(clickThrough: false)
    {
        Width = 760;
        Left = -30000;   // until it has its place, or it would flash somewhere else first
        SizeToContent = SizeToContent.Height;
        Cursor = Cursors.SizeAll;
        Canvas.SetBottom(_text, 0);
        _lines.Children.Add(_text);
        _lines.SizeChanged += (_, _) => _text.Width = _lines.ActualWidth;
        _start = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { _wheel, _what, _time } };
        _cross = new Button
        {
            Width = 26, Height = 26, Margin = new Thickness(0, 4, 5, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Focusable = false, Cursor = Cursors.Hand, Template = CrossTemplate(),
        };
        _cross.Click += (_, _) => TurnedOff?.Invoke();
        Content = new DecoBorder
        {
            Background = Dark, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Child = new Grid { Children = { _lines, _start, _cross } },
        };
        MouseLeftButtonDown += (_, _) => Drag();
        _tick.Tick += (_, _) => ShowTime();
        _hide.Tick += (_, _) => Away();
    }

    /// <summary>Where it was dragged to before, as <see cref="Dragged"/> gave it.</summary>
    public string? PlaceBefore
    {
        set => _place = value?.Split(',') is [var left, var top] && int.TryParse(left, out int x) && int.TryParse(top, out int y) ? (x, y) : null;
    }

    /// <summary>Which captions these are, and the wheel until <see cref="Ready"/>.</summary>
    public void Starting(string what)
    {
        _hide.Stop();
        _text.Text = "";
        _what.Text = what;
        _start.Visibility = _wheel.Visibility = _time.Visibility = Visibility.Visible;
        _since.Restart();
        _tick.Start();
        ShowTime();
        Appear();
    }

    public void Ready()
    {
        _tick.Stop();
        _wheel.Visibility = _time.Visibility = Visibility.Collapsed;
        if (_text.Text.Length == 0) _hide.Start();
    }

    /// <summary>No text: nobody has spoken for a while.</summary>
    public void Say(string text)
    {
        _hide.Stop();
        _tick.Stop();
        _text.Text = text;
        _start.Visibility = Visibility.Collapsed;
        if (text.Length == 0) Away();
        else if (!IsVisible) Appear();
    }

    public void Away()
    {
        _hide.Stop();
        _tick.Stop();
        Hide();
    }

    private void Appear()
    {
        AutomationProperties.SetName(_cross, Texts.Of(Texts.CaptionsOff));
        _cross.ToolTip = Texts.Of(Texts.CaptionsOff);
        Show();
        UpdateLayout();
        // a screen may be gone or smaller since then
        if (_place is { } p && IsOnAScreen(p)) Move(p.Left, p.Top);
        else PlaceLow(MainScreen, AboveTheBottom);
    }

    private void Drag()
    {
        if (Mouse.LeftButton != MouseButtonState.Pressed) return;   // let go already
        var before = Place;
        DragMove();
        if (Place == before) return;
        _place = Place;
        Dragged?.Invoke($"{_place.Value.Left},{_place.Value.Top}");
    }

    private void ShowTime() => _time.Text = _since.Elapsed.ToString("m':'ss");

    private static ControlTemplate CrossTemplate()
    {
        var lines = new FrameworkElementFactory(typeof(Path));
        lines.SetValue(Path.DataProperty, Geometry.Parse("M8 8L18 18M18 8L8 18"));
        lines.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xB8)));
        lines.SetValue(Shape.StrokeThicknessProperty, 1.6);
        var back = new FrameworkElementFactory(typeof(DecoBorder), "back");
        back.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        back.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        back.AppendChild(lines);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = back };
        var over = new Trigger { Property = IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, Edge, "back"));
        template.Triggers.Add(over);
        return template;
    }
}
