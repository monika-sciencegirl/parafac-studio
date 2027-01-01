using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using ParafacStudio.Core;

namespace ParafacStudio.App;

/// <summary>A quick look at a folder, before the files in it are read.</summary>
/// <param name="Files">Relative path and size of every data file. The results that the app wrote itself do not count.</param>
/// <param name="Huge">The folder holds so much that not everything was looked at.</param>
public sealed record FolderLook(HashSet<string> Files, bool Huge, bool IsProject, bool CanWrite)
{
    const int MostFiles = 1000, MostItems = 20000;

    public static FolderLook At(string folder)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int items = 0; bool huge = false;
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        var open = new Stack<DirectoryInfo>([new DirectoryInfo(folder)]);
        while (!huge && open.TryPop(out var next))
            foreach (var item in next.EnumerateFileSystemInfos("*", options))
            {
                if (++items > MostItems || files.Count > MostFiles) { huge = true; break; }
                string name = item.Name.ToLowerInvariant();
                if (item is DirectoryInfo d) { if (name is not ("results" or "library")) open.Push(d); }
                else if (item is FileInfo f && TableReader.Extensions.Contains(f.Extension.ToLowerInvariant()) && name != "readme.txt" && !name.StartsWith("~$")) files.Add($"{Path.GetRelativePath(folder, f.FullName)} {f.Length}");
            }
        return new(files, huge, File.Exists(Path.Combine(folder, "project.json")), Writable(folder));
    }

    /// <summary>Windows gives no simple answer to this question, so a small file is made and removed again.</summary>
    static bool Writable(string folder)
    {
        try
        {
            string project = Path.Combine(folder, "project.json"); if (File.Exists(project) && File.GetAttributes(project).HasFlag(FileAttributes.ReadOnly)) return false;
            using var test = new FileStream(Path.Combine(folder, $".parafac_{Guid.NewGuid():N}.tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose); return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>Which folder is used for what.</summary>
public static class DataFolder
{
    static string Clean(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
    static string Known(Environment.SpecialFolder f) => Environment.GetFolderPath(f);

    /// <summary>The name to show for a folder. A whole drive has no name of its own.</summary>
    public static string Name(string folder) => Path.GetFileName(Clean(folder)) is { Length: > 0 } name ? name : "Drive " + folder[..1].ToUpperInvariant();

    /// <summary>Folders that hold everything someone has, such as the desktop.</summary>
    public static bool IsGeneral(string folder)
    {
        string home = Known(Environment.SpecialFolder.UserProfile), windows = Known(Environment.SpecialFolder.Windows);
        // Downloads can be moved to another drive, and .NET has no name for it.
        string? downloads = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", null) as string;
        string?[] places = [home, Path.GetDirectoryName(home), Path.Combine(home, "Downloads"), downloads, Known(Environment.SpecialFolder.DesktopDirectory), Known(Environment.SpecialFolder.MyDocuments), Environment.GetEnvironmentVariable("OneDrive"),
            windows, Path.GetPathRoot(windows), Known(Environment.SpecialFolder.ProgramFiles), Known(Environment.SpecialFolder.ProgramFilesX86)];
        return places.Any(p => !string.IsNullOrEmpty(p) && Clean(p).Equals(Clean(folder), StringComparison.OrdinalIgnoreCase));
    }

    static readonly string[] Own = ["Samples", "Blanks", "Absorbance", "Raman", "Library", "Results"];
    /// <summary>True when demo data can go into the folder: it holds nothing but what the app itself puts into a new project, and hidden files.</summary>
    public static bool IsEmpty(string folder) => !Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any(f => !Unused(Path.GetRelativePath(folder, f), f));
    static bool Unused(string rel, string file) => rel.Equals("project.json", StringComparison.OrdinalIgnoreCase) || Own.Any(o => rel.Equals(Path.Combine(o, "README.txt"), StringComparison.OrdinalIgnoreCase)) || (File.GetAttributes(file) & FileAttributes.Hidden) != 0;

    /// <summary>The folder for projects that the app makes by itself.</summary>
    public static string Home = Path.Combine(Known(Environment.SpecialFolder.MyDocuments), "PARAFAC Studio");

    /// <summary>Where the settings and results go when the app cannot save next to the data. A project that already uses the data is used again.</summary>
    public static (string Folder, bool Made) ProjectFor(string data)
    {
        string inside = Path.EndsInDirectorySeparator(Clean(data)) ? Clean(data) : Clean(data) + Path.DirectorySeparatorChar;
        for (int n = 1; ; n++)
        {
            string folder = Path.Combine(Home, Name(data) + (n == 1 ? "" : " " + n)); if (!Directory.Exists(folder)) return (folder, false);
            try { if (Project.Open(folder).Files.Any(f => f.Path.StartsWith(inside, StringComparison.OrdinalIgnoreCase))) return (folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) { }
        }
    }

    /// <summary>Where the demo data go. Demo data that were made before are used again.</summary>
    public static (string Folder, bool Made) Practice()
    {
        for (int n = 1; ; n++)
        {
            string folder = Path.Combine(Home, "Practice project" + (n == 1 ? "" : " " + n)); if (!Directory.Exists(folder) || IsEmpty(folder)) return (folder, false);
            // The app's own demo project has these files. Anything else in the way belongs to the user.
            if (File.Exists(Path.Combine(folder, "project.json")) && File.Exists(Path.Combine(folder, "Samples", "Day1", "S01.csv")) && File.Exists(Path.Combine(folder, "Absorbance", "absorbance_all.csv"))) return (folder, true);
        }
    }
}

/// <summary>The projects that were opened last, newest first. The list belongs to the user and is kept next to the choice of the look.</summary>
public static class RecentProjects
{
    const int Most = 8;
    static string Store => Path.Combine(Path.GetDirectoryName(Theme.File)!, "recent.txt");
    /// <summary>Also those that cannot be reached now, for example on a drive that is not connected.</summary>
    static List<string> Stored() { try { return File.Exists(Store) ? [.. File.ReadAllLines(Store).Where(l => l != "")] : []; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; } }
    static void Save(IEnumerable<string> all) { try { Directory.CreateDirectory(Path.GetDirectoryName(Store)!); File.WriteAllLines(Store, all.Take(Most)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    public static List<string> Load() => [.. Stored().Where(f => File.Exists(Path.Combine(f, "project.json")))];
    public static void Add(string folder) { folder = Path.TrimEndingDirectorySeparator(folder); Save([folder, .. Stored().Where(f => !Same(f, folder))]); }
    public static void Remove(string folder) => Save(Stored().Where(f => !Same(f, folder)));
    public static void Clear() => Save([]);
}
