namespace ParafacStudio.Core;

/// <summary>Raw EEMs in, corrected and aligned EEMs out. Raw files are never changed.</summary>
public static class Corrections
{
    /// <summary>Inner filter correction, absorbance method: F * 10^((Aex + Aem) / 2), for a 1 cm cell.</summary>
    public static double InnerFilter(Eem e, Spectrum abs, double pathCm, Settings o)
    {
        double worst = 0;
        for (int j = 0; j < e.Em.Length; j++)
            for (int k = 0; k < e.Ex.Length; k++)
            {
                double a = (abs.At(e.Ex[k]) + abs.At(e.Em[j])) / pathCm;
                // The warning is about the wavelengths that the model uses.
                if (e.Ex[k] >= o.ExMin && e.Ex[k] <= o.ExMax && e.Em[j] >= o.EmMin && e.Em[j] <= o.EmMax) worst = Math.Max(worst, double.IsNaN(a) ? 0 : a);
                e.F[j, k] *= Math.Pow(10, a / 2);     // NaN when absorbance does not cover this wavelength
            }
        return worst;
    }

    public static void Subtract(Eem e, Eem blank)
    {
        for (int j = 0; j < e.Em.Length; j++)
            for (int k = 0; k < e.Ex.Length; k++) e.F[j, k] -= blank.At(e.Ex[k], e.Em[j]);
    }

    public static void Scale(Eem e, double s)
    {
        for (int j = 0; j < e.Em.Length; j++)
            for (int k = 0; k < e.Ex.Length; k++) e.F[j, k] *= s;
    }

    /// <summary>Water Raman peak area at 350 nm excitation, above a straight baseline.</summary>
    public static double RamanArea(Spectrum s, Settings o)
    {
        double a = s.At(o.RamanFrom), b = s.At(o.RamanTo);
        return s.Area(o.RamanFrom, o.RamanTo) - (a + b) / 2 * (o.RamanTo - o.RamanFrom);
    }

    /// <summary>The Raman line taken out of a blank EEM.</summary>
    public static Spectrum? RamanFromBlank(Eem blank, double ex)
    {
        if (ex < blank.Ex[0] || ex > blank.Ex[^1]) return null;
        return new Spectrum(blank.Name, blank.Em, [.. blank.Em.Select(m => blank.At(ex, m))]);
    }

    public static Eem Average(List<Eem> all)
    {
        if (all.Count == 1) return all[0];
        var r = all[0].Clone();
        for (int j = 0; j < r.Em.Length; j++)
            for (int k = 0; k < r.Ex.Length; k++) r.F[j, k] = all.Average(b => b.At(r.Ex[k], r.Em[j]));
        return r;
    }

    public enum Zone { Signal, Impossible, Rayleigh1, Raman1, Rayleigh2, Raman2 }

    /// <summary>Emission wavelength of the water Raman peak. The shift is about 3400 per cm.</summary>
    public static double RamanLine(double ex) => 1 / (1 / ex - 0.00034);

    /// <summary>All zones that a cell belongs to. Bands can overlap.</summary>
    public static IEnumerable<Zone> Zones(double ex, double em, Settings o)
    {
        double raman = RamanLine(ex);
        if (Math.Abs(em - ex) < o.Rayleigh1) yield return Zone.Rayleigh1; else if (em < ex) yield return Zone.Impossible;
        if (Math.Abs(em - 2 * ex) < o.Rayleigh2) yield return Zone.Rayleigh2;
        if (em > ex && Math.Abs(em - raman) < o.Raman1) yield return Zone.Raman1;
        if (Math.Abs(em - 2 * raman) < o.Raman2) yield return Zone.Raman2;
    }

    static BandFix FixOf(Zone z, Settings o) => z switch
    {
        Zone.Rayleigh1 => o.Rayleigh1Fix, Zone.Raman1 => o.Raman1Fix, Zone.Rayleigh2 => o.Rayleigh2Fix, Zone.Raman2 => o.Raman2Fix,
        Zone.Impossible => o.Impossible == ImpossibleFix.Keep ? BandFix.Keep : BandFix.Missing, _ => BandFix.Keep
    };

