using System.Globalization;
using System.Text.RegularExpressions;

namespace ParafacStudio.Core;

public enum PlotKind { Surface3D, Wireframe3D, Map2D }
public enum ColorMap { Blue, Viridis, Plasma, Inferno, Cividis, Turbo, Jet, Hot, Greys, BlueWhiteRed, Custom }

/// <summary>Everything that can be changed about a publication figure. Saved in project.json. An empty text means automatic.</summary>
public sealed class PlotStyle
{
    // Type and view
    public PlotKind Kind { get; set; } = PlotKind.Surface3D;
    public double Rotation { get; set; } = 215;
    public double Tilt { get; set; } = 30;
    public double Height { get; set; } = 0.6;
    public double Zoom { get; set; } = 1;
    // Surface
    public int Detail { get; set; } = 70;
    public double Opacity { get; set; } = 1;
    public bool Shading { get; set; } = true;
    public bool MeshLines { get; set; } = true;
    public string MeshColor { get; set; } = "#333333";
    public double MeshWidth { get; set; } = 0.2;
    public int ContourLines { get; set; } = 0;
    public string ContourColor { get; set; } = "#000000";
    public double ContourWidth { get; set; } = 0.6;
    public bool FloorMap { get; set; } = false;
    public bool FillGaps { get; set; } = false;
    public bool ScaleToOne { get; set; } = false;
    // Colours
    public ColorMap Colors { get; set; } = ColorMap.Turbo;
    public string CustomColors { get; set; } = "#ffffff, #257de0, #082650";
    public bool ReverseColors { get; set; } = false;
    public int ColorSteps { get; set; } = 0;
    public bool ColorBar { get; set; } = true;
    public string ColorBarTitle { get; set; } = "";
    // Axes
    public string ExFrom { get; set; } = "";
    public string ExTo { get; set; } = "";
    public string ExTick { get; set; } = "";
    public string EmFrom { get; set; } = "";
    public string EmTo { get; set; } = "";
    public string EmTick { get; set; } = "";
    public string ZFrom { get; set; } = "";
    public string ZTo { get; set; } = "";
    public string ZTick { get; set; } = "";
    public bool SwapAxes { get; set; } = false;
    public bool Box { get; set; } = true;
    public bool GridLines { get; set; } = true;
    public string WallColor { get; set; } = "#f7f7f7";
    public string GridColor { get; set; } = "#d0d0d0";
    public string AxisColor { get; set; } = "#191919";
    public double AxisWidth { get; set; } = 0.75;
    // Text
    public string Title { get; set; } = "{name}";
    public string ExTitle { get; set; } = "Excitation (nm)";
    public string EmTitle { get; set; } = "Emission (nm)";
    public string ZTitle { get; set; } = "Intensity ({unit})";
    public string Font { get; set; } = "Arial";
    public double TitleSize { get; set; } = 11;
    public double AxisTitleSize { get; set; } = 9;
    public double TickSize { get; set; } = 8;
    public bool BoldTitles { get; set; } = false;
    public string TextColor { get; set; } = "#000000";
    // Size and export
    public double WidthCm { get; set; } = 12;
    public double HeightCm { get; set; } = 10;
    public int Dpi { get; set; } = 600;
    public string Background { get; set; } = "#ffffff";
    public bool Transparent { get; set; } = false;

    public PlotStyle Clone() => (PlotStyle)MemberwiseClone();
}

