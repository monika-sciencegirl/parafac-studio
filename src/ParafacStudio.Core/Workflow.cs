namespace ParafacStudio.Core;

public enum Status { Waiting, Good, Warning, Blocked }

/// <summary>One finding: what was seen, and what to do about it.</summary>
public sealed record Finding(Status Level, string What, string Next = "");

public sealed class Step(string name)
{
    public string Name { get; } = name;
    public List<Finding> Findings { get; } = [];
    public bool Done { get; set; }
    public Status Status => !Done && Findings.Count == 0 ? Status.Waiting : Findings.Count == 0 ? Status.Good : Findings.Max(f => f.Level);
}

/// <summary>One sample with its partners.</summary>
public sealed class SampleSet
{
    public DataFile File = null!;
    public Eem Raw = null!, Full = null!, Final = null!;       // Full = corrected, scatter still in; Final = common grid, scatter treated
    /// <summary>Absorbance as measured, after the blank, and after the blank and the baseline.</summary>
    public Spectrum? AbsMeasured, AbsBlanked, Abs;
    public double AbsOffset;
    public string IndexNote = "";
    /// <summary>Values below zero in the model range, before they were treated, in percent of its cells.</summary>
    public double NegativePercent;
    public double[] Index = [];
}

/// <summary>One line of the correction log.</summary>
public sealed record AuditRow(string Step, string Method, string Extent);

/// <summary>The chosen model, refitted after one correction choice was changed.</summary>
public sealed record SensitivityRow(string Change, double[] Tcc, double Explained, double FmaxR);

/// <summary>Runs the whole analysis, step by step. The Windows app and the terminal tool both use this class.</summary>
public sealed class Workflow(Project project)
{
    public Project Project { get; } = project;
    public Step Files { get; } = new("1  Files");
    public Step Check { get; } = new("2  Check data");
    public Step Correct { get; } = new("3  Correct");
    public Step Model { get; } = new("4  Find components");
    public Step Validate { get; } = new("5  Validate");
    public Step Report { get; } = new("6  Report");
    public Step[] Steps => [Files, Check, Correct, Model, Validate, Report];

    public List<SampleSet> Samples = [];
    readonly List<(DataFile File, Eem Data)> blanks = [];
    readonly List<(DataFile File, Spectrum Data)> raman = [];
    readonly List<(DataFile File, Spectrum Data)> absorbance = [], absBlanks = [];
    double[] areas = []; bool ife, sub, norm, cutEnd;
    public List<AuditRow> Audit = [];
    public List<SensitivityRow> Sensitivity = [];
    public List<(int Component, string What)> SpectralFlags = [];
    public Tensor? Data;
    public List<ModelResult> Models = [];
    public Advice? Advice;
    public ModelResult? Selected;
    public List<LibraryModel> Library = [];
    public List<LibraryMatch> Matches = [];
    public List<(int Index, string Why)> Outliers = [];
    public string Unit = "a.u.";
    public List<string> Applied = [];
    public string ReportFolder = "";
    /// <summary>The content of the last report, for the Word file.</summary>
    public List<ReportPart> ReportParts = [];

    // ---------------------------------------------------------------- results that no longer belong to the settings
    static readonly string[] FitSettings = ["MinComponents", "MaxComponents", "Starts", "MaxIterations", "Tolerance", "MatchThreshold", "MinCoreConsistency", "RequireCore", "MinSplitsPassed", "SplitStarts", "SplitBy", "SplitSeed", "SplitRepeats", "MinGain", "MaxTwinSimilarity"], TestSettings = ["StabilityRuns", "Sensitivity"];
    readonly Dictionary<Step, string> made = [];
    /// <summary>The choices that a step depends on, written as text.</summary>
    string Choices(Step s)
    {
        string List(Func<string, bool> use) => string.Join(";", typeof(Settings).GetProperties().Where(q => use(q.Name)).Select(q => q.Name + "=" + Convert.ToString(q.GetValue(O), System.Globalization.CultureInfo.InvariantCulture)));
        string basis = Selection() + List(n => !FitSettings.Contains(n) && !TestSettings.Contains(n)); if (s == Correct) return basis; basis += List(FitSettings.Contains);
        return s == Model ? basis : basis + List(TestSettings.Contains) + Selected?.R;
    }
    /// <summary>True when a step was run, and the files or its settings were changed afterwards.</summary>
    public bool Outdated(Step s) => s == Check ? s.Done && read != Selection() : s.Done && made.TryGetValue(s, out var then) && then != Choices(s);
    void Finish(Step s) { made[s] = Choices(s); s.Done = true; }
    /// <summary>After a stop or an error: a step that did not finish must not look finished.</summary>
    public void DropUnfinished() { foreach (var s in Steps) if (!s.Done && s.Status != Status.Blocked) s.Findings.Clear(); }

    Settings O => Project.Settings;
    static void Say(Step s, Status l, string what, string next = "") => s.Findings.Add(new(l, what, next));
    void Reset(int from) { foreach (var s in Steps.Skip(from)) { s.Findings.Clear(); s.Done = false; } if (from <= 3) { Models = []; Advice = null; Selected = null; } }

    // ---------------------------------------------------------------- 1 Files
    public void CheckFiles()
    {
        Reset(0);
        int Count(FileKind k) => Project.Files.Count(f => f.Include && f.Kind == k);
        int s = Count(FileKind.Sample);
        if (s == 0) Say(Files, Status.Blocked, "No sample EEMs. They are required.", "Put them in the Samples folder and press Scan, or use Add files.");
        else if (s < 8) Say(Files, Status.Warning, $"Only {s} samples. PARAFAC will run, but split-half validation needs at least 8.", "Add more samples. 20 is a sensible minimum, and more is better.");
        else if (s < 20) Say(Files, Status.Warning, $"{s} samples. The model will run, but small sets give less certain components.", "Add more samples if you can. 20 or more is better.");
        else Say(Files, Status.Good, $"{s} sample EEMs.");
        if (Count(FileKind.Blank) == 0) Say(Files, Status.Warning, "No blank EEM. Optional, but blank subtraction is skipped and scatter stays stronger.", "Add the ultrapure-water EEM of the same day.");
        else Say(Files, Status.Good, $"{Count(FileKind.Blank)} blank EEM(s).");
        if (Count(FileKind.Absorbance) == 0) Say(Files, Status.Warning, "No absorbance data. Optional, but the inner filter correction is skipped.", "Add absorbance spectra if the samples are coloured or concentrated.");
        else Say(Files, Status.Good, $"{Count(FileKind.Absorbance)} absorbance file(s).");
        if (Count(FileKind.Raman) > 0) Say(Files, Status.Good, $"{Count(FileKind.Raman)} water Raman scan(s).");
        else if (Count(FileKind.Blank) > 0) Say(Files, Status.Good, "No separate Raman scan. The 350 nm line of the blank is used instead.");
        else Say(Files, Status.Warning, "No Raman scan and no blank. Results stay in arbitrary units.", "Add a water Raman scan to compare with other studies.");
        foreach (var f in Project.Files.Where(f => f.Include && f.Confidence == "Low")) Say(Files, Status.Warning, $"{f.DisplayName}: {f.Reason}.", "Set its type by hand in the table.");
        Files.Done = true;
    }