    /// <summary>True when the measured value of this cell must not be used.</summary>
    public static bool IsScatter(double ex, double em, Settings o) => o.RemoveScatter && Zones(ex, em, o).Any(z => FixOf(z, o) != BandFix.Keep);

    /// <summary>
    /// Cut out the scatter bands and the impossible region, bridge the bands that should be interpolated, then treat negative values.
    /// Only gaps with measured signal on both sides are bridged. Nothing is extrapolated. Returns the number of negative cells.
    /// </summary>
    public static int Clean(Eem e, Settings o)
    {
        int negative = 0;
        for (int k = 0; k < e.Ex.Length; k++)
        {
            bool[] bridge = new bool[e.Em.Length], blocked = new bool[e.Em.Length];
            if (o.RemoveScatter)
            {
                for (int j = 0; j < e.Em.Length; j++)
                {
                    var fixes = Zones(e.Ex[k], e.Em[j], o).Select(z => (z, Fix: FixOf(z, o))).Where(q => q.Fix != BandFix.Keep).ToList();
                    if (fixes.Count == 0) continue;
                    e.F[j, k] = double.NaN; blocked[j] = fixes.Any(q => q.Fix == BandFix.Missing); bridge[j] = !blocked[j];
                    if (o.Impossible == ImpossibleFix.Zero && fixes.Any(q => q.z == Zone.Impossible)) e.F[j, k] = 0;
                }
                Bridge(e, k, bridge, blocked);
            }
            for (int j = 0; j < e.Em.Length; j++)
                if (e.F[j, k] < 0) { negative++; if (o.Negatives != NegativeFix.Keep) e.F[j, k] = o.Negatives == NegativeFix.Zero ? 0 : double.NaN; }
        }
        return negative;
    }

    /// <summary>
    /// Fill gaps along emission with a shape-preserving cubic (PCHIP), which cannot overshoot the measured values.
    /// Up to three support points on each side, about 5 nm apart, keep noise next to the gap from bending the curve.
    /// </summary>
    static void Bridge(Eem e, int k, bool[] band, bool[] blocked)
    {
        int n = e.Em.Length;
        for (int j = 0; j < n; j++)
        {
            if (double.IsFinite(e.F[j, k])) continue;
            int end = j; while (end < n && !double.IsFinite(e.F[end, k])) end++;
            var left = Support(j - 1, -1); var right = Support(end, 1);
            if (left.Count > 0 && right.Count > 0 && Enumerable.Range(j, end - j).Any(q => band[q]))
            {
                int[] at = [.. left.AsEnumerable().Reverse(), .. right]; double[] x = [.. at.Select(q => e.Em[q])], y = [.. at.Select(q => e.F[q, k])];
                var v = Enumerable.Range(j, end - j).Select(q => blocked[q] ? double.NaN : Pchip(x, y, e.Em[q])).ToArray();
                for (int q = j; q < end; q++) e.F[q, k] = v[q - j];
            }
            j = end;
        }

        List<int> Support(int from, int dir)
        {
            var s = new List<int>();
            for (int q = from; q >= 0 && q < n && double.IsFinite(e.F[q, k]) && s.Count < 3; q += dir) if (s.Count == 0 || Math.Abs(e.Em[q] - e.Em[s[^1]]) >= 4.99) s.Add(q);
            return s;
        }
    }