/// <summary>Draws one EEM as a 3D surface, a 3D wireframe or a 2D contour map, in the style the user chose.</summary>
public static class Plot3D
{
    static readonly Dictionary<ColorMap, int[]> Maps = new()
    {
        [ColorMap.Blue] = [0xffffff, 0xcce3fd, 0x9dc8f7, 0x6aabf1, 0x338ced, 0x2370cd, 0x1757ac, 0x0e3d7e, 0x082650],
        [ColorMap.Viridis] = [0x440154, 0x472d7b, 0x3b528b, 0x2c728e, 0x21918c, 0x28ae80, 0x5ec962, 0xaddc30, 0xfde725],
        [ColorMap.Plasma] = [0x0d0887, 0x4c02a1, 0x7e03a8, 0xaa2395, 0xcc4778, 0xe66c5c, 0xf89540, 0xfdc527, 0xf0f921],
        [ColorMap.Inferno] = [0x000004, 0x210c4a, 0x57106e, 0x8a226a, 0xbc3754, 0xe45a31, 0xf98e09, 0xf9cb35, 0xfcffa4],
        [ColorMap.Cividis] = [0x00224e, 0x123570, 0x3b496c, 0x575d6d, 0x707173, 0x8a8678, 0xa59c74, 0xc3b369, 0xfee838],
        [ColorMap.Turbo] = [0x30123b, 0x4662d7, 0x36aaf9, 0x1ae4b6, 0x72fe5e, 0xc8ef34, 0xfaba39, 0xf66b19, 0xca2a04, 0x7a0403],
        [ColorMap.Jet] = [0x000080, 0x0000ff, 0x0080ff, 0x00ffff, 0x80ff80, 0xffff00, 0xff8000, 0xff0000, 0x800000],
        [ColorMap.Hot] = [0x0b0000, 0x800000, 0xff0000, 0xff8000, 0xffff00, 0xffffff],
        [ColorMap.Greys] = [0xffffff, 0xd0d0d0, 0x909090, 0x505050, 0x000000],
        [ColorMap.BlueWhiteRed] = [0x2166ac, 0x92c5de, 0xf7f7f7, 0xf4a582, 0xb2182b]
    };

