using System.Numerics;
using System.Runtime.InteropServices;

namespace ParafacStudio.Core;

/// <summary>Samples x cells. Cells that are missing in most samples (scatter) are left out. A gap in single samples stays a gap: it never counts in the fit.</summary>
public sealed class Tensor
{
    public int I, J, K, P;
    public double[] Ex = [], Em = [];
    public int[] Jp = [], Kp = [];           // emission and excitation index of each kept cell
    public double[] X = [];                  // I * P, one sample after another
    public double[] Norm = [];               // what each sample was divided by
    public string[] Names = [], Groups = [];
    public double SumSq;                     // of the observed cells
    /// <summary>Positions in X without a value, or null when there are none. X holds 0 there.</summary>
    public int[]? Holes;
    public bool IsHole(int at) => Holes != null && Array.BinarySearch(Holes, at) >= 0;

    public static Tensor From(List<Eem> eems, bool normalise)
    {
        var a = eems[0];
        var t = new Tensor { I = eems.Count, J = a.Em.Length, K = a.Ex.Length, Ex = a.Ex, Em = a.Em, Names = [.. eems.Select(e => e.Name)], Groups = [.. eems.Select(e => e.Group)] };
        var jp = new List<int>(); var kp = new List<int>();
        for (int j = 0; j < t.J; j++)
            for (int k = 0; k < t.K; k++)
                if (2 * eems.Count(e => double.IsFinite(e.F[j, k])) > eems.Count) { jp.Add(j); kp.Add(k); }
        t.Jp = [.. jp]; t.Kp = [.. kp]; t.P = jp.Count;
        if (t.P < 50) throw new InvalidOperationException("Too few cells are left after the corrections. Check the wavelength limits and the scatter widths.");
        t.X = new double[t.I * t.P]; t.Norm = new double[t.I]; var holes = new List<int>();
        for (int i = 0; i < t.I; i++)
        {
            double s = 0;
            for (int p = 0; p < t.P; p++) { double v = eems[i].F[jp[p], kp[p]]; if (!double.IsFinite(v)) { holes.Add(i * t.P + p); v = 0; } t.X[i * t.P + p] = v; s += v * v; }
            t.Norm[i] = normalise && s > 0 ? Math.Sqrt(s) : 1;
            for (int p = 0; p < t.P; p++) t.X[i * t.P + p] /= t.Norm[i];
        }
        t.SumSq = t.X.Sum(v => v * v); t.Holes = holes.Count > 0 ? [.. holes] : null;
        return t;
    }

    public Tensor Subset(IReadOnlyList<int> rows)
    {
        var x = new double[rows.Count * P]; var holes = new List<int>();
        for (int i = 0; i < rows.Count; i++)
        {
            Array.Copy(X, rows[i] * P, x, i * P, P); if (Holes == null) continue;
            int at = Array.BinarySearch(Holes, rows[i] * P); for (at = at < 0 ? ~at : at; at < Holes.Length && Holes[at] < (rows[i] + 1) * P; at++) holes.Add(Holes[at] - rows[i] * P + i * P);
        }
        return new Tensor
        {
            I = rows.Count, J = J, K = K, P = P, Ex = Ex, Em = Em, Jp = Jp, Kp = Kp, X = x, Holes = holes.Count > 0 ? [.. holes] : null,
            Norm = [.. rows.Select(r => Norm[r])], Names = [.. rows.Select(r => Names[r])], Groups = [.. rows.Select(r => Groups[r])], SumSq = x.Sum(v => v * v)
        };
    }

    /// <summary>X with every gap filled by a model.</summary>
    public double[] Filled(Fit m) { if (Holes == null) return X; var x = (double[])X.Clone(); FillGaps(x, m.A, m.B, m.C, m.R); return x; }
    internal void FillGaps(double[] x, double[,] a, double[,] b, double[,] c, int r)
    {
        foreach (int h in Holes!) { int i = h / P, p = h % P; double v = 0; for (int f = 0; f < r; f++) v += a[i, f] * b[Jp[p], f] * c[Kp[p], f]; x[h] = v; }
    }
}

public sealed class Fit
{
    public int R;                                           // number of components
    public double[,] A = null!, B = null!, C = null!;       // samples, emission, excitation
    public double Sse;
    public int Iterations;
    public bool Converged;
}

/// <summary>PARAFAC by alternating least squares, with every loading kept at zero or above.</summary>
public static class Parafac
{
    /// <summary>Strength of the pull towards zero for loadings that the data do not define.</summary>
    public const double Ridge = 1e-3;

