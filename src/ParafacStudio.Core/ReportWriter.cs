using System.Globalization;
using System.Net;
using System.Text;

namespace ParafacStudio.Core;

/// <summary>Writes report.html, the charts as SVG files, and all tables as CSV files.</summary>
public static class ReportWriter
{
    static string E(string s) => WebUtility.HtmlEncode(s);
    static string Num(double v, string f = "G4") => double.IsFinite(v) ? v.ToString(f, CultureInfo.InvariantCulture) : "";

    static string Core(ModelResult m) => m.CoreConsistency < 0 ? "below 0 %" : $"{m.CoreConsistency:0} %";

    static readonly (string Key, string Text)[] References =
    [
        ("Bro 1997", "Bro R. (1997). PARAFAC. Tutorial and applications. Chemometrics and Intelligent Laboratory Systems 38, 149-171."),
        ("Bro & de Jong 1997", "Bro R., de Jong S. (1997). A fast non-negativity-constrained least squares algorithm. Journal of Chemometrics 11, 393-401."),
        ("Bro & Kiers 2003", "Bro R., Kiers H.A.L. (2003). A new efficient method for determining the number of components in PARAFAC models. Journal of Chemometrics 17, 274-286."),
        ("Benjamini & Hochberg 1995", "Benjamini Y., Hochberg Y. (1995). Controlling the false discovery rate: a practical and powerful approach to multiple testing. Journal of the Royal Statistical Society B 57, 289-300."),
        ("Chen 1977", "Chen Y., Senesi N., Schnitzer M. (1977). Information provided on humic substances by E4/E6 ratios. Soil Science Society of America Journal 41, 352-358."),
        ("Chen 2003", "Chen W. et al. (2003). Fluorescence excitation-emission matrix regional integration to quantify spectra for dissolved organic matter. Environmental Science & Technology 37, 5701-5710."),
        ("Coble 1996", "Coble P.G. (1996). Characterization of marine and terrestrial DOM in seawater using excitation-emission matrix spectroscopy. Marine Chemistry 51, 325-346."),
        ("Coble 2007", "Coble P.G. (2007). Marine optical biogeochemistry: the chemistry of ocean color. Chemical Reviews 107, 402-418."),
        ("Cory & McKnight 2005", "Cory R.M., McKnight D.M. (2005). Fluorescence spectroscopy reveals ubiquitous presence of oxidized and reduced quinones in dissolved organic matter. Environmental Science & Technology 39, 8142-8149."),
        ("Helms 2008", "Helms J.R. et al. (2008). Absorption spectral slopes and slope ratios as indicators of molecular weight, source, and photobleaching of chromophoric dissolved organic matter. Limnology and Oceanography 53, 955-969."),
        ("Huguet 2009", "Huguet A. et al. (2009). Properties of fluorescent dissolved organic matter in the Gironde Estuary. Organic Geochemistry 40, 706-719."),
        ("Kothawala 2013", "Kothawala D.N. et al. (2013). Inner filter correction of dissolved organic matter fluorescence. Limnology and Oceanography: Methods 11, 616-630."),
        ("Lawaetz & Stedmon 2009", "Lawaetz A.J., Stedmon C.A. (2009). Fluorescence intensity calibration using the Raman scatter peak of water. Applied Spectroscopy 63, 936-940."),
        ("Lorenzo-Seva & ten Berge 2006", "Lorenzo-Seva U., ten Berge J.M.F. (2006). Tucker's congruence coefficient as a meaningful index of factor similarity. Methodology 2, 57-64."),
        ("McKnight 2001", "McKnight D.M. et al. (2001). Spectrofluorometric characterization of dissolved organic matter for indication of precursor organic material and aromaticity. Limnology and Oceanography 46, 38-48."),
        ("Murphy 2013", "Murphy K.R. et al. (2013). Fluorescence spectroscopy and multi-way techniques. PARAFAC. Analytical Methods 5, 6557-6566."),
        ("Murphy 2014", "Murphy K.R. et al. (2014). OpenFluor - an online spectral library of auto-fluorescence by organic compounds in the environment. Analytical Methods 6, 658-661."),
        ("Ohno 2002", "Ohno T. (2002). Fluorescence inner-filtering correction for determining the humification index of dissolved organic matter. Environmental Science & Technology 36, 742-746."),
        ("Parlanti 2000", "Parlanti E. et al. (2000). Dissolved organic matter fluorescence spectroscopy as a tool to estimate biological activity in a coastal zone submitted to anthropogenic inputs. Organic Geochemistry 31, 1765-1781."),
        ("Peuravuori & Pihlaja 1997", "Peuravuori J., Pihlaja K. (1997). Molecular size distribution and spectroscopic properties of aquatic humic substances. Analytica Chimica Acta 337, 133-149."),
        ("Stedmon & Bro 2008", "Stedmon C.A., Bro R. (2008). Characterizing dissolved organic matter fluorescence with parallel factor analysis: a tutorial. Limnology and Oceanography: Methods 6, 572-579."),
        ("Weishaar 2003", "Weishaar J.L. et al. (2003). Evaluation of specific ultraviolet absorbance as an indicator of the chemical composition and reactivity of dissolved organic carbon. Environmental Science & Technology 37, 4702-4708."),
        ("Zsolnay 1999", "Zsolnay A. et al. (1999). Differentiating with fluorescence spectroscopy the sources of dissolved organic matter in soils subjected to drying. Chemosphere 38, 45-50.")
    ];

