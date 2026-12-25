using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace ParafacStudio.Core;

/// <summary>What a chart is drawn on. The report uses SVG; the Windows app uses WPF. Charts look the same in both.</summary>
public abstract class Surface
{
    public abstract void Rect(double x, double y, double w, double h, string fill, string? tip = null);
    public abstract void Line(double x1, double y1, double x2, double y2, string color, double width = 1, bool dashed = false);
    public abstract void Path(IReadOnlyList<(double X, double Y)> points, string color, double width = 2);
    public abstract void Area(IReadOnlyList<(double X, double Y)> points, string color, double opacity);
    public abstract void Dot(double x, double y, double r, string color, string? tip = null);
    /// <param name="anchor">0 = left, 0.5 = centred, 1 = right</param>
    public abstract void Text(double x, double y, string s, double size, string color, double anchor = 0, bool bold = false, bool vertical = false);
    /// <summary>A filled shape with an outline. Used for surfaces in 3D.</summary>
    public abstract void Quad(IReadOnlyList<(double X, double Y)> points, string fill, string edge, double width, double opacity);
    /// <summary>Text in any font, turned by an angle in degrees.</summary>
    public abstract void Label(double x, double y, string s, double size, string color, double anchor, bool bold, double angle, string font);
    public abstract void Image(double x, double y, double w, double h, byte[] rgb, int pw, int ph);
}

public sealed record Figure(double Width, double Height, Action<Surface> Draw)
{
    public string ToSvg() { var s = new SvgSurface(Width, Height); Draw(s); return s.Finish(); }
}

