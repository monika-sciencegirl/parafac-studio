namespace ParafacStudio.Core;

/// <summary>Checks the whole chain against simulated data with a known answer. Needs no test library.</summary>
public static class SelfTest
{
    public static bool Run(string folder, Action<string> log)
    {
        int failed = 0; void Ok(bool pass, string what) { log((pass ? "PASS  " : "FAIL  ") + what); if (!pass) failed++; }

        // Statistics against values that are known exactly.
        Ok(Math.Abs(Stats.ChiSquareTail(3.841458820694124, 1) - 0.05) < 1e-9 && Math.Abs(Stats.ChiSquareTail(5.991464547107979, 2) - 0.05) < 1e-9, "Chi-square p values");
        Ok(Math.Abs(Stats.KruskalWallis([1, 2, 3, 4, 5, 6], ["a", "a", "a", "b", "b", "b"]).H - 27.0 / 7) < 1e-9, "Kruskal-Wallis statistic");
        double[] x = new double[2]; Nnls.Solve([2, 1, 1, 2], [3, -1], x, 2); Ok(Math.Abs(x[0] - 1.5) < 1e-12 && x[1] == 0, "Non-negative least squares");

        var truth = DemoData.Create(folder); var p = Project.Open(folder); var notes = p.Rescan(); p.Settings.StabilityRuns = 10;
        int N(FileKind k) => p.Files.Count(f => f.Kind == k);
        Ok(notes.Count == 0 && N(FileKind.Sample) == 32 && N(FileKind.Blank) == 2 && N(FileKind.Absorbance) == 1 && N(FileKind.Raman) == 2, "Files are recognised by type");
        string odd = Path.Combine(folder, "Samples", "mq11my"); Directory.CreateDirectory(odd); File.Copy(p.Files.First(f => f.Kind == FileKind.Sample).Path, Path.Combine(odd, "d441sf.csv"));
        Ok(FileDetector.Scan(folder).First(f => f.SampleName == "d441sf").Kind == FileKind.Sample, "A folder name that only resembles a blank does not mislead"); Directory.Delete(odd, true);
        p.Files.First(f => f.Kind == FileKind.Raman).Kind = FileKind.Ignore; p.Save(); p = Project.Open(folder); p.Rescan();
        Ok(p.Files.Count(f => f.Kind == FileKind.Raman) == 1, "A choice made by hand survives save and rescan");
        foreach (var f in p.Files.Where(f => f.Kind == FileKind.Ignore)) f.Kind = FileKind.Raman;

        string lab = folder + "_export";
        try
        {
            Eem one = new() { Ex = [.. Enumerable.Range(0, 11).Select(i => 250.0 + 5 * i)], Em = [.. Enumerable.Range(0, 1001).Select(i => 400 + i / 10.0)], F = new double[1001, 11] };
            for (int j = 0; j < 1001; j++) for (int k = 0; k < 11; k++) one.F[j, k] = j + k;
            foreach (var (dir, id, add) in new[] { ("ABC_5MIN", 1, 1), ("ABC_24__", 2, 2), ("BLANK", 3, 3), ("ABC", 0, 1) })
            {
                string at = Path.Combine(lab, "EEM SCANS", dir); Directory.CreateDirectory(at);
                var rows = one.Em.Select((m, j) => FormattableString.Invariant($"{m:0.0},") + string.Join(",", one.Ex.Select((_, k) => one.F[j, k] + add)) + ",");
                File.WriteAllLines(Path.Combine(at, id == 0 ? "ABC_5MIN.csv" : $"Analyst {id}.CSV"), rows.Prepend("nm," + string.Concat(one.Ex.Select(x => FormattableString.Invariant($"INT({x:0.0}),")))).Prepend("Created as New Dataset,Sample By Analyst Date Monday, January 05 2026"));
                if (id > 0) foreach (var q in new[] { "Sample Table.csv", "Result Table.csv" }) File.WriteAllText(Path.Combine(at, q), "\"Sample ID\",\"Description\"\n\"Analyst\",\"x\"\n");
            }
            File.WriteAllLines(Path.Combine(lab, "uvvis.csv"), Enumerable.Range(200, 501).Select(q => $"{q},0.01,0.02").Prepend("Wavelength (nm),5 min [ABC_5M],24 h [ABC_24H]"));
            var e = FileDetector.Scan(lab); var used = e.Where(f => f.Include).ToList();
            Ok(e.Count == 5 && used.Count(f => f.Kind == FileKind.Sample) == 2 && used.Any(f => f.Kind == FileKind.Blank && f.Name == "BLANK") && used.Any(f => f is { Kind: FileKind.Sample, Name: "ABC_24", Group: "ABC" }) && used.Any(f => f.Kind == FileKind.Absorbance), "Instrument export folders are recognised, and copies are unticked");
            var lw = new Workflow(new Project { Root = lab, Files = e }); lw.CheckData();
            Ok(lw.Samples.Count == 2 && lw.Samples.First(s => s.Raw.Name == "ABC_5MIN").AbsMeasured?.V[0] == 0.01 && lw.Samples.First(s => s.Raw.Name == "ABC_24").AbsMeasured?.V[0] == 0.02 && lw.Samples[0].Raw.Ex[1] == 255, "Absorbance is paired by the code in brackets");
            Ok(!lw.Check.Findings.Any(f => f.What.Contains("last few nm")), "A clean scan end raises no warning");
            var needle = new Fit { R = 2, B = new double[40, 2], C = new double[20, 2] };
            for (int q = 0; q < 40; q++) { needle.B[q, 0] = Math.Exp(-0.5 * Math.Pow((q - 20) / 4.0, 2)); needle.B[q, 1] = q == 39 ? 1 : 0.01; }
            for (int q = 0; q < 20; q++) needle.C[q, 0] = needle.C[q, 1] = Math.Exp(-0.5 * Math.Pow((q - 8) / 3.0, 2));
            Ok(Validation.Needles(needle) is [1], "A needle-shaped component is recognised as an artefact");
            string bent = Path.Combine(lab, "EEM SCANS", "ABC_5MIN", "Analyst 1.CSV"); var text = File.ReadAllLines(bent);
            for (int q = text.Length - 10; q < text.Length; q++) text[q] = text[q].Split(',')[0] + "," + string.Concat(Enumerable.Repeat("900000,", 11));
            File.WriteAllLines(bent, text); lw.CheckData();
            Ok(lw.Check.Findings.Any(f => f.What.Contains("last few nm")), "A fault at the end of the scan is reported");
            one.F[500, 0] += 51; var avg = one.ResampleMean([250, 255], [440, 450, 460], 5, (x, m) => x > 252 && Math.Abs(m - 462) < 0.01);
            Ok(Math.Abs(avg.F[1, 0] - 501) < 1e-6 && Math.Abs(avg.F[1, 1] - 501) < 1e-6 && double.IsNaN(avg.F[2, 1]) && Math.Abs(avg.F[2, 0] - 600) < 1e-6, "Averaging uses every measured point and keeps scatter out");
        }
        finally { if (Directory.Exists(lab)) Directory.Delete(lab, true); }

        var hill = new Eem { Ex = [.. Enumerable.Range(0, 21).Select(i => 250.0 + 5 * i)], Em = [.. Enumerable.Range(0, 31).Select(i => 300.0 + 5 * i)], F = new double[31, 21] };
        for (int j = 0; j < 31; j++) for (int k = 0; k < 21; k++) hill.F[j, k] = j is 10 or 11 ? double.NaN : 5 * Math.Exp(-(Math.Pow(j - 15, 2) + Math.Pow(k - 9, 2)) / 40.0);
        bool drawn = true;
        foreach (var kind in Enum.GetValues<PlotKind>()) foreach (var colors in Enum.GetValues<ColorMap>()) foreach (double turn in new[] { 0.0, 90, 215 })
        {
            string svg = Plot3D.Make(hill, "a<b", "R.U.", new PlotStyle { Kind = kind, Colors = colors, Rotation = turn, Detail = 15, ContourLines = 4, FloorMap = turn > 0, TextColor = "nonsense" }).ToSvg();
            drawn &= svg.Contains("a&lt;b") && svg.Contains("Intensity (R.U.)") == (kind != PlotKind.Map2D) && !svg.Contains("NaN") && !svg.Contains("nonsense") && System.Xml.Linq.XDocument.Parse(svg).Descendants().Count() > 150;
        }
        Ok(drawn, "3D surfaces, wireframes and maps are drawn in every colour scale");
        Ok(Math.Abs(Plot3D.Fill(hill).F[10, 9] - (hill.F[9, 9] * 2 + hill.F[12, 9]) / 3) < 1e-9 && double.IsNaN(hill.F[10, 9]), "Bridging gaps changes the figure and not the data");
        var rnd = new Random(1); var noise = hill.Clone(); for (int j = 0; j < 31; j++) for (int k = 0; k < 21; k++) noise.F[j, k] = rnd.NextDouble() - 0.5;
        Ok(Corrections.NoiseShare(hill) < 0.05 && Corrections.NoiseShare(noise) > 0.6, "Noise is told apart from fluorescence");

        Ok(new Settings().Problem() == null && new Settings { ExMax = 450400 }.Problem()!.Contains("450400") && new Settings { EmMin = 500, EmMax = 400 }.Problem() != null && new Settings { MinComponents = 5, MaxComponents = 3 }.Problem() != null && new Settings { Tolerance = double.NaN }.Problem() != null, "Impossible settings are refused");

        Corrected(Ok); Help(Ok); Odd(Ok, p); Range(Ok, p);

        var w = new Workflow(p); bool ran = w.RunAll(log); Ok(ran, "The whole workflow runs");
        if (!ran) { foreach (var s in w.Steps) foreach (var f in s.Findings) log($"      {s.Name}: {f.What} {f.Next}"); return false; }
        Errors(Ok, w); Lucky(Ok, w); Order(Ok, w); Ok(w.Advice!.Recommended == 4, $"Four components are recommended (got {w.Advice.Recommended?.ToString() ?? "none"})");
        var late = new Workflow(p); late.RunCorrections(); int all = late.Data?.I ?? 0; var off = p.Files.First(f => f.Include && f.Kind == FileKind.Sample); off.Include = false; late.RunCorrections(); int fewer = late.Data?.I ?? 0; off.Include = true;
        Ok(all == 32 && fewer == 31, $"Steps load the data themselves and follow the ticks in the file table ({all}, then {fewer} samples)");
        var m = w.Models.First(q => q.R == 4); var real = DemoData.TrueSpectra(w.Data!); int[] map = Validation.Match(real, m.Fit); double worst = 1, err = 0;
        for (int f = 0; f < 4; f++)
        {
            worst = Math.Min(worst, Math.Min(Validation.Tcc(Grid.Column(real.B, f), Grid.Column(m.Fit.B, map[f])), Validation.Tcc(Grid.Column(real.C, f), Grid.Column(m.Fit.C, map[f]))));
            double scale = Grid.Column(real.B, f).Max() * Grid.Column(real.C, f).Max();
            for (int i = 0; i < 32; i++) err += Math.Abs(m.Fmax[i, map[f]] / (truth[i, f] * scale) - 1) / 128;
        }
        Ok(worst > 0.99, $"Recovered spectra match the truth (lowest similarity {worst:0.0000})");
        Ok(err < 0.10, $"Recovered amounts match the truth in Raman units (mean error {100 * err:0.0} %)");

        // Library: the exported model must find itself again.
        var lib = SpectralLibrary.Load(w.ReportFolder); var hits = SpectralLibrary.Search(lib, w.Data!, w.Selected!.Fit, 0.95);
        Ok(lib.Count == 1 && Enumerable.Range(0, w.Selected.R).All(f => hits.Any(h => h.Component == f && h.LibraryComponent == f && h.Score > 0.9999)), "Library matching finds identical components");
        Ok(File.Exists(Path.Combine(w.ReportFolder, "report.html")), "The report is written");
        Ok(w.Sensitivity.Count >= 4 && w.Sensitivity.All(q => q.Tcc.Min() > 0.95), "Components do not depend on the correction choices");
        var final = w.Samples[0].Final; bool band = true; for (int j = 0; j < final.Em.Length; j++) for (int k = 0; k < final.Ex.Length; k++) if (final.Em[j] < final.Ex[k] + p.Settings.Rayleigh1 && double.IsFinite(final.F[j, k]) || final.F[j, k] < 0) band = false;
        Ok(band, "Nothing is left in the 1st Rayleigh band, in the region Ex > Em, or below zero");
        string book = Path.Combine(w.ReportFolder, "all_tables.xlsx"); var sheets = TableReader.Read(book);
        Ok(sheets.Count >= 8 && sheets.Any(s => s.Sheet == "indices") && Directory.GetFiles(Path.Combine(w.ReportFolder, "corrected_eems")).Length == 32, "The Excel file opens again and the corrected EEMs are saved");
        log(failed == 0 ? "All tests passed." : $"{failed} test(s) failed."); return failed == 0;
    }

