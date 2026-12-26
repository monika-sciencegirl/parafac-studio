namespace ParafacStudio.Core;

/// <summary>What a file is used for.</summary>
public enum FileKind { Ignore, Sample, Blank, Absorbance, Raman }

/// <summary>One excitation-emission matrix. F[emission, excitation]; missing cells are NaN.</summary>
public sealed class Eem
{
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public double[] Ex { get; init; } = [];
    public double[] Em { get; init; } = [];
    public double[,] F { get; init; } = new double[0, 0];

    public Eem Clone() => new() { Name = Name, Group = Group, Ex = [.. Ex], Em = [.. Em], F = (double[,])F.Clone() };

    /// <summary>Bilinear interpolation. Returns NaN outside the measured range.</summary>
    public double At(double ex, double em)
    {
        if (!Grid.Bracket(Ex, ex, out int k, out double u) || !Grid.Bracket(Em, em, out int j, out double v)) return double.NaN;
        int k1 = Math.Min(k + 1, Ex.Length - 1), j1 = Math.Min(j + 1, Em.Length - 1);
        double a = Mix(F[j, k], F[j, k1], u), b = Mix(F[j1, k], F[j1, k1], u);
        return Mix(a, b, v);
        static double Mix(double p, double q, double t) => t == 0 ? p : t == 1 ? q : p * (1 - t) + q * t;
    }

    public Eem Resample(double[] ex, double[] em)
    {
        var f = new double[em.Length, ex.Length];
        for (int j = 0; j < em.Length; j++)
            for (int k = 0; k < ex.Length; k++) f[j, k] = At(ex[k], em[j]);
        return new Eem { Name = Name, Group = Group, Ex = ex, Em = em, F = f };
    }

    /// <summary>
    /// Like Resample, but each new emission point is the mean of all measured points within half a step on both sides.
    /// A step that touches a dropped cell (scatter) is left empty, so no scatter leaks into its neighbours.
    /// </summary>
    public Eem ResampleMean(double[] ex, double[] em, double step, Func<double, double, bool>? drop)
    {
        var f = new double[em.Length, ex.Length];
        for (int j = 0; j < em.Length; j++)
        {
            double half = Math.Min(step / 2, Math.Min(em[j] - Em[0], Em[^1] - em[j])) + 1e-9;
            double[] near = [.. Em.Where(m => Math.Abs(m - em[j]) <= half)];
            for (int k = 0; k < ex.Length; k++)
            {
                if (near.Length < 3) { f[j, k] = At(ex[k], em[j]); continue; }
                double s = 0;
                foreach (double m in near) s += drop != null && drop(ex[k], m) ? double.NaN : At(ex[k], m);
                f[j, k] = s / near.Length;
            }
        }
        return new Eem { Name = Name, Group = Group, Ex = ex, Em = em, F = f };
    }
}

/// <summary>A one-dimensional spectrum: absorbance, or a Raman water scan.</summary>
public sealed record Spectrum(string Name, double[] Wl, double[] V)
{
    public double At(double wl)
    {
        if (!Grid.Bracket(Wl, wl, out int i, out double t)) return double.NaN;
        return t == 0 ? V[i] : V[i] * (1 - t) + V[i + 1] * t;
    }

    /// <summary>Trapezoid area between two wavelengths, on a 1 nm grid.</summary>
    public double Area(double from, double to)
    {
        double s = 0;
        for (double w = from; w < to; w += 1) s += (At(w) + At(Math.Min(w + 1, to))) / 2 * (Math.Min(w + 1, to) - w);
        return s;
    }

    /// <summary>Least-squares slope of ln(absorbance) against wavelength (the spectral slope S is minus this).</summary>
    public double LogSlope(double from, double to) => LogFit(from, to).Slope;

    /// <summary>The same slope, with the R2 of the straight line. Every nm must be above zero, or the slope would be biased.</summary>
    public (double Slope, double R2) LogFit(double from, double to)
    {
        double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0, syy = 0;
        for (double w = from; w <= to; w++)
        {
            double a = At(w);
            if (!(a > 0)) return (double.NaN, double.NaN);
            double y = Math.Log(a); n++; sx += w; sy += y; sxx += w * w; sxy += w * y; syy += y * y;
        }
        double xy = n * sxy - sx * sy, xx = n * sxx - sx * sx, yy = n * syy - sy * sy;
        return n < 5 ? (double.NaN, double.NaN) : (xy / xx, yy > 0 ? xy * xy / (xx * yy) : 0);
    }
}

public static class Grid
{
    /// <summary>Find i and t so that x = a[i]*(1-t) + a[i+1]*t. The array must be ascending.</summary>
    public static bool Bracket(double[] a, double x, out int i, out double t)
    {
        i = 0; t = 0;
        if (a.Length == 0 || double.IsNaN(x) || x < a[0] - 1e-9 || x > a[^1] + 1e-9) return false;
        int p = Array.BinarySearch(a, x);
        if (p >= 0) { i = p; return true; }
        i = Math.Clamp(~p - 1, 0, Math.Max(0, a.Length - 2));
        t = a.Length == 1 ? 0 : Math.Clamp((x - a[i]) / (a[i + 1] - a[i]), 0, 1);
        return true;
    }

