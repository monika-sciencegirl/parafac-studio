using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ParafacStudio.Core;
using Path = System.IO.Path;

namespace ParafacStudio.App;

/// <summary>The start page, and everything that opens a data folder.</summary>
public sealed partial class MainWindow
{
    List<string> recent = [];
    /// <summary>The data files that were in the folder when it was last read.</summary>
    FolderLook? seen;

    void ShowStart()
    {
        if (project == null) { var logo = Picture(112); logo.HorizontalAlignment = HorizontalAlignment.Left; logo.Margin = new Thickness(0, 4, 0, 14); body.Children.Add(logo); }
        body.Children.Add(Say(project == null ? "Start here" : DataFolder.Name(project.Root), 24, Ink, true));
        body.Children.Add(Say(project == null ? "Your raw files are never changed. The app saves its settings and results in the same folder." : project.Root, 14, Soft));
        if (project != null)
        {
            body.Children.Add(Say("Run all steps at once, or go through them one by one on the left.", 14, Ink, false, 14));
            Row(MakeButton("Run everything", RunAll, true), MakeButton("Open folder", () => Open(project.Root)));
            foreach (var n in notes) body.Children.Add(Say(n, 13, Soft));
            body.Children.Add(Say("Work on other data", 16, Ink, true, 18));
        }
        var cards = new WrapPanel { Margin = new Thickness(0, 10, 0, 6) };
        cards.Children.Add(Card("\uE8B7", "Choose data folder", "Pick the folder that holds your files" + (project == null ? ", or drop it here" : "") + ". The app finds the samples, blanks and absorbance for you.", PickData, true));
        cards.Children.Add(Card("\uE7BE", "Try demo data", "New here? Try every step with 32 simulated samples. There is nothing to prepare.", TryDemo));
        body.Children.Add(cards);
        ShowRecent();
        if (project == null) Row(MakeButton("How does it work? Read the guide", () => Help(-1)));
    }

    static Button Card(string sign, string title, string text, Action click, bool main = false)
    {
        var inside = new StackPanel();
        inside.Children.Add(new TextBlock { Text = sign, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 24, Foreground = Theme.Link, Margin = new Thickness(0, 0, 0, 8) });
        inside.Children.Add(Say(title, 16, Ink, true)); inside.Children.Add(Say(text, 13, Soft));
        var b = new Button { Content = inside, Width = 300, MinHeight = 150, Padding = new Thickness(18, 16, 18, 8), Margin = new Thickness(0, 0, 14, 14), Background = Back, BorderBrush = main ? Accent : Theme.Divider, BorderThickness = new Thickness(main ? 2 : 1), HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top };
        System.Windows.Automation.AutomationProperties.SetName(b, title); System.Windows.Automation.AutomationProperties.SetHelpText(b, text); b.Click += (_, _) => click(); return b;
    }

    void ShowRecent()
    {
        var others = recent.Where(f => project == null || !f.Equals(Path.TrimEndingDirectorySeparator(project.Root), StringComparison.OrdinalIgnoreCase)).ToList(); if (others.Count == 0) return;
        body.Children.Add(Say("Recent projects", 16, Ink, true, 8));
        var list = new StackPanel { MaxWidth = 614, HorizontalAlignment = HorizontalAlignment.Left, Width = 614 };
        foreach (string folder in others)
        {
            var text = new StackPanel(); text.Children.Add(new TextBlock { Text = DataFolder.Name(folder), TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock { Text = Path.GetDirectoryName(folder) ?? folder, FontSize = 12.5, Foreground = Soft, TextTrimming = TextTrimming.CharacterEllipsis });
            var b = new Button { Content = text, ToolTip = folder, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 0, 2), Background = Back, BorderThickness = new Thickness(0) };
            System.Windows.Automation.AutomationProperties.SetName(b, "Open " + DataFolder.Name(folder)); b.Click += (_, _) => OpenData(folder);
            MenuItem Item(string name, Action act) { var i = new MenuItem { Header = name }; i.Click += (_, _) => act(); return i; }
            b.ContextMenu = new ContextMenu { Items = { Item("Show in File Explorer", () => Open(folder)), Item("Remove from this list", () => { RecentProjects.Remove(folder); RefreshRecent(); }) } };
            list.Children.Add(b);
        }
        body.Children.Add(list); Row(MakeButton("Clear list", () => { RecentProjects.Clear(); RefreshRecent(); }));
    }