    /// <summary>Corrections and indices against values that can be worked out by hand.</summary>
    static void Corrected(Action<bool, string> ok)
    {
        // A smooth surface with sharp ridges on the four scatter lines. After the treatment only the surface may be left.
        double[] ex = [.. Enumerable.Range(0, 37).Select(i => 220.0 + 5 * i)], em = [.. Enumerable.Range(0, 171).Select(i => 260.0 + 2 * i)];
        static double Hill(double x, double m) => 10 * Math.Exp(-Math.Pow((x - 320) / 70, 2) - Math.Pow((m - 440) / 90, 2)); static double Ridge(double d) => 100 * Math.Exp(-d * d / 18);
        Eem Make(double shift = 0) { var q = new Eem { Ex = ex, Em = em, F = new double[em.Length, ex.Length] }; for (int j = 0; j < em.Length; j++) for (int k = 0; k < ex.Length; k++) { double x = ex[k], m = em[j], r = 1 / (1 / x - 0.00034); q.F[j, k] = (m > x ? Hill(x, m) : 0) + Ridge(m - x) + Ridge(m - r) + Ridge(m - 2 * x) + Ridge(m - 2 * r) + shift; } return q; }
        var o = new Settings(); var e = Make(); Corrections.Clean(e, o); double worst = 0; int bridged = 0, inside = 0;
        for (int j = 0; j < em.Length; j++) for (int k = 0; k < ex.Length; k++) { if (em[j] < ex[k] + o.Rayleigh1) { if (double.IsFinite(e.F[j, k])) inside++; continue; } if (!double.IsFinite(e.F[j, k])) continue; worst = Math.Max(worst, Math.Abs(e.F[j, k] - Hill(ex[k], em[j]))); if (Corrections.IsScatter(ex[k], em[j], o)) bridged++; }
        ok(inside == 0 && bridged > 500 && worst < 0.6, $"Rayleigh and Raman bands are cut out and bridged (largest error {worst:0.00} beside ridges of 100, {bridged} cells)");
        var gap = Make(); Corrections.Clean(gap, new Settings { Raman1Fix = BandFix.Missing, Rayleigh2Fix = BandFix.Missing, Raman2Fix = BandFix.Missing }); int left = 0; for (int j = 0; j < em.Length; j++) for (int k = 0; k < ex.Length; k++) if (double.IsFinite(gap.F[j, k]) && Corrections.IsScatter(ex[k], em[j], o)) left++;
        ok(left == 0, "Bands stay empty when interpolation is switched off");
        var zero = Make(); Corrections.Clean(zero, new Settings { Impossible = ImpossibleFix.Zero }); ok(zero.At(400, 300) == 0, "The region Ex > Em can be set to zero");
        var parts = Enum.GetValues<NegativeFix>().Select(n => { var q = Make(-1); int c = Corrections.Clean(q, new Settings { Negatives = n }); var v = q.F.Cast<double>().ToArray(); return (n, c, Low: v.Where(double.IsFinite).Min(), Empty: v.Count(double.IsNaN)); }).ToDictionary(q => q.n);
        ok(parts[NegativeFix.Zero].c > 0 && parts[NegativeFix.Zero].Low == 0 && parts[NegativeFix.Keep].Low < -0.5 && parts[NegativeFix.Missing].Low >= 0 && parts[NegativeFix.Missing].Empty >= parts[NegativeFix.Keep].Empty + parts[NegativeFix.Missing].c, "Values below zero are set to zero, removed or kept");

        // Absorbance: 0.8 exp(-0.018 (w - 254)) up to 300 nm and a flatter slope above, plus a blank and a constant offset.
        double[] wl = [.. Enumerable.Range(200, 501).Select(q => (double)q)]; static double Pure(double w) => w <= 320 ? 0.8 * Math.Exp(-0.018 * (w - 254)) : 0.8 * Math.Exp(-0.018 * 66 - 0.012 * (w - 320));
        double tail = Enumerable.Range(690, 11).Average(w => Pure(w)); var water = new Spectrum("blank", wl, [.. wl.Select(w => 0.02 + 2 / w)]); var dirty = new Spectrum("S", wl, [.. wl.Select(w => Pure(w) + 0.02 + 2 / w + 0.05)]);
        var (abs, offset) = Corrections.Absorbance(dirty, water, o); ok(Math.Abs(abs.At(254) - (0.8 - tail)) < 1e-9 && Math.Abs(offset - 0.05 - tail) < 1e-9, "Absorbance: the blank and the baseline are subtracted");

        // Flat EEM steps make every ratio known.
        var flat = new Eem { Ex = [.. Enumerable.Range(0, 41).Select(i => 220.0 + 5 * i)], Em = [.. Enumerable.Range(0, 351).Select(i => 250.0 + i)], F = new double[351, 41] };
        for (int j = 0; j < 351; j++) for (int k = 0; k < 41; k++) flat.F[j, k] = Math.Exp(-0.01 * (flat.Em[j] - 400));
        var exact = new Spectrum("S", wl, [.. wl.Select(Pure)]); var (v, _) = Indices.For(flat, exact, exact, new DataFile { Dilution = 2, Doc = 4 }, new Settings { IndexWindow = 0 }); double I(string n) => v[Array.IndexOf(Indices.Names, n)]; bool Near(string n, double want, double by = 1e-3) => Math.Abs(I(n) / want - 1) < by;
        double hi = (Math.Exp(-0.35) - Math.Exp(-0.8)) / 0.01, lo = (Math.Exp(1) - Math.Exp(0.55)) / 0.01;
        ok(Near("FI", Math.Exp(0.5)) && Near("FI 450/500", Math.Exp(0.5)) && Near("BIX", Math.Exp(0.5)) && Near("HIX", hi / (hi + lo)) && Near("HIX (Zsolnay)", hi / lo), $"FI, BIX and HIX match hand calculation ({I("FI"):0.000}, {I("BIX"):0.000}, {I("HIX"):0.000})");
        ok(Near("A254 (per cm)", 1.6) && Near("a254 (per m)", 368.5) && Near("SUVA254", 40) && Near("E2:E3", Pure(250) / Pure(365)) && Near("E4:E6", Math.Exp(2.4)) && Near("S275-295 (per nm)", 0.018) && Near("S350-400 (per nm)", 0.012) && Near("SR", 1.5), $"A254, SUVA, E2:E3, E4:E6 and the slope ratio match hand calculation (E4:E6 {I("E4:E6"):0.00}, SR {I("SR"):0.000})");
        ok(Math.Abs(Charts.Hours("ABC_30MIN") - 0.5) < 1e-9 && Charts.Hours("X_24H") == 24 && Charts.Hours("S1_2d") == 48 && double.IsNaN(Charts.Hours("S01")), "Times are read from sample names");
        ok(Math.Abs(Stats.Fdr([0.01, 0.04, 0.03, 0.5])[0] - 0.04) < 1e-9, "False discovery rate");
    }