    /// <summary>Piecewise cubic Hermite interpolation (Fritsch-Carlson slopes), inside the range of x.</summary>
    public static double Pchip(double[] x, double[] y, double at)
    {
        int n = x.Length; if (n == 1) return y[0];
        double H(int i) => x[i + 1] - x[i]; double D(int i) => (y[i + 1] - y[i]) / H(i);
        double Slope(int i)
        {
            if (n == 2) return D(0);
            if (i > 0 && i < n - 1)
            {
                double a = D(i - 1), b = D(i); if (a * b <= 0) return 0;
                double w1 = 2 * H(i) + H(i - 1), w2 = H(i) + 2 * H(i - 1); return (w1 + w2) / (w1 / a + w2 / b);
            }
            int p = i == 0 ? 0 : n - 2, q = i == 0 ? 1 : n - 3; double d = ((2 * H(p) + H(q)) * D(p) - H(p) * D(q)) / (H(p) + H(q));
            return d * D(p) <= 0 ? 0 : D(p) * D(q) <= 0 && Math.Abs(d) > 3 * Math.Abs(D(p)) ? 3 * D(p) : d;
        }
        int s = 0; while (s < n - 2 && at > x[s + 1]) s++;
        double h = H(s), t = (at - x[s]) / h, t2 = t * t, t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * y[s] + (t3 - 2 * t2 + t) * h * Slope(s) + (3 * t2 - 2 * t3) * y[s + 1] + (t3 - t2) * h * Slope(s + 1);
    }

    /// <summary>The EEM that optical indices are read from: 1 nm emission steps, each the mean of the points within the window, then cleaned.</summary>
    public static Eem ForIndices(Eem full, Settings o)
    {
        double lo = Math.Ceiling(full.Em[0]), hi = Math.Floor(full.Em[^1]); double[] em = [.. Enumerable.Range(0, (int)(hi - lo) + 1).Select(i => lo + i)];
        var e = new Eem { Name = full.Name, Group = full.Group, Ex = full.Ex, Em = em, F = new double[em.Length, full.Ex.Length] };
        if ((full.Em[^1] - full.Em[0]) / (full.Em.Length - 1) > o.IndexWindow / 2)      // too coarse for a mean: clean first, then read between the points
        {
            var c = full.Clone(); Clean(c, o); return c.Resample(full.Ex, em);
        }
        int a = 0, b = 0;
        for (int j = 0; j < em.Length; j++)
        {
            while (a < full.Em.Length && full.Em[a] < em[j] - o.IndexWindow - 1e-9) a++;
            while (b < full.Em.Length && full.Em[b] <= em[j] + o.IndexWindow + 1e-9) b++;
            for (int k = 0; k < full.Ex.Length; k++)
            {
                // Scatter points inside the window are left out of the mean.
                double s = 0; int n = 0; for (int q = a; q < b; q++) { double v = full.F[q, k]; if (double.IsFinite(v) && !IsScatter(full.Ex[k], full.Em[q], o)) { s += v; n++; } }
                e.F[j, k] = n > 0 ? s / n : b > a ? double.NaN : full.At(full.Ex[k], em[j]);
            }
        }
        Clean(e, o); return e;
    }

    /// <summary>Subtract the blank spectrum and, if asked, the flat offset at long wavelengths. Returns the offset that was removed.</summary>
    public static (Spectrum Result, double Offset) Absorbance(Spectrum s, Spectrum? blank, Settings o)
    {
        if (blank != null) { int[] keep = [.. Enumerable.Range(0, s.Wl.Length).Where(i => double.IsFinite(blank.At(s.Wl[i])))]; s = new(s.Name, [.. keep.Select(i => s.Wl[i])], [.. keep.Select(i => s.V[i] - blank.At(s.Wl[i]))]); }
        if (!o.AbsBaseline) return (s, 0);
        var tail = Enumerable.Range(0, s.Wl.Length).Where(i => s.Wl[i] >= o.AbsBaseFrom && s.Wl[i] <= o.AbsBaseTo).Select(i => s.V[i]).ToArray();
        if (tail.Length == 0) return (s, double.NaN);
        double off = tail.Average(); return (new(s.Name, s.Wl, [.. s.V.Select(v => v - off)]), off);
    }