    public static Fit Solve(Tensor t, int r, int seed, int maxIter, double tol, CancellationToken stop = default)
    {
        var rnd = new Random(seed);
        double[,] a = new double[t.I, r], b = Rand(t.J, r), c = Rand(t.K, r);
        double[][] z = Buffers(), y = Buffers();
        double old = double.MaxValue, sse = old;
        int it = 0; bool converged = false;
        // Gaps are filled with the current model in every round (expectation maximisation), so they end up without influence.
        double[] x = t.X; double sum = t.SumSq;
        if (t.Holes != null)
        {
            x = (double[])t.X.Clone(); var mean = new double[t.P]; var seen = new int[t.P]; for (int i = 0; i < t.I * t.P; i++) { mean[i % t.P] += x[i]; seen[i % t.P]++; }
            foreach (int q in t.Holes) seen[q % t.P]--; foreach (int q in t.Holes) x[q] = mean[q % t.P] / Math.Max(1, seen[q % t.P]);
            foreach (int q in t.Holes) sum += x[q] * x[q];
        }
        double[] h = new double[r * r], rhs = new double[r], sol = new double[r];

        for (; it < maxIter; it++)
        {
            stop.ThrowIfCancellationRequested();
            // Samples. The kept cells are the same for all samples, so one small matrix serves them all.
            for (int f = 0; f < r; f++) for (int p = 0; p < t.P; p++) z[f][p] = b[t.Jp[p], f] * c[t.Kp[p], f];
            for (int f = 0; f < r; f++) for (int g = f; g < r; g++) h[f * r + g] = h[g * r + f] = Dot(z[f], z[g]);
            for (int i = 0; i < t.I; i++)
            {
                for (int f = 0; f < r; f++) rhs[f] = Dot(x.AsSpan(i * t.P, t.P), z[f]);
                Nnls.Solve(h, rhs, sol, r);
                for (int f = 0; f < r; f++) a[i, f] = sol[f];
            }
            Revive(a, rnd);
            var ata = Gram(a, r);
            for (int f = 0; f < r; f++)
            {
                Array.Clear(y[f]);
                for (int i = 0; i < t.I; i++) if (a[i, f] != 0) AddScaled(y[f], x.AsSpan(i * t.P, t.P), a[i, f]);
            }
            UpdateMode(b, c, t.Jp, t.Kp, t.J, out _);
            Revive(b, rnd); UnitColumns(b, a);
            // b now has unit length and its size moved into a, so the products with a are renewed.
            ata = Gram(a, r);
            for (int f = 0; f < r; f++)
            {
                Array.Clear(y[f]);
                for (int i = 0; i < t.I; i++) if (a[i, f] != 0) AddScaled(y[f], x.AsSpan(i * t.P, t.P), a[i, f]);
            }
            UpdateMode(c, b, t.Kp, t.Jp, t.K, out double fitTerm);
            sse = Math.Max(0, sum + fitTerm);
            Revive(c, rnd); UnitColumns(c, a);

            if (it > 5 && Math.Abs(old - sse) <= tol * Math.Max(sse, 1e-12 * t.SumSq)) { converged = true; it++; break; }
            old = sse;
            if (t.Holes != null) { t.FillGaps(x, a, b, c, r); sum = t.SumSq; foreach (int q in t.Holes) sum += x[q] * x[q]; }

            // Solve one mode row by row. "fit" returns model'model - 2 data'model.
            void UpdateMode(double[,] target, double[,] other, int[] row, int[] col, int n, out double fit)
            {
                var gram = new double[n * r * r]; var right = new double[n * r];
                for (int p = 0; p < t.P; p++)
                {
                    int q = row[p], o = col[p];
                    for (int f = 0; f < r; f++)
                    {
                        double of = other[o, f];
                        right[q * r + f] += y[f][p] * of;
                        for (int g = f; g < r; g++) gram[(q * r + f) * r + g] += of * other[o, g];
                    }
                }
                fit = 0;
                // Where scatter removal hides a component almost completely, its loading is not defined by the data and could
                // take any value. A very small pull towards zero settles it, and changes well-measured wavelengths by about 0.1 %.
                var pull = new double[r];
                for (int f = 0; f < r; f++) { for (int q = 0; q < n; q++) pull[f] += gram[(q * r + f) * r + f]; pull[f] *= Ridge * ata[f, f] / n; }
                for (int q = 0; q < n; q++)
                {
                    for (int f = 0; f < r; f++)
                    {
                        rhs[f] = right[q * r + f];
                        for (int g = f; g < r; g++) h[f * r + g] = h[g * r + f] = gram[(q * r + f) * r + g] * ata[f, g];
                        h[f * r + f] += pull[f];
                    }
                    Nnls.Solve(h, rhs, sol, r);
                    for (int f = 0; f < r; f++)
                    {
                        target[q, f] = sol[f];
                        fit -= 2 * rhs[f] * sol[f];
                        for (int g = 0; g < r; g++) fit += sol[f] * h[f * r + g] * sol[g];
                        fit -= pull[f] * sol[f] * sol[f];
                    }
                }
            }
        }
        if (t.Holes != null)          // the misfit that counts is the one of measured cells
        {
            sse = 0; int next = 0;
            for (int i = 0; i < t.I; i++) for (int p = 0; p < t.P; p++)
            {
                int q = i * t.P + p; if (next < t.Holes.Length && t.Holes[next] == q) { next++; continue; }
                double v = t.X[q]; for (int f = 0; f < r; f++) v -= a[i, f] * b[t.Jp[p], f] * c[t.Kp[p], f]; sse += v * v;
            }
        }
        return new Fit { R = r, A = a, B = b, C = c, Sse = sse, Iterations = it, Converged = converged };

        double[,] Rand(int n, int m) { var q = new double[n, m]; for (int i = 0; i < n; i++) for (int f = 0; f < m; f++) q[i, f] = rnd.NextDouble(); return q; }
        double[][] Buffers() => [.. Enumerable.Range(0, r).Select(_ => new double[t.P])];
    }

