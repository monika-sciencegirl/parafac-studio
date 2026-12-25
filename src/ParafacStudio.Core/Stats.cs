namespace ParafacStudio.Core;

public static class Stats
{
    /// <summary>Quantile of a sorted array, with linear interpolation.</summary>
    public static double Quantile(double[] sorted, double q)
    {
        if (sorted.Length == 0) return double.NaN;
        double p = q * (sorted.Length - 1); int i = (int)p;
        return i + 1 < sorted.Length ? sorted[i] + (p - i) * (sorted[i + 1] - sorted[i]) : sorted[i];
    }

    public static double Sd(double[] v)
    {
        if (v.Length < 2) return double.NaN;
        double m = v.Average(); return Math.Sqrt(v.Sum(x => (x - m) * (x - m)) / (v.Length - 1));
    }

    public static double[] Ranks(double[] v)
    {
        var order = Enumerable.Range(0, v.Length).OrderBy(i => v[i]).ToArray(); var r = new double[v.Length];
        for (int i = 0; i < order.Length;)
        {
            int j = i; while (j + 1 < order.Length && v[order[j + 1]] == v[order[i]]) j++;
            for (int k = i; k <= j; k++) r[order[k]] = (i + j) / 2.0 + 1;
            i = j + 1;
        }
        return r;
    }

    public static double Pearson(double[] a, double[] b)
    {
        double ma = a.Average(), mb = b.Average(), ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Length; i++) { ab += (a[i] - ma) * (b[i] - mb); aa += (a[i] - ma) * (a[i] - ma); bb += (b[i] - mb) * (b[i] - mb); }
        return aa == 0 || bb == 0 ? double.NaN : ab / Math.Sqrt(aa * bb);
    }

    public static double Spearman(double[] a, double[] b) => Pearson(Ranks(a), Ranks(b));

    /// <summary>Two-sided p value of a Spearman correlation, from Fisher's z with the variance for ranks. Good for about 10 samples or more.</summary>
    public static double SpearmanP(double r, int n) => !double.IsFinite(r) || n < 6 ? double.NaN : Math.Abs(r) >= 1 ? 0 : ChiSquareTail(Math.Pow(Math.Atanh(r), 2) * (n - 3) / 1.06, 1);

    /// <summary>Benjamini-Hochberg adjusted p values (false discovery rate). NaN stays NaN.</summary>
    public static double[] Fdr(double[] p)
    {
        var order = Enumerable.Range(0, p.Length).Where(i => double.IsFinite(p[i])).OrderByDescending(i => p[i]).ToArray(); var q = new double[p.Length]; Array.Fill(q, double.NaN); double run = 1;
        for (int i = 0; i < order.Length; i++) q[order[i]] = run = Math.Min(run, p[order[i]] * order.Length / (order.Length - i));
        return q;
    }

    /// <summary>Kruskal-Wallis test with tie correction. Returns H and the chi-square p value.</summary>
    public static (double H, double P) KruskalWallis(double[] v, string[] group)
    {
        var r = Ranks(v); double n = v.Length;
        var g = group.Select((name, i) => (name, i)).GroupBy(x => x.name).ToList();
        double h = 12 / (n * (n + 1)) * g.Sum(q => Math.Pow(q.Sum(x => r[x.i]), 2) / q.Count()) - 3 * (n + 1);
        double ties = v.GroupBy(x => x).Sum(q => Math.Pow(q.Count(), 3) - q.Count());
        h /= 1 - ties / (n * n * n - n);
        return (h, ChiSquareTail(h, g.Count - 1));
    }

    /// <summary>P(X > x) for a chi-square variable with df degrees of freedom.</summary>
    public static double ChiSquareTail(double x, int df)
    {
        if (!(x > 0)) return 1;
        double a = df / 2.0, z = x / 2, lg = LogGamma(a);
        if (z < a + 1)
        {
            double t = 1 / a, s = t;
            for (int i = 1; i < 500 && t > s * 1e-15; i++) { t *= z / (a + i); s += t; }
            return 1 - s * Math.Exp(-z + a * Math.Log(z) - lg);
        }
        double b = z + 1 - a, c = 1e300, d = 1 / b, h = d;
        for (int i = 1; i < 500; i++)
        {
            double an = -i * (i - a); b += 2; d = 1 / (an * d + b); c = b + an / c; double q = d * c; h *= q;
            if (Math.Abs(q - 1) < 1e-14) break;
        }
        return h * Math.Exp(-z + a * Math.Log(z) - lg);
    }

    static double LogGamma(double x)          // exact for the half-integers used here
    {
        double s = 0; while (x > 1.25) { x -= 1; s += Math.Log(x); }
        return s + (Math.Abs(x - 0.5) < 1e-9 ? 0.5 * Math.Log(Math.PI) : 0);
    }

    /// <summary>Principal components of the standardised columns. Returns scores, loadings and % of variance.</summary>
    public static (double[,] Scores, double[,] Loadings, double[] Percent) Pca(double[,] x)
    {
        int n = x.GetLength(0), m = x.GetLength(1); var z = new double[n, m];
        for (int f = 0; f < m; f++) { var c = Grid.Column(x, f); double mu = c.Average(), sd = Sd(c); for (int i = 0; i < n; i++) z[i, f] = sd > 0 ? (c[i] - mu) / sd : 0; }
        var a = Parafac.Gram(z, m); var v = new double[m, m]; for (int i = 0; i < m; i++) v[i, i] = 1;
        for (int sweep = 0; sweep < 60; sweep++)      // Jacobi rotations
            for (int p = 0; p < m; p++) for (int q = p + 1; q < m; q++)
            {
                if (Math.Abs(a[p, q]) < 1e-14) continue;
                double th = (a[q, q] - a[p, p]) / (2 * a[p, q]), t = (th >= 0 ? 1 : -1) / (Math.Abs(th) + Math.Sqrt(th * th + 1)), c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                for (int k = 0; k < m; k++) { double u = a[k, p], w = a[k, q]; a[k, p] = c * u - s * w; a[k, q] = s * u + c * w; }
                for (int k = 0; k < m; k++) { double u = a[p, k], w = a[q, k]; a[p, k] = c * u - s * w; a[q, k] = s * u + c * w; }
                for (int k = 0; k < m; k++) { double u = v[k, p], w = v[k, q]; v[k, p] = c * u - s * w; v[k, q] = s * u + c * w; }
            }
        int[] o = [.. Enumerable.Range(0, m).OrderByDescending(i => a[i, i])]; double total = Enumerable.Range(0, m).Sum(i => a[i, i]);
        var load = new double[m, m]; var score = new double[n, m];
        for (int c = 0; c < m; c++) for (int i = 0; i < m; i++) load[i, c] = v[i, o[c]];
        for (int i = 0; i < n; i++) for (int c = 0; c < m; c++) for (int f = 0; f < m; f++) score[i, c] += z[i, f] * load[f, c];
        return (score, load, [.. o.Select(i => 100 * a[i, i] / total)]);
    }
}

