namespace ParafacStudio.Core;

public sealed record SplitTest(string Name, double MinEx, double MinEm, bool Passed);

/// <summary>Everything known about one number of components.</summary>
public sealed class ModelResult
{
    public int R;
    public Fit Fit = null!;
    public int Starts, StartsAgreeing;
    public double Explained, CoreConsistency, MaxSimilarity;
    public List<SplitTest> Splits = [];
    public int SplitsPassed => Splits.Count(s => s.Passed);
    /// <summary>The same three tests, with the samples divided in other ways. Only filled for models that could be recommended.</summary>
    public List<List<SplitTest>> MoreSplits = [];
    /// <summary>In how many ways the samples were divided.</summary>
    public int Divisions => Splits.Count == 0 ? 0 : 1 + MoreSplits.Count;
    /// <summary>In how many of these ways at least this many of the three tests passed.</summary>
    public int DivisionsPassed(int tests) => Splits.Count == 0 ? 0 : MoreSplits.Append(Splits).Count(d => d.Count(s => s.Passed) >= tests);
    /// <summary>A result that depends on how the samples happen to be divided is not firm, so at least 80 % of the ways must agree.</summary>
    public bool Holds(int tests) => tests <= 0 || Divisions > 0 && DivisionsPassed(tests) >= 0.8 * Divisions - 1e-9;
    /// <summary>Drop in unexplained variation compared with one component fewer, in percent.</summary>
    public double Gain = double.NaN;
    public double[,] Fmax = null!;                 // samples x components, in the units of the data
    public double[] Leverage = [], RelativeError = [];
    public double[] ExMax = [], EmMax = [];
    /// <summary>Size of the residual in the unit of the data: root mean square, mean and largest absolute difference, and the root mean square in percent of the mean signal.</summary>
    public double Rmse, Mae, MaxError, RmsePercent;
    /// <summary>RMSE of samples that were left out when the spectra were fitted (from the split halves). NaN when there are none.</summary>
    public double NewRmse = double.NaN;
    public double[] SampleRmse = [], SampleMaxError = [];
    /// <summary>The six split halves, with components in the order of this model.</summary>
    public List<(string Name, Fit Fit)> Halves = [];
    /// <summary>Influence of each wavelength on the model, from 0 to 1.</summary>
    public double[] LeverageEx = [], LeverageEm = [];
    /// <summary>Unexplained signal at each wavelength, as a share of all signal in percent.</summary>
    public double[] ErrorEx = [], ErrorEm = [];
    // Filled for the selected model only:
    public double[] StabilityEx = [], StabilityEm = [];
    public double[,]? ExLow, ExHigh, EmLow, EmHigh, FmaxSd;
}

