using ParafacStudio.Core;

namespace ParafacStudio.Bridge;

/// <summary>The help of the engine, with the lines changed that describe buttons of the Windows app. Keep the list short: when the two apps do the same, no line is needed.</summary>
public static class MacHelp
{
    /// <summary>Chapter, start of a line in Guide.cs, and what stands there instead. null leaves the line out.</summary>
    static readonly (string Key, string Old, string? New)[] Changes =
    [
        ("start", "1. Press Project on the left", "1. Press Try Demo Data on the start screen, or choose it in the File menu. The app makes simulated data with 4 known components, in the folder PARAFAC Studio in your Documents."),
        ("start", "3. The report opens", "3. The Report page opens. The app should suggest 4 components. Press Open Report to read the report in your browser."),
        ("start", "1. Press Choose data folder", "1. Press Choose Data Folder on the start screen, or choose it in the File menu, and pick the folder that holds your files. You can also drop the folder on the start screen. The app finds the files, also in sub-folders."),
        ("start", "2. No files there yet?", "2. No files there yet? Choose an empty folder, and press Add Files or paste your files into it in Finder. To go on with earlier work, click it under Recent projects."),
        ("start", "- Left: the steps.", "- Left: the steps. The mark behind the name shows the state. Green tick: fine. Amber triangle: it works, but read the advice. Red cross: solve this first. Grey circle: not run yet."),
        ("start", "- Help (the ? icon", "- Help on the left, or in the Help menu: opens this guide. Type a word in the search box to find it in every chapter."),
        ("start", "- Help for this step", "- The ? button on a page: opens the guide at the right chapter."),
        ("files", "1. Files that you paste", "1. Files that you paste into the folder appear when you come back to this page. If not, press Scan Folder. You can also press Add Files, or drop files or folders on this page."),
        ("files", "6. Press Apply", "6. Press Next: Check Data."),
        ("model", "6. Choose another number", "6. Press Use in another row if you have a reason to, and explain it in your paper."),
        ("figures", "- Use the same scale", "- An empty axis box shows the value that the app takes from the data, such as 250 (auto). Type a number to fix it.\n- Use the same scale for figures that readers will compare. Fix Intensity from and to, so that they do not follow each sample."),
        ("report", "3. Press Save as PDF", "3. Press Save as PDF to get report.pdf, for sharing and printing. It is made on your own computer."),
        ("trouble", "- The PDF cannot be made", "- The PDF cannot be made: open the report in your browser, press Command-P and choose Save as PDF."),
        ("trouble", "- The window is too bright", "- The window is too bright or too dark: choose Appearance in the View menu. Saved figures and reports always stay white."),
    ];

    /// <summary>Changes that no longer fit, because the text in Guide.cs is different now. The bridge test fails when there are any.</summary>
    public static readonly List<string> Stale = [];
    public static readonly HelpTopic[] Topics = [.. Guide.Topics.Select(Change)];

    static HelpTopic Change(HelpTopic t)
    {
        var lines = t.Text.Split('\n').Select(l => (string?)l.Trim()).ToList();
        foreach (var (_, old, now) in Changes.Where(c => c.Key == t.Key))
        {
            int at = lines.FindIndex(l => l != null && l.StartsWith(old, StringComparison.Ordinal));
            if (at < 0) Stale.Add($"{t.Key}: {old}"); else lines[at] = now;
        }
        return t with { Text = string.Join('\n', lines.Where(l => l != null)) };
    }

    /// <summary>All chapters, or the lines that answer a question.</summary>
    public static object Answer(string question)
    {
        var words = Guide.Words(question);
        var found = words.Length == 0 ? Topics.Select(t => (Topic: t, Lines: Guide.Lines(t))) : Guide.Search(question, Topics);
        return new { words, stale = Stale, topics = found.Select(h => new { key = h.Topic.Key, title = h.Topic.Title, lines = h.Lines.Select(l => new { kind = l.Kind switch { '#' => "heading", '-' => "point", '1' => "step", _ => "text" }, label = l.Label, text = l.Text, head = l.Head }) }) };
    }
}
