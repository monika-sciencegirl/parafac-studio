using System.Globalization;
using System.Reflection;
using ParafacStudio.Core;

namespace ParafacStudio.Bridge;

/// <summary>Everything the user can change, in the groups in which the app shows it. Every value travels as text.</summary>
public static class Options
{
    static readonly (string Page, string Title, string[] Names)[] SettingGroups =
    [
        ("files", "", ["Study"]),
        ("correct", "1  Absorbance", ["AbsBaseline", "AbsBaseFrom", "AbsBaseTo", "PathLengthCm"]),
        ("correct", "2  Blank, inner filter and Raman units", ["SubtractBlank", "InnerFilter", "RamanNormalise", "BlankFirst", "RamanEx", "RamanFrom", "RamanTo"]),
        ("correct", "3  Scatter bands", ["RemoveScatter", "Rayleigh1", "Rayleigh1Fix", "Raman1", "Raman1Fix", "Rayleigh2", "Rayleigh2Fix", "Raman2", "Raman2Fix"]),
        ("correct", "4  Impossible region and negative values", ["Impossible", "Negatives"]),
        ("correct", "5  Range and fitting", ["ExMin", "ExMax", "EmMin", "EmMax", "EmStep", "EmAverage", "NormaliseSamples"]),
        ("indices", "", ["IndexWindow", "MinSlopeR2"]),
        ("model", "Range and fit", ["MinComponents", "MaxComponents", "Starts", "MaxIterations", "Tolerance", "StabilityRuns"]),
        ("model", "Rules for the tests", ["RequireCore", "MinCoreConsistency", "MinSplitsPassed", "MatchThreshold", "SplitBy", "SplitStarts", "SplitSeed", "SplitRepeats", "MinGain", "MaxTwinSimilarity"]),
        ("validate", "", ["StabilityRuns", "Sensitivity"]),
    ];
    /// <summary>The same groups and labels as on the figure page of the Windows app.</summary>
    static readonly (string Title, (string Name, string Label)[] Items)[] PlotGroups =
    [
        ("Type and view", [("Kind", "Type"), ("Rotation", "Rotation (degrees)"), ("Tilt", "Tilt (5-85 degrees)"), ("Height", "Height of the peaks"), ("Zoom", "Zoom"), ("ScaleToOne", "Scale highest value to 1")]),
        ("Size and resolution", [("WidthCm", "Width (cm)"), ("HeightCm", "Height (cm)"), ("Dpi", "Resolution (dpi)"), ("Background", "Background colour"), ("Transparent", "Transparent background")]),
        ("Colours", [("Colors", "Colour scale"), ("CustomColors", "Custom colours, low to high"), ("ReverseColors", "Reverse colours"), ("ColorSteps", "Colour steps (0 = smooth)"), ("ColorBar", "Show colour bar"), ("ColorBarTitle", "Colour bar title")]),
        ("Surface and contours", [("Detail", "Detail (10-250)"), ("Opacity", "Opacity (0-1)"), ("Shading", "Light and shadow"), ("MeshLines", "Mesh lines"), ("MeshColor", "Mesh colour"), ("MeshWidth", "Mesh width (pt)"), ("ContourLines", "Contour lines (0 = none)"), ("ContourColor", "Contour colour"), ("ContourWidth", "Contour width (pt)"), ("FloorMap", "Map on the floor"), ("FillGaps", "Bridge scatter gaps")]),
        ("Axes", [("ExFrom", "Excitation from"), ("ExTo", "Excitation to"), ("ExTick", "Excitation tick step"), ("EmFrom", "Emission from"), ("EmTo", "Emission to"), ("EmTick", "Emission tick step"), ("ZFrom", "Intensity from"), ("ZTo", "Intensity to"), ("ZTick", "Intensity tick step"), ("SwapAxes", "Swap the two wavelength axes"), ("Box", "Show box"), ("GridLines", "Show grid"), ("WallColor", "Wall colour"), ("GridColor", "Grid colour"), ("AxisColor", "Axis colour"), ("AxisWidth", "Axis width (pt)")]),
        ("Text", [("Title", "Title"), ("ExTitle", "Excitation title"), ("EmTitle", "Emission title"), ("ZTitle", "Intensity title"), ("Font", "Font"), ("TextColor", "Text colour"), ("TitleSize", "Title size (pt)"), ("AxisTitleSize", "Axis title size (pt)"), ("TickSize", "Number size (pt)"), ("BoldTitles", "Bold titles")]),
    ];

