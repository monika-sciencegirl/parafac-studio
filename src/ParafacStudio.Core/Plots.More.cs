using System.Globalization;
using System.Text.RegularExpressions;

namespace ParafacStudio.Core;

/// <summary>Charts for corrections, residuals, validation and trends.</summary>
public static partial class Charts
{
    /// <summary>Blue below zero, light grey at zero, red above zero.</summary>
    static int Diverge(double q)
    {
        int[] r = q < 0 ? [0xf0efec, 0x9ec5f4, 0x3987e5, 0x184f95] : [0xf0efec, 0xf3aaa9, 0xe34948, 0x8f1f1f]; double p = Math.Round(Math.Abs(q) * 8) / 8 * 3; int i = Math.Min((int)p, 2); double f = p - i;
        int M(int sh) => (int)(((r[i] >> sh) & 255) * (1 - f) + ((r[i + 1] >> sh) & 255) * f);
        return M(16) << 16 | M(8) << 8 | M(0);
    }

    /// <summary>One sample after every correction. The colour scale follows the fluorescence, so scatter runs off the scale instead of hiding everything else.</summary>
    public static Figure Stages(List<(string Name, Eem Data)> stages, Settings o, int per = 3)
    {
        int rows = (stages.Count + per - 1) / per; var all = new Settings();
        double[] top = [.. stages.Select(q =>
        {
            var e = q.Data; var v = new List<double>(); int step = Math.Max(1, e.Em.Length / 300);
            for (int j = 0; j < e.Em.Length; j += step) for (int k = 0; k < e.Ex.Length; k++) if (e.Ex[k] >= o.ExMin && double.IsFinite(e.F[j, k]) && !Corrections.Zones(e.Ex[k], e.Em[j], all).Any()) v.Add(e.F[j, k]);
            return v.Count == 0 ? Top(e) : Math.Max(Stats.Quantile([.. v.Order()], 0.995), 1e-12);
        })];
        return new Figure(Math.Min(per, stages.Count) * 310, rows * 270, s => { for (int i = 0; i < stages.Count; i++) Map(s, 52 + i % per * 310, 32 + i / per * 270, 200, 185, stages[i].Data, $"{i + 1}  {stages[i].Name}", top[i]); });
    }

    /// <summary>Data, model and signed residual of one sample. The residual has its own scale, so that weak patterns can be seen.</summary>
    public static Figure Residual(Tensor t, ModelResult m, int sample, Eem data, int per = 3)
    {
        Eem model = data.Clone(), rest = data.Clone();
        for (int j = 0; j < t.J; j++) for (int k = 0; k < t.K; k++) { double v = 0; for (int f = 0; f < m.R; f++) v += m.Fit.A[sample, f] * t.Norm[sample] * m.Fit.B[j, f] * m.Fit.C[k, f]; model.F[j, k] = double.IsFinite(data.F[j, k]) ? v : double.NaN; rest.F[j, k] = data.F[j, k] - v; }
        double top = Top(data); var size = rest.F.Cast<double>().Where(double.IsFinite).Select(Math.Abs).Order().ToArray(); double r = Math.Max(Stats.Quantile(size, 0.995), 1e-12);
        double X(int i) => 52 + i % per * 310; double Y(int i) => 32 + i / per * 270;
        return new Figure(Math.Min(per, 3) * 310, (3 + per - 1) / per * 270, s => { Map(s, X(0), Y(0), 200, 185, data, "Data", top); Map(s, X(1), Y(1), 200, 185, model, "Model", top); Map(s, X(2), Y(2), 200, 185, rest, "Residual (data - model)", r, true, true); });
    }

    /// <summary>Spectra from the six split halves on top of each other, one panel per component.</summary>
    public static Figure SplitOverlay(Tensor t, ModelResult m, int per = 3)
    {
        int rows = (m.R + per - 1) / per;
        return new Figure(Math.Max(450, Math.Min(per, m.R) * 310), rows * 220 + 24, s =>
        {
            s.Line(48, 10, 66, 10, Series[0], 2); s.Text(71, 14, "Excitation", 12, Ink); s.Line(150, 10, 168, 10, Series[1], 2); s.Text(173, 14, "Emission", 12, Ink); s.Text(246, 14, "Thin: six halves. Thick: all samples", 12, Soft);
            double lo = Math.Min(t.Ex[0], t.Em[0]), hi = Math.Max(t.Ex[^1], t.Em[^1]);
            for (int f = 0; f < m.R; f++)
            {
                double x = 36 + f % per * 310, y = 52 + f / per * 220, w = 250, h = 140; double X(double v) => x + (v - lo) / (hi - lo) * w;
                s.Text(x, y - 8, $"C{f + 1}", 13, Ink, 0, true); s.Line(x, y + h, x + w, y + h, Hair); foreach (double q in Ticks(lo, hi, 5)) s.Text(X(q), y + h + 15, N(q), 11, Soft, 0.5); s.Text(x + w / 2, y + h + 30, "Wavelength (nm)", 11, Soft, 0.5);
                foreach (var (fit, thick) in m.Halves.Select(q => (q.Fit, 0.9)).Append((m.Fit, 2.2))) { One(t.Ex, fit.C, Series[0], thick); One(t.Em, fit.B, Series[1], thick); }
                void One(double[] wl, double[,] l, string color, double width) { double top = Grid.Column(l, f).Max(); if (top > 0) s.Path([.. wl.Select((v, i) => (X(v), y + h - l[i, f] / top / 1.05 * h))], color, width); }
            }
        });
    }