public sealed class SvgSurface(double width, double height) : Surface
{
    readonly StringBuilder b = new(string.Create(CultureInfo.InvariantCulture,
        $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {width} {height}\" width=\"{width}\" height=\"{height}\" font-family=\"Segoe UI, Arial, sans-serif\">"));
    void Add(FormattableString s) => b.Append(s.ToString(CultureInfo.InvariantCulture)).Append('\n');
    static string Esc(string s) => WebUtility.HtmlEncode(s);
    static string Pts(IReadOnlyList<(double X, double Y)> p) => string.Join(' ', p.Select(q => string.Create(CultureInfo.InvariantCulture, $"{q.X:0.##},{q.Y:0.##}")));
    static string Tip(string? t) => t == null ? "" : "<title>" + Esc(t) + "</title>";
    public override void Rect(double x, double y, double w, double h, string fill, string? tip) => Add($"<rect x=\"{x:0.##}\" y=\"{y:0.##}\" width=\"{Math.Max(0, w):0.##}\" height=\"{Math.Max(0, h):0.##}\" fill=\"{fill}\">{Tip(tip)}</rect>");
    public override void Line(double x1, double y1, double x2, double y2, string color, double width, bool dashed) => Add($"<line x1=\"{x1:0.##}\" y1=\"{y1:0.##}\" x2=\"{x2:0.##}\" y2=\"{y2:0.##}\" stroke=\"{color}\" stroke-width=\"{width}\"{(dashed ? " stroke-dasharray=\"6 4\"" : "")}/>");
    public override void Path(IReadOnlyList<(double X, double Y)> p, string color, double width) => Add($"<polyline points=\"{Pts(p)}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"{width}\" stroke-linejoin=\"round\" stroke-linecap=\"round\"/>");
    public override void Area(IReadOnlyList<(double X, double Y)> p, string color, double opacity) => Add($"<polygon points=\"{Pts(p)}\" fill=\"{color}\" fill-opacity=\"{opacity}\"/>");
    public override void Dot(double x, double y, double r, string color, string? tip) => Add($"<circle cx=\"{x:0.##}\" cy=\"{y:0.##}\" r=\"{r}\" fill=\"{color}\" stroke=\"#ffffff\" stroke-width=\"2\">{Tip(tip)}</circle>");
    public override void Text(double x, double y, string s, double size, string color, double anchor, bool bold, bool vertical) =>
        Add($"<text x=\"{x:0.##}\" y=\"{y:0.##}\" font-size=\"{size}\" fill=\"{color}\" text-anchor=\"{(anchor == 0 ? "start" : anchor == 1 ? "end" : "middle")}\"{(bold ? " font-weight=\"600\"" : "")}{(vertical ? string.Create(CultureInfo.InvariantCulture, $" transform=\"rotate(-90 {x:0.##} {y:0.##})\"") : "")}>{Esc(s)}</text>");
    public override void Quad(IReadOnlyList<(double X, double Y)> p, string fill, string edge, double width, double opacity) => Add($"<polygon points=\"{Pts(p)}\" fill=\"{fill}\" stroke=\"{(width > 0 ? edge : "none")}\" stroke-width=\"{width:0.###}\" stroke-linejoin=\"round\"{(opacity < 1 ? string.Create(CultureInfo.InvariantCulture, $" opacity=\"{opacity:0.##}\"") : "")}/>");
    public override void Label(double x, double y, string s, double size, string color, double anchor, bool bold, double angle, string font) =>
        Add($"<text x=\"{x:0.##}\" y=\"{y:0.##}\" font-family=\"{Esc(font)}, Arial, sans-serif\" font-size=\"{size:0.##}\" fill=\"{color}\" text-anchor=\"{(anchor == 0 ? "start" : anchor == 1 ? "end" : "middle")}\"{(bold ? " font-weight=\"700\"" : "")}{(angle != 0 ? string.Create(CultureInfo.InvariantCulture, $" transform=\"rotate({angle:0.##} {x:0.##} {y:0.##})\"") : "")}>{Esc(s)}</text>");
    public override void Image(double x, double y, double w, double h, byte[] rgb, int pw, int ph) => Add($"<image x=\"{x:0.##}\" y=\"{y:0.##}\" width=\"{w:0.##}\" height=\"{h:0.##}\" preserveAspectRatio=\"none\" href=\"data:image/png;base64,{Convert.ToBase64String(Png(rgb, pw, ph))}\"/>");
    public string Finish() => b.Append("</svg>").ToString();

    static byte[] Png(byte[] rgb, int w, int h)
    {
        using var o = new MemoryStream(); o.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var head = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(head, w); BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), h); head[8] = 8; head[9] = 2;
        Chunk("IHDR", head);
        using var z = new MemoryStream();
        using (var c = new ZLibStream(z, CompressionLevel.Optimal, true)) for (int y = 0; y < h; y++) { c.WriteByte(0); c.Write(rgb, y * w * 3, w * 3); }
        Chunk("IDAT", z.ToArray()); Chunk("IEND", []);
        return o.ToArray();
        void Chunk(string type, byte[] data)
        {
            var body = Encoding.ASCII.GetBytes(type).Concat(data).ToArray(); Span<byte> n = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(n, data.Length); o.Write(n); o.Write(body);
            uint crc = 0xFFFFFFFF; foreach (byte q in body) { crc ^= q; for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1; }
            BinaryPrimitives.WriteUInt32BigEndian(n, ~crc); o.Write(n);
        }
    }
}

/// <summary>All charts of the app and the report.</summary>
public static partial class Charts
{
    /// <summary>Component colours, in fixed order. Checked for colour-blind readers.</summary>
    public static readonly string[] Series = ["#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17", "#6a4ce2", "#ec4647"];
    const string Ink = "#191919", Soft = "#666666", Hair = "#e4e4e4";
    static readonly int[] Ramp = [0xffffff, 0xcce3fd, 0x9dc8f7, 0x6aabf1, 0x338ced, 0x2370cd, 0x1757ac, 0x0e3d7e, 0x082650];

