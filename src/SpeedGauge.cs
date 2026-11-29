using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace PulseCheck;

/// <summary>Speedometer: a 270-degree arc on a logarithmic scale (0 to 1000 Mb/s), the live value in the middle.</summary>
public sealed class SpeedGauge : FrameworkElement
{
    double value;
    string caption = "";
    string colorKey = "Accent";

    public void Set(double mbps, string text, string color)
    {
        value = mbps; caption = text; colorKey = color;
        InvalidateVisual();
    }

    /// <summary>0..1 position on a log scale, so 5 and 500 Mb/s are both readable.</summary>
    public static double Fraction(double mbps) => Math.Clamp(Math.Log10(1 + Math.Max(0, mbps)) / Math.Log10(1001), 0, 1);

    static void Arc(DrawingContext dc, Point c, double r, double startDeg, double sweepDeg, Pen pen)
    {
        if (sweepDeg <= 0.1) return;
        Point P(double deg) => new(c.X + r * Math.Cos(deg * Math.PI / 180), c.Y + r * Math.Sin(deg * Math.PI / 180));
        var fig = new PathFigure { StartPoint = P(startDeg), IsClosed = false };
        fig.Segments.Add(new ArcSegment(P(startDeg + sweepDeg), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true));
        var geo = new PathGeometry(); geo.Figures.Add(fig);
        dc.DrawGeometry(null, pen, geo);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        double th = Math.Max(10, size * 0.065), r = size / 2 - th;
        Pen Make(string key) => new(Theme.Br(key), th) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        Arc(dc, c, r, 135, 270, Make("Soft"));
        Arc(dc, c, r, 135, 270 * Fraction(value), Make(colorKey));

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        string number = value >= 100 ? value.ToString("0", CultureInfo.CurrentUICulture) : value.ToString("0.0", CultureInfo.CurrentUICulture);
        var big = new FormattedText(number, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size * 0.22, Theme.Br("Ink"), dpi);
        dc.DrawText(big, new Point(c.X - big.Width / 2, c.Y - big.Height * 0.62));

        var unit = new FormattedText("Mb/s", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size * 0.065, Theme.Br("Muted"), dpi);
        dc.DrawText(unit, new Point(c.X - unit.Width / 2, c.Y + big.Height * 0.28));

        if (caption.Length > 0)
        {
            var cap = new FormattedText(caption, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), size * 0.058, Theme.Br(colorKey), dpi);
            dc.DrawText(cap, new Point(c.X - cap.Width / 2, c.Y + size * 0.30));
        }
    }
}