    /// <summary>In the background, because a network drive that is not there can take seconds to answer.</summary>
    async void RefreshRecent()
    {
        var now = await Task.Run(RecentProjects.Load); if (now.SequenceEqual(recent)) return;
        recent = now; if (page == -1 || page < 6 && project == null) { double at = scroll.VerticalOffset; Show(page); UpdateLayout(); scroll.ScrollToVerticalOffset(at); }
    }

    // ------------------------------------------------------------ opening a folder
    void PickData() { if (running == null && PickFolder("Choose the folder that holds your data, or a project you made before") is { } f) OpenData(f); }

    /// <summary>Short work that cannot be stopped, such as reading a folder. Nothing else can start meanwhile.</summary>
    async Task Busy(string what, Func<Task> job)
    {
        if (running != null) { status.Text = "Please wait, or stop the running calculation first."; return; }
        running = new CancellationTokenSource(); body.IsEnabled = false; bar.Visibility = Visibility.Visible; bar.IsIndeterminate = true; status.Text = what; string end = "Ready";
        try { await job(); }
        catch (Exception e) { end = "Stopped by a problem: " + e.Message; MessageBox.Show(this, e.Message, Title); }
        running = null; bar.Visibility = Visibility.Collapsed; bar.IsIndeterminate = false; status.Text = end; body.IsEnabled = true;
    }

    /// <summary>Uses a folder with data, or an empty one, or a project that was made before.</summary>
    async void OpenData(string folder, bool sure = false)
    {
        bool another = false;
        await Busy("Opening the folder", async () =>
        {
            var look = await Task.Run(() => FolderLook.At(folder));
            if (!sure && !look.IsProject && (look.Huge || DataFolder.IsGeneral(folder)))
            {
                var answer = AskFolder(folder); another = answer == null; if (answer != true) return;
            }
            if (look.CanWrite) { await Use(folder, look); return; }
            // Data that the app may read but not change: the project goes into Documents, and the files stay where they are.
            string name = DataFolder.Name(folder);
            if (look.Files.Count == 0) throw new IOException($"\"{name}\" holds no data files, and the app cannot save anything in it. Please choose another folder.");
            var place = await Task.Run(() => { var p = DataFolder.ProjectFor(folder); Directory.CreateDirectory(p.Folder); return p; });
            await Use(place.Folder, null, place.Made ? null : folder);
            if (!place.Made) MessageBox.Show(this, $"The app cannot save in \"{name}\", because that folder is read-only. Your files are fine.\n\nSettings and results are saved in {place.Folder}", Title);
        });
        if (another) PickData();
    }

    /// <summary>Reads the folder and makes it the open project. If that fails, the project that was open stays.</summary>
    async Task Use(string folder, FolderLook? look, string? data = null)
    {
        Save();
        var (p, n, w, l) = await Task.Run(() =>
        {
            var p = Project.Open(folder); var n = p.Rescan(); if (data != null) p.Add(DataFiles([data]), null, n);
            var w = new Workflow(p); w.CheckFiles(); p.Save(); return (p, n, w, look ?? FolderLook.At(folder));
        });
        (project, notes, flow, seen) = (p, n, w, l); Show(0);
        await Task.Run(() => RecentProjects.Add(p.Root)); recent = await Task.Run(RecentProjects.Load);
    }