public static class Validation
{
    /// <summary>Tucker congruence: 1 = same shape. Scale does not matter.</summary>
    public static double Tcc(double[] a, double[] b)
    {
        double ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Length; i++) { ab += a[i] * b[i]; aa += a[i] * a[i]; bb += b[i] * b[i]; }
        return aa == 0 || bb == 0 ? 0 : ab / Math.Sqrt(aa * bb);
    }

    /// <summary>
    /// Components whose emission or excitation sits almost entirely in one wavelength step. Fluorescence is broad,
    /// so such a needle comes from scatter, a spike or a fault at the end of a scan.
    /// </summary>
    public static int[] Needles(Fit m) => [.. Enumerable.Range(0, m.R).Where(f => new[] { m.B, m.C }.Any(s =>
    {
        var v = Grid.Column(s, f); double all = v.Sum(q => q * q), top = v.Max();
        return v.Length >= 15 && all > 0 && top * top > 0.6 * all;
    }))];

    /// <summary>Pair the components of two models. Returns, for each component of x, its partner in y.</summary>
    public static int[] Match(Fit x, Fit y)
    {
        int r = x.R; var map = new int[r]; Array.Fill(map, -1); var used = new bool[r];
        var pairs = from f in Enumerable.Range(0, r) from g in Enumerable.Range(0, r)
                    orderby Tcc(Grid.Column(x.B, f), Grid.Column(y.B, g)) * Tcc(Grid.Column(x.C, f), Grid.Column(y.C, g)) descending
                    select (f, g);
        foreach (var (f, g) in pairs) if (map[f] < 0 && !used[g]) { map[f] = g; used[g] = true; }
        return map;
    }

    /// <summary>
    /// Does each spectrum look like that of a real fluorophore? The four signs are those of Murphy et al. (2013), "Visualise spectral loadings".
    /// </summary>
    public static List<(int Component, string What)> SpectralSense(Tensor t, Fit m)
    {
        var list = new List<(int, string)>();
        for (int f = 0; f < m.R; f++)
        {
            double[] ex = Scaled(m.C, f), em = Scaled(m.B, f);
            // 1. Excitation and emission overlap by less than about 50 nm. A tenth of the maximum marks where a spectrum begins and ends.
            double exEnd = t.Ex[Array.FindLastIndex(ex, v => v >= 0.1)], emStart = t.Em[Array.FindIndex(em, v => v >= 0.1)];
            if (exEnd - emStart > 50) list.Add((f, $"excitation and emission overlap by {exEnd - emStart:0} nm (usually below 50)"));
            // Light at twice the excitation wavelength or beyond is 2nd-order scatter and not fluorescence.
            double exTop = t.Ex[Array.IndexOf(ex, ex.Max())], emTop = t.Em[Array.IndexOf(em, em.Max())];
            if (emTop >= 2 * exTop) list.Add((f, $"its emission peak ({emTop:0} nm) is at or above twice its excitation peak ({exTop:0} nm), which points to 2nd-order scatter"));
            // 2. One emission peak.
            var peaks = Peaks(em, 0.1); if (peaks.Count > 1) list.Add((f, $"{peaks.Count} separate emission peaks ({string.Join(", ", peaks.Select(p => $"{t.Em[p]:0}"))} nm), and a fluorophore has one"));
            // 3. Some excitation between two excitation peaks.
            var bands = Peaks(ex, 0.1); for (int i = 1; i < bands.Count; i++) if (ex[bands[i - 1]..bands[i]].Min() < 0.01) list.Add((f, $"no excitation at all between its peaks at {t.Ex[bands[i - 1]]:0} and {t.Ex[bands[i]]:0} nm"));
            // 4. No abrupt change over a short distance.
            foreach (var (name, wl, v) in new[] { ("excitation", t.Ex, ex), ("emission", t.Em, em) })
            {
                int at = Enumerable.Range(1, v.Length - 1).MaxBy(i => Math.Abs(v[i] - v[i - 1])); double step = Math.Abs(v[at] - v[at - 1]);
                if (step > Math.Max(0.35, 0.08 * (wl[at] - wl[at - 1]))) list.Add((f, $"the {name} spectrum jumps by {100 * step:0} % between {wl[at - 1]:0} and {wl[at]:0} nm"));
            }
        }
        return list;
        static double[] Scaled(double[,] s, int f) { var v = Grid.Column(s, f); double top = v.Max(); return top > 0 ? [.. v.Select(q => q / top)] : v; }
    }

    /// <summary>Local maxima that rise by at least "depth" above the valley on their lower side.</summary>
    public static List<int> Peaks(double[] v, double depth)
    {
        var found = new List<int>(); int top = 0, low = 0; bool rising = true;
        for (int i = 1; i < v.Length; i++)
        {
            if (rising) { if (v[i] > v[top]) top = i; else if (v[i] < v[top] - depth) { found.Add(top); low = i; rising = false; } }
            else if (v[i] < v[low]) low = i; else if (v[i] > v[low] + depth) { top = i; rising = true; }
        }
        if (rising && v[top] >= depth && (found.Count == 0 || v[top] > v[low] + depth)) found.Add(top);
        return found;
    }

    /// <summary>Core consistency (CORCONDIA). Cells that are missing are filled with the model.</summary>
    public static double CoreConsistency(Tensor t, Fit m)
    {
        int r = m.R; var data = t.Filled(m);
        if (r == 1) return 100;
        double[,] a = (double[,])m.A.Clone(), b = (double[,])m.B.Clone(), c = (double[,])m.C.Clone();
        for (int f = 0; f < r; f++)          // spread the size evenly over the three modes
        {
            double n = Math.Sqrt(Grid.Column(a, f).Sum(v => v * v)); if (n == 0) return 0;
            double q = Math.Cbrt(n);
            for (int i = 0; i < t.I; i++) a[i, f] *= q / n;
            for (int j = 0; j < t.J; j++) b[j, f] *= q;
            for (int k = 0; k < t.K; k++) c[k, f] *= q;
        }
        double[,]? pa = Pinv(a), pb = Pinv(b), pc = Pinv(c);
        if (pa == null || pb == null || pc == null) return 0;
        // First squeeze the sample mode, then emission, then excitation.
        var g1 = new double[r, t.J, t.K];
        var ata = new double[r, r];          // pa * a, equal to identity
        for (int f = 0; f < r; f++) for (int g = 0; g < r; g++) for (int i = 0; i < t.I; i++) ata[f, g] += pa[f, i] * a[i, g];
        for (int f = 0; f < r; f++)
        {
            for (int j = 0; j < t.J; j++) for (int k = 0; k < t.K; k++) { double v = 0; for (int g = 0; g < r; g++) v += ata[f, g] * b[j, g] * c[k, g]; g1[f, j, k] = v; }
            for (int p = 0; p < t.P; p++) { double v = 0; for (int i = 0; i < t.I; i++) v += pa[f, i] * data[i * t.P + p]; g1[f, t.Jp[p], t.Kp[p]] = v; }
        }
        double err = 0;
        for (int f = 0; f < r; f++)
        {
            var g2 = new double[r, t.K];
            for (int g = 0; g < r; g++) for (int j = 0; j < t.J; j++) for (int k = 0; k < t.K; k++) g2[g, k] += pb[g, j] * g1[f, j, k];
            for (int g = 0; g < r; g++) for (int h = 0; h < r; h++)
            {
                double v = 0; for (int k = 0; k < t.K; k++) v += pc[h, k] * g2[g, k];
                double ideal = f == g && g == h ? 1 : 0; err += (v - ideal) * (v - ideal);
            }
        }
        return 100 * (1 - err / r);
    }

    static double[,]? Pinv(double[,] m)
    {
        int n = m.GetLength(0), r = m.GetLength(1);
        var inv = Invert(Parafac.Gram(m, r));
        if (inv == null) return null;
        var p = new double[r, n];
        for (int f = 0; f < r; f++) for (int i = 0; i < n; i++) for (int g = 0; g < r; g++) p[f, i] += inv[f, g] * m[i, g];
        return p;
    }

    public static double[,]? Invert(double[,] src)
    {
        int n = src.GetLength(0); var a = (double[,])src.Clone(); var v = new double[n, n];
        for (int i = 0; i < n; i++) v[i, i] = 1;
        double scale = 0; foreach (double q in a) scale = Math.Max(scale, Math.Abs(q));
        for (int c = 0; c < n; c++)
        {
            int p = c; for (int i = c + 1; i < n; i++) if (Math.Abs(a[i, c]) > Math.Abs(a[p, c])) p = i;
            if (Math.Abs(a[p, c]) <= 1e-13 * scale) return null;
            for (int j = 0; j < n; j++) { (a[c, j], a[p, j]) = (a[p, j], a[c, j]); (v[c, j], v[p, j]) = (v[p, j], v[c, j]); }
            double d = a[c, c]; for (int j = 0; j < n; j++) { a[c, j] /= d; v[c, j] /= d; }
            for (int i = 0; i < n; i++) if (i != c && a[i, c] != 0) { double q = a[i, c]; for (int j = 0; j < n; j++) { a[i, j] -= q * a[c, j]; v[i, j] -= q * v[c, j]; } }
        }
        return v;
    }

    /// <summary>
    /// Split-half analysis, S4C6T3 design: four splits, six halves, three tests.
    /// Each test compares two halves that share no sample. Similarity must reach the threshold for excitation and emission.
    /// </summary>
    public static List<SplitTest> SplitHalf(Tensor t, int r, Settings o, CancellationToken stop = default, List<(string, Fit)>? halves = null, List<int[]>? left = null)
    {
        if (t.I < 4 * Math.Max(2, (r + 1) / 2)) return [];      // halves would be too small to hold r components
        var rnd = new Random(o.SplitSeed); var split = new int[t.I];
        // The samples are divided in the order of their names. Windows and macOS list the files of a folder in a different order, and the result must not depend on that.
        int[] byName = [.. Enumerable.Range(0, t.I).OrderBy(i => t.Names[i], StringComparer.OrdinalIgnoreCase)]; var groups = byName.Select(i => (g: t.Groups[i], i)).GroupBy(q => q.g).ToList();
        if (o.SplitBy == SplitMode.Alternating) for (int s = 0; s < t.I; s++) split[s] = s % 4;
        else if (o.SplitBy == SplitMode.WholeGroups && groups.Count >= 4)
        {
            // The hard test: every group lies in one split only, so halves differ by origin. Large groups are placed first, to keep the splits even.
            var size = new int[4]; foreach (var g in groups.OrderBy(_ => rnd.Next()).OrderByDescending(g => g.Count())) { int s = Array.IndexOf(size, size.Min()); foreach (var (_, i) in g) split[i] = s; size[s] += g.Count(); }
        }
        // Shuffle inside blocks of four with a fixed seed, so a regular sampling pattern cannot fall into one split.
        else
        for (int s = 0; s < t.I; s += 4) { int[] q = [0, 1, 2, 3]; rnd.Shuffle(q); for (int i = s; i < Math.Min(s + 4, t.I); i++) split[byName[i]] = q[i - s]; }
        var held = new int[4]; foreach (int s in split) held[s]++; if (held.Order().Take(2).Sum() < Math.Max(4, r)) return [];
        Fit Half(int p, int q, int seed) => Parafac.Best(t.Subset([.. Enumerable.Range(0, t.I).Where(i => split[i] == p || split[i] == q)]), r, Math.Max(1, o.SplitStarts), o, seed, stop).Best;
        var tests = new List<SplitTest>();
        foreach (var (n, p, q, u, v) in new[] { ("AB vs CD", 0, 1, 2, 3), ("AC vs BD", 0, 2, 1, 3), ("AD vs BC", 0, 3, 1, 2) })
        {
            Fit x = Half(p, q, 100), y = Half(u, v, 200); halves?.Add((n[..2], x)); halves?.Add((n[^2..], y));
            int[] Members(int a, int b) => [.. Enumerable.Range(0, t.I).Where(i => split[i] == a || split[i] == b)];
            left?.Add(Members(u, v)); left?.Add(Members(p, q));      // the samples that x and y have not seen
            int[] m = Match(x, y);
            double em = Enumerable.Range(0, r).Min(f => Tcc(Grid.Column(x.B, f), Grid.Column(y.B, m[f])));
            double ex = Enumerable.Range(0, r).Min(f => Tcc(Grid.Column(x.C, f), Grid.Column(y.C, m[f])));
            tests.Add(new SplitTest(n, ex, em, ex >= o.MatchThreshold && em >= o.MatchThreshold));
        }
        return tests;
    }

    public static ModelResult Evaluate(Tensor t, int r, Settings o, Action<string>? log, CancellationToken stop)
    {
        log?.Invoke($"{r} components: fitting {o.Starts} random starts");
        var (fit, agree) = Parafac.Best(t, r, o.Starts, o, 1, stop);
        var m = new ModelResult { R = r, Fit = fit, Starts = o.Starts, StartsAgreeing = agree, Explained = 100 * (1 - fit.Sse / t.SumSq) };
        SortByEmission(m, t);
        m.CoreConsistency = CoreConsistency(t, fit);
        for (int f = 0; f < r; f++) for (int g = f + 1; g < r; g++)
            m.MaxSimilarity = Math.Max(m.MaxSimilarity, Tcc(Grid.Column(fit.B, f), Grid.Column(fit.B, g)) * Tcc(Grid.Column(fit.C, f), Grid.Column(fit.C, g)));

        m.Fmax = new double[t.I, r]; m.RelativeError = new double[t.I]; m.Leverage = new double[t.I]; m.ErrorEx = new double[t.K]; m.ErrorEm = new double[t.J];
        m.LeverageEx = LeverageOf(fit.C); m.LeverageEm = LeverageOf(fit.B);
        m.SampleRmse = new double[t.I]; m.SampleMaxError = new double[t.I]; double sum = 0, square = 0, signal = 0; long cells = 0;
        var inv = Invert(Parafac.Gram(fit.A, r));
        for (int i = 0; i < t.I; i++)
        {
            for (int f = 0; f < r; f++) m.Fmax[i, f] = fit.A[i, f] * t.Norm[i] * Grid.Column(fit.B, f).Max() * Grid.Column(fit.C, f).Max();
            double e = 0, s = 0, norm = t.Norm[i]; int n = 0;
            for (int p = 0; p < t.P; p++)
            {
                double v = 0; for (int f = 0; f < r; f++) v += fit.A[i, f] * fit.B[t.Jp[p], f] * fit.C[t.Kp[p], f];
                if (t.IsHole(i * t.P + p)) continue;
                double x = t.X[i * t.P + p]; m.ErrorEm[t.Jp[p]] += 100 * (x - v) * (x - v) / t.SumSq; m.ErrorEx[t.Kp[p]] += 100 * (x - v) * (x - v) / t.SumSq; e += (x - v) * (x - v); s += x * x;
                double d = Math.Abs(x - v) * norm; n++; sum += d; signal += x * norm; m.SampleMaxError[i] = Math.Max(m.SampleMaxError[i], d);
            }
            m.RelativeError[i] = s > 0 ? 100 * e / s : 0; m.SampleRmse[i] = n > 0 ? Math.Sqrt(e / n) * norm : 0; square += e * norm * norm; cells += n;
            if (inv != null) for (int f = 0; f < r; f++) for (int g = 0; g < r; g++) m.Leverage[i] += fit.A[i, f] * inv[f, g] * fit.A[i, g];
        }
        m.Rmse = Math.Sqrt(square / cells); m.Mae = sum / cells; m.MaxError = m.SampleMaxError.Max(); m.RmsePercent = signal > 0 ? 100 * m.Rmse / (signal / cells) : double.NaN;
        log?.Invoke($"{r} components: split-half validation"); var left = new List<int[]>();
        m.Splits = SplitHalf(t, r, o, stop, m.Halves, left);
        if (left.Count > 0) m.NewRmse = RmseOf(t, m.Halves.Zip(left, (h, i) => (h.Fit, i)));
        m.Halves = [.. m.Halves.Select(h => (h.Name, Align(m.Fit, h.Fit)))];
        return m;
    }

    /// <summary>How well spectra describe samples that were not used to find them. Only the amounts are fitted.</summary>
    static double RmseOf(Tensor t, IEnumerable<(Fit Fit, int[] Samples)> parts)
    {
        double square = 0; long cells = 0;
        foreach (var (fit, samples) in parts)
            foreach (int i in samples)
            {
                var a = Parafac.Project(t, i, fit.B, fit.C);
                for (int p = 0; p < t.P; p++)
                {
                    if (t.IsHole(i * t.P + p)) continue;
                    double v = t.X[i * t.P + p]; for (int f = 0; f < fit.R; f++) v -= a[f] * fit.B[t.Jp[p], f] * fit.C[t.Kp[p], f];
                    v *= t.Norm[i]; square += v * v; cells++;
                }
            }
        return Math.Sqrt(square / cells);
    }

    // The same tables are shown in both apps and in the report.
    static string Short(double v) => double.IsFinite(v) ? v.ToString("G4", System.Globalization.CultureInfo.InvariantCulture) : "–";
    static string Percent(double v) => double.IsFinite(v) ? v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "–";
    public static string[] ErrorHead(string unit) => ["Components", $"RMSE ({unit})", "RMSE, % of mean signal", $"RMSE of left-out samples ({unit})", $"Mean error, MAE ({unit})", $"Largest error ({unit})"];
    public static IEnumerable<string[]> ErrorRows(IEnumerable<ModelResult> models) => models.Select(m => new[] { m.R.ToString(), Short(m.Rmse), Percent(m.RmsePercent), Short(m.NewRmse), Short(m.Mae), Short(m.MaxError) });
    public static string[] SampleHead(string unit) => ["Sample", $"RMSE ({unit})", "Unexplained %", $"Largest error ({unit})", "Leverage"];
    public static IEnumerable<string[]> SampleRows(Tensor t, ModelResult m) => Enumerable.Range(0, t.I).OrderByDescending(i => m.RelativeError[i]).Select(i => new[] { t.Names[i], Short(m.SampleRmse[i]), Percent(m.RelativeError[i]), Short(m.SampleMaxError[i]), Short(m.Leverage[i]) });
    public const string ErrorNote = "Smaller is better. RMSE is the typical difference between data and model. It always falls with more components, so it cannot choose the number alone. For left-out samples, the spectra come from the other half of the samples. If that error stops falling or is much larger than the RMSE, the extra component does not help with new samples.";

    static double[] LeverageOf(double[,] s)
    {
        int n = s.GetLength(0), r = s.GetLength(1); var h = new double[n]; if (Invert(Parafac.Gram(s, r)) is not { } inv) return h;
        for (int i = 0; i < n; i++) for (int f = 0; f < r; f++) for (int g = 0; g < r; g++) h[i] += s[i, f] * inv[f, g] * s[i, g];
        return h;
    }

    /// <summary>The spectra of y, with its components in the order of x.</summary>
    public static Fit Align(Fit x, Fit y)
    {
        int[] map = Match(x, y); double[,] P(double[,] s) { var q = new double[s.GetLength(0), x.R]; for (int i = 0; i < q.GetLength(0); i++) for (int f = 0; f < x.R; f++) q[i, f] = s[i, map[f]]; return q; }
        return new Fit { R = x.R, A = P(y.A), B = P(y.B), C = P(y.C), Sse = y.Sse, Converged = y.Converged };
    }

    static void SortByEmission(ModelResult m, Tensor t)
    {
        int r = m.R; var fit = m.Fit;
        double[] Peak(double[,] s, double[] wl) => [.. Enumerable.Range(0, r).Select(f => { var c = Grid.Column(s, f); return wl[Array.IndexOf(c, c.Max())]; })];
        var em = Peak(fit.B, t.Em);
        int[] order = [.. Enumerable.Range(0, r).OrderByDescending(f => Grid.Column(fit.A, f).Sum())];   // C1 is the largest
        double[,] Pick(double[,] s) { var q = new double[s.GetLength(0), r]; for (int i = 0; i < q.GetLength(0); i++) for (int f = 0; f < r; f++) q[i, f] = s[i, order[f]]; return q; }
        fit.A = Pick(fit.A); fit.B = Pick(fit.B); fit.C = Pick(fit.C);
        m.EmMax = [.. order.Select(f => em[f])]; m.ExMax = Peak(fit.C, t.Ex);
    }

    /// <summary>Samples that the model fits badly, or that pull the model towards themselves.</summary>
    public static List<(int Index, string Why)> Outliers(ModelResult m)
    {
        var list = new List<(int, string)>();
        double limLev = LimitOf(m.Leverage), limErr = LimitOf(m.RelativeError);
        for (int i = 0; i < m.Leverage.Length; i++)
        {
            bool l = m.Leverage[i] > Math.Max(limLev, 2.0 * m.R / m.Leverage.Length), e = m.RelativeError[i] > limErr;
            if (l || e) list.Add((i, l && e ? "high leverage and poor fit" : l ? "high leverage (pulls the model)" : "poor fit (large residual)"));
        }
        return list;
        static double LimitOf(double[] v) { var s = v.Order().ToArray(); double a = Stats.Quantile(s, .25), b = Stats.Quantile(s, .75); return b + 3 * (b - a); }
    }

    /// <summary>
    /// Bootstrap stability: resample whole samples with replacement, refit, compare with the full model.
    /// Gives a 95 % band for each spectrum and a standard deviation for each Fmax.
    /// </summary>
    public static void Bootstrap(Tensor t, ModelResult m, Settings o, Action<string>? log, CancellationToken stop)
    {
        int n = o.StabilityRuns, r = m.R;
        if (n < 5 || t.I < 8) return;
        var fits = new Fit[n]; var amounts = new double[n][,]; int done = 0;
        Parallel.For(0, n, new ParallelOptions { CancellationToken = stop }, s =>
        {
            var rnd = new Random(5000 + s);
            var sub = t.Subset([.. Enumerable.Range(0, t.I).Select(_ => rnd.Next(t.I))]);
            var best = Enumerable.Range(0, 2).Select(q => Parafac.Solve(sub, r, 31 * s + q, o.MaxIterations, o.Tolerance, stop)).MinBy(f => f.Sse)!;
            int[] map = Match(m.Fit, best);
            double[,] Order(double[,] x) { var q = new double[x.GetLength(0), r]; for (int i = 0; i < q.GetLength(0); i++) for (int f = 0; f < r; f++) q[i, f] = x[i, map[f]]; return q; }
            fits[s] = new Fit { R = r, B = Order(best.B), C = Order(best.C) };
            var fm = new double[t.I, r];
            for (int i = 0; i < t.I; i++)
            {
                var a = Parafac.Project(t, i, fits[s].B, fits[s].C);
                for (int f = 0; f < r; f++) fm[i, f] = a[f] * t.Norm[i] * Grid.Column(fits[s].B, f).Max() * Grid.Column(fits[s].C, f).Max();
            }
            amounts[s] = fm;
            log?.Invoke($"Stability test: {Interlocked.Increment(ref done)} of {n}");
        });
        m.StabilityEm = [.. Enumerable.Range(0, r).Select(f => fits.Average(x => Tcc(Grid.Column(m.Fit.B, f), Grid.Column(x.B, f))))];
        m.StabilityEx = [.. Enumerable.Range(0, r).Select(f => fits.Average(x => Tcc(Grid.Column(m.Fit.C, f), Grid.Column(x.C, f))))];
        (m.EmLow, m.EmHigh) = Band([.. fits.Select(f => f.B)]); (m.ExLow, m.ExHigh) = Band([.. fits.Select(f => f.C)]);
        m.FmaxSd = new double[t.I, r];
        for (int i = 0; i < t.I; i++) for (int f = 0; f < r; f++) m.FmaxSd[i, f] = Stats.Sd([.. amounts.Select(a => a[i, f])]);

        static (double[,], double[,]) Band(double[][,] s)
        {
            int n = s[0].GetLength(0), r = s[0].GetLength(1); double[,] lo = new double[n, r], hi = new double[n, r];
            for (int i = 0; i < n; i++) for (int f = 0; f < r; f++) { var v = s.Select(x => x[i, f]).Order().ToArray(); lo[i, f] = Stats.Quantile(v, .025); hi[i, f] = Stats.Quantile(v, .975); }
            return (lo, hi);
        }
    }
}