    static readonly (string Name, string Meaning, string Rule)[] Tests =
    [
        ("Explained variation", "The share of the signal that the model reproduces. It always rises with more components, so it cannot choose the number alone.", "Above 95 %, usually above 99 %"),
        ("RMSE and MAE", "The typical difference between data and model, in the unit of the data. RMSE gives large differences more weight than MAE. Both always fall with more components. The RMSE of left-out samples uses spectra from the other half of the samples, so it shows how well the model describes samples it has not seen.", "As small as possible; left-out samples close to the RMSE"),
        ("Random starts", "The fit is repeated from different random starting points. If several reach the same answer, it is probably the true optimum.", "At least 2 agree"),
        ("Core consistency", "Shows how well the data follow the strict PARAFAC structure (Bro & Kiers 2003). A sudden drop suggests too many components.", "Caution below 50 %"),
        ("Split-half (S4C6T3)", "The samples are divided into four groups, combined into six halves, and compared in three tests (Murphy 2013). The same components must appear in halves that share no sample. This is the main test.", "Similarity 0.95 or more, excitation and emission"),
        ("Tucker congruence", "The similarity of two spectra from 0 to 1. Size does not matter, only shape (Lorenzo-Seva & ten Berge 2006).", "0.95 or more counts as equal"),
        ("Component twins", "Two components with nearly the same spectra mean that one real component was split.", "Similarity below 0.95"),
        ("Leverage and residuals", "Leverage shows samples that pull the model. Residuals show samples that the model does not describe.", "Flag above Q3 + 3 x IQR"),
        ("Bootstrap", "Samples are drawn again at random and the model is refitted. The spread gives the 95 % band of the spectra and the uncertainty of Fmax.", "Similarity 0.95 or more")
    ];