    /// <summary>Which wavelengths steer the model, and where each model leaves signal unexplained.</summary>
    public static Figure Wavelengths(Tensor t, List<ModelResult> all, ModelResult m, int per = 2)
    {
        var near = all.Where(q => Math.Abs(q.R - m.R) <= 1).ToList();
        bool wide = per > 1; double right = wide ? 532 : 52, second = wide ? 40 : 250, key = wide ? 250 : 460, third = wide ? 290 : 500, fourth = wide ? 290 : 710;
        return new Figure(wide ? 960 : 480, wide ? 500 : 920, s =>
        {
            Panel(52, 40, "Leverage, excitation", t.Ex, [(m.LeverageEx, Series[0], "")]); Panel(right, second, "Leverage, emission", t.Em, [(m.LeverageEm, Series[0], "")]);
            Panel(52, third, "Unexplained signal, excitation (% of all signal)", t.Ex, [.. near.Select(q => (q.ErrorEx, Color(q), q.R.ToString()))]); Panel(right, fourth, "Unexplained signal, emission (% of all signal)", t.Em, [.. near.Select(q => (q.ErrorEm, Color(q), q.R.ToString()))]);
            for (int i = 0; i < near.Count; i++) { s.Line(52 + i * 130, key, 70 + i * 130, key, Color(near[i]), 2); s.Text(76 + i * 130, key + 4, near[i].R + " components", 12, Ink); }
            string Color(ModelResult q) => Series[q.R == m.R ? 0 : q.R < m.R ? 1 : 2];
            void Panel(double x, double y, string title, double[] wl, List<(double[] V, string Color, string Name)> lines)
            {
                const double w = 380, h = 145; double top = Math.Max(lines.Max(l => l.V.Max()) * 1.08, 1e-9); double X(double v) => x + (v - wl[0]) / (wl[^1] - wl[0]) * w; double Y(double v) => y + h - v / top * h;
                s.Text(x, y - 12, title, 13, Ink, 0, true); foreach (double q in Ticks(0, top, 4)) { s.Line(x, Y(q), x + w, Y(q), Hair); s.Text(x - 6, Y(q) + 4, N(q), 11, Soft, 1); }
                foreach (double q in Ticks(wl[0], wl[^1], 6)) s.Text(X(q), y + h + 16, N(q), 11, Soft, 0.5); s.Text(x + w / 2, y + h + 32, "Wavelength (nm)", 11, Soft, 0.5);
                foreach (var l in lines) s.Path([.. wl.Select((v, i) => (X(v), Y(l.V[i])))], l.Color);
            }
        });
    }

    /// <summary>Spearman correlations of components with optical indices. A dot marks an adjusted p value below 0.05.</summary>
    public static Figure Correlations(string[] rows, string[] cols, double[,] r, double[,] q)
    {
        const double cell = 46, high = 24, left = 150, topY = 26; return new Figure(left + cols.Length * cell + 190, topY + rows.Length * high + 16, s =>
        {
            for (int c = 0; c < cols.Length; c++) s.Text(left + (c + 0.5) * cell, 16, cols[c], 12, Ink, 0.5, true);
            for (int i = 0; i < rows.Length; i++)
            {
                double y = topY + i * high; s.Text(left - 8, y + 16, rows[i], 11, Ink, 1);
                for (int c = 0; c < cols.Length; c++)
                {
                    double v = r[i, c]; string fill = double.IsFinite(v) ? "#" + Diverge(v).ToString("x6") : "#ffffff"; s.Rect(left + c * cell, y, cell - 2, high - 2, fill, $"{rows[i]} and {cols[c]}: {N(v)}, adjusted p {N(q[i, c])}");
                    s.Text(left + (c + 0.5) * cell - 1, y + 15, double.IsFinite(v) ? v.ToString("0.00", CultureInfo.InvariantCulture) + (q[i, c] < 0.05 ? " •" : "") : "n/a", 10.5, double.IsFinite(v) && Math.Abs(v) > 0.6 ? "#ffffff" : Ink, 0.5);
                }
            }
            double lx = left + cols.Length * cell + 24; for (int i = 0; i < 17; i++) s.Rect(lx, topY + i * 6, 12, 6.5, "#" + Diverge(1 - i / 8.0).ToString("x6"));
            s.Text(lx + 18, topY + 8, "1", 11, Soft); s.Text(lx + 18, topY + 55, "0", 11, Soft); s.Text(lx + 18, topY + 102, "-1", 11, Soft); s.Text(lx, topY + 122, "• adjusted p < 0.05", 11, Soft);
        });
    }