    // ---------------------------------------------------------------- 2 Check data
    /// <summary>The file table as it was when the data were last read. Any change means: read again.</summary>
    string read = "";
    string Selection() => string.Join("\n", Project.Files.Where(f => f.Include).Select(f => $"{f.Path}|{f.Sheet}|{f.Kind}|{f.SampleName}|{f.Batch}|{f.Group}|{f.Dilution}|{f.Doc}")) + O.Study;

    public void CheckData()
    {
        read = Selection(); Reset(1); Samples = []; blanks.Clear(); raman.Clear(); absorbance.Clear(); absBlanks.Clear();
        var cache = new Dictionary<string, List<Table>>();
        foreach (var f in Project.Files.Where(f => f.Include && f.Kind != FileKind.Ignore))
            try
            {
                if (!cache.TryGetValue(f.Path, out var tables)) cache[f.Path] = tables = TableReader.Read(f.Path);
                var t = tables.First(x => x.Sheet == f.Sheet);
                switch (f.Kind)
                {
                    case FileKind.Sample: { var e = TableReader.ToEem(t, f.SampleName); e.Group = f.Group; Inspect(f, e); Samples.Add(new SampleSet { File = f, Raw = e }); break; }
                    case FileKind.Blank: { var e = TableReader.ToEem(t, f.SampleName); Inspect(f, e); blanks.Add((f, e)); break; }
                    case FileKind.Absorbance: foreach (var s in TableReader.ToSpectra(t, f.SampleName)) (FileDetector.Has(s.Name, FileDetector.BlankWords) ? absBlanks : absorbance).Add((f, s)); break;
                    case FileKind.Raman: foreach (var s in TableReader.ToSpectra(t, f.SampleName)) raman.Add((f, s)); break;
                }
            }
            catch (Exception e) { Say(Check, Status.Blocked, $"{f.DisplayName} could not be read as {f.Kind}: {e.Message}", "Fix the file, change its type, or untick it in the Files step."); }

        if (Samples.Count == 0) { Say(Check, Status.Blocked, "There are no readable samples.", "Go back to the Files step."); return; }
        foreach (var d in Samples.GroupBy(s => s.Raw.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())
        {
            Say(Check, Status.Warning, $"{d.Count()} samples are called {d.Key}. Their folder name or a number is added to tell them apart.");
            foreach (var s in d) if (s.File.Batch != "") s.Raw.Name = $"{s.File.Batch}/{s.Raw.Name}";
        }
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var s in Samples) { string plain = s.Raw.Name; for (int n = 2; !taken.Add(s.Raw.Name); n++) s.Raw.Name = $"{plain} ({n})"; }
        foreach (var s in Samples.Where(s => !(s.File.Dilution > 0))) Say(Check, Status.Blocked, $"{s.Raw.Name}: the dilution factor must be above 0.", "Correct it in the Files step.");

        int diluted = Samples.Count(s => s.File.Dilution != 1);
        const string How = "Dilution factor = final volume / volume of sample. Enter it in the Dilution column of the Files step. Measure absorbance on the same diluted solution.";
        if (O.Study == StudyType.Qualitative) Say(Check, Status.Good, "Qualitative study: component spectra and peak positions can be read without dilution factors." + (diluted == 0 ? " If samples were diluted, do not compare Fmax between samples, because no factor was entered." : ""), How);
        else if (O.Study == StudyType.Quenching) Say(Check, diluted == 0 ? Status.Warning : Status.Good, diluted == 0 ? "Quenching study: every dilution factor is 1. Dilution lowers fluorescence just as quenching does, so a missing factor looks like binding." : $"Quenching study: {diluted} sample(s) have a dilution factor.", How + " For a titration use (start volume + added metal solution) / start volume, multiplied by any earlier dilution.");
        else if (diluted == 0) Say(Check, Status.Good, "Every dilution factor is 1 (undiluted).", "If samples were diluted: " + char.ToLowerInvariant(How[0]) + How[1..]);

        // Pair each sample with its absorbance by sample code. A match in the same batch comes first.
        foreach (var s in Samples)
        {
            string code = FileDetector.Code(s.File.SampleName);
            s.AbsMeasured = absorbance.Where(a => FileDetector.Code(a.Data.Name) == code).OrderByDescending(a => a.File.Batch == s.File.Batch).FirstOrDefault().Data;
            if (s.AbsMeasured != null || code == "" || !char.IsDigit(code[^1])) continue;
            // A folder such as "ABC_24__" lacks its time unit. Accept the partner only when there is exactly one.
            var near = absorbance.Where(a => FileDetector.Code(a.Data.Name) is var c && (c == code + "h" || c == code + "m")).ToList();
            if (near.Count == 1) { s.AbsMeasured = near[0].Data; Say(Check, Status.Good, $"{s.Raw.Name} has no time unit in its name. It was paired with the absorbance {near[0].Data.Name}."); }
        }
        if (absorbance.Count > 0)
        {
            if (absBlanks.Count > 0) Say(Check, Status.Good, $"{absBlanks.Count} absorbance blank(s) were found. They are subtracted from the absorbance spectra.");
            else Say(Check, Status.Good, "The absorbance files hold no blank spectrum, so none can be subtracted. That is right if the spectrophotometer was zeroed with the blank or had it in the reference beam.", "Otherwise add the blank as a column or file with the word blank in its name.");
        }
        var twice = absorbance.GroupBy(a => (a.File.Batch, Code: FileDetector.Code(a.Data.Name))).Where(g => g.Count() > 1 && Samples.Any(s => FileDetector.Code(s.File.SampleName) == g.Key.Code)).Select(g => g.First().Data.Name).ToList();
        if (twice.Count > 0) Say(Check, Status.Warning, $"More than one absorbance spectrum fits the same sample: {string.Join(", ", twice.Take(6))}. The first one is used.", "Untick the file that should not be used, or give the spectra different names.");
        PrepareAbsorbance();
        int missing = Samples.Count(s => s.Abs == null);
        if (absorbance.Count > 0 && missing > 0)
            Say(Check, Status.Warning, $"{missing} of {Samples.Count} samples have no matching absorbance: {string.Join(", ", Samples.Where(s => s.Abs == null).Take(6).Select(s => s.Raw.Name))}{(missing > 6 ? ", ..." : "")}. They would not get an inner filter correction, while the others would.",
                "Give both files the same sample code, for example S01 and S01_abs.");
        var offset = new List<(string Name, double Tail)>();
        foreach (var s in Samples.Where(s => s.AbsBlanked != null))
        {
            if (s.AbsBlanked!.V.Average() is < -0.005) Say(Check, Status.Warning, $"{s.Raw.Name}: absorbance is negative.", "Check the baseline of the absorbance scan.");
            double tail = Enumerable.Range(690, 11).Select(w => s.AbsBlanked.At(w)).Where(double.IsFinite).DefaultIfEmpty(0).Average();
            if (tail > 0.02) offset.Add((s.Raw.Name, tail));
        }
        if (offset.Count > 0)
            Say(Check, Status.Warning, $"{offset.Count} sample(s) have an absorbance near 700 nm above 0.02, and it should be close to 0. Particles or a baseline offset raise it. {string.Join(", ", offset.OrderByDescending(q => q.Tail).Select(q => $"{q.Name} {q.Tail:0.000}"))}.", O.AbsBaseline ? "The offset is subtracted. Filtering the samples (0.45 um or finer) before the measurement is better, because particles also scatter in the EEM." : "Filter the samples, or switch on the absorbance baseline in the Correct step.");
        var grids = Samples.GroupBy(s => (s.Raw.Ex.Length, s.Raw.Em.Length, s.Raw.Ex[0], s.Raw.Em[0])).Count();
        if (grids > 1) Say(Check, Status.Warning, $"The samples were measured on {grids} different wavelength grids. They will be interpolated to the grid they share.", "Best practice is one instrument method for all samples.");
        int jump = Samples.Count(s => Corrections.EndFault(s.Raw, O)); cutEnd = jump > 0;
        if (cutEnd) Say(Check, Status.Good, $"{jump} sample(s) jump sharply in the last few nm of the emission scan, away from any scatter line. That is a measuring or export fault, and it can create a false component. The last {Corrections.FaultWidth:0} nm of every scan are left out.");
        var r = Samples[0].Raw;
        Say(Check, Status.Good, $"{Samples.Count} samples were read. First one: excitation {r.Ex[0]:0}-{r.Ex[^1]:0} nm ({r.Ex.Length} steps), emission {r.Em[0]:0}-{r.Em[^1]:0} nm ({r.Em.Length} steps).");
        ChooseStep();
        if (!Samples.All(s => s.Raw.Em[^1] > s.Raw.Ex[^1])) Say(Check, Status.Warning, "In some files emission does not go beyond excitation, so rows and columns may be swapped.", "Look at the maps in this step.");
        Check.Done = true;

        void Inspect(DataFile f, Eem e)
        {
            var v = e.F.Cast<double>().ToArray(); int bad = v.Count(double.IsNaN); double max = v.Where(double.IsFinite).DefaultIfEmpty(0).Max();
            if (max <= 0) { Say(Check, Status.Blocked, $"{f.DisplayName}: there is no positive signal.", "Check the file, or untick it."); return; }
            if (bad > v.Length / 10) Say(Check, Status.Warning, $"{f.DisplayName}: {100.0 * bad / v.Length:0} % of the cells are empty or not numbers.", "Gaps in one sample do not count in the fit. Cells that are missing in half of the samples or more are left out.");
            if (v.Count(x => x == max) > 5) Say(Check, Status.Warning, $"{f.DisplayName}: the highest value ({max:G4}) occurs {v.Count(x => x == max)} times. The detector was probably saturated.", "If that lies outside the scatter lines, dilute and measure again.");
        }
    }