    /// <summary>The folder is probably not meant, such as the whole desktop. True = use it, null = choose another one, false = do nothing.</summary>
    bool? AskFolder(string folder)
    {
        bool? answer = false; var box = new Window { Title = Title, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, SizeToContent = SizeToContent.Height, Width = 540, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = Theme.Page, Foreground = Ink, FontFamily = FontFamily, FontSize = FontSize };
        box.SourceInitialized += (_, _) => Theme.TitleBar(box);
        var inside = new StackPanel { Margin = new Thickness(24, 20, 24, 14) }; inside.Children.Add(Say($"Use \"{DataFolder.Name(folder)}\" as the data folder?", 18, Ink, true));
        inside.Children.Add(Say("It seems to hold much more than one set of measurements. The app reads every data file in the folder and its sub-folders, and saves its results there. It is better to choose a folder with only your EEM data."));
        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; Button Choice(string text, bool? value, bool main = false) => MakeButton(text, () => { answer = value; box.Close(); }, main);
        var first = Choice("Choose another folder", null, true); first.IsDefault = true; var cancel = Choice("Cancel", false); cancel.IsCancel = true;
        row.Children.Add(first); row.Children.Add(Choice("Use this folder", true)); row.Children.Add(cancel); inside.Children.Add(row); box.Content = inside; box.ShowDialog(); return answer;
    }

    // ------------------------------------------------------------ demo data
    /// <summary>The app chooses the folder. Demo data that were made before are opened again.</summary>
    async void TryDemo()
    {
        await Busy("Making the demo data", async () =>
        {
            var place = await Task.Run(DataFolder.Practice); if (!place.Made) await Task.Run(() => DemoData.Create(place.Folder)); await Use(place.Folder, null);
        });
    }
    /// <summary>Puts the demo data into the open project when its folder is empty, and into a folder of their own otherwise.</summary>
    async void FillWithDemo()
    {
        string root = project!.Root; bool empty = false;
        await Busy("Making the demo data", async () => { empty = await Task.Run(() => DataFolder.IsEmpty(root)); if (empty) { Save(); await Task.Run(() => DemoData.Create(root)); await Use(root, null); } });
        if (!empty && running == null) TryDemo();
    }

    /// <summary>What the Files page shows while the folder holds no data.</summary>
    void ShowEmpty(Action addFiles)
    {
        body.Children.Add(Say("This folder has no data yet", 18, Ink, true, 10));
        body.Children.Add(Say("Add your own files, or drop them here. To try the app first, use the demo data: 32 simulated samples with blanks, absorbance and Raman scans."));
        Row(MakeButton("Add files", addFiles, true), MakeButton("Use demo data", FillWithDemo), MakeButton("Open folder", () => Open(project!.Root)), MakeButton("Scan project folder", Rescan));
        body.Children.Add(Say("You can also paste files into the folder in File Explorer. They appear here when you come back to the app.", 13, Soft));
    }

    // ------------------------------------------------------------ new files in the folder
    static List<string> DataFiles(IEnumerable<string> paths) => [.. paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 }).Where(f => TableReader.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())) : [p])];

    async void Rescan()
    {
        filesTable?.CommitEdit(DataGridEditingUnit.Row, true);
        await Busy("Scanning the folder", async () =>
        {
            var p = project!; var w = flow!; (seen, notes) = await Task.Run(() => { var look = FolderLook.At(p.Root); var n = p.Rescan(); w.CheckFiles(); p.Save(); return (look, n); });
            if (page == 0) Show(0); else DrawSide();
        });
    }

    /// <summary>Reads the folder again when files were put into it or taken out. Otherwise nothing happens, so that finished results stay.</summary>
    async void NoticeNewFiles()
    {
        if (page != 0 || running != null || project is not { } p || seen is not { Huge: false } before) return;
        FolderLook now; try { now = await Task.Run(() => FolderLook.At(p.Root)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        if (page != 0 || running != null || project != p || seen != before || now.Huge || now.Files.SetEquals(before.Files)) return;
        Rescan();
    }
}
