using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ParafacStudio.Core;
using Point = System.Windows.Point;

namespace ParafacStudio.App;

/// <summary>
/// Shows a chart from the engine in the window. The chart is made for the width that is there, and what is still too wide is drawn smaller,
/// so a picture never needs sideways scrolling.
/// </summary>
public sealed class FigureView : FrameworkElement
{
    readonly Func<double, Figure> make; Figure? figure; double madeFor = -1, scale = 1;
    public double Scale => scale;
    /// <summary>A figure for paper keeps its own colours on a white sheet. Every other chart follows the look of the window.</summary>
    public bool Paper { get; init; }
    public FigureView(Figure f) : this(_ => f) { }
    public FigureView(Func<double, Figure> f) { make = f; HorizontalAlignment = HorizontalAlignment.Left; Margin = new Thickness(0, 10, 0, 10); }

    protected override Size MeasureOverride(Size room)
    {
        // Steps of 40, so that dragging the window edge does not redo the chart for every pixel.
        double width = Math.Max(200, double.IsFinite(room.Width) ? room.Width : 1000), step = Math.Min(1000, Math.Floor(width / 40) * 40);
        if (figure == null || step != madeFor) { figure = make(step); madeFor = step; InvalidateVisual(); }
        double fit = Math.Min(1, width / figure.Width); if (fit != scale) { scale = fit; InvalidateVisual(); }
        return new Size(figure.Width * scale, figure.Height * scale);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (figure == null) return; double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (scale < 1) dc.PushTransform(new ScaleTransform(scale, scale)); figure.Draw(new WpfSurface(dc, dpi * scale, Theme.Dark && !Paper)); if (scale < 1) dc.Pop();
    }
}

sealed class WpfSurface(DrawingContext dc, double dpi, bool dark = false) : Surface
{
    // Also used in the background, while the Word report is made.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Brush> Cache = [];
    Brush B(string hex)
    {
        if (dark) hex = Theme.OnDark(hex);
        if (Cache.TryGetValue(hex, out var b)) return b; if (Cache.Count > 20000) Cache.Clear();
        b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze();
        return Cache[hex] = b;
    }
    Pen P(string color, double width) => new(B(color), width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    public override void Rect(double x, double y, double w, double h, string fill, string? tip) => dc.DrawRectangle(B(fill), null, new Rect(x, y, Math.Max(0, w), Math.Max(0, h)));
    public override void Line(double x1, double y1, double x2, double y2, string color, double width, bool dashed)
    {
        var pen = new Pen(B(color), width); if (dashed) pen.DashStyle = new DashStyle([4, 3], 0);
        dc.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
    }
    public override void Path(IReadOnlyList<(double X, double Y)> p, string color, double width) => dc.DrawGeometry(null, P(color, width), Shape(p, false));
    public override void Area(IReadOnlyList<(double X, double Y)> p, string color, double opacity) { dc.PushOpacity(opacity); dc.DrawGeometry(B(color), null, Shape(p, true)); dc.Pop(); }
    public override void Dot(double x, double y, double r, string color, string? tip) => dc.DrawEllipse(B(color), new Pen(dark ? Theme.Page : Brushes.White, 2), new Point(x, y), r, r);
    public override void Text(double x, double y, string s, double size, string color, double anchor, bool bold, bool vertical)
    {
        var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
        var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, B(color), dpi);
        if (vertical) dc.PushTransform(new RotateTransform(-90, x, y));
        dc.DrawText(t, new Point(x - t.Width * anchor, y - t.Baseline));
        if (vertical) dc.Pop();
    }
    public override void Quad(IReadOnlyList<(double X, double Y)> p, string fill, string edge, double width, double opacity)
    {
        if (opacity < 1) dc.PushOpacity(opacity);
        dc.DrawGeometry(B(fill), width > 0 ? P(edge, width) : null, Shape(p, true)); if (opacity < 1) dc.Pop();
    }
    public override void Label(double x, double y, string s, double size, string color, double anchor, bool bold, double angle, string font)
    {
        var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font + ", Arial"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, B(color), dpi);
        if (angle != 0) dc.PushTransform(new RotateTransform(angle, x, y)); dc.DrawText(t, new Point(x - t.Width * anchor, y - t.Baseline)); if (angle != 0) dc.Pop();
    }
    public override void Image(double x, double y, double w, double h, byte[] rgb, int pw, int ph)
    {
        var bmp = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Rgb24, null, rgb, pw * 3); bmp.Freeze();
        dc.DrawImage(bmp, new Rect(x, y, w, h));
    }

    static Geometry Shape(IReadOnlyList<(double X, double Y)> p, bool closed)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(new Point(p[0].X, p[0].Y), closed, closed); c.PolyLineTo([.. p.Skip(1).Select(q => new Point(q.X, q.Y))], true, true); }
        g.Freeze(); return g;
    }
}