    /// <summary>Emission points closer together than this (nm) only slow the fit down.</summary>
    const double FineStep = 0.75, StandardStep = 5;
    static double Spacing(double[] em) => (em[^1] - em[0]) / (em.Length - 1);

    /// <summary>In a new project the app sets the emission step for very fine scans, until the user changes it.</summary>
    void ChooseStep()
    {
        if (Project.AutoStep is not { } last) return;
        if (O.EmStep != last) { Project.AutoStep = null; return; }
        var measured = O.Clone(); measured.EmStep = 0; double[] em;
        try { em = Corrections.CommonGrid([.. Samples.Select(s => s.Raw)], measured).Em; } catch (InvalidOperationException) { return; }
        // A short scan keeps its measured points, because too few steps would be left for a model.
        bool fine = Spacing(em) < FineStep && em[^1] - em[0] >= 20 * StandardStep;
        Project.AutoStep = O.EmStep = fine ? StandardStep : 0;
        if (fine) Say(Check, Status.Good, $"The emission was measured every {Spacing(em):0.##} nm, so the app set Emission step to {StandardStep:0} nm. " + (O.EmAverage ? "Every measured point still counts, because the points in each step are averaged." : "Average all points in each step is switched off, so single points are read."), "You can change it in the Correct step. 0 keeps every measured point.");
    }

    // ---------------------------------------------------------------- 3 Correct
    static List<T> Partners<T>(List<(DataFile File, T Data)> all, DataFile s) { var same = all.Where(x => x.File.Batch == s.Batch).Select(x => x.Data).ToList(); return same.Count > 0 ? same : [.. all.Select(x => x.Data)]; }

    /// <summary>Blank and baseline of the absorbance spectra, with the settings of this moment.</summary>
    void PrepareAbsorbance()
    {
        var plain = new Settings { AbsBaseline = false };
        foreach (var s in Samples)
        {
            s.Abs = s.AbsBlanked = null; s.AbsOffset = 0; if (s.AbsMeasured == null) continue;
            var water = Partners(absBlanks, s.File); Spectrum? blank = water.Count == 0 ? null : water.Count == 1 ? water[0] : new("blank", water[0].Wl, [.. water[0].Wl.Select(w => water.Average(b => b.At(w)))]);
            s.AbsBlanked = Corrections.Absorbance(s.AbsMeasured, blank, plain).Result; (s.Abs, s.AbsOffset) = Corrections.Absorbance(s.AbsBlanked, null, O);
        }
    }

    /// <summary>One sample after each correction, in the order in which they are applied. The last one is what the indices are read from.</summary>
    public List<(string Name, Eem Data)> Stages(SampleSet s)
    {
        var list = new List<(string, Eem)> { ("Raw", s.Raw) }; var e = s.Raw.Clone(); if (cutEnd) Corrections.CutEnd(e);
        void Blank() { if (!sub) return; Corrections.Subtract(e, Corrections.Average(Partners(blanks, s.File))); list.Add(("Blank subtracted", e.Clone())); }
        void Filter() { if (!ife) return; Corrections.InnerFilter(e, s.Abs!, O.PathLengthCm, O); list.Add(("Inner filter corrected", e.Clone())); }
        if (O.BlankFirst) { Blank(); Filter(); } else { Filter(); Blank(); }
        if (Samples.IndexOf(s) is >= 0 and var i && (norm || s.File.Dilution != 1)) { Corrections.Scale(e, s.File.Dilution * (norm ? 1 / areas[i] : 1)); list.Add((norm ? "Raman units" : "Dilution", e.Clone())); }
        // The last two pictures split the scatter treatment, so that the cut and the bridge can both be seen.
        if (O.RemoveScatter)
        {
            var cut = O.Clone(); cut.Rayleigh1Fix = cut.Raman1Fix = cut.Rayleigh2Fix = cut.Raman2Fix = BandFix.Missing; if (cut.Impossible == ImpossibleFix.Zero) cut.Impossible = ImpossibleFix.Missing; cut.Negatives = NegativeFix.Keep;
            if (O.Rayleigh1Fix == BandFix.Keep) cut.Rayleigh1Fix = BandFix.Keep; if (O.Raman1Fix == BandFix.Keep) cut.Raman1Fix = BandFix.Keep; if (O.Rayleigh2Fix == BandFix.Keep) cut.Rayleigh2Fix = BandFix.Keep; if (O.Raman2Fix == BandFix.Keep) cut.Raman2Fix = BandFix.Keep;
            list.Add(("Scatter and Ex > Em cut out", Corrections.ForIndices(e, cut)));
        }
        list.Add(("Bands bridged, negatives treated", Corrections.ForIndices(e, O))); return list;
    }