    /// <summary>Several random starts. Returns the best fit, and how many starts reached it.</summary>
    public static (Fit Best, int Agreeing) Best(Tensor t, int r, int starts, Settings o, int seed, CancellationToken stop = default)
    {
        var fits = new Fit[starts];
        Parallel.For(0, starts, new ParallelOptions { CancellationToken = stop }, s => fits[s] = Solve(t, r, seed + 977 * s, o.MaxIterations, o.Tolerance, stop));
        var best = fits.MinBy(f => f.Sse)!;
        return (best, fits.Count(f => f.Sse <= best.Sse * 1.001 + 1e-9 * t.SumSq));
    }

    /// <summary>With spectra fixed, find the amounts for one sample.</summary>
    public static double[] Project(Tensor t, int sample, double[,] b, double[,] c)
    {
        int r = b.GetLength(1);
        double[] h = new double[r * r], rhs = new double[r], sol = new double[r], z = new double[r];
        for (int p = 0; p < t.P; p++)
        {
            if (t.IsHole(sample * t.P + p)) continue;
            for (int f = 0; f < r; f++) z[f] = b[t.Jp[p], f] * c[t.Kp[p], f];
            for (int f = 0; f < r; f++) { rhs[f] += z[f] * t.X[sample * t.P + p]; for (int g = 0; g < r; g++) h[f * r + g] += z[f] * z[g]; }
        }
        Nnls.Solve(h, rhs, sol, r);
        return sol;
    }

    static void UnitColumns(double[,] m, double[,] carrier)
    {
        for (int f = 0; f < m.GetLength(1); f++)
        {
            double n = 0;
            for (int i = 0; i < m.GetLength(0); i++) n += m[i, f] * m[i, f];
            n = Math.Sqrt(n);
            if (n == 0) continue;
            for (int i = 0; i < m.GetLength(0); i++) m[i, f] /= n;
            for (int i = 0; i < carrier.GetLength(0); i++) carrier[i, f] *= n;
        }
    }

    /// <summary>A component that fell to zero everywhere gets a small random restart.</summary>
    static void Revive(double[,] m, Random rnd)
    {
        int n = m.GetLength(0);
        for (int f = 0; f < m.GetLength(1); f++)
        {
            bool dead = true;
            for (int i = 0; i < n && dead; i++) dead = m[i, f] <= 0;
            if (dead) for (int i = 0; i < n; i++) m[i, f] = 1e-3 * rnd.NextDouble();
        }
    }

    public static double[,] Gram(double[,] m, int r)
    {
        var g = new double[r, r];
        for (int i = 0; i < m.GetLength(0); i++) for (int f = 0; f < r; f++) for (int h = 0; h < r; h++) g[f, h] += m[i, f] * m[i, h];
        return g;
    }