    static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase) { ["black"] = "#000000", ["white"] = "#ffffff", ["grey"] = "#808080", ["gray"] = "#808080", ["red"] = "#ff0000", ["blue"] = "#0000ff", ["green"] = "#008000", ["orange"] = "#ff8000", ["yellow"] = "#ffff00", ["purple"] = "#800080" };

    /// <summary>A colour typed by the user: #rrggbb, #rgb or a simple name. Anything else gives the fallback.</summary>
    public static string Color(string text, string fallback)
    {
        text = text.Trim(); if (Names.TryGetValue(text, out var n)) return n;
        if (Regex.IsMatch(text, "^#?[0-9a-fA-F]{6}$")) return "#" + text.TrimStart('#').ToLowerInvariant();
        return Regex.IsMatch(text, "^#?[0-9a-fA-F]{3}$") ? "#" + string.Concat(text.TrimStart('#').ToLowerInvariant().Select(c => $"{c}{c}")) : fallback;
    }

    static double? Number(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;
    static double Within(double v, double lo, double hi) => double.IsFinite(v) ? Math.Clamp(v, lo, hi) : lo;

    static double[] Ticks(double lo, double hi, string step, int about)
    {
        if (Number(step) is not { } s || s <= 0 || (hi - lo) / s > 60) return Charts.Ticks(lo, hi, about);
        var t = new List<double>(); for (double v = Math.Ceiling(lo / s - 1e-9) * s; v <= hi + 1e-9 * s; v += s) t.Add(Math.Round(v / s) * s);
        return [.. t];
    }

    static (double Lo, double Hi) Range(string from, string to, double lo, double hi)
    {
        double a = Number(from) ?? lo, b = Number(to) ?? hi; return b > a ? (a, b) : (lo, hi);
    }

    static double Highest(Eem data)
    {
        double max = data.F.Cast<double>().Where(double.IsFinite).DefaultIfEmpty(1).Max(), top = Charts.Top(data);
        // A lone scatter spike should not flatten everything else.
        return max < 1.5 * top ? max : top;
    }

    /// <summary>What Make uses for the axis values that are left empty, so that an app can show it.</summary>
    public static Dictionary<string, double> Automatic(Eem data, PlotStyle s)
    {
        if (s.FillGaps) data = Fill(data);
        double top = Highest(data); if (top <= 0 || s.ScaleToOne) top = 1;
        double Step(string from, string to, double lo, double hi, int about) { var (a, b) = Range(from, to, lo, hi); var t = Charts.Ticks(a, b, about); return t.Length > 1 ? t[1] - t[0] : 0; }
        return new()
        {
            ["ExFrom"] = data.Ex[0], ["ExTo"] = data.Ex[^1], ["ExTick"] = Step(s.ExFrom, s.ExTo, data.Ex[0], data.Ex[^1], 5),
            ["EmFrom"] = data.Em[0], ["EmTo"] = data.Em[^1], ["EmTick"] = Step(s.EmFrom, s.EmTo, data.Em[0], data.Em[^1], 5),
            ["ZFrom"] = 0, ["ZTo"] = top, ["ZTick"] = Step(s.ZFrom, s.ZTo, 0, top, 4)
        };
    }

    /// <summary>Close gaps between measured points with straight lines along emission. The corner below the first Rayleigh line stays empty.</summary>
    public static Eem Fill(Eem e)
    {
        e = e.Clone();
        for (int k = 0; k < e.Ex.Length; k++)
            for (int j = 0, last = -1; j < e.Em.Length; j++)
            {
                if (!double.IsFinite(e.F[j, k])) continue;
                if (last >= 0) for (int q = last + 1; q < j; q++) { double t = (e.Em[q] - e.Em[last]) / (e.Em[j] - e.Em[last]); e.F[q, k] = e.F[last, k] * (1 - t) + e.F[j, k] * t; }
                last = j;
            }
        return e;
    }

    public static Figure Make(Eem data, string name, string unit, PlotStyle s)
    {
        const double pt = 96 / 72.0; double W = Within(s.WidthCm, 3, 60) / 2.54 * 96, H = Within(s.HeightCm, 3, 60) / 2.54 * 96;
        double fTitle = Within(s.TitleSize, 1, 72) * pt, fAxis = Within(s.AxisTitleSize, 1, 72) * pt, fTick = Within(s.TickSize, 1, 72) * pt, wAxis = Within(s.AxisWidth, 0, 20) * pt;
        string ink = Color(s.TextColor, "#000000"), axis = Color(s.AxisColor, "#191919"), grid = Color(s.GridColor, "#d0d0d0"), back = Color(s.Background, "#ffffff"), font = s.Font.Trim() == "" ? "Arial" : s.Font.Trim();
        if (s.FillGaps) data = Fill(data);
        double top = Highest(data);
        double unitScale = 1; if (s.ScaleToOne && top > 0) { unitScale = 1 / top; top = 1; unit = "scaled to 1"; }
        var (ex0, ex1) = Range(s.ExFrom, s.ExTo, data.Ex[0], data.Ex[^1]); var (em0, em1) = Range(s.EmFrom, s.EmTo, data.Em[0], data.Em[^1]); var (z0, z1) = Range(s.ZFrom, s.ZTo, 0, top > 0 ? top : 1);
        string Text(string t) => t.Replace("{name}", name).Replace("{unit}", unit);

        bool flat = s.Kind == PlotKind.Map2D, wire = s.Kind == PlotKind.Wireframe3D, swap = s.SwapAxes;
        int n = (int)Within(s.Detail, 10, 250); if (flat) n = Math.Min(250, n * 2);
        // The first direction (a) is excitation and the second (b) emission, unless they are swapped.
        var (a0, a1, b0, b1) = swap ? (em0, em1, ex0, ex1) : (ex0, ex1, em0, em1);
        var v = new double[n + 1, n + 1];
        for (int i = 0; i <= n; i++) for (int j = 0; j <= n; j++)
        {
            double a = a0 + (a1 - a0) * i / n, b = b0 + (b1 - b0) * j / n, q = (swap ? data.At(b, a) : data.At(a, b)) * unitScale;
            v[i, j] = double.IsFinite(q) ? Math.Clamp((q - z0) / (z1 - z0), 0, 1) : double.NaN;
        }

        int[] stops = s.Colors == ColorMap.Custom ? [.. s.CustomColors.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).Select(c => Color(c, "")).Where(c => c != "").Select(c => Convert.ToInt32(c[1..], 16))] : Maps[s.Colors];
        if (stops.Length < 2) stops = Maps[ColorMap.Blue]; if (s.ReverseColors) stops = [.. stops.Reverse()];
        int bands = (int)Within(s.ColorSteps, 0, 100);
        string Shade(double q, double light = 1)
        {
            if (bands > 1) q = Math.Min(bands - 1, Math.Floor(q * bands)) / (bands - 1);
            double p = Math.Clamp(q, 0, 1) * (stops.Length - 1); int i = Math.Min((int)p, stops.Length - 2); double f = p - i;
            int M(int sh) => (int)Math.Clamp((((stops[i] >> sh) & 255) * (1 - f) + ((stops[i + 1] >> sh) & 255) * f) * light, 0, 255);
            return $"#{M(16) << 16 | M(8) << 8 | M(0):x6}";
        }

        // ---- Where a point in the unit cube lands on the page
        double turn = (double.IsFinite(s.Rotation) ? s.Rotation : 0) * Math.PI / 180, sin = Math.Sin(turn), cos = Math.Cos(turn), tilt = Within(s.Tilt, 5, 85) * Math.PI / 180, tall = Within(s.Height, 0.05, 3), floor = s.FloorMap && !flat ? -0.4 : 0;
        double Depth(double x, double y) => (x - 0.5) * sin + (y - 0.5) * cos;
        (double X, double Y) Raw(double x, double y, double z) => ((x - 0.5) * cos - (y - 0.5) * sin, -(z * tall * Math.Cos(tilt) + Depth(x, y) * Math.Sin(tilt)));
        string title = Text(s.Title), aTitle = Text(swap ? s.EmTitle : s.ExTitle), bTitle = Text(swap ? s.ExTitle : s.EmTitle), zTitle = Text(s.ZTitle), barTitle = Text(s.ColorBarTitle);
        double digits = Ticks(z0, z1, s.ZTick, 4).Select(q => Charts.N(q).Length).DefaultIfEmpty(1).Max(); double bar = s.ColorBar ? fTick * (3.2 + 0.58 * digits) + (barTitle == "" ? 0 : fAxis * 1.6) : 0, edge = fTick * Math.Max(3.4, 1.4 + 0.58 * digits) + fAxis * 1.9;
        double left = edge + 4, right = W - bar - (flat ? fTick * 1.6 : edge * 0.75), upper = (title == "" ? 4 : fTitle * 1.9) + fTick * 0.7, lower = H - (flat ? fTick * 1.9 + fAxis * 1.7 + 4 : edge * 0.95);
        right = Math.Max(right, left + 20); lower = Math.Max(lower, upper + 20);
        var corners = (from x in new[] { 0.0, 1 } from y in new[] { 0.0, 1 } from z in new[] { floor, 1 } select Raw(x, y, z)).ToArray();
        double cx0 = corners.Min(c => c.X), cx1 = corners.Max(c => c.X), cy0 = corners.Min(c => c.Y), cy1 = corners.Max(c => c.Y), scale = Math.Min((right - left) / (cx1 - cx0), (lower - upper) / (cy1 - cy0)) * Within(s.Zoom, 0.2, 5);
        (double X, double Y) P(double x, double y, double z)
        {
            if (flat) return (left + x * (right - left), lower - y * (lower - upper));
            var r = Raw(x, y, z); return ((left + right) / 2 + (r.X - (cx0 + cx1) / 2) * scale, (upper + lower) / 2 + (r.Y - (cy0 + cy1) / 2) * scale);
        }

        return new Figure(W, H, g =>
        {
            if (!s.Transparent) g.Rect(0, 0, W, H, back);
            if (title != "") g.Label(W / 2, fTitle * 1.3, title, fTitle, ink, 0.5, s.BoldTitles, 0, font);
            double[] aTicks = Ticks(a0, a1, swap ? s.EmTick : s.ExTick, 5), bTicks = Ticks(b0, b1, swap ? s.ExTick : s.EmTick, 5), zTicks = Ticks(z0, z1, s.ZTick, 4);
            double A(double q) => (q - a0) / (a1 - a0); double B(double q) => (q - b0) / (b1 - b0); double Z(double q) => (q - z0) / (z1 - z0);
            void Join((double X, double Y) p, (double X, double Y) q, string color, double width) { if (width > 0) g.Line(p.X, p.Y, q.X, q.Y, color, width); }
            double xFar = sin > 0 ? 1 : 0, yFar = cos > 0 ? 1 : 0, xNear = 1 - xFar, yNear = 1 - yFar;

            // ---- Walls and grid behind the surface
            if (!flat && s.Box)
            {
                string wall = Color(s.WallColor, "#f7f7f7");
                foreach (var w in new[] { new[] { P(0, 0, floor), P(1, 0, floor), P(1, 1, floor), P(0, 1, floor) }, [P(xFar, 0, floor), P(xFar, 1, floor), P(xFar, 1, 1), P(xFar, 0, 1)], [P(0, yFar, floor), P(1, yFar, floor), P(1, yFar, 1), P(0, yFar, 1)] })
                    g.Quad(w, wall, grid, wAxis * 0.7, 1);
                if (s.GridLines)
                {
                    foreach (double q in aTicks) { Join(P(A(q), 0, floor), P(A(q), 1, floor), grid, wAxis * 0.6); Join(P(A(q), yFar, floor), P(A(q), yFar, 1), grid, wAxis * 0.6); }
                    foreach (double q in bTicks) { Join(P(0, B(q), floor), P(1, B(q), floor), grid, wAxis * 0.6); Join(P(xFar, B(q), floor), P(xFar, B(q), 1), grid, wAxis * 0.6); }
                    foreach (double q in zTicks) { Join(P(xFar, 0, Z(q)), P(xFar, 1, Z(q)), grid, wAxis * 0.6); Join(P(0, yFar, Z(q)), P(1, yFar, Z(q)), grid, wAxis * 0.6); }
                }
            }

            // ---- The data, from back to front
            int levels = (int)Within(s.ContourLines, 0, 50); string line = Color(s.ContourColor, "#000000"), mesh = Color(s.MeshColor, "#333333");
            double wLine = Within(s.ContourWidth, 0, 20) * pt, wMesh = Within(s.MeshWidth, 0, 20) * pt, opacity = Within(s.Opacity, 0.05, 1);
            var cells = (from i in Enumerable.Range(0, n) from j in Enumerable.Range(0, n) where double.IsFinite(v[i, j] + v[i + 1, j] + v[i, j + 1] + v[i + 1, j + 1]) orderby Depth((i + 0.5) / n, (j + 0.5) / n) descending select (I: i, J: j)).ToArray();
            void Lines(int i, int j, bool down)
            {
                Span<(int X, int Y)> c = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)];
                for (int l = 1; l <= levels; l++)
                {
                    double h = l / (levels + 1.0); (double X, double Y)? first = null;
                    for (int q = 0; q < 4; q++)
                    {
                        var (p, r) = (c[q], c[(q + 1) % 4]); double u = v[p.X, p.Y], w = v[r.X, r.Y]; if (u < h == w < h) continue;
                        double t = (h - u) / (w - u); var here = P((p.X + (r.X - p.X) * t) / n, (p.Y + (r.Y - p.Y) * t) / n, down ? floor : h);
                        if (first is { } f) { Join(f, here, line, wLine); first = null; } else first = here;
                    }
                }
            }
            if (flat || s.FloorMap)
            {
                foreach (var (i, j) in cells) { string c = Shade((v[i, j] + v[i + 1, j] + v[i, j + 1] + v[i + 1, j + 1]) / 4); g.Quad([P((double)i / n, (double)j / n, floor), P((i + 1.0) / n, (double)j / n, floor), P((i + 1.0) / n, (j + 1.0) / n, floor), P((double)i / n, (j + 1.0) / n, floor)], c, c, 0.4, 1); }
                if (levels > 0) foreach (var (i, j) in cells) Lines(i, j, true);
            }
            if (!flat) foreach (var (i, j) in cells)
            {
                double mean = (v[i, j] + v[i + 1, j] + v[i, j + 1] + v[i + 1, j + 1]) / 4, light = 1;
                if (s.Shading && !wire)
                {
                    double dx = (v[i + 1, j] + v[i + 1, j + 1] - v[i, j] - v[i, j + 1]) / 2 * n * tall, dy = (v[i, j + 1] + v[i + 1, j + 1] - v[i, j] - v[i + 1, j]) / 2 * n * tall;
                    // The light comes from the upper left of the page, so it turns with the view.
                    double lx = -0.5 * cos - 0.3 * sin, ly = 0.5 * sin - 0.3 * cos; light = 0.78 + 0.27 * (-dx * lx - dy * ly + 0.81) / Math.Sqrt(dx * dx + dy * dy + 1);
                }
                string c = Shade(mean, light); (double, double)[] q = [P((double)i / n, (double)j / n, v[i, j]), P((i + 1.0) / n, (double)j / n, v[i + 1, j]), P((i + 1.0) / n, (j + 1.0) / n, v[i + 1, j + 1]), P((double)i / n, (j + 1.0) / n, v[i, j + 1])];
                if (wire) g.Quad(q, s.Transparent ? "#ffffff" : back, c, Math.Max(wMesh, 0.3), opacity); else g.Quad(q, c, s.MeshLines && wMesh > 0 ? mesh : c, s.MeshLines && wMesh > 0 ? wMesh : opacity < 1 ? 0 : 0.4, opacity);
                if (levels > 0) Lines(i, j, false);
            }

            // ---- Axes, ticks and names
            double tick = fTick * 0.4; var placed = new List<(double X, double Y, double W)>();
            if (flat)
            {
                foreach (double q in aTicks) { var p = P(A(q), 0, 0); Join(p, (p.X, p.Y + tick), axis, wAxis); g.Label(p.X, p.Y + tick + fTick * 1.05, Charts.N(q), fTick, ink, 0.5, false, 0, font); }
                foreach (double q in bTicks) { var p = P(0, B(q), 0); Join(p, (p.X - tick, p.Y), axis, wAxis); g.Label(p.X - tick * 1.6, p.Y + fTick * 0.35, Charts.N(q), fTick, ink, 1, false, 0, font); }
                Join(P(0, 0, 0), P(1, 0, 0), axis, wAxis); Join(P(1, 0, 0), P(1, 1, 0), axis, wAxis); Join(P(1, 1, 0), P(0, 1, 0), axis, wAxis); Join(P(0, 1, 0), P(0, 0, 0), axis, wAxis);
                g.Label((left + right) / 2, lower + tick + fTick * 1.5 + fAxis * 1.1, aTitle, fAxis, ink, 0.5, s.BoldTitles, 0, font); g.Label(left - fTick * 3.1 - fAxis * 0.3, (upper + lower) / 2, bTitle, fAxis, ink, 0.5, s.BoldTitles, -90, font);
            }
            else
            {
                Side(P(0, yNear, floor), P(1, yNear, floor), P(0.5, yFar, floor), [.. aTicks.Select(q => (P(A(q), yNear, floor), Charts.N(q)))], aTitle);
                Side(P(xNear, 0, floor), P(xNear, 1, floor), P(xFar, 0.5, floor), [.. bTicks.Select(q => (P(xNear, B(q), floor), Charts.N(q)))], bTitle);
                var (zx, zy) = P(xFar, yNear, 0).X < P(xNear, yFar, 0).X ? (xFar, yNear) : (xNear, yFar);
                Join(P(zx, zy, 0), P(zx, zy, 1), axis, wAxis); double wide = 0;
                foreach (double q in zTicks) { var p = P(zx, zy, Z(q)); string t = Charts.N(q); wide = Math.Max(wide, t.Length * fTick * 0.55); Join(p, (p.X - tick, p.Y), axis, wAxis); g.Label(p.X - tick * 1.6, p.Y + fTick * 0.35, t, fTick, ink, 1, false, 0, font); }
                var mid = P(zx, zy, 0.5); g.Label(mid.X - tick * 1.6 - wide - fAxis * 0.5, mid.Y, zTitle, fAxis, ink, 0.5, s.BoldTitles, -90, font);
            }

            if (!s.ColorBar) return;
            double bw = fTick * 1.1, bx = W - bar + fTick * 0.6, bh = (lower - upper) * (flat ? 1 : 0.7), by = flat ? lower : (upper + lower + bh) / 2; int steps = bands > 1 ? bands : 128;
            for (int i = 0; i < steps; i++) g.Rect(bx, by - (i + 1) * bh / steps, bw, bh / steps + (i == 0 ? 0 : 0.6), Shade(bands > 1 ? (i + 0.5) / steps : i / (steps - 1.0)));
            foreach (double q in zTicks) { double y = by - Z(q) * bh; g.Line(bx + bw, y, bx + bw + tick, y, axis, Math.Max(wAxis, 0.3)); g.Label(bx + bw + tick * 1.6, y + fTick * 0.35, Charts.N(q), fTick, ink, 0, false, 0, font); }
            if (barTitle != "") g.Label(W - fAxis * 0.6, by - bh / 2, barTitle, fAxis, ink, 0.5, s.BoldTitles, -90, font);

            // One floor axis: line, ticks that point away from the box, and the name along the line.
            void Side((double X, double Y) p, (double X, double Y) q, (double X, double Y) inside, ((double X, double Y) At, string Text)[] ticks, string name)
            {
                if (p.X > q.X) (p, q) = (q, p); double lx = q.X - p.X, ly = q.Y - p.Y, len = Math.Max(1e-6, Math.Sqrt(lx * lx + ly * ly)), nx = -ly / len, ny = lx / len, mx = (p.X + q.X) / 2, my = (p.Y + q.Y) / 2;
                if ((mx - inside.X) * nx + (my - inside.Y) * ny < 0) { nx = -nx; ny = -ny; }
                Join(p, q, axis, wAxis); double wide = 0;
                foreach (var (at, text) in ticks)
                {
                    // Two axes meet in the front corner. The second number is left out there when it would touch the first.
                    double lw = text.Length * fTick * 0.55, lx0 = at.X + nx * (tick * 1.8 + lw / 2), ly0 = at.Y + ny * (tick * 1.8 + fTick * 0.45);
                    if (placed.Any(o => Math.Abs(o.X - lx0) < (o.W + lw) / 2 + fTick * 0.3 && Math.Abs(o.Y - ly0) < fTick)) { Join(at, (at.X + nx * tick, at.Y + ny * tick), axis, wAxis); continue; }
                    placed.Add((lx0, ly0, lw)); Number(at, text);
                }
                void Number((double X, double Y) at, string text)
                {
                    double w = text.Length * fTick * 0.55; wide = Math.Max(wide, Math.Abs(nx) * w + Math.Abs(ny) * fTick); Join(at, (at.X + nx * tick, at.Y + ny * tick), axis, wAxis);
                    g.Label(at.X + nx * (tick * 1.8 + w / 2), at.Y + ny * (tick * 1.8 + fTick * 0.45) + fTick * 0.35, text, fTick, ink, 0.5, false, 0, font);
                }
                double off = tick * 2.4 + wide + fAxis * 0.75; g.Label(mx + nx * off, my + ny * off + fAxis * 0.3, name, fAxis, ink, 0.5, s.BoldTitles, Math.Atan2(ly, lx) * 180 / Math.PI, font);
            }
        });
    }
}