    /// <summary>Tables with gaps, equal names, and results that no longer belong to the settings.</summary>
    static void Odd(Action<bool, string> ok, Project p)
    {
        var rows = Enumerable.Range(0, 20).Select(i => new[] { $"{200 + 5 * i}", i == 7 ? "" : "0.5", i == 9 ? "OVER" : "0.25" }).Prepend(["nm", "S1", "S2"]).ToList();
        var s = TableReader.ToSpectra(new Table("x.csv", "", rows), "x"); ok(s.Count == 2 && s.All(q => q.Wl.Length == 19 && q.V.All(double.IsFinite)) && s[0].Name == "S1", "An empty cell in an absorbance table does not cut the table short");
        var w = new Workflow(p); w.CheckData(); bool fresh = !w.Outdated(w.Check); w.RunCorrections(); fresh &= !w.Outdated(w.Correct); double was = p.Settings.Raman1; p.Settings.Raman1 = was + 2; bool old = w.Outdated(w.Correct) && !w.Outdated(w.Check); p.Settings.Raman1 = was;
        ok(fresh && old && !w.Outdated(w.Correct), "Results of older settings are recognised");
        var twin = w.Samples[0].File; var again = new Workflow(new Project { Root = p.Root, Settings = p.Settings.Clone(), Files = [.. p.Files, new DataFile { Path = twin.Path, Sheet = twin.Sheet, Kind = twin.Kind, Name = twin.Name, Batch = twin.Batch, Group = twin.Group }] }); again.CheckData();
        ok(again.Samples.Count == w.Samples.Count + 1 && again.Samples.Select(q => q.Raw.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == again.Samples.Count, "Samples with equal names stay apart");
    }

    /// <summary>The errors, calculated again from the corrected EEMs and the reported amounts.</summary>
    static void Errors(Action<bool, string> ok, Workflow w)
    {
        var m = w.Models.First(q => q.R == 4); var t = w.Data!; double square = 0, sum = 0, top = 0; int n = 0;
        double[] b = [.. Enumerable.Range(0, 4).Select(f => Grid.Column(m.Fit.B, f).Max())], c = [.. Enumerable.Range(0, 4).Select(f => Grid.Column(m.Fit.C, f).Max())];
        for (int i = 0; i < t.I; i++) for (int p = 0; p < t.P; p++)
        {
            double d = w.Samples[i].Final.F[t.Jp[p], t.Kp[p]]; if (!double.IsFinite(d)) continue;
            for (int f = 0; f < 4; f++) d -= m.Fmax[i, f] * m.Fit.B[t.Jp[p], f] / b[f] * m.Fit.C[t.Kp[p], f] / c[f];
            square += d * d; sum += Math.Abs(d); top = Math.Max(top, Math.Abs(d)); n++;
        }
        bool Same(double x, double y) => Math.Abs(x - y) <= 1e-6 * Math.Abs(y);
        ok(Same(m.Rmse, Math.Sqrt(square / n)) && Same(m.Mae, sum / n) && Same(m.MaxError, top), $"RMSE, MAE and largest error match a separate calculation (RMSE {m.Rmse:G3})");
        double Left(int r) => w.Models.First(q => q.R == r).NewRmse;
        ok(m.NewRmse >= 0.98 * m.Rmse && Left(4) < 0.9 * Left(3) && Left(5) > 0.95 * Left(4), $"The error of left-out samples stops falling at the right number ({Left(3):G3}, {Left(4):G3}, {Left(5):G3})");
    }

    /// <summary>The order of the files must not change the split-half tests, and a peak at twice the excitation must be reported.</summary>
    static void Order(Action<bool, string> ok, Workflow w)
    {
        var t = w.Data!; var o = w.Project.Settings; int[] mixed = [.. Enumerable.Range(0, t.I)]; new Random(3).Shuffle(mixed);
        var a = Validation.SplitHalf(t, 5, o); var b = Validation.SplitHalf(t.Subset(mixed), 5, o);
        ok(a.Count == 3 && a.Zip(b).All(q => q.First.Passed == q.Second.Passed && Math.Abs(q.First.MinEx - q.Second.MinEx) < 1e-3 && Math.Abs(q.First.MinEm - q.Second.MinEm) < 1e-3), "The split-half tests do not depend on the order of the files");
        static double[,] Peak(int n, int at) { var v = new double[n, 1]; for (int i = 0; i < n; i++) v[i, 0] = Math.Exp(-Math.Pow((i - at) / 3.0, 2)); return v; }
        int x = 0; bool Flag(int m) => Validation.SpectralSense(t, new Fit { R = 1, B = Peak(t.J, m), C = Peak(t.K, x) }).Any(q => q.What.Contains("twice"));
        int twice = Array.FindIndex(t.Em, v => v >= 2 * t.Ex[x]); ok(twice > 0 && Flag(twice) && !Flag(twice - 1), "A component with emission at twice its excitation is reported");
    }

    /// <summary>A model that passes the split-half tests by luck must not be suggested.</summary>
    static void Lucky(Action<bool, string> ok, Workflow w)
    {
        var four = w.Models.First(m => m.R == 4); ok(four.Divisions == 20 && four.Holds(3) && w.Advice!.Recommended == 4, $"The suggested model also passes with other splits ({four.DivisionsPassed(3)} of {four.Divisions})");
        var kept = four.MoreSplits; var firm = w.Models.First(m => m.R == 3); var (was, more) = (firm.Splits, firm.MoreSplits);
        List<SplitTest> pass = [.. four.Splits.Select(s => s with { Passed = true })], fail = [.. four.Splits.Select(s => s with { Passed = false })];
        firm.Splits = pass; firm.MoreSplits = [pass, pass, pass, fail]; four.MoreSplits = [pass, fail, fail, pass]; var advice = Advisor.Choose(w.Models, w.Project.Settings);
        ok(advice.Recommended == 3 && advice.Reasons.Any(r => r.Contains("only 3 of 5")), "A model that passes in only 3 of 5 splits is not suggested, one with 4 of 5 is");
        (firm.Splits, firm.MoreSplits, four.MoreSplits) = (was, more, kept);
    }

    /// <summary>Scan ends without data, and scans with very many points.</summary>
    static void Range(Action<bool, string> ok, Project p)
    {
        var w = new Workflow(new Project { Root = p.Root, Settings = p.Settings.Clone(), Files = p.Files }); w.CheckData(); var o = w.Project.Settings;
        bool Fine() => w.Correct.Findings.Any(f => f.What.Contains("points per scan"));
        bool Covered() => w.Data!.Jp.Distinct().Count() == w.Data.J && w.Data.Kp.Distinct().Count() == w.Data.K;
        w.RunCorrections(); double top = w.Data!.Em[^1]; bool plain = !Fine();
        foreach (var s in w.Samples) for (int j = 0; j < s.Raw.Em.Length; j++) if (s.Raw.Em[j] > top - 20) for (int k = 0; k < s.Raw.Ex.Length; k++) s.Raw.F[j, k] = double.NaN;
        bool good = true; foreach (double step in new[] { 0.0, 5 }) { o.EmStep = step; w.RunCorrections(); good &= w.Data!.Em[^1] <= top - 20 && w.Data.Em[^1] > top - 31 && Covered() && w.Samples[0].Final.Em.Length == w.Data.J; }
        ok(good, "Wavelengths without data at the end of the scans are left out");
        foreach (var s in w.Samples) { var e = s.Raw; s.Raw = e.Resample(e.Ex, [.. Enumerable.Range(0, (int)((e.Em[^1] - e.Em[0]) * 2) + 1).Select(q => e.Em[0] + q / 2.0)]); s.Raw.Name = e.Name; }
        o.EmStep = 0; w.RunCorrections(); bool told = Fine(); o.EmStep = 5; w.RunCorrections(); ok(plain && told && !Fine(), "A step of 5 nm is suggested for very fine scans only");
        Step(ok);
    }

    /// <summary>A new project sets the emission step for very fine scans, and never overrules the user.</summary>
    static void Step(Action<bool, string> ok)
    {
        string root = Path.Combine(Path.GetTempPath(), "parafac_step_" + Guid.NewGuid().ToString("N"));
        // One folder with ten samples: emission from 300 nm, with this distance between the points and this length.
        Workflow Make(string name, double step, double length)
        {
            string dir = Path.Combine(root, name); Directory.CreateDirectory(dir); var c = System.Globalization.CultureInfo.InvariantCulture;
            for (int i = 1; i <= 10; i++)
                File.WriteAllLines(Path.Combine(dir, $"S{i:00}.csv"), Enumerable.Range(0, (int)Math.Round(length / step) + 1).Select(j => 300 + j * step).Select(m => m.ToString("0.0##", c) + "," + string.Join(",", Enumerable.Range(0, 11).Select(k => (i * Math.Exp(-Math.Pow((m - 420) / 60, 2)) * (12 - k)).ToString("0.0000", c)))).Prepend("nm," + string.Join(",", Enumerable.Range(0, 11).Select(k => 250 + 5 * k))));
            return Again(name);
        }
        Workflow Again(string name) { var p = Project.Open(Path.Combine(root, name)); p.Rescan(); return new Workflow(p); }
        double After(Workflow w) { w.CheckData(); w.Project.Save(); return w.Project.Settings.EmStep; }
        bool Told(Workflow w) => w.Check.Findings.Any(f => f.What.Contains("the app set Emission step"));
        try
        {
            var fine = Make("fine", 0.5, 200); ok(fine.Project.Files.Count == 10 && fine.Project.Files.All(f => f.Kind == FileKind.Sample && f.Batch == ""), "Samples that lie directly in the project folder are found");
            bool set = After(fine) == 5 && Told(fine) && fine.Samples.Count == 10; fine.RunCorrections(); set &= fine.Data!.J <= 41 && !fine.Correct.Findings.Any(f => f.What.Contains("points per scan"));
            var coarse = Make("coarse", 2, 200); var brief = Make("brief", 0.5, 60);
            ok(set && After(Again("fine")) == 5 && After(coarse) == 0 && !Told(coarse) && After(brief) == 0, "A new project uses a step of 5 nm for very fine scans only");
            var own = Again("fine"); own.Project.Settings.EmStep = 0; bool kept = After(own) == 0 && !Told(own) && After(Again("fine")) == 0;
            var two = Make("two", 0.5, 200); two.Project.Settings.EmStep = 2; kept &= After(two) == 2;
            // A project from an earlier version says nothing about who chose the step.
            var older = Make("older", 0.5, 200); older.Project.Save(); string file = Path.Combine(root, "older", "project.json"); File.WriteAllLines(file, File.ReadAllLines(file).Where(l => !l.Contains("AutoStep")).ToArray() is var l && l[^2].EndsWith(',') ? [.. l[..^2], l[^2].TrimEnd(','), l[^1]] : l);
            var opened = Again("older"); kept &= opened.Project.AutoStep == null && After(opened) == 0;
            ok(kept, "A step chosen by the user, and the step of an older project, are kept");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    /// <summary>The help must explain every setting, and the search must find things.</summary>
    static void Help(Action<bool, string> ok)
    {
        var known = typeof(Settings).GetProperties().Select(q => q.Name).ToHashSet(); string all = string.Join("\n", Guide.Topics.Select(t => t.Text));
        var told = System.Text.RegularExpressions.Regex.Matches(all, @"\{settings:([^}]*)\}").SelectMany(m => m.Groups[1].Value.Split(',')).ToHashSet();
        ok(known.SetEquals(Guide.Settings.Keys) && known.SetEquals(told) && Guide.Topics.All(t => Guide.Lines(t).Count > 3), $"The help explains all {known.Count} settings");
        bool Finds(string q, string key) => Guide.Search(q).Any(h => h.Topic.Key == key);
        ok(Finds("raman", "correct") && Finds("HIX", "indices") && Finds("negative values", "correct") && Finds("how do I remove outliers?", "validate") && Finds("BLANKS", "prepare") && Guide.Search("xyzzy").Count == 0 && Guide.Search(" ").Count == 0, "The help search finds the right chapters");
    }
}