    /// <summary>What the app needs to draw the boxes and lists. It does not depend on a project.</summary>
    public static object Describe() => new
    {
        forgotten = Forgotten(),
        settings = SettingGroups.Select(g => new { page = g.Page, title = g.Title, items = g.Names.Select(n => One(typeof(Settings), n, Guide.Settings[n].Label, Guide.Settings[n].Tip)) }),
        plot = PlotGroups.Select(g => new { page = "figures", title = g.Title, items = g.Items.Select(i => One(typeof(PlotStyle), i.Name, i.Label, "")) })
    };

    /// <summary>Names that no group holds. The bridge test fails when there are any, so that a new setting is not forgotten.</summary>
    static IEnumerable<string> Forgotten() =>
        [.. typeof(Settings).GetProperties().Select(p => p.Name).Except(SettingGroups.SelectMany(g => g.Names)), .. typeof(PlotStyle).GetProperties().Select(p => p.Name).Except(PlotGroups.SelectMany(g => g.Items).Select(i => i.Name))];

    /// <summary>Numbers that may be left empty. The app then shows what is used instead, from "automatic" in the answer to "figure".</summary>
    static readonly string[] Axis = ["ExFrom", "ExTo", "ExTick", "EmFrom", "EmTo", "EmTick", "ZFrom", "ZTo", "ZTick"];

    static object One(Type owner, string name, string label, string tip)
    {
        var t = owner.GetProperty(name)!.PropertyType;
        return new
        {
            name, label, tip,
            type = t == typeof(bool) ? "switch" : t.IsEnum ? "choice" : owner == typeof(PlotStyle) && Axis.Contains(name) ? "range" : t == typeof(string) ? "text" : "number",
            choices = t.IsEnum ? Enum.GetValues(t).Cast<object>().Select(v => new { value = v.ToString(), word = Word(v) }) : []
        };
    }

    static string Word(object v) => v switch { PlotKind.Surface3D => "3D surface", PlotKind.Wireframe3D => "3D wireframe", PlotKind.Map2D => "2D map", ColorMap.BlueWhiteRed => "Blue, white, red", _ => Guide.Word(v) };

    public static Dictionary<string, string> Values(object of) => of.GetType().GetProperties().ToDictionary(p => p.Name, p => Convert.ToString(p.GetValue(of), CultureInfo.InvariantCulture)!);

    public static void Set(object of, string name, string text)
    {
        var p = of.GetType().GetProperty(name) ?? throw new ArgumentException($"There is no setting {name}.");
        string label = of is Settings && Guide.Settings.TryGetValue(name, out var help) ? help.Label : PlotGroups.SelectMany(g => g.Items).FirstOrDefault(i => i.Name == name).Label ?? name;
        // These are stored as text because they may be empty. Make would skip a word without telling anyone.
        if (of is PlotStyle && Axis.Contains(name)) { text = text.Trim(); if (text != "") { double v = (double)Read(typeof(double), label, text); if (name.EndsWith("Tick") && v <= 0) throw new ArgumentException($"{label}: enter a number above 0, or leave the box empty."); } }
        p.SetValue(of, Read(p.PropertyType, label, text));
    }

    public static object Read(Type t, string label, string text)
    {
        if (t == typeof(string)) return text;
        text = text.Trim();
        if (t == typeof(bool) && bool.TryParse(text, out bool yes)) return yes;
        if (t.IsEnum && Enum.GetNames(t).Contains(text)) return Enum.Parse(t, text);
        if (t == typeof(int) && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole)) return whole;
        // No thousands separator: a decimal comma must not turn 1,5 into 15.
        if (t == typeof(double) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)) return number;
        throw new ArgumentException($"{label}: \"{text}\" is not a {(t == typeof(int) ? "whole number" : t == typeof(double) ? "number" : "value")} that can be used here.");
    }
}
