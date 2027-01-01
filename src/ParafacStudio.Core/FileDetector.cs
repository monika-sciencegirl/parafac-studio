using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ParafacStudio.Core;

/// <summary>Works out what each file is. Order of trust: numbers in the file, then folder name, then file name.</summary>
public static class FileDetector
{
    internal static readonly string[] BlankWords = ["blank", "milliq", "milli-q", "mq", "ultrapure", "blk", "purewater"];
    static readonly string[] AbsWords = ["abs", "uvvis", "uv-vis", "uv_vis"];
    static readonly string[] RamanWords = ["raman"];
    static readonly string[] SkipFolders = ["results", "library", "bin", "obj"];

    public static List<DataFile> Scan(string root, Action<string>? log = null)
    {
        var found = new List<DataFile>();
        // Folders that may not be opened are passed over, such as the hidden links in Documents on Windows.
        var all = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
        foreach (var path in Directory.EnumerateFiles(root, "*", all).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            string[] parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);
            if (parts.Take(parts.Length - 1).Any(p => SkipFolders.Contains(p.ToLowerInvariant()))) continue;
            string file = parts[^1].ToLowerInvariant();
            if (file is "readme.txt" or "project.json" || file.StartsWith("~$")) continue;
            if (Path.GetExtension(file) == ".xls") { log?.Invoke($"{parts[^1]}: old .xls format was skipped. Save it as .xlsx or .csv."); continue; }
            if (!TableReader.Extensions.Contains(Path.GetExtension(file)) || IsExportTable(file)) continue;
            try { found.AddRange(Detect(path, parts[..^1])); }
            catch (Exception e) { log?.Invoke($"{parts[^1]}: could not be read ({e.Message})"); }
        }
        MarkCopies(found, log);
        return found;
    }

    /// <summary>Some instruments write these two small lists next to every EEM. They hold no spectra.</summary>
    public static bool IsExportTable(string path) => Path.GetFileName(path).ToLowerInvariant() is "sample table.csv" or "result table.csv";

    /// <summary>Untick samples whose file is byte for byte the same as another one, so that no sample counts twice.</summary>
    public static void MarkCopies(List<DataFile> files, Action<string>? log = null)
    {
        int n = 0;
        var sameSize = files.Where(f => f.Include && f.Kind == FileKind.Sample && f.Sheet == "").GroupBy(f => new FileInfo(f.Path).Length).Where(g => g.Count() > 1);
        foreach (var g in sameSize.SelectMany(s => s.GroupBy(f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f.Path))))).Where(g => g.Count() > 1).ToList())
        {
            var keep = g.OrderByDescending(f => f.Name != "").First();
            foreach (var f in g.Where(f => f != keep)) { f.Include = false; f.Reason = $"Exact copy of {keep.DisplayName}, so not used"; n++; }
        }
        if (n > 0) log?.Invoke($"{n} file(s) are exact copies of other samples and were unticked.");
    }

    public static List<DataFile> Detect(string path, string[]? folders = null)
    {
        folders ??= [Path.GetFileName(Path.GetDirectoryName(path)) ?? ""];
        return [.. TableReader.Read(path).Select(t => Classify(t, folders))];
    }

    internal static bool Has(string text, string[] words)
    {
        text = text.ToLowerInvariant();
        var tokens = text.Split([' ', '_', '-', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        // Very short words must stand alone, so that a folder such as "mq11my" is not mistaken for a blank.
        return words.Any(w => w.Length <= 3 ? tokens.Contains(w) || tokens.Any(t => t.StartsWith(w) && t[w.Length..].All(char.IsDigit)) : text.Contains(w));
    }

    static DataFile Classify(Table t, string[] folders)
    {
        var d = new DataFile { Path = t.Path, Sheet = t.Sheet };
        string name = Path.GetFileNameWithoutExtension(t.Path) + " " + t.Sheet, folder = string.Join(" ", folders);
        // Files that lie directly in the project folder have no sub-folder.
        string last = folders.Length > 0 ? folders[^1] : "";
        // Batch = the sub-folder under Samples, Blanks, Absorbance or Raman, when there is one.
        if (folders.Length > 1) d.Batch = d.Group = last;

        // Instrument export: one folder per sample, a default file name such as "Analyst 1.CSV", and the two lists beside it.
        string dir = Path.GetDirectoryName(t.Path) ?? "";
        bool export = Directory.Exists(dir) && Directory.EnumerateFiles(dir).Any(IsExportTable)
            && Directory.EnumerateFiles(dir).Count(f => TableReader.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()) && !IsExportTable(f)) == 1;
        bool inSamples = folders.Any(f => f.Equals("samples", StringComparison.OrdinalIgnoreCase));

        void Set(FileKind k, string confidence, string why) { d.Kind = k; d.Confidence = confidence; d.Reason = why; }

        switch (TableReader.Shape(t))
        {
            case TableShape.Eem:
                if (Has(name, BlankWords)) Set(FileKind.Blank, "High", "Full grid, and the file name says blank");
                else if (!inSamples && Has(last, BlankWords)) Set(FileKind.Blank, "High", "Full grid inside a blanks folder");
                else if (Has(folder, ["sample", "eem"])) Set(FileKind.Sample, "High", "Full grid inside a samples folder");
                else if (Has(folder, BlankWords)) Set(FileKind.Blank, "High", "Full grid inside a blanks folder");
                else Set(FileKind.Sample, "Medium", "Full grid. No blank word in the name, so taken as a sample");
                if (export && t.Sheet == "")
                {
                    d.Name = (last != "" ? last : Path.GetFileName(dir)).Trim('_', ' ', '-'); d.Batch = ""; int cut = d.Name.LastIndexOf('_');
                    d.Group = d.Kind == FileKind.Sample && cut > 0 ? d.Name[..cut].ToUpperInvariant() : ""; d.Reason += ". Named after its folder";
                }
                break;
            case TableShape.ManySpectra:
                Set(FileKind.Absorbance, "High", "Wavelength column plus one column per sample");
                break;
            case TableShape.SingleSpectrum:
                var s = TableReader.ToSpectra(t, "x")[0];
                double peak = s.Wl[Array.IndexOf(s.V, s.V.Max())];
                bool looksRaman = s.Wl[0] >= 330 && peak is > 380 and < 412;
                bool looksAbs = s.Wl[0] <= 320 && s.Wl[^1] - s.Wl[0] >= 100;
                if (Has(name + " " + folder, RamanWords)) Set(FileKind.Raman, looksAbs ? "Medium" : "High", "One spectrum, and the name says Raman");
                else if (Has(name + " " + folder, AbsWords)) Set(FileKind.Absorbance, looksRaman ? "Low" : "High", "One spectrum, and the name says absorbance");
                else if (looksRaman) Set(FileKind.Raman, "Medium", $"One spectrum with a peak at {peak:0} nm, like water Raman at 350 nm excitation");
                else if (looksAbs) Set(FileKind.Absorbance, "Medium", "One spectrum that starts in the UV, like an absorbance scan");
                else Set(FileKind.Ignore, "Low", "One spectrum, type unclear. Please choose");
                break;
            default:
                Set(FileKind.Ignore, "Low", "No spectrum or grid was recognised");
                break;
        }
        return d;
    }

    /// <summary>
    /// Reduce a name to its sample code, so that "S01_abs" pairs with "S01_EEM".
    /// A code in square brackets wins, and time units are written one way: "5 min [ABC_5M]" pairs with "ABC_5MIN".
    /// </summary>
    public static string Code(string name)
    {
        var inside = Regex.Match(name, @"\[([^\]]+)\]"); if (inside.Success) name = inside.Groups[1].Value;
        var words = name.ToLowerInvariant().Split([' ', '_', '-', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not ("abs" or "absorbance" or "uvvis" or "uv" or "vis" or "eem" or "eems" or "sample" or "corr" or "corrected"));
        return Regex.Replace(Regex.Replace(string.Concat(words), @"(?<=\d)mins?$", "m"), @"(?<=\d)(hrs?|hours?)$", "h");
    }
}
