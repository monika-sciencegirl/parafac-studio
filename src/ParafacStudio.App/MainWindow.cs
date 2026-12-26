using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using ParafacStudio.Core;
using Path = System.IO.Path;
using Grid = System.Windows.Controls.Grid;

namespace ParafacStudio.App;

/// <summary>The window: steps on the left, the chosen step on the right, progress at the bottom.</summary>
public sealed class MainWindow : Window
{
    Project? project;
    Workflow? flow;
    int page = -1;                                   // -1 = start page, 6 = help, 7 = figures, 8 = about, 9 = indices
    CancellationTokenSource? running;
    List<string> notes = [];

    readonly StackPanel side = new() { Margin = new Thickness(12) }, body = new() { Margin = new Thickness(28, 20, 28, 28) };
    readonly ScrollViewer scroll;
    readonly TextBlock status = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly ProgressBar bar = new() { Width = 140, Height = 8, Margin = new Thickness(0, 0, 12, 0), Visibility = Visibility.Collapsed };
    readonly Button stop;

    static Brush Ink => Theme.Ink; static Brush Soft => Theme.Soft; static Brush Back => Theme.Back; static Brush Accent => Theme.Accent;
    readonly Border left, bottom; readonly ToggleButton night;

    public MainWindow(string? folder)
    {
        // Never open larger than the screen, or the progress bar and Stop button would be out of sight.
        var area = SystemParameters.WorkArea; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Title = "PARAFAC Studio"; Width = Math.Min(1280, area.Width); Height = Math.Min(840, area.Height); MinWidth = Math.Min(900, area.Width); MinHeight = Math.Min(600, area.Height); FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
        scroll = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        stop = MakeButton("Stop", () => running?.Cancel()); stop.Visibility = Visibility.Collapsed; stop.Margin = new Thickness(8, 0, 0, 0);
        var foot = new DockPanel { Margin = new Thickness(16, 8, 16, 8), Height = 32 };
        DockPanel.SetDock(bar, Dock.Left); DockPanel.SetDock(stop, Dock.Right); 
        night = new ToggleButton { Content = "Dark mode", Style = (Style?)Application.Current?.TryFindResource("Switch"), IsChecked = Theme.Dark, ToolTip = "Switch between the light and the dark look (F9)", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(night, "Dark mode"); night.Click += (_, _) => Dress(night.IsChecked == true ? Look.Dark : Look.Light); DockPanel.SetDock(night, Dock.Right); foot.Children.Add(night);
        foot.Children.Add(bar); foot.Children.Add(stop); foot.Children.Add(status);
        left = new Border { Width = 230, Child = side }; bottom = new Border { Child = foot }; Paint();
        var root = new DockPanel(); DockPanel.SetDock(bottom, Dock.Bottom); DockPanel.SetDock(left, Dock.Left);
        root.Children.Add(bottom); root.Children.Add(left); root.Children.Add(scroll); Content = root;
        AllowDrop = true; Drop += (_, e) => { if (running == null && e.Data.GetData(DataFormats.FileDrop) is string[] f) AddPaths(f, null); };
        Closing += (_, _) => { running?.Cancel(); Save(); };
        // A click that nothing else has used, such as one on an empty part, takes the cursor out of a box. The box then keeps its value.
        MouseLeftButtonDown += (_, _) => { if (System.Windows.Input.Keyboard.FocusedElement is TextBox) scroll.Focus(); };
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.F1) { e.Handled = true; Help(page); } if (e.Key == System.Windows.Input.Key.F9) { e.Handled = true; Dress(Theme.Dark ? Look.Light : Look.Dark); } };
        // Follow Windows when it changes between day and night, as long as the user has not chosen a look.
        UserPreferenceChangedEventHandler follow = (_, _) => Dispatcher.BeginInvoke(() => { if (Theme.Refresh()) Dress(null); }); SystemEvents.UserPreferenceChanged += follow; Closed += (_, _) => SystemEvents.UserPreferenceChanged -= follow;
        SourceInitialized += (_, _) => Theme.TitleBar(this);
        if (folder != null && Directory.Exists(folder)) OpenProject(folder); else Show(-1);
    }

    void Paint() { Background = Theme.Page; Foreground = Ink; left.Background = bottom.Background = Back; night.IsChecked = Theme.Dark; Theme.TitleBar(this); }
    /// <summary>Change the look and draw the page again, at the place where the reader was.</summary>
    void Dress(Look? look)
    {
        double at = scroll.VerticalOffset; (System.Windows.Input.Keyboard.FocusedElement as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (look is { } l) Theme.Set(l); Paint(); Show(page); UpdateLayout(); scroll.ScrollToVerticalOffset(at);
    }

    // ------------------------------------------------------------ small building blocks
    static Button MakeButton(string text, Action click, bool main = false)
    {
        var b = new Button { Content = text, Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 8), MinHeight = 30 };
        if (main) { b.Background = Accent; b.Foreground = Brushes.White; b.BorderBrush = Accent; b.FontWeight = FontWeights.SemiBold; b.IsEnabledChanged += (_, _) => b.Foreground = b.IsEnabled ? Brushes.White : Soft; }
        b.Click += (_, _) => click(); return b;
    }
    static TextBlock Say(string text, double size = 14, Brush? color = null, bool bold = false, double top = 0) => new() { Text = text, FontSize = size, Foreground = color ?? Ink, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, top, 0, 8) };
    void Row(params Button[] buttons) { var p = new WrapPanel { MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 6) }; foreach (var b in buttons) p.Children.Add(b); body.Children.Add(p); }
    static (string Mark, Brush Color, string Word) Sign(Status s) => s switch { Status.Good => ("✓", Theme.Good, "Good"), Status.Warning => ("!", Theme.Warning, "Warning"), Status.Blocked => ("✕", Theme.Blocked, "Blocked"), _ => ("○", Soft, "Not run yet") };
    static readonly ImageSource Logo = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/ParafacStudio;component/logo.png"));
    static Image Picture(double size) { var i = new Image { Source = Logo, Width = size, Height = size }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); System.Windows.Automation.AutomationProperties.SetName(i, "PARAFAC Studio logo"); return i; }
    static string? PickFolder(string title) { var d = new OpenFolderDialog { Title = title }; return d.ShowDialog() == true ? d.FolderName : null; }
    void Save() { try { project?.Save(); } catch (Exception e) { status.Text = "The project could not be saved: " + e.Message; } }

    static Border Round(string sign, Brush color) => new() { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = color, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = sign, Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -1, 0, 0) } };
    static Border HelpIcon() => Round("?", Accent);

    /// <summary>Title of a page, with the button that opens the help at the right chapter.</summary>
    void Head(string title)
    {
        var line = new WrapPanel(); var t = Say(title, 24, Ink, true); t.Margin = new Thickness(0, 0, 20, 8); line.Children.Add(t);
        var b = MakeButton("", () => Help(page)); var inside = new StackPanel { Orientation = Orientation.Horizontal }; inside.Children.Add(HelpIcon()); inside.Children.Add(new TextBlock { Text = "Help for this step", VerticalAlignment = VerticalAlignment.Center });
        b.Content = inside; b.ToolTip = "Opens the help at this step (F1)"; b.VerticalAlignment = VerticalAlignment.Center; System.Windows.Automation.AutomationProperties.SetName(b, "Help for this step"); line.Children.Add(b); body.Children.Add(line);
        // Results that belong to older settings must never look current.
        if (page is >= 1 and not 6 and not 8 && flow != null && flow.Steps.Skip(1).Take(page is 5 or 7 ? 5 : page == 9 ? 2 : page).Any(flow.Outdated)) body.Children.Add(new Border { Background = Theme.NoteBack, BorderBrush = Theme.NoteLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(12, 8, 12, 2), Margin = new Thickness(0, 0, 0, 10), MaxWidth = 960, HorizontalAlignment = HorizontalAlignment.Left, Child = Say("The files or settings were changed after the last run. What you see here belongs to the old ones. Run this step again, or press Run everything on the Project page.") });
    }

    /// <summary>The title of a column with a fixed width. It takes a second line where it needs one.</summary>
    static readonly DataTemplate LongHead = MakeLongHead();
    static DataTemplate MakeLongHead() { var t = new FrameworkElementFactory(typeof(TextBlock)); t.SetBinding(TextBlock.TextProperty, new Binding()); t.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap); return new DataTemplate { VisualTree = t }; }

    /// <summary>A table that can be scrolled and copied.</summary>
    void Table(string[] head, IEnumerable<string[]> rows, double high = 360, params double[] widths)
    {
        var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserSortColumns = false, SelectionUnit = DataGridSelectionUnit.CellOrRowHeader, ClipboardCopyMode = DataGridClipboardCopyMode.IncludeHeader, ItemsSource = rows.ToList(), MaxHeight = high, MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 12), HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, HorizontalGridLinesBrush = Theme.Hair, FontSize = 13 };
        var wrap = new Style(typeof(TextBlock)); wrap.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap)); wrap.Setters.Add(new Setter(MarginProperty, new Thickness(4, 3, 8, 3)));
        for (int i = 0; i < head.Length; i++) { var c = new DataGridTextColumn { Header = head[i], Binding = new Binding($"[{i}]") { Mode = BindingMode.OneWay }, ElementStyle = wrap }; if (i < widths.Length) { c.Width = widths[i]; c.HeaderTemplate = LongHead; } grid.Columns.Add(c); }
        if (head.Length > 6) grid.FrozenColumnCount = 1; PassWheel(grid); body.Children.Add(grid);
    }

    /// <summary>A table keeps the mouse wheel only while it can scroll. Then the page goes on, so that nobody gets stuck.</summary>
    void PassWheel(DataGrid grid) => grid.PreviewMouseWheel += (_, e) =>
    {
        static ScrollViewer? Inner(DependencyObject d) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var c = VisualTreeHelper.GetChild(d, i); if ((c as ScrollViewer ?? Inner(c)) is { } s) return s; } return null; }
        var s = Inner(grid); if (s != null && (e.Delta < 0 ? s.VerticalOffset < s.ScrollableHeight : s.VerticalOffset > 0)) return;
        e.Handled = true; scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta);
    };

    // ------------------------------------------------------------ navigation
    void Show(int p)
    {
        page = p; body.Children.Clear(); scroll.ScrollToTop(); DrawSide();
        if (p == 6) { ShowGuide(); return; }
        if (p == 8) { ShowAbout(); return; }
        if (project == null || flow == null || p < 0) { ShowStart(); return; }
        new Action[] { ShowFiles, ShowCheck, ShowCorrect, ShowModel, ShowValidate, ShowReport, ShowGuide, ShowFigures, ShowAbout, ShowIndices }[p]();
        body.IsEnabled = running == null;
    }

    void DrawSide()
    {
        side.Children.Clear(); var brand = new DockPanel { Margin = new Thickness(0, 0, 0, 10) }; brand.Children.Add(Picture(40)); var word = Say("PARAFAC Studio", 18, Ink, true); word.Margin = new Thickness(10, 0, 0, 0); word.VerticalAlignment = VerticalAlignment.Center; brand.Children.Add(word); side.Children.Add(brand);
        Item("Project", -1, null); if (flow != null) { for (int i = 0; i < 6; i++) Item(flow.Steps[i].Name, i, flow.Outdated(flow.Steps[i]) ? Status.Warning : flow.Steps[i].Status); Item("Optical indices", 9, null); Item("3D and figures", 7, null); }
        side.Children.Add(new Border { Height = 1, Background = Theme.Divider, Margin = new Thickness(4, 6, 4, 6) });
        Item("Help", 6, null, HelpIcon()); Item("About", 8, null, Round("i", Theme.Round));
        void Item(string text, int target, Status? s, UIElement? icon = null)
        {
            var line = new DockPanel(); if (s is { } q) { var (mark, color, word) = Sign(q); var m = new TextBlock { Text = mark, Foreground = color, FontWeight = FontWeights.Bold, Width = 20, ToolTip = word }; line.Children.Add(m); } if (icon != null) line.Children.Add(icon);
            line.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontWeight = target == page ? FontWeights.SemiBold : FontWeights.Normal });
            var b = new Button { Content = line, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 2, 0, 2), BorderThickness = new Thickness(0), Background = target == page ? Theme.Page : Brushes.Transparent };
            System.Windows.Automation.AutomationProperties.SetName(b, text); b.Click += (_, _) => { if (target == 6) question = ""; Show(target); }; side.Children.Add(b);
        }
    }

    void Findings(Step s)
    {
        foreach (var f in s.Findings.OrderByDescending(f => f.Level))
        {
            var (mark, color, word) = Sign(f.Level); var text = new StackPanel(); text.Children.Add(Say(f.What)); if (f.Next != "") text.Children.Add(Say(f.Next, 13, Soft));
            var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) }; line.Children.Add(new TextBlock { Text = mark + "  " + word, Foreground = color, FontWeight = FontWeights.SemiBold, Width = 100 }); line.Children.Add(text); body.Children.Add(line);
        }
    }

    // ------------------------------------------------------------ project
    void ShowStart()
    {
        if (project == null) { var logo = Picture(112); logo.HorizontalAlignment = HorizontalAlignment.Left; logo.Margin = new Thickness(0, 4, 0, 14); body.Children.Add(logo); }
        body.Children.Add(Say(project == null ? "Start here" : Path.GetFileName(project.Root.TrimEnd('\\', '/')), 24, Ink, true));
        body.Children.Add(Say(project == null ? "A project is one folder that holds your data and the results. Your raw files are never changed." : project.Root, 14, Soft));
        Row(MakeButton("New project", () => { if (PickFolder("Choose or make an empty folder") is { } f) { Project.Create(f); OpenProject(f); } }, project == null),
            MakeButton("Open project", () => { if (PickFolder("Choose a project folder") is { } f) OpenProject(f); }),
            MakeButton("Practice project", () => { if (PickFolder("Choose an empty folder for the simulated data") is { } f) { if (Directory.EnumerateFileSystemEntries(f).Any()) { MessageBox.Show(this, "That folder is not empty. Please choose an empty one.", Title); return; } DemoData.Create(f); OpenProject(f); } }));
        if (project == null) return;
        body.Children.Add(Say("Run all steps at once, or go through them one by one on the left.", 14, Ink, false, 14));
        Row(MakeButton("Run everything", RunAll, true), MakeButton("Open folder", () => Open(project.Root)));
        foreach (var n in notes) body.Children.Add(Say(n, 13, Soft));
    }

    void OpenProject(string folder)
    {
        if (running != null) { status.Text = "Please stop the running calculation first."; return; }
        try { Save(); project = Project.Open(folder); notes = project.Rescan(); flow = new Workflow(project); flow.CheckFiles(); Save(); Show(project.Files.Count > 0 ? 0 : -1); }
        catch (Exception e) { MessageBox.Show(this, "The project could not be opened: " + e.Message, Title); }
    }

    static void Open(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception e) { MessageBox.Show(e.Message, "PARAFAC Studio"); } }

    /// <summary>Do work in the background, so the window stays alive.</summary>
    async void Work(string what, Action<Action<string>, CancellationToken> job, int then)
    {
        if (running != null) return;
        // Take over what stands in the boxes now, also when a box was never left, and stop at a value that cannot be used.
        foreach (var box in body.Children.OfType<UniformGrid>().SelectMany(g => g.Children.OfType<DockPanel>()).SelectMany(d => d.Children.OfType<TextBox>()))
        {
            if (box.GetBindingExpression(TextBox.TextProperty) is not { } link) continue; link.UpdateSource(); if (!link.HasError) continue;
            string label = ((DockPanel)box.Parent).Children.OfType<TextBlock>().First().Text; status.Text = "Check the values"; MessageBox.Show(this, $"{label}: \"{box.Text}\" is not a number that can be used here.", Title); box.Focus(); box.SelectAll(); return;
        }
        if (project!.Settings.Problem() is { } wrong) { status.Text = "Check the values"; MessageBox.Show(this, wrong, Title); return; }
        running = new CancellationTokenSource(); body.IsEnabled = false; bar.Visibility = stop.Visibility = Visibility.Visible; bar.IsIndeterminate = true; status.Text = what;
        var report = new Progress<string>(s => { if (running != null) status.Text = s; }); string end = "Ready";
        try { var token = running.Token; await Task.Run(() => job(((IProgress<string>)report).Report, token)); }
        catch (OperationCanceledException) { end = "Stopped"; }
        catch (Exception e) { end = "Stopped by a problem: " + e.Message; MessageBox.Show(this, e.Message, Title); }
        if (end != "Ready") flow!.DropUnfinished();
        running = null; bar.Visibility = stop.Visibility = Visibility.Collapsed; bar.IsIndeterminate = false; status.Text = end; body.IsEnabled = true; Save();
        Show(then >= 0 ? then : Math.Max(0, Array.FindLastIndex(flow!.Steps, s => s.Status != Status.Waiting)));
        if (page == 5 && flow!.Report.Done) Open(Path.Combine(flow.ReportFolder, "report.html"));
    }

    void RunAll() => Work("Working", (log, token) => flow!.RunAll(log, token), -1);

    // ------------------------------------------------------------ 1 files
    void ShowFiles()
    {
        Head("Files");
        body.Children.Add(Say("The type of each file was detected. Change it in the Type column if it is wrong. You can also drop files or folders on this window.", 14, Soft));
        Row(MakeButton("Scan project folder", () => { notes = project!.Rescan(); Refresh(); }), MakeButton("Add files (detect type)", () => Pick(null)), MakeButton("Add samples", () => Pick(FileKind.Sample)), MakeButton("Add blanks", () => Pick(FileKind.Blank)),
            MakeButton("Add absorbance", () => Pick(FileKind.Absorbance)), MakeButton("Add Raman", () => Pick(FileKind.Raman)), MakeButton("Add folder", () => { if (PickFolder("Choose a folder with data") is { } f) AddPaths([f], null); }));
        SettingsPanel(["Study"], "", 2);
        body.Children.Add(Say("Dilution factor = final volume / volume of sample (1 = undiluted). You can leave it at 1 when you only compare the shapes of spectra (qualitative). For amounts, and for quenching with a metal, enter it for every sample. In a titration, include the added metal solution: (start volume + added volume) / start volume.", 13, Soft));
        var grid = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, ItemsSource = project!.Files, MaxHeight = 360, MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 10), HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, HorizontalGridLinesBrush = Theme.Hair };
        Binding Two(string p) => new(p) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged };
        grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Use", Binding = Two("Include") });
        grid.Columns.Add(new DataGridTextColumn { Header = "File", Binding = new Binding("DisplayName") { Mode = BindingMode.OneWay }, IsReadOnly = true, Width = 215 });
        grid.Columns.Add(new DataGridComboBoxColumn { Header = "Type", ItemsSource = Enum.GetValues<FileKind>(), SelectedItemBinding = Two("Kind"), Width = 110 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Certainty", Binding = new Binding("Confidence"), IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = "Why", Binding = new Binding("Reason"), IsReadOnly = true, Width = 190 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Day / batch", Binding = new Binding("Batch") });
        grid.Columns.Add(new DataGridTextColumn { Header = "Group", Binding = new Binding("Group") });
        grid.Columns.Add(new DataGridTextColumn { Header = "Dilution", Binding = new Binding("Dilution") });
        grid.Columns.Add(new DataGridTextColumn { Header = "DOC (mg/L)", Binding = new Binding("Doc") });
        // Cells that are being edited do not take the dark styles by themselves.
        if (Theme.Dark) foreach (var c in grid.Columns)
        {
            Style S(object key) => (Style)FindResource(key);
            if (c is DataGridCheckBoxColumn k) (k.ElementStyle, k.EditingElementStyle) = (S("GridCheck"), S("GridCheckEdit")); else if (c is DataGridTextColumn t) t.EditingElementStyle = S("GridText"); else if (c is DataGridComboBoxColumn b) b.EditingElementStyle = S(typeof(ComboBox));
        }
        PassWheel(grid); body.Children.Add(grid);
        Row(MakeButton("Apply and check data", () => { grid.CommitEdit(DataGridEditingUnit.Row, true); Work("Reading files", (_, _) => { flow!.CheckFiles(); if (flow.Files.Status != Status.Blocked) flow.CheckData(); }, 1); }, true), MakeButton("Run everything", () => { grid.CommitEdit(DataGridEditingUnit.Row, true); RunAll(); }));
        Findings(flow!.Files); foreach (var n in notes) body.Children.Add(Say(n, 13, Soft));

        void Pick(FileKind? k) { var d = new OpenFileDialog { Multiselect = true, Filter = "Data files|*.csv;*.txt;*.dat;*.tsv;*.xlsx|All files|*.*" }; if (d.ShowDialog(this) == true) AddPaths(d.FileNames, k); }
    }

    void AddPaths(string[] paths, FileKind? kind)
    {
        if (project == null) { status.Text = "Open or make a project first."; return; }
        notes = []; var files = paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p, "*.*", SearchOption.AllDirectories).Where(f => TableReader.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())) : [p]);
        project.Add(files, kind, notes); Refresh();
    }
    void Refresh() { flow!.CheckFiles(); Save(); Show(0); }

    // ------------------------------------------------------------ 2 check
    void ShowCheck()
    {
        Head("Check data"); Row(MakeButton("Check again", () => Work("Reading files", (_, _) => { flow!.CheckFiles(); flow.CheckData(); }, 1)), MakeButton("Next: correct", () => Work("Correcting", (_, _) => flow!.RunCorrections(), 2), true));
        Findings(flow!.Check); if (flow.Samples.Count > 0) SampleViewer(i => _ => Charts.Maps([("Raw data", flow.Samples[i].Raw)]));
    }

    void SampleViewer(Func<int, Func<double, Figure>> figure, int first = 0)
    {
        var line = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) }; var pick = new ComboBox { ItemsSource = flow!.Samples.Select(s => s.Raw.Name).ToList(), SelectedIndex = Math.Clamp(first, 0, flow.Samples.Count - 1), MinWidth = 180 }; var place = new ContentControl { Focusable = false };
        line.Children.Add(new TextBlock { Text = "Sample  ", VerticalAlignment = VerticalAlignment.Center }); line.Children.Add(pick); body.Children.Add(line); body.Children.Add(place);
        void Draw() { if (pick.SelectedIndex >= 0) place.Content = new FigureView(figure(pick.SelectedIndex)); }
        pick.SelectionChanged += (_, _) => Draw(); Draw();
    }

    // ------------------------------------------------------------ settings
    /// <summary>Settings side by side. Where three columns are too narrow for the labels, there are two.</summary>
    sealed class Fields(int most) : UniformGrid
    {
        protected override Size MeasureOverride(Size room) { int n = room.Width < 720 ? Math.Min(most, 2) : most; if (Columns != n) Columns = n; return base.MeasureOverride(room); }
    }
    void SettingsPanel(string[] names, string title = "", int columns = 3) { if (title != "") body.Children.Add(Say(title, 16, Ink, true, 10)); SettingsPanel([.. names.Select(n => (n, Guide.Settings[n].Label))], null, null, columns); }
    void SettingsPanel((string Property, string Label)[] items, object? of = null, Panel? into = null, int columns = 3)
    {
        of ??= project!.Settings;
        var grid = new Fields(columns) { MaxWidth = 960, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 6) };
        foreach (var (name, label) in items)
        {
            var type = of.GetType().GetProperty(name)!.PropertyType; bool yes = type == typeof(bool); var bind = new Binding(name) { Source = of, Mode = BindingMode.TwoWay, UpdateSourceTrigger = yes || type.IsEnum ? UpdateSourceTrigger.PropertyChanged : UpdateSourceTrigger.LostFocus, NotifyOnSourceUpdated = true };
            object? tip = of is Settings && Guide.Settings.TryGetValue(name, out var help) ? new ToolTip { Content = new TextBlock { Text = help.Tip, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 } } : null;
            if (yes) { var c = new CheckBox { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, ToolTip = tip, Margin = new Thickness(0, 8, 16, 4) }; System.Windows.Automation.AutomationProperties.SetName(c, label); c.SetBinding(ToggleButton.IsCheckedProperty, bind); grid.Children.Add(c); continue; }
            Control box;
            if (type.IsEnum) { var words = Enum.GetValues(type).Cast<object>().Select(v => new KeyValuePair<object, string>(v, Guide.Word(v))).ToList(); var c = new ComboBox { Width = words.Any(w => w.Value.Length > 14) ? 185 : 120, ItemsSource = words, DisplayMemberPath = "Value", SelectedValuePath = "Key" }; c.SetBinding(Selector.SelectedValueProperty, bind); box = c; }
            else if (name == "Font") { var c = new ComboBox { Width = 120, IsEditable = true, ItemsSource = new[] { "Arial", "Times New Roman", "Calibri", "Cambria", "Segoe UI", "Verdana", "Georgia" } }; c.SetBinding(ComboBox.TextProperty, bind); box = c; }
            else { var c = new TextBox { Width = type != typeof(string) ? 70 : OnAxis(name) ? 104 : 120, Padding = new Thickness(4, 3, 4, 3) }; c.SetBinding(TextBox.TextProperty, bind); c.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) c.GetBindingExpression(TextBox.TextProperty)?.UpdateSource(); }; box = c; }
            System.Windows.Automation.AutomationProperties.SetName(box, label); box.VerticalAlignment = VerticalAlignment.Center; var p = new DockPanel { Margin = new Thickness(0, 4, 24, 4), ToolTip = tip, Background = Brushes.Transparent }; DockPanel.SetDock(box, Dock.Right); p.Children.Add(box); p.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) }); grid.Children.Add(p);
        }
        (into ?? body).Children.Add(grid);
    }

    // ------------------------------------------------------------ 3 correct
    void ShowCorrect()
    {
        Head("Correct");
        body.Children.Add(Say("The corrections run in the order below. Rest the mouse on a setting to read what it does.", 14, Soft));
        SettingsPanel(["AbsBaseline", "AbsBaseFrom", "AbsBaseTo", "PathLengthCm"], "1  Absorbance");
        SettingsPanel(["SubtractBlank", "InnerFilter", "RamanNormalise", "BlankFirst", "RamanEx", "RamanFrom", "RamanTo"], "2  Blank, inner filter and Raman units");
        SettingsPanel(["Rayleigh1", "Rayleigh1Fix", "Raman1", "Raman1Fix", "Rayleigh2", "Rayleigh2Fix", "Raman2", "Raman2Fix"], "3  Scatter bands", 2); SettingsPanel(["RemoveScatter"]);
        SettingsPanel(["Impossible", "Negatives"], "4  Impossible region and negative values", 2);
        SettingsPanel(["ExMin", "ExMax", "EmStep", "EmMin", "EmMax", "EmAverage", "NormaliseSamples"], "5  Range and fitting");
        Row(MakeButton("Apply corrections", () => Work("Correcting", (_, _) => flow!.RunCorrections(), 2), !flow!.Correct.Done), MakeButton("Next: find components", () => Fit(), flow.Correct.Done));
        Findings(flow.Correct); if (!flow.Correct.Done) return;
        body.Children.Add(Say("What each correction did", 16, Ink, true, 16)); body.Children.Add(Say("Every picture shows the sample after one more correction. Grey cells hold no value. Scatter may run off the colour scale.", 13, Soft)); SampleViewer(i => { var stages = flow.Stages(flow.Samples[i]); return w => Charts.Stages(stages, project!.Settings, Charts.Across(w, 310)); });
        body.Children.Add(Say("Correction log", 16, Ink, true, 10)); Table(["Step", "Method", "Extent"], flow.Audit.Select(a => new[] { a.Step, a.Method, a.Extent }), 420, 190, 380, 390); Row(MakeButton("Optical indices", () => Show(9)));
    }
    void Fit() => Work("Fitting models", (log, token) => { flow!.RunCorrections(); flow.FitModels(log, token); }, 3);

    // ------------------------------------------------------------ optical indices
    void ShowIndices()
    {
        Head("Optical indices"); body.Children.Add(Say("Read from the corrected EEM and the corrected absorbance. They do not depend on the PARAFAC model. An empty cell was not measured, or was too close to zero.", 14, Soft));
        SettingsPanel(["IndexWindow", "MinSlopeR2"]); Row(MakeButton("Calculate", () => Work("Correcting", (_, _) => flow!.RunCorrections(), 9), !flow!.Correct.Done), MakeButton("Save as Excel", SaveIndices)); if (!flow.Correct.Done) { Findings(flow.Correct); return; }
        int n = Indices.Fluorescence.Length; string[] Cells(IEnumerable<double> v) => [.. v.Select(q => double.IsFinite(q) ? q.ToString(Math.Abs(q) is >= 100 and < 1e5 ? "0" : "G3") : "")];
        body.Children.Add(Say($"Fluorescence (peaks in {flow.Unit})", 16, Ink, true, 10)); Table(["Sample", .. Indices.Fluorescence.Select(q => q.Name)], flow.Samples.Select(s => (string[])[s.Raw.Name, .. Cells(s.Index.Take(n))]));
        body.Children.Add(Say("Absorption (UV-Vis)", 16, Ink, true, 10));
        if (flow.Samples.All(s => s.Abs == null)) body.Children.Add(Say("There is no absorbance data in this project.", 14, Soft)); else Table(["Sample", .. Indices.Absorption.Select(q => q.Name)], flow.Samples.Select(s => (string[])[s.Raw.Name, .. Cells(s.Index.Skip(n))]));
        var noted = flow.Samples.Where(s => s.IndexNote != "").ToList(); if (noted.Count > 0) { body.Children.Add(Say("Remarks. Read these before you use a value.", 16, Ink, true, 10)); Table(["Sample", "Remark"], noted.Select(s => new[] { s.Raw.Name, s.IndexNote }), 300, 160, 800); }
        body.Children.Add(Say("What they mean", 16, Ink, true, 10)); Table(["Index", "Calculation", "Usual reading", "Source"], Indices.All.Select(q => new[] { q.Name, q.Formula, q.Reading, q.Source }), 420, 150, 300, 340, 170);
    }
    void SaveIndices()
    {
        if (!flow!.Correct.Done) { status.Text = "Press Calculate first."; return; }
        var d = new SaveFileDialog { FileName = "optical_indices.xlsx", Filter = "Excel workbook|*.xlsx", AddExtension = true }; if (d.ShowDialog(this) != true) return;
        static string F(double v) => double.IsFinite(v) ? v.ToString("G6") : "";
        try { Xlsx.Write(d.FileName, [("Indices", [["Sample", "Group", .. Indices.Names, "Remark"], .. flow.Samples.Select(s => (string[])[s.Raw.Name, s.File.Group, .. s.Index.Select(F), s.IndexNote])]), ("Meaning", [["Index", "Calculation", "Usual reading", "Source"], .. Indices.All.Select(q => new[] { q.Name, q.Formula, q.Reading, q.Source })])]); status.Text = "Saved " + d.FileName; }
        catch (Exception e) { MessageBox.Show(this, e.Message, Title); }
    }

    // ------------------------------------------------------------ 4 model
    void ShowModel()
    {
        Head("Find components"); SettingsPanel(["MinComponents", "MaxComponents", "Starts", "MaxIterations", "Tolerance", "StabilityRuns"]);
        SettingsPanel(["RequireCore", "MinCoreConsistency", "MinSplitsPassed", "MatchThreshold", "SplitBy", "SplitStarts", "SplitSeed", "SplitRepeats", "MinGain", "MaxTwinSimilarity"], "Rules for the tests");
        Row(MakeButton("Fit and test all", Fit, flow!.Models.Count == 0)); Findings(flow.Model); if (!flow.Model.Done) return;
        body.Children.Add(new FigureView(w => Charts.Diagnostics(flow.Models, flow.Selected!.R, project!.Settings, Charts.Across(w, 310)))); TestTable();
        var pick = new WrapPanel(); pick.Children.Add(new TextBlock { Text = "Use the model with  ", VerticalAlignment = VerticalAlignment.Center });
        foreach (var m in flow.Models) { var q = new RadioButton { Content = m.R + (m.R == flow.Advice!.Recommended ? " (suggested)" : ""), IsChecked = m == flow.Selected, GroupName = "model", Margin = new Thickness(0, 0, 16, 0), VerticalContentAlignment = VerticalAlignment.Center }; q.Checked += (_, _) => { if (flow.Selected == m) return; flow.Selected = m; foreach (var s in new[] { flow.Validate, flow.Report }) { s.Findings.Clear(); s.Done = false; } Show(3); }; pick.Children.Add(q); }
        body.Children.Add(pick); var chosen = flow.Selected!; body.Children.Add(new FigureView(w => Charts.Maps(Charts.ComponentEems(flow.Data!, chosen), perRow: Charts.Across(w, 310)))); body.Children.Add(new FigureView(w => Charts.Spectra(flow.Data!, chosen, Charts.Across(w, 310))));
        Row(MakeButton("Next: validate", () => Work("Validating", (log, token) => flow.ValidateSelected(log, token), 4), true));
    }

    /// <summary>Every test result for every number of components, side by side.</summary>
    void TestTable()
    {
        var o = project!.Settings; var table = new Grid(); int cell = 0; foreach (int part in new[] { 90, 74, 46, 84, 66, 66, 66, 66, 68 }) table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
        void Cell(string text, bool head = false, Brush? color = null) { if (cell % 9 == 0) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var t = new TextBlock { Text = text, FontSize = 12.5, Foreground = color ?? (head ? Soft : Ink), FontWeight = head ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 4, 4) }; Grid.SetRow(t, cell / 9); Grid.SetColumn(t, cell++ % 9); table.Children.Add(t); }
        foreach (var h in new[] { "Components", "Explained %", "Gain %", "Core consistency %", "AB vs CD", "AC vs BD", "AD vs BC", "Splits passed", "Twin similarity" }) Cell(h, true);
        Brush good = Sign(Status.Good).Color, bad = Sign(Status.Blocked).Color;
        foreach (var m in flow!.Models)
        {
            Cell(m.R + (m == flow.Selected ? "  (chosen)" : "")); Cell($"{m.Explained:0.000}"); Cell(double.IsNaN(m.Gain) ? "" : $"{m.Gain:0.0}");
            Cell(m.CoreConsistency < 0 ? "below 0" : $"{m.CoreConsistency:0.0}", false, m.CoreConsistency >= o.MinCoreConsistency ? good : bad);
            for (int i = 0; i < 3; i++) { if (i < m.Splits.Count) { var s = m.Splits[i]; Cell($"{Math.Min(s.MinEx, s.MinEm):0.000} {(s.Passed ? "✓" : "✕")}", false, s.Passed ? good : bad); } else Cell("not possible"); }
            if (m.Divisions > 1) Cell($"{m.DivisionsPassed(3)} of {m.Divisions}", false, m.Holds(3) ? good : bad); else Cell("–");
            Cell($"{m.MaxSimilarity:0.00}", false, m.MaxSimilarity < o.MaxTwinSimilarity ? good : bad);
        }
        var limit = new Grid { Margin = new Thickness(0, 4, 0, 14) }; limit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 980 }); limit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.0001, GridUnitType.Star) }); limit.Children.Add(table); body.Children.Add(limit); body.Children.Add(Say($"Split-half shows the lowest similarity of any component between two halves. {o.MatchThreshold:0.00} or more passes. Splits passed counts the ways to divide the samples in which all three tests passed. Twin similarity is the highest similarity between two components of one model.", 13, Soft));
        body.Children.Add(Say("Error of each model", 16, Ink, true, 14)); body.Children.Add(Say(Core.Validation.ErrorNote, 13, Soft)); Table(Core.Validation.ErrorHead(flow.Unit), Core.Validation.ErrorRows(flow.Models), 300, 88, 76, 104, 122, 96, 88);
    }

    // ------------------------------------------------------------ 5 validate
    void ShowValidate()
    {
        Head("Validate"); SettingsPanel(["StabilityRuns", "Sensitivity"]);
        Row(MakeButton("Validate", () => Work("Validating", (log, token) => flow!.ValidateSelected(log, token), 4), !flow!.Validate.Done), MakeButton("Next: report", () => Work("Writing the report", (_, _) => flow.WriteReport(), 5), flow.Validate.Done)); Findings(flow.Validate);
        if (!flow.Validate.Done || flow.Selected is not { } m) return;
        foreach (var g in flow.Matches.GroupBy(h => h.Component)) body.Children.Add(Say($"C{g.Key + 1} matches: " + string.Join("; ", g.Take(5).Select(h => $"{h.Model.Name} C{h.LibraryComponent + 1} ({h.Score:0.000})"))));
        body.Children.Add(new FigureView(w => Charts.Spectra(flow.Data!, m, Charts.Across(w, 310)))); body.Children.Add(Say("Influence of each sample", 16, Ink, true, 14)); body.Children.Add(new FigureView(Charts.Influence(flow.Data!.Names, m, [.. flow.Outliers.Select(q => q.Index)])));
        if (m.Halves.Count > 0) { body.Children.Add(Say("Split halves", 16, Ink, true, 14)); body.Children.Add(new FigureView(w => Charts.SplitOverlay(flow.Data, m, Charts.Across(w, 310)))); }
        body.Children.Add(Say("Residual of each sample", 16, Ink, true, 14)); body.Children.Add(Say("The residual should look like noise. A red peak means signal that no component describes. The sample with the poorest fit is shown first.", 13, Soft));
        SampleViewer(i => w => Charts.Residual(flow.Data, m, i, flow.Samples[i].Final, Charts.Across(w, 310)), Array.IndexOf(m.RelativeError, m.RelativeError.Max()));
        body.Children.Add(Say("Error of each sample", 16, Ink, true, 14)); body.Children.Add(Say("The poorest fit comes first.", 13, Soft)); Table(Core.Validation.SampleHead(flow.Unit), Core.Validation.SampleRows(flow.Data, m), 300, 170, 88, 104, 112, 78);
        body.Children.Add(Say("Influence of each wavelength", 16, Ink, true, 14)); body.Children.Add(new FigureView(w => Charts.Wavelengths(flow.Data, flow.Models, m, Charts.Across(w, 480, 2))));
        if (flow.Sensitivity.Count > 0) { body.Children.Add(Say("Sensitivity to the correction choices", 16, Ink, true, 14)); body.Children.Add(Say("Similarity of each component after one choice was changed. 0.95 or more is safe.", 13, Soft)); Table(["Change", .. Enumerable.Range(1, m.R).Select(f => "C" + f), "Explained %"], flow.Sensitivity.Select(q => (string[])[q.Change, .. q.Tcc.Select(v => v.ToString("0.000")), q.Explained.ToString("0.00")]), 300, 360); }
        if (flow.Outliers.Count > 0) Row(MakeButton("Leave out flagged samples and run again", () =>
        {
            string list = string.Join(", ", flow.Outliers.Select(q => flow.Data.Names[q.Index]));
            if (MessageBox.Show(this, $"Leave out {list}?\n\nDo this only if you have a reason, such as a measuring error. You can tick them again in the Files step.", Title, MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            foreach (var q in flow.Outliers) flow.Samples[q.Index].File.Include = false; RunAll();
        }));
    }

    // ------------------------------------------------------------ 6 report
    void ShowReport()
    {
        Head("Report"); body.Children.Add(Say("One page with all charts, tables, tests, explanations, a methods text and references. It can be saved as PDF and as Word file too. The tables are also saved as one Excel file and as CSV files, the charts as SVG files, and the corrected EEMs as CSV files.", 14, Soft));
        Row(MakeButton("Write report", () => Work("Writing the report", (_, _) => flow!.WriteReport(), 5), !flow!.Report.Done)); Findings(flow.Report); if (!flow.Report.Done) return;
        Row(MakeButton("Open report", () => Open(Path.Combine(flow.ReportFolder, "report.html")), true), MakeButton("Save as PDF", () => Export("report.pdf")), MakeButton("Save as Word", () => Export("report.docx")), MakeButton("Open results folder", () => Open(flow.ReportFolder)), MakeButton("Go to openfluor.org", () => Open("https://openfluor.org")));
        var saved = new[] { "report.pdf", "report.docx" }.Where(q => File.Exists(Path.Combine(flow.ReportFolder, q))).ToList(); if (saved.Count > 0) body.Children.Add(Say("Also saved in the results folder: " + string.Join(" and ", saved), 13, Soft));
        body.Children.Add(new FigureView(w => Charts.FmaxBars(flow.Data!.Names, flow.Selected!.Fmax, flow.Unit, Math.Clamp(w, 480, 880))));
    }

    bool openSaved = true;
    void Export(string name) => Work(name.EndsWith("pdf") ? "Making the PDF" : "Making the Word file", (log, token) =>
    {
        string file = Path.Combine(flow!.ReportFolder, name);
        if (name.EndsWith("pdf")) Pdf.Write(Path.Combine(flow.ReportFolder, "report.html"), file, token); else Docx.Write(file, flow.ReportParts, FigureExport.Png, log, token);
        if (openSaved) Open(file);
    }, 5);

    // ------------------------------------------------------------ about
    void ShowAbout()
    {
        var logo = Picture(112); logo.HorizontalAlignment = HorizontalAlignment.Left; logo.Margin = new Thickness(0, 4, 0, 14); body.Children.Add(logo);
        body.Children.Add(Say("PARAFAC Studio", 24, Ink, true)); body.Children.Add(Say($"Version {typeof(MainWindow).Assembly.GetName().Version!.ToString(3)}. PARAFAC analysis of fluorescence excitation-emission matrices.", 14, Soft));
        body.Children.Add(Say("Developed by", 16, Ink, true, 14)); Person("Dr. Monika", "www.drmonikamahajan.com"); Person("Dr. Rahul Raoniar", "www.rahulraoniar.com");
        body.Children.Add(Say("Appearance", 16, Ink, true, 18)); var looks = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (l, name) in new[] { (Look.Windows, "Same as Windows"), (Look.Light, "Light"), (Look.Dark, "Dark") }) { var q = new RadioButton { Content = name, IsChecked = Theme.Choice == l, GroupName = "look", Margin = new Thickness(0, 0, 20, 4), VerticalContentAlignment = VerticalAlignment.Center }; q.Click += (_, _) => Dress(l); looks.Children.Add(q); }
        body.Children.Add(looks); body.Children.Add(Say("This changes the window only. Saved figures and reports are always made for white paper.", 13, Soft));
        body.Children.Add(Say("Terms and conditions", 16, Ink, true, 18));
        using var r = new StreamReader(Application.GetResourceStream(new Uri("pack://application:,,,/ParafacStudio;component/terms.txt")).Stream);
        body.Children.Add(new TextBox { Text = r.ReadToEnd(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxWidth = 860, Height = 300, HorizontalAlignment = HorizontalAlignment.Left, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(12), BorderBrush = Theme.Hair, FontSize = 13 });

        void Person(string name, string site)
        {
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(site)) { Foreground = Theme.Link }; link.Click += (_, _) => Open("https://" + site);
            var t = Say("", 15); t.Inlines.Add(new System.Windows.Documents.Run(name + "   ")); t.Inlines.Add(link); body.Children.Add(t);
        }
    }

    // ------------------------------------------------------------ 3D and publication figures
    static bool OnAxis(string name) => name.EndsWith("From") || name.EndsWith("To") || name.EndsWith("Tick");
    /// <summary>Grey words in an empty box. They lie on top of it, so they are never read or saved as a value.</summary>
    static TextBlock Hint(TextBox box)
    {
        var line = (DockPanel)box.Parent; int at = line.Children.IndexOf(box); line.Children.Remove(box);
        var hint = new TextBlock { Foreground = Soft, FontSize = 12.5, Margin = new Thickness(7, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
        var field = new Grid { VerticalAlignment = VerticalAlignment.Center }; field.Children.Add(box); field.Children.Add(hint); DockPanel.SetDock(field, Dock.Right); line.Children.Insert(at, field);
        void Look() => hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed; box.TextChanged += (_, _) => Look(); Look(); return hint;
    }

    int figureSource, figurePick;
    void ShowFigures()
    {
        Head("3D and figures");
        var sources = new List<(string Name, string Unit, Func<List<(string Name, Eem Data)>> Items)>();
        if (flow!.Data != null && flow.Selected is { } model) sources.Add(("Components", "scaled to 1", () => [.. Charts.ComponentEems(flow.Data, model).Select((c, i) => ("C" + (i + 1), c.Item2))]));
        if (flow.Correct.Done) { sources.Add(("Samples, used in the model", flow.Unit, () => [.. flow.Samples.Select(s => (s.Raw.Name, s.Final))])); sources.Add(("Samples, corrected", flow.Unit, () => [.. flow.Samples.Select(s => (s.Raw.Name, s.Full))])); }
        if (flow.Samples.Count > 0) sources.Add(("Samples, raw data", "a.u.", () => [.. flow.Samples.Select(s => (s.Raw.Name, s.Raw))]));
        if (sources.Count == 0) { body.Children.Add(Say("There is nothing to draw yet. Check the data first, or run everything to see the components too.", 14, Soft)); Row(MakeButton("Check data", () => Work("Reading files", (_, _) => { flow.CheckFiles(); if (flow.Files.Status != Status.Blocked) flow.CheckData(); }, 7), true), MakeButton("Run everything", RunAll)); return; }
        body.Children.Add(Say("Drag the 3D picture with the mouse to turn it. An empty axis box is automatic, and shows the value that is used in grey. {name} and {unit} are filled in for you. Colours: #rrggbb or a simple name such as red.", 14, Soft));

        var style = project!.Plot; figureSource = Math.Clamp(figureSource, 0, sources.Count - 1); var items = sources[figureSource].Items();
        var from = new ComboBox { ItemsSource = sources.Select(q => q.Name).ToList(), SelectedIndex = figureSource, MinWidth = 200, Margin = new Thickness(0, 0, 10, 8) }; var pick = new ComboBox { MinWidth = 160, Margin = new Thickness(0, 0, 10, 8) };
        var choose = new WrapPanel(); choose.Children.Add(from); choose.Children.Add(pick); body.Children.Add(choose);
        var place = new Border { Background = Brushes.White, BorderBrush = Theme.Hair, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.SizeAll }; body.Children.Add(place);

        Figure Current(int i, PlotStyle s) => Plot3D.Make(items[i].Data, items[i].Name, sources[figureSource].Unit, s);
        bool turning = false; List<TextBox> boxes = []; Dictionary<string, TextBlock> hints = [];
        void Draw()
        {
            if (pick.SelectedIndex < 0) return; figurePick = pick.SelectedIndex; var s = style;
            if (turning) { s = style.Clone(); s.Detail = Math.Min(s.Detail, 35); }
            try { place.Child = new FigureView(Current(figurePick, s)) { Paper = true, Margin = new Thickness(0) }; } catch (Exception e) { status.Text = "The figure could not be drawn: " + e.Message; }
            if (turning) return; var used = Plot3D.Automatic(items[figurePick].Data, style);
            foreach (var (name, hint) in hints) hint.Text = used[name] != 0 || !name.EndsWith("Tick") ? $"{used[name]:0.####} (auto)" : "auto";
        }
        void Fill() { pick.ItemsSource = items.Select(q => q.Name).ToList(); pick.SelectedIndex = Math.Clamp(figurePick, 0, items.Count - 1); }
        pick.SelectionChanged += (_, _) => Draw(); from.SelectionChanged += (_, _) => { figureSource = from.SelectedIndex; figurePick = 0; items = sources[figureSource].Items(); Fill(); Draw(); };

        Point start = default; double rotation = 0, tilt = 0;
        place.MouseLeftButtonDown += (_, e) => { if (style.Kind == PlotKind.Map2D) return; start = e.GetPosition(body); rotation = style.Rotation; tilt = style.Tilt; turning = place.CaptureMouse(); };
        place.MouseMove += (_, e) => { if (!turning) return; var p = e.GetPosition(body); style.Rotation = Math.Round(((rotation - (p.X - start.X) * 0.5) % 360 + 360) % 360); style.Tilt = Math.Round(Math.Clamp(tilt + (p.Y - start.Y) * 0.4, 5, 85)); Draw(); };
        void Stop() { if (!turning) return; turning = false; place.ReleaseMouseCapture(); foreach (var b in boxes) b.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget(); Draw(); }
        place.MouseLeftButtonUp += (_, _) => Stop(); place.LostMouseCapture += (_, _) => Stop();

        Row(MakeButton("Save this figure", () =>
        {
            var d = new SaveFileDialog { FileName = Safe(items[figurePick].Name), Filter = "PNG image|*.png|TIFF image|*.tif|JPG image|*.jpg|SVG vector drawing|*.svg", AddExtension = true }; if (d.ShowDialog(this) != true) return;
            try { FigureExport.Save(Current(figurePick, style), d.FileName, style.Dpi, style.Transparent); status.Text = $"Saved {d.FileName}"; } catch (Exception e) { MessageBox.Show(this, e.Message, Title); }
        }, true), MakeButton("Save all in this list", () =>
        {
            if (PickFolder("Choose a folder for the figures") is not { } folder) return; var kinds = new[] { ".tif", ".svg" }; int done = 0;
            try { foreach (var (i, q) in items.Index()) foreach (var k in kinds) { string file = Path.Combine(folder, Safe(q.Name) + k); if (File.Exists(file)) continue; FigureExport.Save(Current(i, style), file, style.Dpi, style.Transparent); done++; } status.Text = $"Saved {done} files (TIFF and SVG) in {folder}. Files that already existed were left alone."; }
            catch (Exception e) { MessageBox.Show(this, e.Message, Title); }
        }), MakeButton("Standard look", () => { project.Plot = new PlotStyle(); Show(7); }));

        void Part(string name, bool open, params (string, string)[] rows)
        {
            var inside = new StackPanel(); SettingsPanel(rows, style, inside); body.Children.Add(new Expander { Header = name, IsExpanded = open, Content = inside, FontWeight = FontWeights.Normal, Margin = new Thickness(0, 4, 0, 4) });
            inside.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => Draw()));
            foreach (var b in inside.Children.OfType<UniformGrid>().SelectMany(g => g.Children.OfType<DockPanel>()).SelectMany(p => p.Children.OfType<TextBox>()).ToList())
            {
                boxes.Add(b); string of = b.GetBindingExpression(TextBox.TextProperty).ParentBinding.Path.Path;
                if (OnAxis(of)) hints[of] = Hint(b); else if (of.EndsWith("Title")) Hint(b).Text = "No title";
            }
        }
        Part("Type and view", true, ("Kind", "Type"), ("Rotation", "Rotation (degrees)"), ("Tilt", "Tilt (5-85 degrees)"), ("Height", "Height of the peaks"), ("Zoom", "Zoom"), ("ScaleToOne", "Scale highest value to 1"));
        Part("Size and resolution", true, ("WidthCm", "Width (cm)"), ("HeightCm", "Height (cm)"), ("Dpi", "Resolution (dpi)"), ("Background", "Background colour"), ("Transparent", "Transparent background"));
        Part("Colours", false, ("Colors", "Colour scale"), ("CustomColors", "Custom colours, low to high"), ("ReverseColors", "Reverse colours"), ("ColorSteps", "Colour steps (0 = smooth)"), ("ColorBar", "Show colour bar"), ("ColorBarTitle", "Colour bar title"));
        Part("Surface and contours", false, ("Detail", "Detail (10-250)"), ("Opacity", "Opacity (0-1)"), ("Shading", "Light and shadow"), ("MeshLines", "Mesh lines"), ("MeshColor", "Mesh colour"), ("MeshWidth", "Mesh width (pt)"), ("ContourLines", "Contour lines (0 = none)"), ("ContourColor", "Contour colour"), ("ContourWidth", "Contour width (pt)"), ("FloorMap", "Map on the floor"), ("FillGaps", "Bridge scatter gaps"));
        Part("Axes", false, ("ExFrom", "Excitation from"), ("ExTo", "Excitation to"), ("ExTick", "Excitation tick step"), ("EmFrom", "Emission from"), ("EmTo", "Emission to"), ("EmTick", "Emission tick step"), ("ZFrom", "Intensity from"), ("ZTo", "Intensity to"), ("ZTick", "Intensity tick step"), ("SwapAxes", "Swap the two wavelength axes"), ("Box", "Show box"), ("GridLines", "Show grid"), ("WallColor", "Wall colour"), ("GridColor", "Grid colour"), ("AxisColor", "Axis colour"), ("AxisWidth", "Axis width (pt)"));
        Part("Text", false, ("Title", "Title"), ("ExTitle", "Excitation title"), ("EmTitle", "Emission title"), ("ZTitle", "Intensity title"), ("Font", "Font"), ("TextColor", "Text colour"), ("TitleSize", "Title size (pt)"), ("AxisTitleSize", "Axis title size (pt)"), ("TickSize", "Number size (pt)"), ("BoldTitles", "Bold titles"));
        body.Children.Add(Say("Bridge scatter gaps draws straight lines across the removed scatter bands. Say so in the figure caption if you use it. The analysis itself is not affected.", 13, Soft)); Fill(); Draw();

        static string Safe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
    }

    // ------------------------------------------------------------ help
    string chapter = "start", question = "";

    /// <summary>Opens the help at the chapter of a page.</summary>
    void Help(int from) { question = ""; chapter = from switch { 0 => "files", 1 => "check", 2 => "correct", 3 => "model", 4 => "validate", 5 => "report", 7 => "figures", 9 => "indices", 6 => chapter, _ => "start" }; Show(6); }

    void ShowGuide()
    {
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) }; var icon = HelpIcon(); icon.LayoutTransform = new ScaleTransform(1.5, 1.5); title.Children.Add(icon); var name = Say("Help", 24, Ink, true); name.Margin = new Thickness(6, 0, 0, 0); title.Children.Add(name); body.Children.Add(title);
        var box = new TextBox { Text = question, Width = 420, FontSize = 15, Padding = new Thickness(8, 6, 8, 6), VerticalContentAlignment = VerticalAlignment.Center }; System.Windows.Automation.AutomationProperties.SetName(box, "Search the help");
        var hint = new TextBlock { Text = "Search, for example: Raman, negative values, HIX", Foreground = Soft, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false }; var field = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Width = 420 }; field.Children.Add(box); field.Children.Add(hint);
        var clear = MakeButton("Clear", () => { box.Text = ""; box.Focus(); }); clear.Margin = new Thickness(8, 0, 0, 0); var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) }; top.Children.Add(field); top.Children.Add(clear); body.Children.Add(top);

        var both = new Grid { HorizontalAlignment = HorizontalAlignment.Left }; both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) }); both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 720 });
        var list = new StackPanel { Margin = new Thickness(0, 0, 20, 0) }; var text = new StackPanel(); Grid.SetColumn(text, 1); both.Children.Add(list); both.Children.Add(text); body.Children.Add(both);
        box.TextChanged += (_, _) => { question = box.Text; Draw(); }; Draw(); box.Loaded += (_, _) => box.Focus();

        void Open(HelpTopic t) { chapter = t.Key; question = ""; if (box.Text != "") box.Text = ""; else Draw(); scroll.ScrollToTop(); }
        void Draw()
        {
            hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed; clear.Visibility = box.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            list.Children.Clear(); text.Children.Clear(); var words = Guide.Words(question); bool search = words.Length > 0; var hits = search ? Guide.Search(question) : [];
            foreach (var t in Guide.Topics)
            {
                int n = hits.Where(h => h.Topic == t).Sum(h => h.Lines.Count); bool here = !search && t.Key == chapter;
                var b = new Button { Content = new TextBlock { Text = t.Title + (n > 0 ? $"  ({n})" : ""), TextWrapping = TextWrapping.Wrap, FontWeight = here || n > 0 ? FontWeights.SemiBold : FontWeights.Normal, Foreground = search && n == 0 ? Soft : Ink }, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 2), BorderThickness = new Thickness(0), Background = here ? Back : Brushes.Transparent };
                b.Click += (_, _) => Open(t); list.Children.Add(b);
            }
            if (!search) { var t = Guide.Topics.First(q => q.Key == chapter); text.Children.Add(Say(t.Title, 20, Ink, true)); foreach (var l in Guide.Lines(t)) text.Children.Add(Line(l, words)); return; }
            if (hits.Count == 0) { text.Children.Add(Say($"Nothing was found for \"{question.Trim()}\". Try one shorter word, or choose a chapter on the left.")); return; }
            text.Children.Add(Say($"{hits.Sum(h => h.Lines.Count)} results in {hits.Count} chapter(s). Click a title to open the chapter.", 13, Soft));
            foreach (var (t, lines) in hits)
            {
                var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(t.Title)) { Foreground = Theme.Link, TextDecorations = null }; link.Click += (_, _) => Open(t); var h = Say("", 17, Ink, true, 14); h.Inlines.Add(link); text.Children.Add(h);
                string under = ""; foreach (var l in lines) { if (l.Kind != '#' && l.Head != under && l.Head != "") text.Children.Add(Say(l.Head, 13, Soft, true)); under = l.Head; text.Children.Add(Line(l, words)); }
            }
        }
    }

    /// <summary>One line of the help. The words of the search are marked.</summary>
    static UIElement Line(HelpLine l, string[] words)
    {
        if (l.Kind == '#') { var h = Say("", 16, Ink, true, 14); Mark(h, l.Text, false); return h; }
        var t = Say(""); t.MaxWidth = 700; t.LineHeight = 21; t.Margin = new Thickness(0, 0, 0, 8);
        if (l.Kind == '1') { Mark(t, l.Text, false); } else { if (l.Label != "") Mark(t, l.Label + ": ", true); Mark(t, l.Text, false); }
        if (l.Kind == ' ') return t;
        var line = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 0, 0, 0) }; line.Children.Add(new TextBlock { Text = l.Kind == '1' ? l.Label : "•", Width = 24, Foreground = l.Kind == '1' ? Theme.Link : Soft, FontWeight = FontWeights.SemiBold, LineHeight = 21 }); t.MaxWidth = 670; line.Children.Add(t); return line;

        void Mark(TextBlock to, string s, bool bold)
        {
            int at = 0; while (at < s.Length)
            {
                var next = words.Select(w => (At: s.IndexOf(w, at, StringComparison.OrdinalIgnoreCase), w.Length)).Where(q => q.At >= 0).OrderBy(q => q.At).ThenByDescending(q => q.Length).FirstOrDefault((At: s.Length, Length: 0));
                if (next.At > at) to.Inlines.Add(Run(s[at..next.At])); if (next.Length > 0) { var r = Run(s.Substring(next.At, next.Length)); r.Background = Theme.Found; to.Inlines.Add(r); } at = next.At + next.Length;
            }
            System.Windows.Documents.Run Run(string x) { var r = new System.Windows.Documents.Run(x); if (bold) r.FontWeight = FontWeights.SemiBold; return r; }
        }
    }
}