    public static double[] Column(double[,] m, int f) => [.. Enumerable.Range(0, m.GetLength(0)).Select(i => m[i, f])];
}

/// <summary>One table found on disk. An Excel workbook gives one DataFile per sheet.</summary>
public sealed class DataFile
{
    public string Path { get; set; } = "";
    public string Sheet { get; set; } = "";
    public FileKind Kind { get; set; }
    public string Reason { get; set; } = "";
    /// <summary>High, Medium or Low. Low means a person should confirm the choice.</summary>
    public string Confidence { get; set; } = "High";
    public bool Include { get; set; } = true;
    /// <summary>Dilution factor: 1 = undiluted, 2 = diluted to half.</summary>
    public double Dilution { get; set; } = 1;
    /// <summary>Sub-folder name. Used to pair samples with the blank and Raman scan of the same day.</summary>
    public string Batch { get; set; } = "";
    /// <summary>Dissolved organic carbon in mg/L, for SUVA254. 0 = not given.</summary>
    public double Doc { get; set; }
    /// <summary>Optional group for statistics, for example a site or a season.</summary>
    public string Group { get; set; } = "";

    /// <summary>Set when the instrument gives every file a default name, and the folder holds the real sample name.</summary>
    public string Name { get; set; } = "";

    public string DisplayName => Name != "" ? $"{Name}  ({System.IO.Path.GetFileName(Path)})" : System.IO.Path.GetFileName(Path) + (Sheet == "" ? "" : "  [" + Sheet + "]");
    public string SampleName => Name != "" ? Name : Sheet == "" ? System.IO.Path.GetFileNameWithoutExtension(Path) : Sheet;
    public string Key => Path + "|" + Sheet;
}

/// <summary>What the study is for. This decides what the app says about dilution.</summary>
public enum StudyType { Qualitative, Quantitative, Quenching }

/// <summary>What happens to a scatter band. Interpolate = cut out and bridge from both sides, Missing = cut out and leave empty (NaN).</summary>
public enum BandFix { Interpolate, Missing, Keep }

/// <summary>The region where emission is shorter than excitation. Fluorescence cannot occur there.</summary>
public enum ImpossibleFix { Missing, Zero, Keep }

/// <summary>Values below zero, which are left after the blank is subtracted from a weak signal.</summary>
public enum NegativeFix { Zero, Missing, Keep }

/// <summary>How samples are divided for the split-half test.</summary>
public enum SplitMode { Random, Alternating, WholeGroups }

/// <summary>Everything the user can change. Saved in project.json.</summary>
public sealed class Settings
{
    public StudyType Study { get; set; } = StudyType.Quantitative;
    public double PathLengthCm { get; set; } = 1;
    public double ExMin { get; set; } = 250;
    public double ExMax { get; set; } = 450;
    public double EmMin { get; set; } = 300;
    public double EmMax { get; set; } = 600;
    /// <summary>Emission step in nm after resampling. 0 keeps the measured step.</summary>
    public double EmStep { get; set; } = 0;
    /// <summary>With an emission step: average all measured points in each step. Off = read single points.</summary>
    public bool EmAverage { get; set; } = true;
    public bool InnerFilter { get; set; } = true;
    public bool SubtractBlank { get; set; } = true;
    public bool RamanNormalise { get; set; } = true;
    /// <summary>Subtract the blank first and correct afterwards. Off = inner filter correction first, then the blank.</summary>
    public bool BlankFirst { get; set; } = true;
    /// <summary>Subtract the mean absorbance of a long-wavelength window, where dissolved matter does not absorb.</summary>
    public bool AbsBaseline { get; set; } = true;
    public double AbsBaseFrom { get; set; } = 690;
    public double AbsBaseTo { get; set; } = 700;
    public bool RemoveScatter { get; set; } = true;
    public BandFix Rayleigh1Fix { get; set; } = BandFix.Missing;
    public BandFix Raman1Fix { get; set; } = BandFix.Interpolate;
    public BandFix Rayleigh2Fix { get; set; } = BandFix.Interpolate;
    public BandFix Raman2Fix { get; set; } = BandFix.Interpolate;
    public ImpossibleFix Impossible { get; set; } = ImpossibleFix.Missing;
    public NegativeFix Negatives { get; set; } = NegativeFix.Zero;
    /// <summary>Half-widths in nm of the bands cut out around each scatter line.</summary>
    public double Rayleigh1 { get; set; } = 15;
    public double Raman1 { get; set; } = 12;
    public double Rayleigh2 { get; set; } = 15;
    public double Raman2 { get; set; } = 12;
    /// <summary>Optical indices are read from the mean of all points within this distance (nm), which lowers noise.</summary>
    public double IndexWindow { get; set; } = 2.5;
    /// <summary>A spectral slope is only used for the slope ratio when its fit reaches this R2.</summary>
    public double MinSlopeR2 { get; set; } = 0.9;
    public double RamanEx { get; set; } = 350;
    public double RamanFrom { get; set; } = 371;
    public double RamanTo { get; set; } = 428;
    /// <summary>Scale each sample to unit norm while fitting. Undone before results are reported.</summary>
    public bool NormaliseSamples { get; set; } = true;
    public int MinComponents { get; set; } = 2;
    public int MaxComponents { get; set; } = 6;
    public int Starts { get; set; } = 6;
    public int MaxIterations { get; set; } = 3000;
    public double Tolerance { get; set; } = 1e-7;
    public double MatchThreshold { get; set; } = 0.95;
    public int StabilityRuns { get; set; } = 20;
    /// <summary>Core consistency in percent below which a model gets a caution.</summary>
    public double MinCoreConsistency { get; set; } = 50;
    /// <summary>Only recommend models that also reach MinCoreConsistency.</summary>
    public bool RequireCore { get; set; } = false;
    /// <summary>Split-half tests (of 3) that a model must pass to be recommended.</summary>
    public int MinSplitsPassed { get; set; } = 2;
    /// <summary>Random starts for each half. More starts make the split-half test more reliable, and slower.</summary>
    public int SplitStarts { get; set; } = 4;
    public SplitMode SplitBy { get; set; } = SplitMode.Random;
    /// <summary>Refit the chosen model with other correction choices, to see whether the components depend on them.</summary>
    public bool Sensitivity { get; set; } = true;
    /// <summary>Changes how samples are divided into the four groups. Repeat with other numbers to test the result.</summary>
    public int SplitSeed { get; set; } = 20;
    /// <summary>How many other ways to divide the samples are tried before a model is recommended. With only a few, an unstable model still passes often by luck.</summary>
    public int SplitRepeats { get; set; } = 19;
    /// <summary>An extra component must remove at least this percentage of the variation that was left.</summary>
    public double MinGain { get; set; } = 10;
    /// <summary>Two components that are more alike than this count as twins.</summary>
    public double MaxTwinSimilarity { get; set; } = 0.95;