    /// <summary>The data cube for a set of correction choices.</summary>
    Tensor Build(Settings o, double[] ex, double[] em, bool keep)
    {
        bool mean = o.EmStep > 0 && o.EmAverage; var final = new Eem[Samples.Count]; var below = new double[Samples.Count];
        Parallel.For(0, Samples.Count, i =>
        {
            var s = Samples[i]; var f = mean ? s.Full.ResampleMean(ex, em, o.EmStep, (x, m) => Corrections.IsScatter(x, m, o)) : s.Full.Resample(ex, em);
            f.Name = s.Raw.Name; f.Group = s.File.Group; int n = Corrections.Clean(f, o); below[i] = 100.0 * n / f.F.Length; final[i] = f;
        });
        if (keep) for (int i = 0; i < final.Length; i++) { Samples[i].Final = final[i]; Samples[i].NegativePercent = below[i]; }
        return Tensor.From([.. final], o.NormaliseSamples);
    }

    public void RunCorrections()
    {
        if (O.Problem() is { } wrong) throw new ArgumentException(wrong);
        if (Samples.Count == 0 || read != Selection()) { CheckFiles(); if (Files.Status != Status.Blocked) CheckData(); }
        Reset(2); Applied = []; Audit = []; Unit = "a.u.";
        if (Check.Status == Status.Blocked || Samples.Count == 0) { Say(Correct, Status.Blocked, "The data check has a blocking problem.", "Solve it in the Check data step first."); return; }
        void Log(string step, string method, string extent) => Audit.Add(new(step, method, extent));

        PrepareAbsorbance(); cutEnd = Samples.Any(s => Corrections.EndFault(s.Raw, O));
        if (cutEnd) Log("End of scan", $"Last {Corrections.FaultWidth:0} nm of emission left out", "All samples, because of a jump at the end of the scan");
        if (absorbance.Count > 0)
        {
            if (absBlanks.Count > 0) Log("Absorbance blank", "Subtracted from every absorbance spectrum", $"{absBlanks.Count} blank spectrum/spectra"); else Log("Absorbance blank", "Not subtracted", "The files hold no blank spectrum");
            var off = Samples.Where(s => s.Abs != null).Select(s => s.AbsOffset).ToList();
            if (!O.AbsBaseline) Log("Absorbance baseline", "Not subtracted", "Switched off");
            else if (off.Any(double.IsNaN)) { Say(Correct, Status.Warning, $"The absorbance scans do not reach {O.AbsBaseFrom:0}-{O.AbsBaseTo:0} nm, so no baseline was subtracted.", "Change the baseline window in the settings."); Log("Absorbance baseline", "Not subtracted", "Scan does not cover the window"); }
            else if (off.Count > 0) { Applied.Add($"absorbance baseline subtraction (mean of {O.AbsBaseFrom:0}-{O.AbsBaseTo:0} nm)"); Log("Absorbance baseline", $"Mean of {O.AbsBaseFrom:0}-{O.AbsBaseTo:0} nm subtracted", $"Offset {off.Min():0.000} to {off.Max():0.000}"); }
        }

        if (O.SubtractBlank && blanks.Count > 0)
        {
            var r = Samples.Select(s => (Eem: s.Raw, Water: Partners(blanks, s.File))).ToList(); double Low(double set, Func<Eem, double> f) => Math.Max(set, r.Max(q => f(q.Eem))); double High(double set, Func<Eem, double> f) => Math.Min(set, r.Min(q => f(q.Eem)));
            double x0 = Low(O.ExMin, e => e.Ex[0]), x1 = High(O.ExMax, e => e.Ex[^1]), m0 = Low(O.EmMin, e => e.Em[0]), m1 = High(O.EmMax, e => e.Em[^1]);
            if (r.Any(q => q.Water.Any(b => b.Ex[0] > x0 + 0.01 || b.Ex[^1] < x1 - 0.01 || b.Em[0] > m0 + 0.01 || b.Em[^1] < m1 - 0.01))) Say(Correct, Status.Warning, "A blank covers a smaller wavelength range than the samples. Nothing can be subtracted outside it, so those cells are left out.", "Measure the blank with the same settings as the samples.");
        }

        // Inner filter correction is applied to all samples or to none, so that they stay comparable.
        ife = O.InnerFilter && Samples.All(s => s.Abs != null); sub = O.SubtractBlank && blanks.Count > 0;
        if (O.InnerFilter && !ife) Say(Correct, Status.Warning, absorbance.Count == 0 ? "The inner filter correction was skipped, because there is no absorbance data." : "The inner filter correction was skipped, because some samples have no absorbance. Correcting only a part would make the samples incomparable.", "Add the missing absorbance files, or untick those samples.");
        if (O.SubtractBlank && !sub) Say(Correct, Status.Warning, "Blank subtraction was skipped, because there is no blank.");

        areas = new double[Samples.Count]; norm = O.RamanNormalise;
        for (int i = 0; i < Samples.Count; i++)
        {
            var scans = Partners(raman, Samples[i].File);
            if (scans.Count == 0) scans = [.. Partners(blanks, Samples[i].File).Select(b => Corrections.RamanFromBlank(b, O.RamanEx)).OfType<Spectrum>()];
            areas[i] = scans.Count == 0 ? double.NaN : scans.Average(x => Corrections.RamanArea(x, O));
        }
        if (norm && areas.Any(a => !(a > 0)))
        {
            norm = false; Say(Correct, Status.Warning, "Raman normalisation was skipped, because no usable water Raman peak was found for every sample. Results stay in arbitrary units.", "Add a water Raman scan (350 nm excitation, emission 365-450 nm).");
        }
        if (norm && areas.Max() / areas.Min() > 1.3) Say(Correct, Status.Warning, $"The water Raman area differs by a factor of {areas.Max() / areas.Min():0.0} between days. The normalisation corrects this, but check the lamp and the settings.");

        double worst = 0; string worstName = ""; Eem?[] water = [.. Samples.Select(s => sub ? Corrections.Average(Partners(blanks, s.File)) : null)];
        for (int i = 0; i < Samples.Count; i++)
        {
            var s = Samples[i]; var e = s.Raw.Clone(); if (cutEnd) Corrections.CutEnd(e);
            if (sub && O.BlankFirst) Corrections.Subtract(e, water[i]!);
            if (ife) { double a = Corrections.InnerFilter(e, s.Abs!, O.PathLengthCm, O); if (a > worst) { worst = a; worstName = s.Raw.Name; } }
            if (sub && !O.BlankFirst) Corrections.Subtract(e, water[i]!);
            if (norm) Corrections.Scale(e, 1 / areas[i]);
            if (s.File.Dilution != 1) Corrections.Scale(e, s.File.Dilution);
            s.Full = e;
        }
        Parallel.ForEach(Samples, s => (s.Index, s.IndexNote) = Indices.For(Corrections.ForIndices(s.Full, O), s.Abs, s.AbsBlanked, s.File, O));
        void NoteBlank() { if (sub) { Applied.Add("blank subtraction"); Log("Blank", "Ultrapure-water EEM subtracted" + (O.BlankFirst ? ", before the inner filter correction" : ", after the inner filter correction"), $"{blanks.Count} blank(s)"); } else Log("Blank", "Not subtracted", O.SubtractBlank ? "No blank EEM" : "Switched off"); }
        void NoteFilter() { if (ife) { Applied.Add("inner filter correction (absorbance method)"); Log("Inner filter", "F x 10^((Aex + Aem) / 2)", $"Largest factor {Math.Pow(10, worst / 2):0.00} ({worstName})"); } else Log("Inner filter", "Not corrected", O.InnerFilter ? "Absorbance is missing" : "Switched off"); }
        if (O.BlankFirst) { NoteBlank(); NoteFilter(); } else { NoteFilter(); NoteBlank(); }
        if (ife && worst > 1.5) Say(Correct, Status.Warning, $"{worstName} has a total absorbance (excitation + emission) of {worst:0.00} per cm. Above about 1.5 the correction becomes unreliable.", "Dilute that sample, measure it again, and enter the dilution factor.");
        if (norm) { Applied.Add("Raman normalisation"); Unit = "R.U."; Log("Raman units", $"Divided by the water Raman area at ex {O.RamanEx:0}, em {O.RamanFrom:0}-{O.RamanTo:0} nm", $"Area {areas.Min():G4}" + (areas.Max() > areas.Min() ? $" to {areas.Max():G4}" : "")); } else Log("Raman units", "Not applied", "Intensities are in arbitrary units");
        if (Samples.Any(s => s.File.Dilution != 1)) { Applied.Add("dilution correction"); Log("Dilution", "Multiplied by the dilution factor", $"{Samples.Count(s => s.File.Dilution != 1)} sample(s)"); }

        var (ex, em) = Corrections.CommonGrid([.. Samples.Select(s => s.Full)], O); bool mean = O.EmStep > 0 && O.EmAverage;
        if (O.EmStep > 0) { Applied.Add(mean ? $"averaging of all measured emission points in steps of {O.EmStep:0.##} nm" : $"interpolation of emission to steps of {O.EmStep:0.##} nm"); Log("Emission step", mean ? "Mean of all measured points in each step" : "Read at single points", $"{O.EmStep:0.##} nm"); }
        Data = Build(O, ex, em, true);
        // Wavelengths at the ends that hold no data, for example after a cut scan end, would get a loading of 0. That looks like a sudden drop of the spectrum.
        double[] ex1 = ex[Data.Kp.Min()..(Data.Kp.Max() + 1)], em1 = em[Data.Jp.Min()..(Data.Jp.Max() + 1)];
        if (ex1.Length < ex.Length || em1.Length < em.Length)
        {
            if (ex1.Length < 5 || em1.Length < 10) throw new InvalidOperationException("Too few wavelengths hold data after the corrections. Check the wavelength limits and the scatter widths.");
            Log("Range", "Wavelengths without data at the ends left out", $"Model range: excitation {ex1[0]:0.#}-{ex1[^1]:0.#} nm, emission {em1[0]:0.#}-{em1[^1]:0.#} nm");
            (ex, em) = (ex1, em1); Data = Build(O, ex, em, true);
        }
        LogScatter(ex, em, Log);
        double fine = Spacing(em);
        if (O.EmStep == 0 && fine < FineStep) Say(Correct, Status.Warning, $"The emission was measured every {fine:0.##} nm, which gives {em.Length} points per scan. Fluorescence spectra are much smoother than that, so the fit becomes slow without gaining detail.", "Set Emission step to 5 nm and keep Average all points in each step switched on. Every measured point still counts.");
        double negative = Samples.Average(s => s.NegativePercent);
        string low = O.Negatives switch { NegativeFix.Zero => "set to zero", NegativeFix.Missing => "set to missing (NaN)", _ => "kept" };
        Log("Values below zero", char.ToUpperInvariant(low[0]) + low[1..], $"{negative:0.0} % of the cells on average, {Samples.Max(s => s.NegativePercent):0.0} % at most ({Samples.MaxBy(s => s.NegativePercent)!.Raw.Name})");
        if (negative > 0 && O.Negatives != NegativeFix.Keep) Applied.Add($"values below zero {low}");
        if (O.NormaliseSamples) { Applied.Add("scaling of each sample to unit norm during fitting (reversed afterwards)"); Log("Unit norm", "Each sample divided by its norm during the fit, reversed for Fmax", "All samples"); }

        if (ife && Data.P < 0.25 * Data.J * Data.K) Say(Correct, Status.Warning, "Many cells were lost. The absorbance scans may not cover the whole wavelength range.", "Absorbance should reach from the lowest excitation to the highest emission wavelength.");
        if (negative > 10) Say(Correct, Status.Warning, $"{negative:0} % of the corrected values were below zero.", "The blank may be too strong, or from another day.");
        if (O.Negatives == NegativeFix.Missing && negative > 1) Say(Correct, Status.Warning, "Values below zero are treated as missing. Noise around zero then loses its lower half, so weak samples and weak components come out a little too high.", "Compare with the option Zero or Keep.");
        var hollow = Samples.Where(s => s.NegativePercent > 30).OrderByDescending(s => s.NegativePercent).ToList();
        if (hollow.Count > 0) Say(Correct, Status.Warning, $"{hollow.Count} sample(s) are below the blank in more than 30 % of the range: {string.Join(", ", hollow.Take(10).Select(s => $"{s.Raw.Name} {s.NegativePercent:0} %"))}{(hollow.Count > 10 ? ", ..." : "")}. They hold little more fluorescence than water.", "Their indices and Fmax values are uncertain. Do not read much into them.");
        double[] sig = [.. Samples.Select(s => s.Final.F.Cast<double>().Where(double.IsFinite).DefaultIfEmpty(0).Average())]; double med = Stats.Quantile([.. sig.Order()], 0.5);
        var weak = Samples.Zip(sig).Where(q => q.Second < 0.05 * med).OrderBy(q => q.Second).Select(q => $"{q.First.Raw.Name} {100 * q.Second / med:0} %").ToList();
        if (weak.Count > 0) Say(Correct, Status.Warning, $"{weak.Count} sample(s) have a very weak signal compared with the typical sample: {string.Join(", ", weak)}. They may be blanks or failed measurements.", "Check them, and untick them if needed.");
        var noisy = Samples.Select(s => (s.Raw.Name, Share: Corrections.NoiseShare(s.Final))).Where(q => q.Share > 0.33).OrderByDescending(q => q.Share).ToList();
        if (noisy.Count > 0)
        {
            string list = string.Join(", ", noisy.Take(12).Select(q => $"{q.Name} {100 * q.Share:0} %")) + (noisy.Count > 12 ? ", ..." : "");
            if (O.NormaliseSamples) Say(Correct, Status.Warning, $"{noisy.Count} weak sample(s) are largely noise (estimated share: {list}). Unit norm gives them the same weight as strong samples, so their noise can hide minor components.", "Switch off Unit norm while fitting, and compare the results.");
            else Say(Correct, Status.Good, $"{noisy.Count} weak sample(s) are largely noise (estimated share: {list}). Without unit norm they have little weight in the model. Their own Fmax values are uncertain.");
        }
        Say(Correct, Status.Good, $"Applied: {string.Join("; ", Applied)}.");
        Say(Correct, Status.Good, $"Data for the model: {Data.I} samples x {Data.J} emission x {Data.K} excitation. {100.0 * Data.P / (Data.J * Data.K):0} % of the cells are used." + (Data.Holes != null ? $" {100.0 * Data.Holes.Length / Data.X.Length:0.0} % of these are gaps in single samples, which do not count in the fit." : ""));
        Finish(Correct);
    }