public sealed record IndexInfo(string Name, string Formula, string Reading, string Source);

/// <summary>The optical indices that papers usually report next to PARAFAC.</summary>
public static class Indices
{
    /// <summary>Absorbance below this is not told apart from zero. Most spectrophotometers resolve 0.001.</summary>
    public const double AbsLimit = 0.003;

    public static readonly IndexInfo[] Fluorescence =
    [
        new("Peak B", "highest value, ex 270-280 / em 300-310", "Tyrosine-like", "Coble 2007"),
        new("Peak T", "highest value, ex 270-280 / em 330-350", "Tryptophan-like", "Coble 2007"),
        new("Peak N", "highest value, ex 275-285 / em 365-375", "Linked to recent plankton production", "Coble 2007"),
        new("Peak A", "highest value, ex 255-265 / em 400-460", "UV-excited humic-like", "Coble 2007"),
        new("Peak M", "highest value, ex 290-310 / em 370-410", "Marine or microbial humic-like", "Coble 2007"),
        new("Peak C", "highest value, ex 320-360 / em 420-460", "Visible humic-like", "Coble 2007"),
        new("T:C", "Peak T / Peak C", "Higher: more protein-like than humic-like material", "Coble 2007"),
        new("C:A", "Peak C / Peak A", "Falls when long-wavelength humic-like matter is lost, for example by light", "Coble 2007"),
        new("C:M", "Peak C / Peak M", "Higher: emission is shifted to longer wavelengths", "Coble 2007"),
        new("FI", "em 470 / em 520 at ex 370", "About 1.2: plant or soil source. About 1.8: microbial source", "Cory & McKnight 2005"),
        new("FI 450/500", "em 450 / em 500 at ex 370", "Older form of FI: about 1.4 plant or soil, about 1.9 microbial", "McKnight 2001"),
        new("BIX", "em 380 / em 430 at ex 310", "Above 1: freshly produced biological matter. Below 0.6: little of it", "Huguet 2009"),
        new("b:a", "em 380 / highest value of em 420-435 at ex 310", "Freshness index (beta:alpha). Higher: more recently produced matter", "Parlanti 2000"),
        new("HIX", "H / (L + H) at ex 254. H = area em 435-480, L = area em 300-345", "0 to 1. Higher: more humified", "Ohno 2002"),
        new("HIX (Zsolnay)", "H / L at ex 254", "Above about 10: strongly humified. Below about 4: weakly humified", "Zsolnay 1999"),
        new("FRI I %", "volume of ex 220-250 / em 290-330, scaled for its area", "Tyrosine-like proteins", "Chen 2003"),
        new("FRI II %", "volume of ex 220-250 / em 330-380", "Tryptophan-like proteins", "Chen 2003"),
        new("FRI III %", "volume of ex 220-250 / em 380-550", "Fulvic-like", "Chen 2003"),
        new("FRI IV %", "volume of ex 250-400 / em 290-380", "Microbial by-product-like", "Chen 2003"),
        new("FRI V %", "volume of ex 250-400 / em 380-550", "Humic-like", "Chen 2003"),
    ];

