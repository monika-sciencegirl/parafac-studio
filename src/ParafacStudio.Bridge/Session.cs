using System.Text.Json;
using ParafacStudio.Core;

namespace ParafacStudio.Bridge;

/// <summary>One open project, and the commands that work on it.</summary>
public sealed partial class Session
{
    Project? project;
    Workflow? flow;
    List<string> notes = [];

    static readonly string[] StepIds = ["files", "check", "correct", "model", "validate", "report"];

    public object? Handle(JsonElement q, Action<string> log, CancellationToken stop)
    {
        string cmd = Text(q, "cmd");
        switch (cmd)
        {
            case "hello": return new { protocol = 1, version = typeof(Session).Assembly.GetName().Version!.ToString(3) };
            case "create": { string f = Folder(q); Project.Create(f); Open(f); return State(); }
            case "demo":
            {
                string f = Folder(q);
                if (Directory.Exists(f) && Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories).Any(e => !Unused(f, e))) throw new InvalidOperationException("That folder already holds files. Please choose an empty one, so that nothing is mixed up.");
                DemoData.Create(f); Open(f); return State();
            }
            case "open":
            {
                string f = Folder(q); if (!Directory.Exists(f)) throw new DirectoryNotFoundException($"Folder not found: {f}");
                Open(f); return State();
            }
            case "state": return State();
            case "rescan": Need(); notes = project!.Rescan(); flow!.CheckFiles(); project.Save(); return State();
            case "setFile": SetFile(q); return State();
            case "add":
            {
                Need(); notes = [];
                var paths = q.GetProperty("paths").EnumerateArray().Select(p => p.GetString()!).SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p, "*.*", SearchOption.AllDirectories).Where(f => TableReader.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())) : [p]);
                project!.Add(paths.ToList(), q.TryGetProperty("kind", out var kind) ? Enum.Parse<FileKind>(kind.GetString()!) : null, notes); flow!.CheckFiles(); project.Save(); return State();
            }
            case "set": Set(q); return State();
            case "standardLook": Need(); project!.Plot = new PlotStyle(); project.Save(); return State();
            case "leaveOut": return LeaveOut();
            case "figure": return DrawFigure(q);
            case "indices": return IndexTables();
            case "saveIndices": SaveIndices(Text(q, "file")); return State();
            case "reportFigures": return ReportFigures().Select(Picture);
            case "word": WriteWord(Text(q, "images"), log, stop); return State();
            case "select": Select(q.GetProperty("components").GetInt32()); return State();
            case "run": Run(Text(q, "step"), log, stop); return State();
            case "chart": return Chart(Text(q, "name"), q.TryGetProperty("sample", out var s) ? s.GetInt32() : 0, q.TryGetProperty("width", out var w) ? w.GetDouble() : 900);
            default: throw new ArgumentException($"Unknown command {cmd}.");
        }
    }

    static string Text(JsonElement q, string name) => q.TryGetProperty(name, out var v) && v.GetString() is { } s ? s : throw new ArgumentException($"The request needs \"{name}\".");
    static string Folder(JsonElement q) { string f = Text(q, "folder"); return Path.IsPathFullyQualified(f) ? f : throw new ArgumentException("The folder must be a full path."); }
    /// <summary>True for the files that a new project holds before any data is added, and for hidden files such as .DS_Store.</summary>
    static bool Unused(string root, string file)
    {
        string name = Path.GetFileName(file), folder = Path.GetDirectoryName(Path.GetRelativePath(root, file)) ?? "";
        return name.StartsWith('.') || (folder == "" && name == "project.json") || (name == "README.txt" && folder is ("Samples" or "Blanks" or "Absorbance" or "Raman" or "Library" or "Results"));
    }
    void Need() { if (project == null) throw new InvalidOperationException("Open or make a project first."); }

    void Open(string folder)
    {
        var p = Project.Open(folder); var n = p.Rescan(); var w = new Workflow(p); w.CheckFiles(); p.Save();
        (project, flow, notes) = (p, w, n);
    }

    void SetFile(JsonElement q)
    {
        Need(); string key = Text(q, "key"); var f = project!.Files.FirstOrDefault(f => f.Key == key) ?? throw new ArgumentException("That file is not in the project.");
        if (q.TryGetProperty("include", out var include)) f.Include = include.GetBoolean();
        if (q.TryGetProperty("kind", out var kind)) { f.Kind = Enum.Parse<FileKind>(kind.GetString()!); f.Reason = "Chosen by you"; f.Confidence = "High"; }
        if (q.TryGetProperty("batch", out var batch)) f.Batch = batch.GetString()!;
        if (q.TryGetProperty("group", out var group)) f.Group = group.GetString()!;
        if (q.TryGetProperty("dilution", out var dilution)) f.Dilution = (double)Options.Read(typeof(double), "Dilution", dilution.GetString()!);
        if (q.TryGetProperty("doc", out var doc)) f.Doc = (double)Options.Read(typeof(double), "DOC (mg/L)", doc.GetString()!);
        // The other values do not change which files there are, so the results stay and are only marked as outdated.
        if (q.TryGetProperty("include", out _) || q.TryGetProperty("kind", out _)) flow!.CheckFiles();
        project.Save();
    }

    void Select(int r)
    {
        Need(); var m = flow!.Models.FirstOrDefault(m => m.R == r) ?? throw new ArgumentException($"There is no model with {r} components.");
        if (m == flow.Selected) return;
        flow.Selected = m; foreach (var s in new[] { flow.Validate, flow.Report }) { s.Findings.Clear(); s.Done = false; }
    }

    void Run(string step, Action<string> log, CancellationToken stop)
    {
        Need(); if (project!.Settings.Problem() is { } wrong) throw new InvalidOperationException(wrong);
        var w = flow!; bool finished = false;
        try
        {
            switch (step)
            {
                case "all": w.RunAll(log, stop); break;
                case "check": log("Reading files"); w.CheckFiles(); if (w.Files.Status != Status.Blocked) w.CheckData(); break;
                case "correct": log("Correcting"); w.RunCorrections(); break;
                case "model": log("Correcting"); w.RunCorrections(); w.FitModels(log, stop); break;
                case "validate": w.ValidateSelected(log, stop); break;
                case "report": log("Writing the report"); w.WriteReport(); break;
                default: throw new ArgumentException($"Unknown step {step}.");
            }
            finished = true;
        }
        finally { if (!finished) w.DropUnfinished(); project.Save(); }
    }

    /// <summary>Everything the window needs to show, apart from the charts.</summary>
    public object? State()
    {
        if (project is not { } p || flow is not { } w) return null;
        return new
        {
            folder = p.Root, notes,
            steps = w.Steps.Select((s, i) => new { id = StepIds[i], name = s.Name[1..].Trim(), status = s.Status.ToString(), done = s.Done, outdated = w.Outdated(s), findings = s.Findings.Select(f => new { level = f.Level.ToString(), what = f.What, next = f.Next }) }),
            files = p.Files.Select(f => new { key = f.Key, name = f.DisplayName, kind = f.Kind.ToString(), confidence = f.Confidence, reason = f.Reason, include = f.Include, batch = f.Batch, group = f.Group, dilution = f.Dilution, doc = f.Doc }),
            samples = w.Samples.Select(s => s.Raw.Name),
            audit = w.Audit.Select(a => new { step = a.Step, method = a.Method, extent = a.Extent }),
            recommended = w.Advice?.Recommended, selected = w.Selected?.R, unit = w.Unit,
            models = w.Models.Select(m => new
            {
                components = m.R, explained = Number(m.Explained), gain = Number(m.Gain), coreConsistency = Number(m.CoreConsistency), similarity = Number(m.MaxSimilarity),
                splitsPassed = m.SplitsPassed, divisions = m.Divisions, divisionsPassed = m.DivisionsPassed(3), splits = m.Splits.Count, splitTests = m.Splits.Select(t => new { name = t.Name, similarity = Number(Math.Min(t.MinEx, t.MinEm)), passed = t.Passed }), exMax = m.ExMax.Select(Number), emMax = m.EmMax.Select(Number)
            }),
            reportFolder = w.Report.Done ? w.ReportFolder : null,
            saved = w.Report.Done ? new[] { "report.pdf", "report.docx" }.Where(f => File.Exists(Path.Combine(w.ReportFolder, f))) : [],
            settings = Options.Values(p.Settings), plot = Options.Values(p.Plot),
            figures = Sources().Select(s => new { name = s.Name, items = s.Items }),
            outliers = w.Validate.Done ? w.Outliers.Select(o => w.Samples[o.Index].Raw.Name).Distinct() : [],
            poorest = w.Validate.Done && w.Selected is { } chosen ? Array.IndexOf(chosen.RelativeError, chosen.RelativeError.Max()) : 0,
            matches = w.Validate.Done ? w.Matches.GroupBy(h => h.Component).Select(g => $"C{g.Key + 1}: " + string.Join("; ", g.Take(5).Select(h => $"{h.Model.Name} C{h.LibraryComponent + 1} ({h.Score:0.000})"))) : [],
            errors = w.Models.Count > 0 ? TableOf(Validation.ErrorHead(w.Unit), Validation.ErrorRows(w.Models)) : null, errorNote = Validation.ErrorNote,
            sampleErrors = w.Validate.Done && w.Selected is { } m3 && w.Data != null ? TableOf(Validation.SampleHead(w.Unit), Validation.SampleRows(w.Data, m3)) : null,
            sensitivity = w.Validate.Done && w.Sensitivity.Count > 0 && w.Selected is { } m2 ? TableOf(["Change", .. Enumerable.Range(1, m2.R).Select(f => "C" + f), "Explained %"], w.Sensitivity.Select(q => (string[])[q.Change, .. q.Tcc.Select(v => v.ToString("0.000")), q.Explained.ToString("0.00")])) : null
        };
    }

    /// <summary>JSON has no NaN or infinity, so these are sent as null.</summary>
    static double? Number(double v) => double.IsFinite(v) ? v : null;

    object Chart(string name, int sample, double width)
    {
        Need(); var w = flow!; int across = Charts.Across(width, 310);
        SampleSet One() => sample >= 0 && sample < w.Samples.Count ? w.Samples[sample] : throw new ArgumentException("There is no such sample.");
        Tensor Data() => w.Data ?? throw new InvalidOperationException("There is no corrected data.");
        ModelResult Model() => w.Selected ?? throw new InvalidOperationException("There is no model yet.");
        var f = name switch
        {
            "raw" => Charts.Maps([("Raw data", One().Raw)]),
            "stages" when w.Correct.Done => Charts.Stages(w.Stages(One()), project!.Settings, across),
            "stages" => throw new InvalidOperationException("Run the Correct step first."),
            "diagnostics" => Charts.Diagnostics(w.Models, Model().R, project!.Settings, across),
            "components" => Charts.Maps(Charts.ComponentEems(Data(), Model()), perRow: across),
            "spectra" => Charts.Spectra(Data(), Model(), across),
            "influence" => Charts.Influence(Data().Names, Model(), [.. w.Outliers.Select(o => o.Index)]),
            "splits" => Charts.SplitOverlay(Data(), Model(), across),
            "wavelengths" => Charts.Wavelengths(Data(), w.Models, Model(), Charts.Across(width, 480, 2)),
            "residual" => Charts.Residual(Data(), Model(), sample, One().Final, across),
            "fmax" => Charts.FmaxBars(Data().Names, Model().Fmax, w.Unit, Math.Clamp(width, 480, 880)),
            _ => throw new ArgumentException($"Unknown chart {name}.")
        };
        return Picture(f);
    }
}
