using System.Globalization;
using ParafacStudio.Core;

// The terminal version. It uses the same engine as the Windows app.
const string Help = """
    parafac - PARAFAC analysis of fluorescence EEMs

      parafac create <folder>      make a new project with all sub-folders
      parafac scan   <folder>      show what each file was recognised as
      parafac run    <folder>      run everything and write the report
      parafac demo   <folder>      make a practice project with simulated data
      parafac selftest             check that the program works on this computer

    Options for run:
      --components 5               use this number of components
      --range 2-7                  numbers of components to try (default 2-6)
      --set Name=Value             change a setting, for example --set ExMin=240 or --set Plot.Colors=Viridis
      --settings                   list all settings and their values
      --save                       keep the changed settings in the project

    run ends with code 0 if the report was written, 1 if something blocked it, 2 for a wrong command.
    """;

try
{
    if (args.Length == 0 || args[0] is "help" or "--help" or "-h") { Console.WriteLine(Help); return 0; }
    if (args[0] == "selftest")
    {
        string temp = Path.Combine(Path.GetTempPath(), "parafac_selftest_" + Guid.NewGuid().ToString("N")[..8]);
        try { return SelfTest.Run(temp, Console.WriteLine) ? 0 : 1; } finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }
    if (args.Length < 2) { Console.WriteLine(Help); return 2; }
    string folder = Path.GetFullPath(args[1]);
    switch (args[0])
    {
        case "create": Project.Create(folder); Console.WriteLine($"Project folders are ready in {folder}"); return 0;
        case "demo":
            if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) { Console.WriteLine("That folder is not empty. Choose a new one."); return 2; }
            DemoData.Create(folder); Console.WriteLine($"Practice project is ready. Next: parafac run \"{folder}\""); return 0;
        case "scan": case "run":
            if (!Directory.Exists(folder)) { Console.WriteLine($"Folder not found: {folder}"); return 2; }
            var p = Project.Open(folder); foreach (var n in p.Rescan()) Console.WriteLine("Note: " + n);
            if (args[0] == "scan")
            {
                foreach (var f in p.Files) Console.WriteLine($"{f.Kind,-11} {f.Confidence,-7} {Path.GetRelativePath(folder, f.Path)}{(f.Sheet == "" ? "" : " [" + f.Sheet + "]")}  ({f.Reason})");
                p.Save(); return 0;
            }
            int? wanted = null; bool save = false;
            for (int i = 2; i < args.Length; i++)
            {
                string Next() => ++i < args.Length ? args[i] : throw new ArgumentException($"{args[i - 1]} needs a value.");
                switch (args[i])
                {
                    case "--components": wanted = int.Parse(Next()); p.Settings.MaxComponents = Math.Max(p.Settings.MaxComponents, wanted.Value); p.Settings.MinComponents = Math.Min(p.Settings.MinComponents, wanted.Value); break;
                    case "--range": var q = Next().Split('-'); p.Settings.MinComponents = int.Parse(q[0]); p.Settings.MaxComponents = int.Parse(q[^1]); break;
                    case "--set": var kv = Next().Split('=', 2); if (kv.Length < 2) throw new ArgumentException("Write --set Name=Value."); if (kv[0].StartsWith("Plot.", StringComparison.OrdinalIgnoreCase)) Set(p.Plot, kv[0][5..], kv[1]); else { Set(p.Settings, kv[0], kv[1]); if (kv[0].Equals("EmStep", StringComparison.OrdinalIgnoreCase)) p.AutoStep = null; } break;
                    case "--settings": foreach (var s in typeof(Settings).GetProperties()) Console.WriteLine($"{s.Name} = {Convert.ToString(s.GetValue(p.Settings), CultureInfo.InvariantCulture)}"); foreach (var s in typeof(PlotStyle).GetProperties()) Console.WriteLine($"Plot.{s.Name} = {Convert.ToString(s.GetValue(p.Plot), CultureInfo.InvariantCulture)}"); return 0;
                    case "--save": save = true; break;
                    default: throw new ArgumentException($"Unknown option {args[i]}.");
                }
            }
            if (wanted is < 1 or > 8) throw new ArgumentException("The number of components must be from 1 to 8.");
            var before = Project.Open(folder); var (saved, savedPlot) = (before.Settings, before.Plot);
            using (var cancel = new CancellationTokenSource())
            {
                Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
                var w = new Workflow(p); void Log(string s) => Console.WriteLine("  " + s);
                bool ok = Do(w.Files, w.CheckFiles) && Do(w.Check, w.CheckData) && Do(w.Correct, w.RunCorrections) && Do(w.Model, () => w.FitModels(Log, cancel.Token));
                if (ok && wanted is { } r) w.Selected = w.Models.FirstOrDefault(m => m.R == r) ?? throw new ArgumentException($"{r} components cannot be fitted with this many samples.");
                if (ok) { Do(w.Validate, () => w.ValidateSelected(Log, cancel.Token)); ok = Do(w.Report, w.WriteReport); }
                if (!save) (p.Settings, p.Plot, p.AutoStep) = (saved, savedPlot, before.AutoStep);
                p.Save(); Console.WriteLine(ok ? "\nFinished. Open report.html in a browser." : "\nStopped. Solve the point marked BLOCKED and run again."); return ok ? 0 : 1;
            }
    }
    Console.WriteLine(Help); return 2;
}
catch (OperationCanceledException) { Console.WriteLine("Stopped by you."); return 1; }
catch (Exception e) { Console.WriteLine("Error: " + e.Message); return 2; }

static bool Do(Step s, Action run)
{
    Console.WriteLine($"\n{s.Name}"); run();
    foreach (var f in s.Findings) { Console.WriteLine($"  {(f.Level == Status.Good ? "ok     " : f.Level == Status.Warning ? "WARNING" : "BLOCKED")} {f.What}"); if (f.Next != "") Console.WriteLine($"          -> {f.Next}"); }
    return s.Status != Status.Blocked;
}

static void Set(object s, string name, string value)
{
    var p = s.GetType().GetProperties().FirstOrDefault(q => q.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"There is no setting called {name}. See --settings.");
    if (p.PropertyType.IsEnum && !Enum.GetNames(p.PropertyType).Contains(value, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException($"{p.Name} can be {string.Join(", ", Enum.GetNames(p.PropertyType))}.");
    p.SetValue(s, p.PropertyType.IsEnum ? Enum.Parse(p.PropertyType, value, true) : Convert.ChangeType(value, p.PropertyType, CultureInfo.InvariantCulture));
}