    internal static string N(double v) => !double.IsFinite(v) ? "n/a" : v == 0 ? "0" : Math.Abs(v) >= 1000 ? v.ToString("#,0", CultureInfo.InvariantCulture) : Math.Abs(v) >= 0.01 ? v.ToString("G3", CultureInfo.InvariantCulture) : v.ToString("0.0E+0", CultureInfo.InvariantCulture);
    static string Short(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    internal static double[] Ticks(double lo, double hi, int about)
    {
        double raw = (hi - lo) / Math.Max(1, about), mag = Math.Pow(10, Math.Floor(Math.Log10(raw))), step = new[] { 1, 2, 5, 10 }.Select(m => m * mag).First(s => s >= raw * 0.999);
        var t = new List<double>(); for (double v = Math.Ceiling(lo / step - 1e-9) * step; v <= hi + 1e-9 * step; v += step) t.Add(Math.Round(v / step) * step);
        return [.. t];
    }

    /// <summary>Emission against excitation, light = low, dark = high. Grey = removed cells.</summary>
    static void Map(Surface s, double x, double y, double w, double h, Eem e, string title, double top, bool colorBar = true, bool signed = false)
    {
        const int pw = 200, ph = 160; var px = new byte[pw * ph * 3];
        double ex0 = e.Ex[0], ex1 = e.Ex[^1], em0 = e.Em[0], em1 = e.Em[^1];
        for (int r = 0; r < ph; r++) for (int c = 0; c < pw; c++)
        {
            double v = e.At(ex0 + (ex1 - ex0) * (c + 0.5) / pw, em1 - (em1 - em0) * (r + 0.5) / ph); int col = 0xededed;
            if (double.IsFinite(v)) { double q = Math.Clamp(top > 0 ? v / top : 0, 0, 1); q = Math.Floor(q * 16) / 16; col = Shade(q); if (signed) col = Diverge(Math.Clamp(v / top, -1, 1)); }
            int i = (r * pw + c) * 3; px[i] = (byte)(col >> 16); px[i + 1] = (byte)(col >> 8); px[i + 2] = (byte)col;
        }
        s.Text(x, y - 10, title, 13, Ink, 0, true);
        s.Image(x, y, w, h, px, pw, ph);
        foreach (double t in Ticks(ex0, ex1, 4)) { double q = x + (t - ex0) / (ex1 - ex0) * w; s.Line(q, y + h, q, y + h + 4, Soft); s.Text(q, y + h + 16, N(t), 11, Soft, 0.5); }
        foreach (double t in Ticks(em0, em1, 5)) { double q = y + h - (t - em0) / (em1 - em0) * h; s.Line(x - 4, q, x, q, Soft); s.Text(x - 6, q + 4, N(t), 11, Soft, 1); }
        s.Text(x + w / 2, y + h + 32, "Excitation (nm)", 11, Soft, 0.5); s.Text(x - 38, y + h / 2, "Emission (nm)", 11, Soft, 0.5, false, true);
        if (!colorBar) return;
        for (int i = 0; i < 16; i++) s.Rect(x + w + 8, y + h - (i + 1) * h / 16, 8, h / 16 + 0.5, "#" + (signed ? Diverge((i + 0.5) / 8 - 1) : Shade(i / 16.0)).ToString("x6"));
        s.Text(x + w + 20, y + 8, N(top), 10, Soft); s.Text(x + w + 20, y + h, signed ? "-" + N(top) : "0", 10, Soft); if (signed) s.Text(x + w + 20, y + h / 2 + 4, "0", 10, Soft);

        static int Shade(double q)
        {
            double p = q * (Ramp.Length - 1); int i = Math.Min((int)p, Ramp.Length - 2); double f = p - i; int a = Ramp[i], b = Ramp[i + 1];
            int M(int sh) => (int)(((a >> sh) & 255) * (1 - f) + ((b >> sh) & 255) * f);
            return M(16) << 16 | M(8) << 8 | M(0);
        }
    }

    internal static double Top(Eem e) { var v = e.F.Cast<double>().Where(double.IsFinite).Order().ToArray(); return v.Length == 0 ? 1 : Math.Max(Stats.Quantile(v, 0.998), 1e-12); }

    /// <summary>Several maps in a row, each on its own scale or all on the same one.</summary>
    /// <summary>How many panels fit side by side. They may shrink by a tenth before one moves to the next row.</summary>
    public static int Across(double width, double panel, int most = 3) => Math.Clamp((int)(width / (panel * 0.9)), 1, most);

    public static Figure Maps(List<(string Title, Eem Data)> maps, bool sameScale = false, int perRow = 3)
    {
        int rows = (maps.Count + perRow - 1) / perRow; double all = sameScale ? maps.Max(m => Top(m.Data)) : 0;
        return new Figure(Math.Min(perRow, maps.Count) * 310, rows * 270, s =>
        {
            for (int i = 0; i < maps.Count; i++) Map(s, 52 + i % perRow * 310, 32 + i / perRow * 270, 200, 185, maps[i].Data, maps[i].Title, sameScale ? all : Top(maps[i].Data));
        });
    }

    public static List<(string, Eem)> ComponentEems(Tensor t, ModelResult m) => [.. Enumerable.Range(0, m.R).Select(f =>
    {
        var e = new Eem { Ex = t.Ex, Em = t.Em, F = new double[t.J, t.K] }; double top = Grid.Column(m.Fit.B, f).Max() * Grid.Column(m.Fit.C, f).Max();
        for (int j = 0; j < t.J; j++) for (int k = 0; k < t.K; k++) e.F[j, k] = m.Fit.B[j, f] * m.Fit.C[k, f] / top;
        return ($"C{f + 1}   {m.ExMax[f]:0} / {m.EmMax[f]:0} nm", e);
    })];

    /// <summary>Excitation and emission spectrum of each component, with the bootstrap band when there is one.</summary>
    public static Figure Spectra(Tensor t, ModelResult m, int per = 3)
    {
        int rows = (m.R + per - 1) / per;
        return new Figure(Math.Max(450, Math.Min(per, m.R) * 310), rows * 220 + 24, s =>
        {
            s.Line(48, 10, 66, 10, Series[0], 2); s.Text(71, 14, "Excitation", 12, Ink); s.Line(150, 10, 168, 10, Series[1], 2); s.Text(173, 14, "Emission", 12, Ink);
            if (m.ExLow != null) s.Text(246, 14, "Shaded: 95 % bootstrap band", 12, Soft);
            double lo = Math.Min(t.Ex[0], t.Em[0]), hi = Math.Max(t.Ex[^1], t.Em[^1]);
            for (int f = 0; f < m.R; f++)
            {
                double x = 36 + f % per * 310, y = 52 + f / per * 220, w = 250, h = 140;
                double X(double v) => x + (v - lo) / (hi - lo) * w; double Y(double v) => y + h - Math.Clamp(v, 0, 1.15) / 1.05 * h;
                s.Text(x, y - 8, $"C{f + 1}", 13, Ink, 0, true); s.Line(x, y + h, x + w, y + h, Hair);
                foreach (double q in Ticks(lo, hi, 5)) s.Text(X(q), y + h + 15, N(q), 11, Soft, 0.5);
                s.Text(x + w / 2, y + h + 30, "Wavelength (nm)", 11, Soft, 0.5);
                One(t.Ex, m.Fit.C, m.ExLow, m.ExHigh, Series[0]); One(t.Em, m.Fit.B, m.EmLow, m.EmHigh, Series[1]);
                void One(double[] wl, double[,] l, double[,]? low, double[,]? high, string color)
                {
                    double top = Grid.Column(l, f).Max();
                    if (low != null) s.Area([.. wl.Select((v, i) => (X(v), Y(low[i, f] / top))), .. wl.Select((v, i) => (X(v), Y(high![i, f] / top))).Reverse()], color, 0.18);
                    s.Path([.. wl.Select((v, i) => (X(v), Y(l[i, f] / top)))], color);
                }
            }
        });
    }

    /// <summary>One small line chart per diagnostic, against the number of components.</summary>
    public static Figure Diagnostics(List<ModelResult> all, int selected, Settings o, int per = 3)
    {
        var panels = new List<(string, double[], double?, string)>
        {
            ("Unexplained variation (%)", [.. all.Select(m => 100 - m.Explained)], null, ""),
            ("Core consistency (%)", [.. all.Select(m => Math.Max(0, m.CoreConsistency))], o.MinCoreConsistency, $"caution below {o.MinCoreConsistency:0}")
        };
        if (all.Any(m => m.Splits.Count > 0)) panels.Add(("Split-half tests passed (of 3)", [.. all.Select(m => (double)m.SplitsPassed)], o.MinSplitsPassed, $"at least {o.MinSplitsPassed}"));
        return new Figure(Math.Min(per, panels.Count) * 310, (panels.Count + per - 1) / per * 230, s =>
        {
            for (int i = 0; i < panels.Count; i++)
            {
                var (title, v, limit, name) = panels[i]; double x = 44 + i % per * 310, y = 36 + i / per * 230, w = 240, h = 145, top = i == 2 ? 3 : i == 1 ? 100 : Math.Max(v.Max() * 1.1, 1e-6);
                double X(int q) => x + 14 + (all.Count == 1 ? 0 : q * (w - 28.0) / (all.Count - 1)); double Y(double q) => y + h - q / top * h;
                s.Text(x, y - 14, title, 13, Ink, 0, true);
                foreach (double q in Ticks(0, top, i == 2 ? 3 : 4)) { s.Line(x, Y(q), x + w, Y(q), Hair); s.Text(x - 6, Y(q) + 4, N(q), 11, Soft, 1); }
                if (limit is { } l) { s.Line(x, Y(l), x + w, Y(l), Soft, 1.5, true); s.Text(x + 2, Y(l) - 5, name, 11, Soft); }
                s.Path([.. v.Select((q, k) => (X(k), Y(q)))], Series[0]);
                for (int k = 0; k < v.Length; k++) { s.Dot(X(k), Y(v[k]), all[k].R == selected ? 7 : 4.5, Series[0], $"{all[k].R} components: {N(v[k])}"); s.Text(X(k), y + h + 16, all[k].R.ToString(), 11, all[k].R == selected ? Ink : Soft, 0.5, all[k].R == selected); }
                s.Text(x + w / 2, y + h + 32, "Number of components (chosen one is larger)", 11, Soft, 0.5);
            }
        });
    }

    /// <summary>Stacked Fmax per sample.</summary>
    public static Figure FmaxBars(string[] names, double[,] fmax, string unit, double width = 880)
    {
        int n = names.Length, r = fmax.GetLength(1); double row = n > 60 ? 12 : 18, left = 150, w = width - 180;
        double top = Enumerable.Range(0, n).Max(i => Enumerable.Range(0, r).Sum(f => fmax[i, f])); if (!(top > 0)) top = 1;
        return new Figure(left + w + 30, 54 + n * row + 40, s =>
        {
            for (int f = 0; f < r; f++) { s.Rect(left + f * 60, 6, 12, 12, Series[f]); s.Text(left + 17 + f * 60, 16, $"C{f + 1}", 12, Ink); }
            foreach (double q in Ticks(0, top, 6)) { s.Line(left + q / top * w, 34, left + q / top * w, 38 + n * row, Hair); s.Text(left + q / top * w, 54 + n * row, N(q), 11, Soft, 0.5); }
            s.Text(left + w / 2, 72 + n * row, $"Fmax ({unit})", 11, Soft, 0.5);
            for (int i = 0; i < n; i++)
            {
                double x = left, y = 36 + i * row; s.Text(left - 8, y + row * 0.68, Short(names[i], 22), n > 60 ? 9 : 11, Ink, 1);
                for (int f = 0; f < r; f++) { double q = fmax[i, f] / top * w; s.Rect(x, y + 1, Math.Max(0, q - (q > 4 ? 2 : 0)), row - 4, Series[f], $"{names[i]}, C{f + 1}: {N(fmax[i, f])} {unit}"); x += q; }
            }
        });
    }

    /// <summary>Influence plot: samples far to the right pull the model; samples high up are fitted badly.</summary>
    public static Figure Influence(string[] names, ModelResult m, HashSet<int> flagged) =>
        Scatter(m.Leverage, m.RelativeError, "Leverage", "Residual (% of sample signal)", i => flagged.Contains(i) ? Series[7] : Series[0], names, i => flagged.Contains(i), true);

    public static Figure PcaPlot(double[,] scores, double[] pct, string[] names, string[] groups)
    {
        var g = groups.Distinct().ToList(); bool color = g.Count is > 1 and <= 3;      // more than three hues are hard to tell apart in a scatter plot
        var f = Scatter(Grid.Column(scores, 0), Grid.Column(scores, 1), $"PC1 ({pct[0]:0} %)", $"PC2 ({pct[1]:0} %)", i => color ? Series[g.IndexOf(groups[i])] : Series[0], names, _ => names.Length <= 25, false);
        return !color ? f : new Figure(f.Width, f.Height + 22, s => { f.Draw(s); for (int i = 0; i < g.Count; i++) { s.Dot(70 + i * 160, f.Height + 8, 5, Series[i]); s.Text(80 + i * 160, f.Height + 12, Short(g[i], 20), 12, Ink); } });
    }

    static Figure Scatter(double[] a, double[] b, string xName, string yName, Func<int, string> color, string[] names, Func<int, bool> label, bool fromZero) => new(560, 380, s =>
    {
        double x0 = fromZero ? 0 : a.Min(), x1 = a.Max(), y0 = fromZero ? 0 : b.Min(), y1 = b.Max(), dx = Math.Max(x1 - x0, 1e-9), dy = Math.Max(y1 - y0, 1e-9);
        x1 += dx * 0.12; y1 += dy * 0.08; if (!fromZero) { x0 -= dx * 0.06; y0 -= dy * 0.06; }
        double X(double v) => 62 + (v - x0) / (x1 - x0) * 480; double Y(double v) => 330 - (v - y0) / (y1 - y0) * 310;
        foreach (double q in Ticks(x0, x1, 6)) { s.Line(X(q), 20, X(q), 330, Hair); s.Text(X(q), 346, N(q), 11, Soft, 0.5); }
        foreach (double q in Ticks(y0, y1, 6)) { s.Line(62, Y(q), 542, Y(q), Hair); s.Text(56, Y(q) + 4, N(q), 11, Soft, 1); }
        s.Text(302, 366, xName, 12, Soft, 0.5); s.Text(14, 175, yName, 12, Soft, 0.5, false, true);
        for (int i = 0; i < a.Length; i++) { s.Dot(X(a[i]), Y(b[i]), 5, color(i), $"{names[i]}: {N(a[i])}, {N(b[i])}");  }
        // Names move up or down until they are free of each other. A thin line then leads back to the point.
        var taken = new List<(double L, double T, double R, double B)>();
        foreach (int i in Enumerable.Range(0, a.Length).Where(label).OrderBy(i => Y(b[i])).ThenBy(i => a[i]))
        {
            string name = Short(names[i], 14); double px = X(a[i]), py = Y(b[i]), wide = 6.4 * name.Length;
            foreach (int step in Enumerable.Range(0, 57).Select(n => (n + 1) / 2 * (n % 2 == 1 ? 1 : -1)))
            {
                double shift = step * 11, left = px + (step == 0 ? 7 : 20), top = py + shift - 5.5; var box = (L: left, T: top, R: left + wide, B: top + 11);
                if (top < 14 || top + 11 > 330 || taken.Any(q => q.L < box.R && box.L < q.R && q.T < box.B - 0.1 && box.T < q.B - 0.1)) continue;
                if (step != 0) s.Line(px + 5, py, left - 2, py + shift, Soft); s.Text(left, py + shift + 4, name, 10, Ink); taken.Add(box); break;
            }
        }
    });
}