    /// <summary>What happened to each band: how many cells it holds, and how many of them were filled again.</summary>
    void LogScatter(double[] ex, double[] em, Action<string, string, string> log)
    {
        if (!O.RemoveScatter) { log("Scatter", "Not removed", "Switched off"); Say(Correct, Status.Warning, "Scatter was not removed. It does not follow the PARAFAC model and often creates false components."); return; }
        var cells = (from j in Enumerable.Range(0, em.Length) from k in Enumerable.Range(0, ex.Length) select (j, k, Zones: Corrections.Zones(ex[k], em[j], O).ToList())).ToList(); double all = cells.Count;
        var parts = new List<string>();
        foreach (var (zone, name, width, fix) in new[] { (Corrections.Zone.Rayleigh1, "1st-order Rayleigh", O.Rayleigh1, O.Rayleigh1Fix), (Corrections.Zone.Raman1, "1st-order Raman", O.Raman1, O.Raman1Fix), (Corrections.Zone.Rayleigh2, "2nd-order Rayleigh", O.Rayleigh2, O.Rayleigh2Fix), (Corrections.Zone.Raman2, "2nd-order Raman", O.Raman2, O.Raman2Fix) })
        {
            var mine = cells.Where(c => c.Zones.Contains(zone)).ToList(); int filled = mine.Count(c => Samples.Any(s => double.IsFinite(s.Final.F[c.j, c.k])));
            log(name, fix == BandFix.Keep ? "Kept" : $"Cut out, +/- {width:0.#} nm" + (fix == BandFix.Interpolate && filled > 0 ? ", then bridged by shape-preserving cubic interpolation" : ", left missing"),
                mine.Count == 0 ? "Outside the model range" : $"{100 * mine.Count / all:0.0} % of the cells" + (fix != BandFix.Interpolate ? "" : filled == 0 ? ". They could not be bridged, because there is no signal on one side" : filled == mine.Count ? ", all bridged" : $", {100.0 * filled / mine.Count:0} % of them bridged. The rest had no signal on one side"));
            if (fix != BandFix.Keep && mine.Count > 0) parts.Add($"{name} +/- {width:0.#} nm {(fix == BandFix.Interpolate && filled > 0 ? "interpolated" : "missing")}");
        }
        var not = cells.Count(c => c.Zones.Contains(Corrections.Zone.Impossible)); log("Impossible region (Ex > Em)", O.Impossible switch { ImpossibleFix.Missing => "Left missing", ImpossibleFix.Zero => "Set to zero", _ => "Kept" }, $"{100 * not / all:0.0} % of the cells, besides the Rayleigh band");
        if (parts.Count > 0) Applied.Add("removal of scatter bands (" + string.Join(", ", parts) + ")");
        if (O.Impossible != ImpossibleFix.Keep) Applied.Add($"emission below excitation {(O.Impossible == ImpossibleFix.Zero ? "set to zero" : "removed")}"); else Say(Correct, Status.Warning, "The region where excitation is above emission was kept. No fluorescence can occur there.");
    }