    public Settings Clone() => (Settings)MemberwiseClone();

    /// <summary>Says what is wrong with the first impossible value, or null when all values can be used.</summary>
    public string? Problem()
    {
        (string Name, double Value, double Low, double High)[] limits =
        [
            ("Absorbance cell (cm)", PathLengthCm, 0.01, 20), ("Excitation from (nm)", ExMin, 150, 1200), ("Excitation to (nm)", ExMax, 150, 1200), ("Emission from (nm)", EmMin, 150, 1200), ("Emission to (nm)", EmMax, 150, 1200),
            ("Emission step (nm)", EmStep, 0, 50), ("1st Rayleigh half-width (nm)", Rayleigh1, 0, 100), ("1st Raman half-width (nm)", Raman1, 0, 100), ("2nd Rayleigh half-width (nm)", Rayleigh2, 0, 100), ("2nd Raman half-width (nm)", Raman2, 0, 100),
            ("Absorbance baseline from (nm)", AbsBaseFrom, 300, 1100), ("Absorbance baseline to (nm)", AbsBaseTo, 300, 1100), ("Index window (nm)", IndexWindow, 0, 20), ("Lowest R2 of a slope", MinSlopeR2, 0, 1),
            ("Raman peak: excitation (nm)", RamanEx, 150, 1200), ("Raman peak: from (nm)", RamanFrom, 150, 1200), ("Raman peak: to (nm)", RamanTo, 150, 1200), ("Components from", MinComponents, 1, 8), ("Components to", MaxComponents, 1, 8),
            ("Random starts", Starts, 1, 1000), ("Maximum iterations", MaxIterations, 1, 1000000), ("Convergence limit", Tolerance, 1e-15, 0.1), ("Bootstrap runs", StabilityRuns, 0, 10000), ("Lowest core consistency (%)", MinCoreConsistency, 0, 100),
            ("Split-half tests to pass", MinSplitsPassed, 0, 3), ("Split-half similarity", MatchThreshold, 0, 1), ("Random starts per half", SplitStarts, 1, 1000), ("Extra splits to try", SplitRepeats, 0, 50), ("Lowest gain per component (%)", MinGain, 0, 100), ("Twin components from", MaxTwinSimilarity, 0, 1),
        ];
        foreach (var (name, value, low, high) in limits) if (!(value >= low && value <= high)) return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name} is {value}. Enter a number from {low} to {high}.");
        foreach (var (name, from, to) in new[] { ("Excitation", ExMin, ExMax), ("Emission", EmMin, EmMax), ("Raman peak", RamanFrom, RamanTo), ("Absorbance baseline", AbsBaseFrom, AbsBaseTo) }) if (from >= to) return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name}: the lower limit ({from} nm) must be below the upper limit ({to} nm).");
        if (StabilityRuns is > 0 and < 5) return $"Bootstrap runs is {StabilityRuns}. Enter 0 to switch it off, or 5 or more.";
        return MinComponents > MaxComponents ? $"Components from ({MinComponents}) must not be above Components to ({MaxComponents})." : null;
    }
}