    // The two inner loops, written for the processor's vector unit.
    static double Dot(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
    {
        var va = MemoryMarshal.Cast<double, Vector<double>>(a); var vb = MemoryMarshal.Cast<double, Vector<double>>(b);
        var s = Vector<double>.Zero;
        for (int i = 0; i < va.Length; i++) s += va[i] * vb[i];
        double r = Vector.Sum(s);
        for (int i = va.Length * Vector<double>.Count; i < a.Length; i++) r += a[i] * b[i];
        return r;
    }

    static void AddScaled(Span<double> y, ReadOnlySpan<double> x, double s)
    {
        var vy = MemoryMarshal.Cast<double, Vector<double>>(y); var vx = MemoryMarshal.Cast<double, Vector<double>>(x);
        for (int i = 0; i < vy.Length; i++) vy[i] += vx[i] * s;
        for (int i = vy.Length * Vector<double>.Count; i < y.Length; i++) y[i] += x[i] * s;
    }
}

/// <summary>Non-negative least squares on small normal equations (active-set method).</summary>
public static class Nnls
{
    public static void Solve(double[] h, double[] rhs, double[] x, int n)
    {
        Span<bool> on = stackalloc bool[n]; Span<double> s = stackalloc double[n];
        on.Fill(true);
        // Most rows have an all-positive answer, so that is tried first.
        if (SolveOn(h, rhs, on, s, n) && AllPositive(s)) { s.CopyTo(x); return; }
        on.Clear(); Array.Clear(x);
        double scale = 0; for (int i = 0; i < n; i++) scale = Math.Max(scale, Math.Abs(rhs[i]));
        for (int guard = 0; guard < 10 * n; guard++)
        {
            int pick = -1; double best = 1e-12 * scale;
            for (int i = 0; i < n; i++)
            {
                if (on[i]) continue;
                double w = rhs[i];
                for (int j = 0; j < n; j++) w -= h[i * n + j] * x[j];
                if (w > best) { best = w; pick = i; }
            }
            if (pick < 0) return;
            on[pick] = true;
            while (true)
            {
                if (!SolveOn(h, rhs, on, s, n)) { on[pick] = false; return; }
                double alpha = 1; bool negative = false;
                for (int i = 0; i < n; i++) if (on[i] && s[i] <= 0) { negative = true; alpha = Math.Min(alpha, x[i] / Math.Max(x[i] - s[i], 1e-300)); }
                if (!negative) { for (int i = 0; i < n; i++) x[i] = on[i] ? s[i] : 0; break; }
                for (int i = 0; i < n; i++) if (on[i]) { x[i] += alpha * (s[i] - x[i]); if (x[i] <= 1e-14 * scale && s[i] <= 0) { x[i] = 0; on[i] = false; } }
                bool any = false; foreach (bool q in on) any |= q;
                if (!any) break;
            }
        }
    }

    static bool AllPositive(Span<double> s) { foreach (double v in s) if (!(v >= 0)) return false; return true; }

    static bool SolveOn(double[] h, double[] rhs, Span<bool> on, Span<double> s, int n)
    {
        Span<int> idx = stackalloc int[n]; int m = 0;
        for (int i = 0; i < n; i++) if (on[i]) idx[m++] = i;
        s.Clear();
        Span<double> l = stackalloc double[m * m]; Span<double> y = stackalloc double[m];
        double top = 0; for (int i = 0; i < m; i++) top = Math.Max(top, h[idx[i] * n + idx[i]]);
        for (int i = 0; i < m; i++)
        {
            for (int j = 0; j <= i; j++)
            {
                double v = h[idx[i] * n + idx[j]];
                for (int k = 0; k < j; k++) v -= l[i * m + k] * l[j * m + k];
                if (i == j) { if (v <= 1e-13 * top) return false; l[i * m + i] = Math.Sqrt(v); }
                else l[i * m + j] = v / l[j * m + j];
            }
            double b = rhs[idx[i]];
            for (int k = 0; k < i; k++) b -= l[i * m + k] * y[k];
            y[i] = b / l[i * m + i];
        }
        for (int i = m - 1; i >= 0; i--)
        {
            double b = y[i];
            for (int k = i + 1; k < m; k++) b -= l[k * m + i] * s[idx[k]];
            s[idx[i]] = b / l[i * m + i];
        }
        return true;
    }
}
