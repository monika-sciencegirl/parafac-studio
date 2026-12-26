using System.Text.Json;
using ParafacStudio.Core;

namespace ParafacStudio.Bridge;

/// <summary>Settings, publication figures, optical indices and the Word file.</summary>
public sealed partial class Session
{
    void Set(JsonElement q)
    {
        Need(); string name = Text(q, "name"), value = Text(q, "value");
        switch (Text(q, "target"))
        {
            case "settings": Options.Set(project!.Settings, name, value); if (name == "EmStep") project.AutoStep = null; break;
            case "plot": Options.Set(project!.Plot, name, value); break;
            default: throw new ArgumentException("The target must be settings or plot.");
        }
        project!.Save();
    }

    object LeaveOut()
    {
        Need(); foreach (var o in flow!.Outliers) flow.Samples[o.Index].File.Include = false;
        flow.CheckFiles(); project!.Save(); return State()!;
    }

    /// <summary>What can be drawn on the figure page, in the same order as in the Windows app.</summary>
    List<(string Name, string Unit, string[] Items, Func<int, Eem> Data)> Sources()
    {
        var w = flow!; var all = new List<(string, string, string[], Func<int, Eem>)>(); string[] names = [.. w.Samples.Select(s => s.Raw.Name)];
        if (w.Data is { } data && w.Selected is { } m) all.Add(("Components", "scaled to 1", [.. Enumerable.Range(1, m.R).Select(i => "C" + i)], i => Charts.ComponentEems(data, m)[i].Item2));
        if (w.Correct.Done) { all.Add(("Samples, used in the model", w.Unit, names, i => w.Samples[i].Final)); all.Add(("Samples, corrected", w.Unit, names, i => w.Samples[i].Full)); }
        if (names.Length > 0) all.Add(("Samples, raw data", "a.u.", names, i => w.Samples[i].Raw));
        return all;
    }

    object DrawFigure(JsonElement q)
    {
        Need(); string source = Text(q, "source"); int item = q.GetProperty("item").GetInt32();
        var from = Sources().FirstOrDefault(s => s.Name == source); if (from.Items == null || item < 0 || item >= from.Items.Length) throw new ArgumentException("There is nothing to draw yet.");
        var style = project!.Plot.Clone();
        // While the picture is being turned the view is not stored yet, and fewer cells keep it quick.
        if (q.TryGetProperty("rotation", out var rotation)) { style.Rotation = rotation.GetDouble(); style.Tilt = q.GetProperty("tilt").GetDouble(); style.Detail = Math.Min(style.Detail, 35); }
        var data = from.Data(item); var f = Plot3D.Make(data, from.Items[item], from.Unit, style);
        return new { width = f.Width, height = f.Height, svg = f.ToSvg(), automatic = Plot3D.Automatic(data, style).Where(v => v.Value != 0 || !v.Key.EndsWith("Tick")).ToDictionary(v => v.Key, v => v.Value.ToString("0.####")) };
    }

    static object Picture(Figure f) => new { width = f.Width, height = f.Height, svg = f.ToSvg() };

    // ------------------------------------------------------------ optical indices
    static object TableOf(IEnumerable<string> head, IEnumerable<IEnumerable<string>> rows) => new { head, rows };
    object IndexTables()
    {
        Need(); var w = flow!; if (!w.Correct.Done) throw new InvalidOperationException("Run the Correct step first.");
        int n = Indices.Fluorescence.Length; static IEnumerable<string> Cells(IEnumerable<double> v) => v.Select(q => double.IsFinite(q) ? q.ToString(Math.Abs(q) is >= 100 and < 1e5 ? "0" : "G3") : "");
        return new
        {
            fluorescence = TableOf(["Sample", .. Indices.Fluorescence.Select(q => q.Name)], w.Samples.Select(s => (string[])[s.Raw.Name, .. Cells(s.Index.Take(n))])),
            absorption = w.Samples.All(s => s.Abs == null) ? null : TableOf(["Sample", .. Indices.Absorption.Select(q => q.Name)], w.Samples.Select(s => (string[])[s.Raw.Name, .. Cells(s.Index.Skip(n))])),
            remarks = TableOf(["Sample", "Remark"], w.Samples.Where(s => s.IndexNote != "").Select(s => (string[])[s.Raw.Name, s.IndexNote])),
            meaning = TableOf(["Index", "Calculation", "Usual reading", "Source"], Indices.All.Select(q => (string[])[q.Name, q.Formula, q.Reading, q.Source]))
        };
    }
    void SaveIndices(string file)
    {
        Need(); var w = flow!; if (!w.Correct.Done) throw new InvalidOperationException("Run the Correct step first.");
        static string F(double v) => double.IsFinite(v) ? v.ToString("G6") : "";
        Xlsx.Write(file, [("Indices", [["Sample", "Group", .. Indices.Names, "Remark"], .. w.Samples.Select(s => (string[])[s.Raw.Name, s.File.Group, .. s.Index.Select(F), s.IndexNote])]), ("Meaning", [["Index", "Calculation", "Usual reading", "Source"], .. Indices.All.Select(q => new[] { q.Name, q.Formula, q.Reading, q.Source })])]);
    }

    // ------------------------------------------------------------ Word file
    IEnumerable<Figure> ReportFigures()
    {
        Need(); if (!flow!.Report.Done) throw new InvalidOperationException("Write the report first.");
        return flow.ReportParts.Where(p => p.Kind == PartKind.Figure).Select(p => p.Picture!);
    }
    /// <summary>The engine cannot make PNG images. The app makes them from the drawings of "reportFigures" and puts them in a folder as 0.png, 1.png and so on.</summary>
    void WriteWord(string images, Action<string> log, CancellationToken stop)
    {
        var figures = ReportFigures().ToList(); int next = 0;
        Docx.Write(Path.Combine(flow!.ReportFolder, "report.docx"), flow.ReportParts, _ => File.ReadAllBytes(Path.Combine(images, next++ + ".png")), log, stop);
    }

    public static object About()
    {
        using var r = new StreamReader(typeof(Session).Assembly.GetManifestResourceStream("terms.txt")!);
        return new { version = typeof(Session).Assembly.GetName().Version!.ToString(3), terms = r.ReadToEnd() };
    }
}