    /// <summary>
    /// Some instrument software smooths a scan as if its end joined its start, so the Rayleigh peak at the start leaks into the last few nm.
    /// True when the last nm is far above the signal just before it, away from every scatter line.
    /// </summary>
    public static bool EndFault(Eem e, Settings o)
    {
        double end = e.Em[^1];
        for (int k = 0; k < e.Ex.Length; k++)
        {
            double x = e.Ex[k];
            if (x < o.ExMin || x > o.ExMax || end < x + 30 || Math.Abs(end - 2 * x) < 40 || Math.Abs(end - RamanLine(x)) < 30 || Math.Abs(end - 2 * RamanLine(x)) < 30) continue;
            double before = 0, last = 0;
            for (int j = 0; j < e.Em.Length; j++)
            {
                double v = Math.Abs(e.F[j, k]);
                if (e.Em[j] > end - 1.01) last = Math.Max(last, v); else if (e.Em[j] > end - 15 && e.Em[j] < end - 5) before = Math.Max(before, v);
            }
            if (before > 0 && last > 5 * before) return true;
        }
        return false;
    }

    public const double FaultWidth = 3;
    /// <summary>Empty the last few nm of a scan that has an end fault.</summary>
    public static void CutEnd(Eem e) { for (int j = 0; j < e.Em.Length; j++) if (e.Em[j] > e.Em[^1] - FaultWidth) for (int k = 0; k < e.Ex.Length; k++) e.F[j, k] = double.NaN; }

    /// <summary>
    /// Estimated share of noise in the variation of one EEM, from 0 to 1. Fluorescence changes smoothly from one excitation to the next,
    /// so whatever jumps between three neighbouring excitations is noise.
    /// </summary>
    public static double NoiseShare(Eem e)
    {
        var jump = new List<double>(); double sum = 0; int n = 0;
        for (int j = 0; j < e.Em.Length; j++)
            for (int k = 0; k < e.Ex.Length; k++)
            {
                double v = e.F[j, k]; if (!double.IsFinite(v)) continue; sum += v * v; n++;
                if (k > 0 && k + 1 < e.Ex.Length && double.IsFinite(e.F[j, k - 1] + e.F[j, k + 1])) jump.Add(Math.Abs(e.F[j, k - 1] - 2 * v + e.F[j, k + 1]) / Math.Sqrt(6));
            }
        if (jump.Count < 20 || !(sum > 0)) return 0;
        double sd = 1.4826 * Stats.Quantile([.. jump.Order()], 0.5); return Math.Min(1, sd * sd / (sum / n));
    }

    /// <summary>The wavelength grid that every sample shares, inside the chosen limits.</summary>
    public static (double[] Ex, double[] Em) CommonGrid(List<Eem> eems, Settings o)
    {
        double exLo = Math.Max(o.ExMin, eems.Max(e => e.Ex[0])), exHi = Math.Min(o.ExMax, eems.Min(e => e.Ex[^1]));
        double emLo = Math.Max(o.EmMin, eems.Max(e => e.Em[0])), emHi = Math.Min(o.EmMax, eems.Min(e => e.Em[^1]));
        // Use the coarsest sample as the template, so nothing is invented by upsampling.
        double[] ex = [.. eems.MinBy(e => e.Ex.Count(v => v >= exLo && v <= exHi))!.Ex.Where(v => v >= exLo - 1e-9 && v <= exHi + 1e-9)];
        double[] em = [.. eems.MinBy(e => e.Em.Count(v => v >= emLo && v <= emHi))!.Em.Where(v => v >= emLo - 1e-9 && v <= emHi + 1e-9)];
        if (o.EmStep > 0 && em.Length > 1)
        {
            var g = new List<double>();
            for (double w = em[0]; w <= em[^1] + 1e-9; w += o.EmStep) g.Add(w);
            em = [.. g];
        }
        if (ex.Length < 5 || em.Length < 10)
            throw new InvalidOperationException("The samples share too few wavelengths inside the chosen limits. Widen the limits in the Correct step, or remove the sample that was measured over a different range.");
        return (ex, em);
    }
}