    // ---------------------------------------------------------------- 4 Find components
    public void FitModels(Action<string>? log = null, CancellationToken stop = default)
    {
        Reset(3);
        if (Data == null || Correct.Status == Status.Blocked || !Correct.Done) { Say(Model, Status.Blocked, "There is no corrected data.", "Run the Correct step first."); return; }
        int hi = Math.Min(Math.Min(O.MaxComponents, 8), Math.Max(1, Data.I - 1)), lo = Math.Clamp(O.MinComponents, 1, hi);
        for (int r = lo; r <= hi; r++) Models.Add(Validation.Evaluate(Data, r, O, log, stop));
        for (int i = 1; i < Models.Count; i++) Models[i].Gain = 100 * (1 - Models[i].Fit.Sse / Models[i - 1].Fit.Sse);
        foreach (var m in Models)
        {
            if (!m.Fit.Converged) Say(Model, Status.Warning, $"{m.R} components: the fit had not settled after {m.Fit.Iterations} iterations.", "Raise the maximum number of iterations, or do not use this model.");
            else if (m.StartsAgreeing < 2 && m.Starts > 1) Say(Model, Status.Warning, $"{m.R} components: only one of {m.Starts} random starts reached the best fit, so it may not be the true optimum.", "Raise the number of random starts.");
        }
        if (O.SplitBy == SplitMode.WholeGroups && Data.Groups.Distinct().Count() < 4) Say(Model, Status.Warning, "Splitting by whole groups needs at least 4 groups. The samples were divided at random instead.", "Fill in the Group column in the Files step.");
        else if (O.SplitBy == SplitMode.WholeGroups && Models.Any(m => m.Splits.Count == 0) && Data.I >= 8) Say(Model, Status.Warning, "Some split halves would hold too few samples, because the groups differ much in size. Split-half validation was not possible for every model.", "Divide the samples at random or alternating.");
        // One way of dividing the samples can pass by luck. Start with the largest model, and stop at the first one that holds.
        if (O.SplitBy != SplitMode.Alternating)
            foreach (var m in Models.OrderByDescending(m => m.R).Where(m => m.SplitsPassed > 0 && Advisor.Worth(m, O)))
            {
                for (int i = 1; i <= O.SplitRepeats; i++)
                {
                    stop.ThrowIfCancellationRequested(); log?.Invoke($"{m.R} components: split-half with other splits, {i} of {O.SplitRepeats}");
                    var o = O.Clone(); o.SplitSeed = O.SplitSeed + i; if (Validation.SplitHalf(Data, m.R, o, stop) is { Count: > 0 } more) m.MoreSplits.Add(more);
                    if (m.Divisions - m.DivisionsPassed(3) > 0.2 * (O.SplitRepeats + 1)) break;   // It can no longer reach 80 %.
                }
                if (m.Holds(3)) break;
            }
        Advice = Advisor.Choose(Models, O);
        foreach (var m in Models.Where(m => m.SplitsPassed == 3 && m.Divisions > 1 && !m.Holds(3) && m.R != Advice.Recommended))
            Say(Model, Status.Warning, $"{m.R} components pass all split-half tests in only {m.DivisionsPassed(3)} of {m.Divisions} ways to divide the samples, so this number is not stable.", "Do not rely on it. A few unusual samples may cause it. See which samples have high leverage in the Validate step.");
        if (Advice.Recommended is { } n) { Say(Model, Advice.Strength == "Strong" ? Status.Good : Status.Warning, $"Suggested model: {n} components. Support: {Advice.Strength.ToLowerInvariant()}.", string.Join(" ", Advice.Reasons)); }
        else Say(Model, Status.Warning, "No number of components can be recommended.", string.Join(" ", Advice.Reasons));
        Selected = Models.FirstOrDefault(m => m.R == Advice.Recommended) ?? Models.OrderByDescending(m => m.SplitsPassed).ThenBy(m => m.R).First();
        Finish(Model);
    }