    public static void Write(Workflow w, string folder)
    {
        Directory.CreateDirectory(folder); Directory.CreateDirectory(Path.Combine(folder, "charts"));
        var t = w.Data!; var m = w.Selected!; var o = w.Project.Settings; var b = new StringBuilder(); int fig = 0, tab = 0;
        string[] comp = [.. Enumerable.Range(1, m.R).Select(f => "C" + f)]; string[] groups = [.. w.Samples.Select(s => s.File.Group)]; var book = new List<(string, List<string[]>)>();

        // Every part is written to the web page and kept in a list, from which the Word file is made.
        string root = Path.GetFileName(w.Project.Root.TrimEnd('/', '\\')), made = DateTime.Now.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);
        List<ReportPart> parts = [new(PartKind.Title, "PARAFAC report"), new(PartKind.Subtitle, $"{root}, {made}")];
        void H(string s) { parts.Add(new(PartKind.Heading, s)); b.Append("<h2>").Append(E(s)).Append("</h2>\n"); }
        void P(string s) { parts.Add(new(PartKind.Text, s)); b.Append("<p>").Append(E(s)).Append("</p>\n"); }
        void Bullets(IEnumerable<string> s) { parts.AddRange(s.Select(q => new ReportPart(PartKind.Bullet, q))); b.Append("<ul>").Append(string.Concat(s.Select(q => $"<li>{E(q)}</li>"))).Append("</ul>\n"); }
        void Chart(Figure f, string file, string caption) { parts.Add(new(PartKind.Figure, caption, f)); string svg = f.ToSvg(); File.WriteAllText(Path.Combine(folder, "charts", file + ".svg"), svg); b.Append("<figure><div class=scroll>").Append(svg).Append($"</div><figcaption><b>Figure {++fig}.</b> ").Append(E(caption)).Append("</figcaption></figure>\n"); }
        void Table(string caption, IEnumerable<string> head, IEnumerable<IEnumerable<string>> rows)
        {
            var part = new ReportPart(PartKind.Table, caption, null, [.. head], [.. rows.Select(r => r.ToArray())]); parts.Add(part); rows = part.Rows!; head = part.Head!; b.Append(part.Wide ? "<div class=wide>" : "<div>");
            b.Append($"<p class=cap><b>Table {++tab}.</b> ").Append(E(caption)).Append("</p><div class=scroll><table><thead><tr>").Append(string.Concat(head.Select(h => $"<th>{E(h)}</th>"))).Append("</tr></thead>\n");
            foreach (var r in rows) b.Append("<tr>").Append(string.Concat(r.Select(c => $"<td>{E(c)}</td>"))).Append("</tr>\n"); b.Append("</table></div></div>\n");
        }
        void Csv(string file, IEnumerable<string> head, IEnumerable<IEnumerable<string>> rows)
        {
            rows = [.. rows.Select(r => r.ToArray())]; head = [.. head]; book.Add((Path.GetFileNameWithoutExtension(file), [.. rows.Prepend(head).Select(r => r.ToArray())]));
            static string Q(string s) => s.IndexOfAny([',', '"', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
            File.WriteAllLines(Path.Combine(folder, file), rows.Prepend(head).Select(r => string.Join(",", r.Select(Q))), new UTF8Encoding(true));
        }

        // ---- 1 Summary
        bool endorsed = w.Advice?.Recommended == m.R;
        H("1. Summary");
        P($"{t.I} samples were analysed. This report describes the model with {m.R} components. It explains {m.Explained:0.00} % of the variation, passes {(m.Splits.Count == 0 ? "no split-half test because there are too few samples" : $"{m.SplitsPassed} of 3 split-half tests")}, and has a core consistency of {Core(m)}.");
        P(endorsed ? $"The tests support this number of components. Strength of support: {w.Advice!.Strength.ToLowerInvariant()}." : w.Advice?.Recommended is { } rec ? $"You chose {m.R} components. The tests support {rec} components better." : "The tests do not support any number of components yet. Treat everything below as exploratory.");
        Bullets(w.Advice!.Reasons);
        var todo = w.Steps.SelectMany(s => s.Findings.Where(f => f.Level >= Status.Warning).Select(f => (s, f))).ToList();
        parts.Add(new(PartKind.SmallHeading, "Points to check")); b.Append("<h3>Points to check</h3>\n");
        if (todo.Count == 0) P("Nothing. All checks passed.");
        else Table("Warnings from this run, and what to do.", ["Step", "Finding", "What to do"], todo.Select(q => new[] { q.s.Name[1..].Trim(), q.f.What, q.f.Next }));

        // ---- 2 Data
        H("2. Data and corrections");
        P($"Corrections, in this order: {string.Join("; ", w.Applied)}. Intensities are in {(w.Unit == "R.U." ? "Raman units (R.U.)" : "arbitrary units, so they cannot be compared with other studies")}. The model used excitation {t.Ex[0]:0}-{t.Ex[^1]:0} nm and emission {t.Em[0]:0}-{t.Em[^1]:0} nm.");
        var show = w.Samples.OrderByDescending(s => s.Final.F.Cast<double>().Where(double.IsFinite).Sum()).ElementAt(w.Samples.Count / 2);
        Table("Correction log: what was done, in this order, and how much of the data it touched.", ["Step", "Method", "Extent"], w.Audit.Select(a => new[] { a.Step, a.Method, a.Extent }));
        Chart(Charts.Stages(w.Stages(show), o), "corrections", $"A typical sample ({show.Raw.Name}) after each correction. Darker means stronger, and scatter runs off the scale. Grey cells hold no value. Each map has its own scale.");
        P("Interpolated cells are estimates and not measurements. Do not read a peak that lies inside a bridged band, and say in the paper which bands were interpolated.");

        // ---- 3 Number of components
        H("3. How many components?");
        Chart(Charts.Diagnostics(w.Models, m.R, o), "diagnostics", "Fit and validation for each number of components.");
        Table("Test results for each number of components. Splits passed counts the ways to divide the samples in which all three split-half tests passed.", ["Components", "Explained %", "Removes of rest %", "Core consistency %", "Split-half passed", "Splits passed", "Lowest split similarity", "Starts agreeing", "Converged"],
            w.Models.Select(q => new[] { q.R + (q.R == m.R ? " (chosen)" : ""), Num(q.Explained, "0.000"), Num(q.Gain, "0.0"), q.CoreConsistency < 0 ? "below 0" : Num(q.CoreConsistency, "0"), q.Splits.Count == 0 ? "not possible" : q.SplitsPassed + " of 3", q.Divisions > 1 ? $"{q.DivisionsPassed(3)} of {q.Divisions}" : "-", q.Splits.Count == 0 ? "" : Num(q.Splits.Min(s => Math.Min(s.MinEx, s.MinEm)), "0.000"), $"{q.StartsAgreeing} of {q.Starts}", q.Fit.Converged ? "yes" : "no" }));

        Table("Error of each model. " + Validation.ErrorNote, Validation.ErrorHead(w.Unit.Trim()), Validation.ErrorRows(w.Models));

        // ---- 4 Components
        H("4. Components");
        Chart(Charts.Maps(Charts.ComponentEems(t, m)), "components", "The components, with excitation / emission maximum. Each is scaled to 1.");
        Chart(Charts.Spectra(t, m), "spectra", "Excitation and emission spectra of the components, scaled to 1." + (m.ExLow != null ? " The shaded band holds 95 % of the bootstrap results." : ""));
        var look = w.Project.Plot.Clone(); if (look.Kind == PlotKind.Map2D) look.Kind = PlotKind.Surface3D; look.Detail = Math.Min(look.Detail, 50); look.ZTitle = look.ZTitle.Replace("{unit}", "scaled to 1");
        foreach (var (f, (_, e)) in Charts.ComponentEems(t, m).Index()) Chart(Plot3D.Make(e, comp[f], "scaled to 1", look), "component3d_" + comp[f], $"Component {comp[f]} in 3D. Change its look and save it in high resolution on the 3D and figures page of the app.");
        double all = m.Fmax.Cast<double>().Sum();
        Table("Component properties. The peak region is the usual reading of the position (Coble 1996). It is not a chemical identification.", ["Component", "Excitation max (nm)", "Emission max (nm)", "Peak region", "Share of total Fmax %", "Bootstrap similarity ex / em"],
            Enumerable.Range(0, m.R).Select(f => new[] { comp[f], SecondPeak(t.Ex, Grid.Column(m.Fit.C, f)), Num(m.EmMax[f], "0"), Advisor.PeakRegion(m.ExMax[f], m.EmMax[f]), Num(100 * Grid.Column(m.Fmax, f).Sum() / all, "0.0"), m.StabilityEx.Length == 0 ? "not tested" : $"{m.StabilityEx[f]:0.000} / {m.StabilityEm[f]:0.000}" }));

        if (m.Halves.Count > 0) Chart(Charts.SplitOverlay(t, m), "split_half", $"Split-half validation. Each half was modelled on its own ({o.SplitBy switch { SplitMode.WholeGroups => "samples of one group were kept together", SplitMode.Alternating => "samples were assigned in turn", _ => "samples were assigned at random" }}). Lines that lie on top of each other mean that the component does not depend on which samples were used.");
        H("Do the spectra look like real fluorophores?"); P("Murphy et al. (2013) list four signs of a real fluorophore: little overlap of excitation and emission, one emission peak, some excitation between two excitation peaks, and no abrupt changes.");
        if (w.SpectralFlags.Count == 0) P("All components pass these checks."); else Table("Atypical spectral features.", ["Component", "Finding"], w.SpectralFlags.Select(q => new[] { comp[q.Component], q.What }));
        if (w.Sensitivity.Count > 0)
        {
            H("Do the components depend on the corrections?"); P("The model was fitted again after one correction choice was changed at a time. The numbers are the lower of the excitation and the emission similarity with the reported model. The last column is the lowest rank correlation of the amounts.");
            Table("Sensitivity of the components to correction choices.", ["Change", .. comp, "Explained %", "Lowest Fmax correlation"], w.Sensitivity.Select(q => (IEnumerable<string>)[q.Change, .. q.Tcc.Select(v => Num(v, "0.000")), Num(q.Explained, "0.00"), Num(q.FmaxR, "0.000")]));
        }

        // ---- 5 Library
        H("5. Comparison with published models");
        if (w.Library.Count == 0) P("The Library folder was empty, so no comparison was made. Put published models there, or upload openfluor.txt from this folder to openfluor.org.");
        else
        {
            P($"Each component was compared with every component of {w.Library.Count} model(s) in the Library folder, over the wavelengths they share. A match means that excitation similarity x emission similarity is {o.MatchThreshold:0.00} or more, the rule used by OpenFluor (Murphy 2014). Similar spectra support, but do not prove, a similar origin.");
            if (w.Matches.Count == 0) P("No matches were found.");
            else Table("Matches, best first (up to 10 per component).", ["Component", "Published model", "Its component", "Score", "Ex", "Em", "Shared range %", "Reference"], w.Matches.GroupBy(h => h.Component).SelectMany(g => g.Take(10)).Select(h => new[] { comp[h.Component], h.Model.Name, "C" + (h.LibraryComponent + 1), Num(h.Score, "0.000"), Num(h.ExTcc, "0.000"), Num(h.EmTcc, "0.000"), Num(100 * h.Overlap, "0"), $"{h.Model.Reference} {h.Model.Doi}".Trim() }));
            var none = Enumerable.Range(0, m.R).Where(f => w.Matches.All(h => h.Component != f)).Select(f => comp[f]).ToList(); if (none.Count > 0) P($"Without a match: {string.Join(", ", none)}. That can mean a new component, a small library, or a component that is not reliable.");
        }

        // ---- 6 Samples
        H("6. Samples");
        P("Fmax is the highest intensity of a component in a sample. It is proportional to concentration only within one component, because each fluorophore has its own quantum yield. So do not read Fmax of different components as relative amounts of substance.");
        P(o.Study switch
        {
            StudyType.Qualitative => w.Samples.All(s => s.File.Dilution == 1) ? "This is a qualitative study, and no dilution factors were entered. If samples were diluted, read only the component spectra and peak positions. Differences in Fmax between samples may come from dilution, so the values and statistics below are exploratory." : "This is a qualitative study. The entered dilution factors were applied.",
            StudyType.Quenching => "This is a quenching study. Fmax was multiplied by the dilution factor of each sample. The factor must include the added volume of metal solution, (start volume + added volume) / start volume, or dilution will look like quenching.",
            _ => "Fmax was multiplied by the dilution factor of each sample (1 = undiluted)."
        });
        Chart(Charts.FmaxBars(t.Names, m.Fmax, w.Unit), "fmax", "Fmax of each component in each sample.");
        IEnumerable<string> FmaxHead = ["Sample", "Group", .. comp.Select(c => c + " Fmax"), .. comp.Select(c => c + " %"), .. m.FmaxSd == null ? [] : comp.Select(c => c + " SD")];
        var fmaxRows = Enumerable.Range(0, t.I).Select(i => { double s = Enumerable.Range(0, m.R).Sum(f => m.Fmax[i, f]); return (IEnumerable<string>)[t.Names[i], groups[i], .. Enumerable.Range(0, m.R).Select(f => Num(m.Fmax[i, f])), .. Enumerable.Range(0, m.R).Select(f => Num(s > 0 ? 100 * m.Fmax[i, f] / s : 0, "0.0")), .. m.FmaxSd == null ? [] : Enumerable.Range(0, m.R).Select(f => Num(m.FmaxSd[i, f], "G3"))]; }).ToList();
        Table($"Fmax ({w.Unit}), share of each component" + (m.FmaxSd == null ? "." : ", and bootstrap standard deviation (model uncertainty only, not measuring error)."), FmaxHead, fmaxRows);
        if (Charts.Trends(Hours(w), groups, m.Fmax, w.Unit) is { } trend) Chart(trend, "trends", "Fmax against time for each group. The scales differ between groups. Times were read from the sample names.");
        int nf = Indices.Fluorescence.Length;
        Table($"Fluorescence indices, read from the corrected EEM (mean of +/- {o.IndexWindow:0.#} nm emission, scatter treated as above). Unit of the peaks: {w.Unit} Empty cells were outside the measured range or not above the noise.", ["Sample", .. Indices.Fluorescence.Select(q => q.Name)], w.Samples.Select(s => (IEnumerable<string>)[s.Raw.Name, .. s.Index.Take(nf).Select(v => Num(v, "G3"))]));
        if (w.Samples.Any(s => s.Abs != null)) Table("Absorption indices from the UV-Vis spectra" + (Based(w) ? $", after subtracting the mean of {o.AbsBaseFrom:0}-{o.AbsBaseTo:0} nm." : "."), ["Sample", .. Indices.Absorption.Select(q => q.Name)], w.Samples.Select(s => (IEnumerable<string>)[s.Raw.Name, .. s.Index.Skip(nf).Select(v => Num(v, "G3"))]));
        var noted = w.Samples.Where(s => s.IndexNote != "").ToList(); if (noted.Count > 0) Table("Remarks on single samples. Read these before you use the values above.", ["Sample", "Remark"], noted.Select(s => new[] { s.Raw.Name, s.IndexNote }));
        Table("What the indices mean. The limits are rules of thumb from natural waters, and need not hold for other materials.", ["Index", "Calculation", "Usual reading", "Source"], Indices.All.Select(q => new[] { q.Name, q.Formula, q.Reading, q.Source }));

        // ---- 7 Fit per sample
        H("7. Residuals and outliers");
        Chart(Charts.Influence(t.Names, m, [.. w.Outliers.Select(q => q.Index)]), "influence", "Influence plot. Far right: the sample pulls the model. High up: the model describes it badly. Red and named samples were flagged.");
        if (w.Outliers.Count == 0) P("No sample was flagged.");
        Table("Error of each sample. The poorest fit comes first.", Validation.SampleHead(w.Unit.Trim()), Validation.SampleRows(t, m));
        int bad = Array.IndexOf(m.RelativeError, m.RelativeError.Max());
        int mid = Enumerable.Range(0, t.I).OrderBy(i => m.RelativeError[i]).ElementAt(t.I / 2);
        Chart(Charts.Residual(t, m, bad, w.Samples[bad].Final), "residual", $"The sample with the poorest fit ({t.Names[bad]}). The residual should look like noise. A red peak means signal that no component describes. A red peak next to a blue trough means that components do not fit well.");
        Chart(Charts.Residual(t, m, mid, w.Samples[mid].Final), "residual_typical", $"A sample with a typical fit ({t.Names[mid]}). The other samples can be seen in the Validate step of the app.");
        Chart(Charts.Wavelengths(t, w.Models, m), "wavelengths", "Influence of each wavelength, and the signal left unexplained by neighbouring models. Leverage far above the rest marks a wavelength that steers the model. A hump in the unexplained signal that vanishes with one more component suggests that this component is real.");

        // ---- 8 Statistics
        if (t.I >= 8 && m.R >= 2)
        {
            H("8. Statistics on Fmax");
            Table("Spearman rank correlation between components. Values near 1 mean that two components rise and fall together, which also makes them harder to separate.", ["", .. comp], Enumerable.Range(0, m.R).Select(f => (IEnumerable<string>)[comp[f], .. Enumerable.Range(0, m.R).Select(g => Num(Stats.Spearman(Grid.Column(m.Fmax, f), Grid.Column(m.Fmax, g)), "0.00"))]));
            // Components against indices. The false discovery rate allows for the many tests.
            var names = Enumerable.Range(0, Indices.Names.Length).Where(k => !Indices.Names[k].StartsWith("R2") && !Indices.Names[k].Contains("no baseline") && w.Samples.Count(s => double.IsFinite(s.Index[k])) >= Math.Max(8, t.I / 2)).ToArray();
            if (names.Length > 0)
            {
                var rho = new double[names.Length, m.R]; var p = new double[names.Length * m.R];
                for (int k = 0; k < names.Length; k++) for (int f = 0; f < m.R; f++) { int[] ok = [.. Enumerable.Range(0, t.I).Where(i => double.IsFinite(w.Samples[i].Index[names[k]]))]; rho[k, f] = Stats.Spearman([.. ok.Select(i => w.Samples[i].Index[names[k]])], [.. ok.Select(i => m.Fmax[i, f])]); p[k * m.R + f] = Stats.SpearmanP(rho[k, f], ok.Length); }
                var adj = Stats.Fdr(p); var q = new double[names.Length, m.R]; for (int i = 0; i < p.Length; i++) q[i / m.R, i % m.R] = adj[i];
                Chart(Charts.Correlations([.. names.Select(k => Indices.Names[k])], comp, rho, q), "correlations", "Spearman correlation of Fmax with the optical indices. p values are adjusted for the number of tests (Benjamini-Hochberg) and assume independent samples. Repeated samples of one experiment are not fully independent.");
                Csv("correlations.csv", ["Index", .. comp.Select(c => c + " rho"), .. comp.Select(c => c + " adjusted p")], names.Select((k, i) => (IEnumerable<string>)[Indices.Names[k], .. Enumerable.Range(0, m.R).Select(f => Num(rho[i, f], "0.000")), .. Enumerable.Range(0, m.R).Select(f => Num(q[i, f], "G3"))]));
            }
            var (score, load, pct) = Stats.Pca(m.Fmax); Chart(Charts.PcaPlot(score, pct, t.Names, groups), "pca", "Principal component analysis of the standardised Fmax values. Samples that lie close together have a similar composition and strength.");
            Table("PCA loadings.", ["", "PC1", "PC2"], Enumerable.Range(0, m.R).Select(f => new[] { comp[f], Num(load[f, 0], "0.00"), Num(load[f, 1], "0.00") }));
            var sizes = groups.GroupBy(g => g).ToList();
            if (sizes.Count > 1 && sizes.All(g => g.Count() >= 5))
            {
                var kw = Enumerable.Range(0, m.R).Select(f => Stats.KruskalWallis(Grid.Column(m.Fmax, f), groups)).ToList();
                // Holm correction, because one test is made per component.
                var order = Enumerable.Range(0, m.R).OrderBy(f => kw[f].P).ToArray(); var adj = new double[m.R]; double run = 0; for (int i = 0; i < m.R; i++) adj[order[i]] = run = Math.Max(run, Math.Min(1, (m.R - i) * kw[order[i]].P));
                Table($"Kruskal-Wallis test: do the groups ({string.Join(", ", sizes.Select(g => (g.Key == "" ? "no name" : g.Key) + ": " + g.Count()))}) differ? The adjusted p value allows for the number of components tested (Holm). It assumes independent samples.", ["Component", "H", "p", "adjusted p", "Medians", "Reading"],
                    Enumerable.Range(0, m.R).Select(f => new[] { comp[f], Num(kw[f].H, "0.00"), Num(kw[f].P, "G2"), Num(adj[f], "G2"), string.Join(", ", sizes.Select(g => $"{(g.Key == "" ? "no name" : g.Key)} {Num(Stats.Quantile([.. Enumerable.Range(0, t.I).Where(i => groups[i] == g.Key).Select(i => m.Fmax[i, f]).Order()], 0.5), "G3")}")), adj[f] < 0.05 ? "groups differ" : "no clear difference" }));
            }
            else P("No group test was made. For one, fill in the Group column in the Files step, with at least 5 samples per group.");
        }

        // ---- 9 Methods, tests, references
        H("9. Methods text for your paper");
        P("A draft built from the settings of this run. Add your instrument, slit widths and sampling details, and check every sentence.");
        string methods = $"Excitation-emission matrices of {t.I} samples were processed with PARAFAC Studio. Corrections comprised {string.Join(", ", w.Applied)}."
            + (w.Applied.Any(a => a.StartsWith("inner")) ? " Inner filter effects were corrected with the absorbance method (Kothawala 2013)." : "") + (w.Unit == "R.U." ? $" Intensities were normalised to the area of the water Raman peak at {o.RamanEx:0} nm excitation, emission {o.RamanFrom:0}-{o.RamanTo:0} nm (Lawaetz & Stedmon 2009)." : "")
            + $" Parallel factor analysis (Bro 1997; Stedmon & Bro 2008; Murphy 2013) was applied to excitation {t.Ex[0]:0}-{t.Ex[^1]:0} nm and emission {t.Em[0]:0}-{t.Em[^1]:0} nm, with non-negativity constraints on all modes (Bro & de Jong 1997){(t.Holes != null ? ", expectation maximisation for missing values," : "")} and a weak ridge penalty (0.1 %) on the spectral modes to settle wavelengths hidden by scatter removal. Models with {w.Models[0].R} to {w.Models[^1].R} components were fitted from {m.Starts} random starts each (relative convergence criterion {o.Tolerance.ToString("0E+0", CultureInfo.InvariantCulture)})."
            + $" The number of components was judged by split-half analysis (S4C6T3{(o.SplitBy == SplitMode.WholeGroups ? ", whole groups kept together" : "")}; Tucker congruence of at least {o.MatchThreshold:0.00}), core consistency (Bro & Kiers 2003), residuals and spectral shape. The {m.R}-component model explained {m.Explained:0.00} % of the variation (RMSE {Num(m.Rmse, "G3")} {w.Unit.Trim()}, {Num(m.RmsePercent, "0.0")} % of the mean signal), had a core consistency of {Core(m)}" + (m.Splits.Count > 0 ? $", and passed {m.SplitsPassed} of 3 split-half tests." + (m.Divisions > 1 ? $" The tests were repeated with the samples divided in other ways, and all three passed in {m.DivisionsPassed(3)} of {m.Divisions} ways." : "") : ".")
            + (m.StabilityEx.Length > 0 ? $" Stability was examined with {o.StabilityRuns} bootstrap resamples." : "") + (w.Library.Count > 0 ? $" Components were compared with {w.Library.Count} published model(s) (combined congruence of at least {o.MatchThreshold:0.00}; Murphy 2014)." : "");
        methods += w.Sensitivity.Count > 0 ? $" The influence of the correction choices was tested by refitting the model with {w.Sensitivity.Count} alternatives (lowest congruence {w.Sensitivity.Min(q => q.Tcc.Min()):0.00})." : "";
        methods += $" Fluorescence indices were read from the corrected EEMs, averaged over +/- {o.IndexWindow:0.#} nm: FI (470/520 nm at 370 nm excitation; Cory & McKnight 2005), BIX (380/430 nm at 310 nm; Huguet 2009) and HIX (435-480 nm over the sum of 300-345 and 435-480 nm at 254 nm; Ohno 2002). Ratios were left out when a signal was not above the noise."
            + (w.Samples.Any(s => s.IndexNote.Contains("FI uses")) ? " The scans ended just below 520 nm, so FI was read with the last usable wavelength instead (" + string.Join(" or ", w.Samples.Select(s => System.Text.RegularExpressions.Regex.Match(s.IndexNote, @"FI uses (\d+) nm")).Where(q => q.Success).Select(q => q.Groups[1].Value).Distinct().Order()) + " nm)." : "")
            + (w.Samples.Any(s => s.Abs != null) ? $" Absorbance was measured in a {o.PathLengthCm:0.##} cm cell.{(w.Audit.Any(a => a.Step == "Absorbance blank" && a.Method.StartsWith("Sub")) ? " The blank spectrum was subtracted." : "")}{(Based(w) ? $" The mean absorbance at {o.AbsBaseFrom:0}-{o.AbsBaseTo:0} nm was subtracted as a baseline." : "")} A254, E2:E3 (250/365), E4:E6 (465/665), S275-295, S350-400 and the slope ratio (linear fits of ln A; Helms 2008) were calculated. Slope ratios were accepted only when both fits reached R2 {o.MinSlopeR2:0.00}." : "");
        parts.Add(new(PartKind.Quote, methods)); b.Append("<blockquote>").Append(E(methods)).Append("</blockquote>\n"); File.WriteAllText(Path.Combine(folder, "methods.txt"), methods);
        H("10. What the tests mean"); Table("Tests used in this report.", ["Test", "Meaning", "Rule used"], Tests.Select(q => new[] { q.Name, q.Meaning, q.Rule.Replace("50 %", $"{o.MinCoreConsistency:0} %").Replace("0.95", q.Name == "Component twins" ? $"{o.MaxTwinSimilarity:0.00}" : q.Name.StartsWith("Split") ? $"{o.MatchThreshold:0.00}" : "0.95") }));
        H("11. Is it ready to publish?"); Table("Points that reviewers usually ask about.", ["Point", "State", "Remark"], Checklist(w).Select(q => new[] { q.Point, q.Ok == null ? "you check" : q.Ok.Value ? "done" : "open", q.Remark }));
        H("12. References"); Bullets(References.Select(r => r.Text));
        H("13. Settings"); Table("All settings of this run.", ["Setting", "Value"], typeof(Settings).GetProperties().Select(q => new[] { q.Name, Convert.ToString(q.GetValue(o), CultureInfo.InvariantCulture)! }));

        string css = "body{font:15px/1.55 'Segoe UI',Arial,sans-serif;color:#191919;background:#fff;max-width:1020px;margin:32px auto;padding:0 20px}h1{font-size:28px;margin:0}h2{font-size:20px;margin:40px 0 8px}h3{font-size:16px;margin:22px 0 4px}p,li{max-width:75ch}.sub{color:#666}figure{margin:20px 0}figcaption,.cap{color:#444;font-size:14px;max-width:85ch}.scroll{overflow-x:auto}table{border-collapse:collapse;font-size:13px;font-variant-numeric:tabular-nums}th,td{text-align:left;padding:5px 12px 5px 0;border-bottom:1px solid #e4e4e4;vertical-align:top}th{color:#666;font-weight:600}blockquote{margin:0;padding:14px 18px;background:#f5f7fa;max-width:80ch}@page{size:A4;margin:15mm;@bottom-center{content:counter(page);font-size:9px;color:#666}}@page wide{size:A4 landscape;margin:12mm}@media print{body{margin:0;padding:0;max-width:none;font-size:13px}.screen{display:none}.wide{page:wide}.wide table{font-size:8.5px;width:100%}.wide th,.wide td{padding:3px 4px 3px 0}.scroll{overflow:visible}table{font-size:11px}thead{display:table-header-group}figure,tr{break-inside:avoid}h2,h3,.cap{break-after:avoid}p,li,blockquote,.cap,figcaption{max-width:none}svg{max-width:100%;max-height:235mm;height:auto}td{overflow-wrap:break-word}}";
        File.WriteAllText(Path.Combine(folder, "report.html"), $"<!doctype html><html lang=en><meta charset=utf-8><meta name=viewport content=\"width=device-width\"><title>PARAFAC report</title><style>{css}</style><h1>PARAFAC report</h1><p class=sub>{E(root)}, {made}<span class=screen>. For a PDF or Word file, use the buttons on the Report page of the app.</span></p>\n{b}</html>", Encoding.UTF8);

        w.ReportParts = parts;
        // ---- Tables for further work
        Csv("fmax.csv", FmaxHead, fmaxRows);
        Csv("indices.csv", ["Sample", "Group", .. Indices.Names, "Below zero before correction %", "Remark"], w.Samples.Select(s => (IEnumerable<string>)[s.Raw.Name, s.File.Group, .. s.Index.Select(v => Num(v, "G6")), Num(s.NegativePercent, "0.0"), s.IndexNote]));
        Csv("correction_log.csv", ["Step", "Method", "Extent"], w.Audit.Select(a => new[] { a.Step, a.Method, a.Extent }));
        if (w.Sensitivity.Count > 0) Csv("sensitivity.csv", ["Change", .. comp, "Explained", "LowestFmaxCorrelation"], w.Sensitivity.Select(q => (IEnumerable<string>)[q.Change, .. q.Tcc.Select(v => Num(v)), Num(q.Explained, "G6"), Num(q.FmaxR)]));
        Csv("excitation_loadings.csv", ["Excitation", .. comp], t.Ex.Select((x, i) => (IEnumerable<string>)[Num(x), .. Enumerable.Range(0, m.R).Select(f => Num(m.Fit.C[i, f], "G6"))]));
        Csv("emission_loadings.csv", ["Emission", .. comp], t.Em.Select((x, i) => (IEnumerable<string>)[Num(x), .. Enumerable.Range(0, m.R).Select(f => Num(m.Fit.B[i, f], "G6"))]));
        Csv("diagnostics.csv", ["Components", "Explained", "Gain", "CoreConsistency", "SplitTest", "MinEx", "MinEm", "Passed"], w.Models.SelectMany(q => q.Splits.DefaultIfEmpty(new SplitTest("not possible", double.NaN, double.NaN, false)).Concat(q.MoreSplits.SelectMany((d, i) => d.Select(s => s with { Name = $"{s.Name} (extra split {i + 1})" }))).Select(s => new[] { q.R.ToString(), Num(q.Explained, "G6"), Num(q.Gain), Num(q.CoreConsistency), s.Name, Num(s.MinEx), Num(s.MinEm), s.Passed.ToString() })));
        Csv("model_errors.csv", ["Components", "RMSE", "RMSEPercentOfMeanSignal", "RMSELeftOutSamples", "MAE", "LargestError"], w.Models.Select(q => new[] { q.R.ToString(), Num(q.Rmse, "G6"), Num(q.RmsePercent, "G6"), Num(q.NewRmse, "G6"), Num(q.Mae, "G6"), Num(q.MaxError, "G6") }));
        Csv("samples_fit.csv", ["Sample", "Leverage", "ResidualPercent", "RMSE", "LargestError", "Flag"], Enumerable.Range(0, t.I).Select(i => new[] { t.Names[i], Num(m.Leverage[i]), Num(m.RelativeError[i]), Num(m.SampleRmse[i], "G6"), Num(m.SampleMaxError[i], "G6"), w.Outliers.FirstOrDefault(q => q.Index == i).Why ?? "" }));
        Csv("library_matches.csv", ["Component", "Model", "ModelComponent", "Score", "ExTcc", "EmTcc", "Overlap", "Reference", "DOI"], w.Matches.Select(h => new[] { comp[h.Component], h.Model.Name, "C" + (h.LibraryComponent + 1), Num(h.Score), Num(h.ExTcc), Num(h.EmTcc), Num(h.Overlap, "0.00"), h.Model.Reference, h.Model.Doi }));
        Csv("wavelength_influence.csv", ["Mode", "Wavelength", "Leverage", "UnexplainedPercent"], [.. t.Ex.Select((x, i) => new[] { "Excitation", Num(x), Num(m.LeverageEx[i]), Num(m.ErrorEx[i]) }), .. t.Em.Select((x, i) => new[] { "Emission", Num(x), Num(m.LeverageEm[i]), Num(m.ErrorEm[i]) })]);
        Xlsx.Write(Path.Combine(folder, "all_tables.xlsx"), book);
        // Corrected EEMs, as used in the model, for other programs such as drEEM or staRdom.
        string eems = Path.Combine(folder, "corrected_eems"); Directory.CreateDirectory(eems);
        foreach (var s in w.Samples) File.WriteAllLines(Path.Combine(eems, string.Concat(s.Raw.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".csv"), s.Final.Em.Select((e, j) => Num(e) + "," + string.Join(",", s.Final.Ex.Select((_, k) => double.IsFinite(s.Final.F[j, k]) ? Num(s.Final.F[j, k], "G6") : "NaN"))).Prepend("Em/Ex," + string.Join(",", s.Final.Ex.Select(x => Num(x)))));
        SpectralLibrary.Write(Path.Combine(folder, "openfluor.txt"), t, m, w.Unit == "R.U." ? "RU" : "AU", string.Join(", ", w.Applied), m.SplitsPassed == 3 ? "split-half (S4C6T3)" : "?");
        w.Project.Save(); File.Copy(Path.Combine(w.Project.Root, "project.json"), Path.Combine(folder, "project_used.json"));
    }

    static bool Based(Workflow w) => w.Audit.Any(a => a.Step == "Absorbance baseline" && a.Method.StartsWith("Mean"));

    /// <summary>Time of each sample, from its own name or from the name of its absorbance spectrum.</summary>
    public static double[] Hours(Workflow w) => [.. w.Samples.Select(s => { double h = Charts.Hours(s.Raw.Name); return double.IsNaN(h) && s.AbsMeasured != null ? Charts.Hours(s.AbsMeasured.Name.Trim(']', ' ')) : h; })];

    public static List<(string Point, bool? Ok, string Remark)> Checklist(Workflow w)
    {
        var m = w.Selected!; var o = w.Project.Settings; bool Did(string s) => w.Applied.Any(a => a.StartsWith(s));
        return
        [
            ("Instrument-specific spectral correction", null, "The app cannot see this. Check that the instrument exported corrected spectra, and say so."),
            ("Blank subtraction", Did("blank"), Did("blank") ? "" : "Add the ultrapure-water EEM."),
            ("Inner filter correction", Did("inner"), Did("inner") ? "" : "Add absorbance spectra for every sample."),
            ("Raman or quinine sulfate units", w.Unit == "R.U.", w.Unit == "R.U." ? "" : "Arbitrary units cannot be compared with other studies."),
            ("Scatter bands stated, with their widths", o.RemoveScatter, "See the correction log and the methods text."),
            ("At least 20 samples", w.Data!.I >= 20, $"{w.Data.I} samples"),
            ("Split-half validation, 3 of 3", m.SplitsPassed == 3, m.Splits.Count == 0 ? "Too few samples" : $"{m.SplitsPassed} of 3 passed"),
            ("Best fit found from several random starts", m.StartsAgreeing >= 2, $"{m.StartsAgreeing} of {m.Starts} starts agree"),
            ("Spectra look like fluorophores", w.SpectralFlags.Count == 0, w.SpectralFlags.Count == 0 ? "" : "See the atypical features in section 4."),
            ("Components do not depend on correction choices", w.Sensitivity.Count == 0 ? null : w.Sensitivity.All(q => q.Tcc.Min() >= 0.95), w.Sensitivity.Count == 0 ? "The sensitivity test was switched off." : $"Lowest similarity {w.Sensitivity.Min(q => q.Tcc.Min()):0.00}"),
            ("Outliers examined", w.Outliers.Count == 0 ? true : null, w.Outliers.Count == 0 ? "None flagged" : "Report which samples you removed, and why."),
            ("Components compared with published models", w.Library.Count > 0, w.Library.Count > 0 ? "" : "Upload openfluor.txt to openfluor.org, or add models to the Library folder."),
            ("Replicates, and their precision", null, "The bootstrap shows model uncertainty only, not measuring error."),
        ];
    }

    /// <summary>Main excitation maximum, and the second one in brackets, as papers write it.</summary>
    static string SecondPeak(double[] wl, double[] v)
    {
        int top = Array.IndexOf(v, v.Max());
        var other = Enumerable.Range(0, v.Length).Where(i => (i == 0 || v[i] >= v[i - 1]) && (i == v.Length - 1 || v[i] >= v[i + 1]) && Math.Abs(wl[i] - wl[top]) >= 30 && v[i] > 0.15 * v[top]).OrderByDescending(i => v[i]).ToList();
        return $"{wl[top]:0}" + (other.Count == 0 ? "" : $" ({(other[0] == 0 ? "≤" : "")}{wl[other[0]]:0})");
    }
}
