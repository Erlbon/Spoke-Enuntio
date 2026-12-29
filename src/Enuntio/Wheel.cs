using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Enuntio;

/// <summary>Roda's wheel (src/Roda.Common/Loading/WheelArt.cs), on the same grid. It turns while it is seen.</summary>
internal sealed class Wheel : FrameworkElement
{
    internal static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xE8, 0xA3, 0x3D));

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