    // ---------------------------------------------------------------- 5 Validate
    public void ValidateSelected(Action<string>? log = null, CancellationToken stop = default)
    {
        Reset(4);
        if (Outdated(Correct) || Outdated(Model)) { Say(Validate, Status.Blocked, "The files or settings were changed after the models were fitted, so the models no longer belong to them.", "Press Fit and test all in the Find components step, or Run everything."); return; }
        if (Selected is not { } m || Data == null) { Say(Validate, Status.Blocked, "There is no model yet.", "Run the Find components step first."); return; }
        Say(Validate, m.Explained >= 95 ? Status.Good : Status.Warning, $"Explained variation: {m.Explained:0.00} %.", m.Explained >= 95 ? "" : "A good EEM model usually explains far more. Look for leftover scatter, noise or outliers.");
        if (m.Splits.Count == 0) Say(Validate, Status.Warning, "Split-half validation was not possible with so few samples.", "Add samples.");
        else Say(Validate, m.SplitsPassed == 3 ? Status.Good : m.SplitsPassed == 0 ? Status.Blocked : Status.Warning, $"Split-half: {m.SplitsPassed} of 3 tests passed.", m.SplitsPassed == 3 ? "" : "Try one component fewer, or remove outliers and run again.");
        if (m.Divisions > 1) Say(Validate, m.Holds(3) ? Status.Good : Status.Warning, $"Repeated split-half: all 3 tests passed in {m.DivisionsPassed(3)} of {m.Divisions} ways to divide the samples.", m.Holds(3) ? "" : "The result depends on how the samples are divided. Try fewer components.");
        Say(Validate, m.CoreConsistency >= O.MinCoreConsistency ? Status.Good : Status.Warning, m.CoreConsistency < 0 ? "Core consistency: below 0 %." : $"Core consistency: {m.CoreConsistency:0} %.", m.CoreConsistency >= O.MinCoreConsistency ? "" : "Low values can mean too many components. They are also common in valid models of natural organic matter, so judge this together with split-half.");
        Say(Validate, m.MaxSimilarity < O.MaxTwinSimilarity ? Status.Good : Status.Warning, $"Highest similarity between two components: {m.MaxSimilarity:0.00}.", m.MaxSimilarity < O.MaxTwinSimilarity ? "" : "Two components are nearly the same. Use one fewer.");

        SpectralFlags = Validation.SpectralSense(Data, m.Fit);
        if (SpectralFlags.Count == 0) Say(Validate, Status.Good, "Every component has the spectral shape expected of a fluorophore.");
        foreach (var g in SpectralFlags.GroupBy(q => q.Component)) Say(Validate, Status.Warning, $"C{g.Key + 1}: {string.Join("; ", g.Select(q => q.What))}.", "Atypical shapes can mean leftover scatter, mixed fluorophores or too many components. Look at the spectra before you interpret this component.");
        var tied = new List<string>(); for (int f = 0; f < m.R; f++) for (int g = f + 1; g < m.R; g++) { double r = Stats.Pearson(Grid.Column(m.Fmax, f), Grid.Column(m.Fmax, g)); if (r > 0.95) tied.Add($"C{f + 1} and C{g + 1} ({r:0.00})"); }
        if (tied.Count > 0) Say(Validate, Status.Warning, $"These components rise and fall almost together: {string.Join(", ", tied)}. PARAFAC needs independent variation to separate them well.", O.NormaliseSamples ? "More varied samples would help." : "Try Unit norm while fitting, which removes shared concentration differences (Murphy 2013).");

        Outliers = Validation.Outliers(m);
        if (Outliers.Count == 0) Say(Validate, Status.Good, "No outlying samples.");
        foreach (var g in Outliers.GroupBy(x => x.Why)) Say(Validate, Status.Warning, $"{(g.Count() == 1 ? char.ToUpperInvariant(g.Key[0]) + g.Key[1..] : g.Count() + " samples, " + g.Key)}: {string.Join(", ", g.Select(x => Data.Names[x.Index]))}.", "Look at the sample. Remove it only if there is a reason, such as a measuring error, and say so in the paper.");

        Validation.Bootstrap(Data, m, O, log, stop);
        if (m.StabilityEx.Length > 0)
        {
            int[] weak = [.. Enumerable.Range(0, m.R).Where(f => m.StabilityEx[f] < 0.95 || m.StabilityEm[f] < 0.95)];
            if (weak.Length == 0) Say(Validate, Status.Good, $"Bootstrap: every component keeps its shape in {O.StabilityRuns} resampled data sets.");
            else Say(Validate, Status.Warning, $"Bootstrap: {string.Join(", ", weak.Select(f => "C" + (f + 1)))} change shape when samples are resampled.", "Be careful with their interpretation.");
        }
        Sensitivity = []; if (O.Sensitivity) RunSensitivity(m, log, stop);
        foreach (int f in Validation.Needles(m.Fit)) Say(Validate, Status.Warning, $"C{f + 1} is a needle at {m.ExMax[f]:0} / {m.EmMax[f]:0} nm. Fluorescence is broad, so this is an artefact and not a real component.", "Look at the raw maps near that point. Cut off that wavelength range or widen the scatter bands in the Correct step, and run again.");
        for (int f = 0; f < m.R; f++)
        {
            if (m.EmMax[f] == Data.Em[0] || m.EmMax[f] == Data.Em[^1]) Say(Validate, Status.Warning, $"C{f + 1} has its emission peak at the edge of the measured range ({m.EmMax[f]:0} nm), so its real maximum may lie outside.", "Widen the emission range if you can.");
            if (Jagged(Grid.Column(m.Fit.B, f))) Say(Validate, Status.Warning, $"C{f + 1} has a jagged emission spectrum. That often means noise or leftover scatter.", "Widen the scatter bands, or use fewer components.");
        }
        var notes = new List<string>(); Library = SpectralLibrary.Load(Path.Combine(Project.Root, "Library"), notes.Add);
        foreach (var n in notes) Say(Validate, Status.Warning, n);
        Matches = SpectralLibrary.Search(Library, Data, m.Fit, O.MatchThreshold);
        if (Library.Count == 0) Say(Validate, Status.Good, "The Library folder is empty, so components were not compared with published models.", "Optional: add models to the Library folder, or upload openfluor.txt from the results to openfluor.org.");
        else Say(Validate, Status.Good, $"{Matches.Select(x => x.Component).Distinct().Count()} of {m.R} components match something in your library of {Library.Count} model(s).");
        Finish(Validate);

        static bool Jagged(double[] v)
        {
            double top = v.Max(); int turns = 0;
            for (int i = 1; i + 1 < v.Length; i++) if ((v[i] - v[i - 1]) * (v[i + 1] - v[i]) < 0 && Math.Min(Math.Abs(v[i] - v[i - 1]), Math.Abs(v[i + 1] - v[i])) > 0.03 * top) turns++;
            return turns > 6;
        }
    }

