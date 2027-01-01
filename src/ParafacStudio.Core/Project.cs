using System.Text.Json;
using System.Text.Json.Serialization;

namespace ParafacStudio.Core;

/// <summary>A project folder: raw data, the choices made by the user, and results.</summary>
public sealed class Project
{
    [JsonIgnore] public string Root { get; set; } = "";
    public Settings Settings { get; set; } = new();
    /// <summary>How 3D figures and publication maps look.</summary>
    public PlotStyle Plot { get; set; } = new();
    public List<DataFile> Files { get; set; } = [];
    /// <summary>The emission step that the app chose last. While the setting still has this value, the app may choose it again. Empty = the user decides, as in every project from before this choice existed.</summary>
    public double? AutoStep { get; set; }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    static readonly (string Folder, string Text)[] Layout =
    [
        ("Samples", "Put one EEM per sample here (required).\n\nLayout: first row = excitation wavelengths, first column = emission wavelengths, the rest = intensity.\nThe opposite layout also works. Formats: .csv .txt .dat .tsv .xlsx (one EEM per sheet is fine).\nUse the same short code in every file of a sample, for example S01.csv here and S01_abs.csv in Absorbance.\nMeasured on several days? Make one sub-folder per day, with the same names here, in Blanks and in Raman."),
        ("Blanks", "Put the ultrapure-water EEM here (strongly recommended).\n\nMeasure it on the same day, with the same settings, as the samples.\nSeveral blanks of one day are averaged."),
        ("Absorbance", "Put absorbance spectra here (optional, but the inner filter correction needs them).\n\nEither one file per sample (column 1 = wavelength, column 2 = absorbance)\nor one table for all samples (column 1 = wavelength, then one column per sample, with the sample codes as headers).\nCover the whole range from the lowest excitation to the highest emission wavelength.\nUse decadic absorbance (not multiplied by 2.303)."),
        ("Raman", "Put the water Raman scan here (optional).\n\nEmission scan of ultrapure water at 350 nm excitation: column 1 = emission wavelength, column 2 = intensity.\nIf it is missing, the app uses the 350 nm line of the blank EEM."),
        ("Library", "Put published PARAFAC models here (optional). The app compares every component with every model in this folder.\n\nFormat: OpenFluor text file, with lines that start with Ex or Em, then the wavelength, then one value per component.\nGood sources: matched data downloaded from openfluor.org with your account, supplementary files of papers, and your own earlier models."),
        ("Results", "The app writes its reports and tables here. Each run gets its own folder, so nothing is overwritten.")
    ];

    public static Project Create(string root)
    {
        foreach (var (folder, text) in Layout)
        {
            Directory.CreateDirectory(Path.Combine(root, folder));
            string readme = Path.Combine(root, folder, "README.txt");
            if (!File.Exists(readme)) File.WriteAllText(readme, text.Replace("\n", Environment.NewLine));
        }
        var p = Open(root);
        p.Save();
        return p;
    }

    public static Project Open(string root)
    {
        string file = Path.Combine(root, "project.json");
        Project p;
        try { p = File.Exists(file) ? JsonSerializer.Deserialize<Project>(File.ReadAllText(file), Json) ?? new() : new Project { AutoStep = 0 }; }
        catch (JsonException e) { throw new InvalidDataException($"project.json is damaged ({e.Message}). Rename or delete that file, and open the folder again. Your data files are not affected, but settings and file types go back to the standard.", e); }
        p.Settings ??= new(); p.Plot ??= new(); p.Files ??= [];
        p.Root = root;
        foreach (var f in p.Files) f.Path = Path.GetFullPath(f.Path, root);
        return p;
    }

    public void Save()
    {
        if (Root == "") return;
        var copy = JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(this, Json), Json)!;
        // Files inside the project are stored with relative paths, so the folder can be moved or shared.
        foreach (var f in copy.Files)
        {
            string rel = Path.GetRelativePath(Root, f.Path);
            if (!rel.StartsWith("..")) f.Path = rel;
        }
        // Written to a second file first, so that a crash or a full disk cannot damage the project.
        string file = Path.Combine(Root, "project.json"), temp = file + ".tmp"; File.WriteAllText(temp, JsonSerializer.Serialize(copy, Json)); File.Move(temp, file, true);
    }

    /// <summary>Scan the folder. Choices the user already made are kept.</summary>
    public List<string> Rescan()
    {
        var log = new List<string>();
        var old = Files.ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
        var seen = FileDetector.Scan(Root, log.Add);
        var keys = seen.Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // On Windows, the relative path to another drive is the full path.
        bool Outside(string path) { string rel = Path.GetRelativePath(Root, path); return rel.StartsWith("..") || Path.IsPathRooted(rel); }
        var added = Files.Where(f => !keys.Contains(f.Key) && File.Exists(f.Path) && Outside(f.Path));
        Files = [.. seen.Select(f => old.GetValueOrDefault(f.Key) ?? f), .. added];
        return log;
    }

    public void Add(IEnumerable<string> paths, FileKind? force, List<string> log)
    {
        var added = new List<DataFile>();
        // Sorted, because Windows and macOS list the files of a folder in a different order.
        foreach (var path in paths.Where(p => !FileDetector.IsExportTable(p)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            try
            {
                foreach (var f in FileDetector.Detect(path))
                {
                    added.Add(f);
                    if (force is { } k) { f.Kind = k; f.Reason = "Chosen by you"; f.Confidence = "High"; }
                    Files.RemoveAll(o => string.Equals(o.Key, f.Key, StringComparison.OrdinalIgnoreCase));
                    Files.Add(f);
                }
            }
            catch (Exception e) { log.Add($"{Path.GetFileName(path)}: could not be read ({e.Message})"); }
        FileDetector.MarkCopies(added, log.Add);
    }
}