    public static readonly IndexInfo[] Absorption =
    [
        new("A254 (per cm)", "decadic absorbance at 254 nm / path length", "Amount of aromatic, UV-absorbing matter", "Helms 2008"),
        new("a254 (per m)", "2.303 x A254 / path length in m", "The same as an absorption coefficient", "Coble 2007"),
        new("a350 (per m)", "2.303 x A350 / path length in m", "Amount of coloured dissolved matter", "Helms 2008"),
        new("SUVA254", "A254 per m / DOC (L per mg C per m)", "Above 4: mostly aromatic. Below 3: mostly not. Needs DOC", "Weishaar 2003"),
        new("E2:E3", "A250 / A365", "Higher: smaller molecules, lower aromaticity", "Peuravuori & Pihlaja 1997"),
        new("E4:E6", "A465 / A665", "Lower: more condensed, larger humic matter", "Chen 1977"),
        new("E4:E6 (no baseline)", "A465 / A665 without the baseline correction", "Close to 1 means that particles or an offset, not colour, set the value", "Chen 1977"),
        new("S275-295 (per nm)", "slope of ln A, 275-295 nm", "Higher: smaller molecules", "Helms 2008"),
        new("S350-400 (per nm)", "slope of ln A, 350-400 nm", "Used for the slope ratio", "Helms 2008"),
        new("SR", "S275-295 / S350-400", "Below 1: larger, land-derived matter. Above 1: smaller or light-altered matter", "Helms 2008"),
        new("R2 S275-295", "fit of the line", "Quality of the slope", ""),
        new("R2 S350-400", "fit of the line", "Quality of the slope", ""),
    ];

    public static readonly IndexInfo[] All = [.. Fluorescence, .. Absorption];
    public static readonly string[] Names = [.. All.Select(i => i.Name)];