    /// <summary>Refit the chosen model after changing one correction choice at a time. Components that depend on such a choice are not firm.</summary>
    void RunSensitivity(ModelResult m, Action<string>? log, CancellationToken stop)
    {
        var tests = new List<(string, Action<Settings>)>();
        if (O.RemoveScatter)
        {
            tests.Add(("Scatter bands 3 nm wider", s => { s.Rayleigh1 += 3; s.Raman1 += 3; s.Rayleigh2 += 3; s.Raman2 += 3; }));
            bool bridged = new[] { O.Raman1Fix, O.Rayleigh2Fix, O.Raman2Fix }.Contains(BandFix.Interpolate);
            tests.Add(bridged ? ("Scatter bands left missing instead of interpolated", s => s.Rayleigh1Fix = s.Raman1Fix = s.Rayleigh2Fix = s.Raman2Fix = BandFix.Missing) : ("Raman and 2nd-order bands interpolated instead of missing", s => s.Raman1Fix = s.Rayleigh2Fix = s.Raman2Fix = BandFix.Interpolate));
        }
        foreach (var n in Enum.GetValues<NegativeFix>()) if (n != O.Negatives) tests.Add(($"Values below zero: {n switch { NegativeFix.Zero => "set to zero", NegativeFix.Missing => "missing", _ => "kept" }}", s => s.Negatives = n));
        tests.Add((O.NormaliseSamples ? "Without unit norm" : "With unit norm", s => s.NormaliseSamples = !s.NormaliseSamples));
        foreach (var (name, change) in tests)
        {
            stop.ThrowIfCancellationRequested(); log?.Invoke("Sensitivity: " + name); var o = O.Clone(); change(o); var t = Build(o, Data!.Ex, Data.Em, false);
            var fit = Validation.Align(m.Fit, Parafac.Best(t, m.R, Math.Max(4, O.SplitStarts), o, 300, stop).Best);
            double[] tcc = [.. Enumerable.Range(0, m.R).Select(f => Math.Min(Validation.Tcc(Grid.Column(m.Fit.B, f), Grid.Column(fit.B, f)), Validation.Tcc(Grid.Column(m.Fit.C, f), Grid.Column(fit.C, f))))];
            double r = Enumerable.Range(0, m.R).Min(f => Stats.Spearman(Grid.Column(m.Fmax, f), [.. Enumerable.Range(0, t.I).Select(i => fit.A[i, f] * t.Norm[i])]));
            Sensitivity.Add(new(name, tcc, 100 * (1 - fit.Sse / t.SumSq), r));
        }
        var loose = Enumerable.Range(0, m.R).Select(f => (f, Worst: Sensitivity.MinBy(q => q.Tcc[f])!)).Where(q => q.Worst.Tcc[q.f] < 0.95).ToList();
        if (loose.Count == 0) Say(Validate, Status.Good, $"Sensitivity: every component keeps its shape (similarity 0.95 or more) in {Sensitivity.Count} refits with other correction choices.");
        else Say(Validate, Status.Warning, $"Sensitivity: {string.Join("; ", loose.Select(q => $"C{q.f + 1} changes shape (similarity {q.Worst.Tcc[q.f]:0.00}) with \"{q.Worst.Change}\""))}.", "Such a component depends on how the data were corrected. Report this, or treat it with caution.");
    }

    // ---------------------------------------------------------------- 6 Report
    public void WriteReport()
    {
        Reset(5);
        if (Outdated(Correct) || Outdated(Model) || Outdated(Validate)) { Say(Report, Status.Blocked, "The files or settings were changed after the last run. The report would describe settings that were not used.", Outdated(Correct) || Outdated(Model) ? "Press Run everything on the Project page." : "Press Validate again."); return; }
        if (Selected == null || Data == null || !Validate.Done) { Say(Report, Status.Blocked, "There is no validated model.", "Run the Validate step first."); return; }
        string name = DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + $"_{Selected.R}components"; ReportFolder = Path.Combine(Project.Root, "Results", name);
        for (int i = 2; Directory.Exists(ReportFolder); i++) ReportFolder = Path.Combine(Project.Root, "Results", name + "_" + i);
        ReportWriter.Write(this, ReportFolder);
        Say(Report, Status.Good, $"The report and tables are in {ReportFolder}");
        Report.Done = true;
    }

    /// <summary>All steps in one go. Stops at the first blocking problem.</summary>
    public bool RunAll(Action<string>? log = null, CancellationToken stop = default)
    {
        foreach (var (step, run) in new (Step, Action)[] { (Files, CheckFiles), (Check, CheckData), (Correct, RunCorrections), (Model, () => FitModels(log, stop)), (Validate, () => ValidateSelected(log, stop)), (Report, WriteReport) })
        {
            log?.Invoke("Step " + step.Name.Trim()); run();
            // A failed split-half test blocks trust in the model, not the report that explains it.
            if (step.Status == Status.Blocked && step != Validate) return false;
        }
        return true;
    }
}