    /// <summary>Time in hours at the end of a sample name, such as ABC_30MIN or S1_2d. NaN when there is none.</summary>
    public static double Hours(string name)
    {
        var m = Regex.Match(name.Trim('_', ' '), @"(?:^|[_\s\-])(\d+(?:\.\d+)?)\s*(min|mins|m|h|hr|hrs|d|day|days)$", RegexOptions.IgnoreCase); if (!m.Success) return double.NaN;
        return double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * (char.ToLowerInvariant(m.Groups[2].Value[0]) switch { 'm' => 1 / 60.0, 'd' => 24, _ => 1 });
    }

    /// <summary>Fmax against time, one panel per group. Returns null when the names hold no time series.</summary>
    public static Figure? Trends(double[] hours, string[] groups, double[,] fmax, string unit)
    {
        var sets = groups.Distinct().Select(g => (Name: g, Rows: Enumerable.Range(0, groups.Length).Where(i => groups[i] == g && hours[i] > 0).OrderBy(i => hours[i]).ToArray())).Where(g => g.Rows.Select(i => hours[i]).Distinct().Count() >= 4).ToList();
        if (sets.Count == 0) return null; int r = fmax.GetLength(1); const int per = 4; int rows = (sets.Count + per - 1) / per; var used = sets.SelectMany(g => g.Rows).ToList();
        double t0 = Math.Log10(used.Min(i => hours[i])), t1 = Math.Log10(used.Max(i => hours[i]));
        (double H, string Name)[] marks = [(1 / 60.0, "1 min"), (1 / 6.0, "10 min"), (1, "1 h"), (10, "10 h"), (100, "100 h"), (1000, "1000 h")];
        return new Figure(40 + Math.Min(per, sets.Count) * 235, 40 + rows * 200, s =>
        {
            for (int f = 0; f < r; f++) { s.Line(50 + f * 60, 12, 68 + f * 60, 12, Series[f], 2); s.Text(73 + f * 60, 16, $"C{f + 1}", 12, Ink); } s.Text(60 + r * 60, 16, $"Fmax ({unit}) against time, logarithmic time axis. Each group has its own Fmax scale.", 12, Soft);
            for (int g = 0; g < sets.Count; g++)
            {
                double top = Math.Max(sets[g].Rows.Max(i => Enumerable.Range(0, r).Max(f => fmax[i, f])) * 1.05, 1e-9), x = 50 + g % per * 235, y = 56 + g / per * 200, w = 185, h = 118; double X(double v) => x + 6 + (Math.Log10(v) - t0) / Math.Max(t1 - t0, 1e-9) * (w - 12); double Y(double v) => y + h - v / top * h;
                s.Text(x, y - 8, sets[g].Name == "" ? "All samples" : sets[g].Name, 13, Ink, 0, true); foreach (double q in Ticks(0, top, 4)) { s.Line(x, Y(q), x + w, Y(q), Hair); s.Text(x - 6, Y(q) + 4, N(q), 11, Soft, 1); }
                foreach (var (at, name) in marks) if (Math.Log10(at) >= t0 - 1e-9 && Math.Log10(at) <= t1 + 1e-9) s.Text(X(at), y + h + 16, name, 11, Soft, 0.5);
                for (int f = 0; f < r; f++) { s.Path([.. sets[g].Rows.Select(i => (X(hours[i]), Y(fmax[i, f])))], Series[f]); foreach (int i in sets[g].Rows) s.Dot(X(hours[i]), Y(fmax[i, f]), 4, Series[f], $"{sets[g].Name}, {hours[i]:0.##} h, C{f + 1}: {N(fmax[i, f])} {unit}"); }
            }
        });
    }
}