    /// <summary>All indices of one sample, in the order of Names, and a remark on values that are weak or were left empty.</summary>
    /// <param name="e">EEM from Corrections.ForIndices</param>
    /// <param name="abs">Corrected absorbance</param>
    /// <param name="absRaw">Absorbance after the blank, before the baseline</param>
    public static (double[] Values, string Note) For(Eem e, Spectrum? abs, Spectrum? absRaw, DataFile file, Settings o)
    {
        var notes = new List<string>(); double path = o.PathLengthCm, times = file.Dilution;
        double Peak(double exLo, double exHi, double emLo, double emHi)
        {
            double best = double.NaN;
            for (double x = exLo; x <= exHi; x += 1) for (double m = emLo; m <= emHi; m += 1) { double v = e.At(x, m); if (double.IsFinite(v) && !(v <= best)) best = v; }
            return best;
        }
        double Sum(double ex, double a, double b) { double s = 0; for (double m = a; m <= b; m++) s += e.At(ex, m) * (m == a || m == b ? 0.5 : 1); return s; }
        static double Ratio(double a, double b) => b > 0 && a >= 0 ? a / b : double.NaN;

        double noise = Noise(e); List<string> weak = [], lost = [];
        double Check(string name, double value, params double[] terms) { if (terms.Any(double.IsNaN)) return double.NaN; if (terms.Any(t => t <= noise)) { lost.Add(name); return double.NaN; } if (double.IsFinite(value) && terms.Any(t => t < 3 * noise)) weak.Add(name); return value; }

        double b0 = Peak(270, 280, 300, 310), t0 = Peak(270, 280, 330, 350), n0 = Peak(275, 285, 365, 375), a0 = Peak(255, 265, 400, 460), m0 = Peak(290, 310, 370, 410), c0 = Peak(320, 360, 420, 460);
        // A scan that ends just short of 520 nm still gives a usable FI. The remark says which wavelength was read.
        double far = 520; while (far > 515 && double.IsNaN(e.At(370, far))) far--;
        double f470 = e.At(370, 470), f520 = e.At(370, far), f450 = e.At(370, 450), f500 = e.At(370, 500);
        double b380 = e.At(310, 380), b430 = e.At(310, 430), bMax = Peak(310, 310, 420, 435), hi = Sum(254, 435, 480), lo = Sum(254, 300, 345);
        double fi = Check("FI", Ratio(f470, f520), f470, f520); if (far < 520 && double.IsFinite(fi)) notes.Add($"FI uses {far:0} nm instead of 520 nm");
        var values = new List<double> { b0, t0, n0, a0, m0, c0, Ratio(t0, c0), Ratio(c0, a0), Ratio(c0, m0), fi, Check("FI 450/500", Ratio(f450, f500), f450, f500),
            Check("BIX", Ratio(b380, b430), b380, b430), Check("b:a", Ratio(b380, bMax), b380, bMax), Check("HIX", hi + lo > 0 ? hi / (hi + lo) : double.NaN, (hi + lo) / 90), double.NaN };
        values[^1] = double.IsNaN(values[^2]) ? double.NaN : Ratio(hi, lo);
        values.AddRange(Regions(e));
        if (lost.Count > 0) notes.Add($"left empty, signal is not above the noise: {string.Join(", ", lost)}");
        if (weak.Count > 0) notes.Add($"weak signal, uncertain: {string.Join(", ", weak)}");

        if (abs == null) values.AddRange(Enumerable.Repeat(double.NaN, Absorption.Length));
        else
        {
            double A(double w) => abs.At(w) / path; static string Fit(double r) => double.IsNaN(r) ? "values at or below zero" : $"R2 {r:0.00}";
            double a254 = A(254) * times, a665 = abs.At(665), e46 = double.NaN; if (a665 >= AbsLimit) e46 = Ratio(abs.At(465), a665); else notes.Add("E4:E6 left empty, A665 is below detection");
            double e23 = double.NaN; if (abs.At(365) >= AbsLimit) e23 = Ratio(abs.At(250), abs.At(365)); else notes.Add("E2:E3 left empty, A365 is below detection");
            var (s1, r1) = abs.LogFit(275, 295); var (s2, r2) = abs.LogFit(350, 400); bool good = r1 >= o.MinSlopeR2 && r2 >= o.MinSlopeR2 && s1 < 0 && s2 < 0;
            if (!good) notes.Add($"SR left empty, a slope is not a clean exponential ({Fit(r1)} and {Fit(r2)})");
            values.AddRange([a254, 230.3 * a254, 230.3 * A(350) * times, file.Doc > 0 ? 100 * a254 / file.Doc : double.NaN, e23, e46, absRaw != null && absRaw.At(665) >= AbsLimit ? Ratio(absRaw.At(465), absRaw.At(665)) : double.NaN,
                -s1, -s2, good ? s1 / s2 : double.NaN, r1, r2]);
        }
        return ([.. values], string.Join("; ", notes));
    }

    /// <summary>Typical size of the noise, from jumps between neighbouring excitations.</summary>
    static double Noise(Eem e)
    {
        var jump = new List<double>();
        for (int j = 0; j < e.Em.Length; j++) for (int k = 1; k + 1 < e.Ex.Length; k++) { double v = e.F[j, k - 1] - 2 * e.F[j, k] + e.F[j, k + 1]; if (double.IsFinite(v)) jump.Add(Math.Abs(v) / Math.Sqrt(6)); }
        return jump.Count < 20 ? 0 : 1.4826 * Stats.Quantile([.. jump.Order()], 0.5);
    }

    /// <summary>
    /// Fluorescence regional integration (Chen 2003): the mean intensity of each of five regions, as a share of their sum.
    /// The mean over the usable cells is the volume divided by the area, so regions of different size, or cut by scatter, stay comparable.
    /// </summary>
    static double[] Regions(Eem e)
    {
        (double X0, double X1, double M0, double M1)[] box = [(220, 250, 290, 330), (220, 250, 330, 380), (220, 250, 380, 550), (250, 401, 290, 380), (250, 401, 380, 550)];
        var mean = box.Select(b =>
        {
            double s = 0; int n = 0; for (int j = 0; j < e.Em.Length; j++) for (int k = 0; k < e.Ex.Length; k++) if (e.Ex[k] >= b.X0 && e.Ex[k] < b.X1 && e.Em[j] >= b.M0 && e.Em[j] < b.M1 && e.Em[j] > e.Ex[k] && double.IsFinite(e.F[j, k])) { s += e.F[j, k]; n++; }
            return n < 30 ? double.NaN : s / n;
        }).ToArray();
        double all = mean.Sum(); return [.. mean.Select(v => all > 0 ? 100 * v / all : double.NaN)];
    }
}
