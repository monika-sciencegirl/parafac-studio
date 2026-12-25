using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace ParafacStudio.App;

public enum Look { Windows, Light, Dark }

/// <summary>Light and dark look of the window. Saved figures and reports never depend on it: they are always made for white paper.</summary>
public static class Theme
{
    /// <summary>Where the choice is kept. It belongs to the user and not to a project.</summary>
    public static string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ParafacStudio", "look.txt");
    public static Look Choice { get; private set; } = Look.Windows;
    public static bool Dark { get; private set; }

    static readonly Dictionary<string, Brush> Made = [];
    static Brush Pick(string light, string dark) { string hex = Dark ? dark : light; if (Made.TryGetValue(hex, out var b)) return b; b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return Made[hex] = b; }
    public static Brush Page => Pick("#ffffff", "#191919");
    public static Brush Back => Pick("#f5f7fa", "#232528");
    public static Brush Ink => Pick("#191919", "#f0f0f0");
    public static Brush Soft => Pick("#666666", "#ababab");
    public static Brush Hair => Pick("#e4e4e4", "#3d3f43");
    public static Brush Divider => Pick("#d5dae1", "#3d3f43");
    /// <summary>Fill behind white text.</summary>
    public static Brush Accent => Pick("#1b64be", "#1b64be");
    /// <summary>Links and numbers on the page itself.</summary>
    public static Brush Link => Pick("#1b64be", "#74b0f8");
    public static Brush Round => Pick("#666666", "#666666");
    public static Brush Good => Pick("#0a7d1c", "#4cc764");
    public static Brush Warning => Pick("#9a5b00", "#fbb315");
    public static Brush Blocked => Pick("#c22a2b", "#ff8583");
    public static Brush NoteBack => Pick("#fff4dc", "#3a2f16");
    public static Brush NoteLine => Pick("#e0b050", "#8d6c22");
    public static Brush Found => Pick("#ffe58a", "#6b5600");

    /// <summary>The same hues, one step lighter or darker, so that charts can be read on the dark page.</summary>
    static readonly Dictionary<string, string> Chart = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#191919"] = "#f0f0f0", ["#666666"] = "#ababab", ["#e4e4e4"] = "#3d3f43", ["#257de0"] = "#338ced", ["#f47230"] = "#e76624", ["#00b894"] = "#00a888",
        ["#f2a600"] = "#d28e05", ["#ee7fac"] = "#e24d8b", ["#008a17"] = "#0aac23", ["#6a4ce2"] = "#9887ef", ["#ec4647"] = "#eb6263"
    };
    public static string OnDark(string hex) => Chart.GetValueOrDefault(hex, hex);

    public static void Load() { try { if (System.IO.File.Exists(File) && Enum.TryParse(System.IO.File.ReadAllText(File).Trim(), out Look l) && Enum.IsDefined(l)) Choice = l; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } Refresh(); }

    /// <summary>Take a new choice and remember it. If it cannot be stored, it still holds until the app is closed.</summary>
    public static void Set(Look l)
    {
        Choice = l; try { Directory.CreateDirectory(Path.GetDirectoryName(File)!); System.IO.File.WriteAllText(File, l.ToString()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Refresh();
    }

    static bool WindowsIsDark() { try { return !SystemParameters.HighContrast && Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0; } catch (Exception e) when (e is IOException or System.Security.SecurityException) { return false; } }

    static ResourceDictionary? dark, common;
    /// <summary>Work out the look, and swap the styles of the controls. Returns true when the look changed.</summary>
    public static bool Refresh()
    {
        bool was = Dark; Dark = Choice == Look.Dark || Choice == Look.Windows && WindowsIsDark();
        if (Application.Current is { } app)
        {
            var all = app.Resources.MergedDictionaries; common ??= Read(Switch); if (!all.Contains(common)) all.Add(common);
            if (Dark) { dark ??= Read(Styles); if (!all.Contains(dark)) all.Add(dark); } else if (dark != null) all.Remove(dark);
        }
        return was != Dark;
    }
    static ResourceDictionary Read(string s) => (ResourceDictionary)XamlReader.Parse("<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" + s + "</ResourceDictionary>");

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
    /// <summary>The title bar belongs to Windows, which must be told separately.</summary>
    public static void TitleBar(Window w)
    {
        if (new WindowInteropHelper(w).Handle is var h && h == IntPtr.Zero) return; int on = Dark ? 1 : 0;
        try { if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4); } catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    const string Switch = """
        <Style x:Key='Switch' TargetType='ToggleButton'>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'>
            <StackPanel Orientation='Horizontal' Background='Transparent'>
              <ContentPresenter VerticalAlignment='Center' Margin='0,0,8,0'/>
              <Border x:Name='track' Width='40' Height='20' CornerRadius='10' Background='#7a7f87' BorderThickness='2' BorderBrush='Transparent'>
                <Ellipse x:Name='knob' Width='12' Height='12' Fill='White' HorizontalAlignment='Left' Margin='2,0,2,0'/>
              </Border>
            </StackPanel>
            <ControlTemplate.Triggers>
              <Trigger Property='IsChecked' Value='True'><Setter TargetName='track' Property='Background' Value='#2f7fdb'/><Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/></Trigger>
              <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='track' Property='BorderBrush' Value='#74b0f8'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
          <Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Cursor' Value='Hand'/>
        </Style>
        """;

    const string Styles = """
        <SolidColorBrush x:Key='{x:Static SystemColors.HighlightBrushKey}' Color='#1b64be'/><SolidColorBrush x:Key='{x:Static SystemColors.HighlightTextBrushKey}' Color='White'/>
        <SolidColorBrush x:Key='{x:Static SystemColors.InactiveSelectionHighlightBrushKey}' Color='#3a4a5e'/><SolidColorBrush x:Key='{x:Static SystemColors.InactiveSelectionHighlightTextBrushKey}' Color='White'/>
        <SolidColorBrush x:Key='{x:Static SystemColors.ControlTextBrushKey}' Color='#f0f0f0'/><SolidColorBrush x:Key='{x:Static SystemColors.WindowTextBrushKey}' Color='#f0f0f0'/>
        <SolidColorBrush x:Key='{x:Static SystemColors.ControlBrushKey}' Color='#2d2f33'/><SolidColorBrush x:Key='{x:Static SystemColors.WindowBrushKey}' Color='#191919'/>
        <SolidColorBrush x:Key='{x:Static SystemColors.GrayTextBrushKey}' Color='#ababab'/>

        <Style x:Key='Ring'><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Rectangle Margin='-2' Stroke='#74b0f8' StrokeThickness='1.5' RadiusX='3' RadiusY='3'/></ControlTemplate></Setter.Value></Setter></Style>

        <Style TargetType='Button'>
          <Setter Property='Background' Value='#34373c'/><Setter Property='Foreground' Value='#f0f0f0'/><Setter Property='BorderBrush' Value='#6b7078'/><Setter Property='BorderThickness' Value='1'/>
          <Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
            <Border x:Name='all' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'><Grid>
              <Border x:Name='over' Background='White' Opacity='0'/>
              <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Grid></Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='over' Property='Opacity' Value='0.10'/></Trigger>
              <Trigger Property='IsPressed' Value='True'><Setter TargetName='over' Property='Opacity' Value='0.20'/></Trigger>
              <Trigger Property='IsEnabled' Value='False'><Setter TargetName='all' Property='Opacity' Value='0.5'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>

        <Style TargetType='TextBox'>
          <Setter Property='Background' Value='#26282c'/><Setter Property='Foreground' Value='#f0f0f0'/><Setter Property='BorderBrush' Value='#7a7f87'/><Setter Property='CaretBrush' Value='#f0f0f0'/><Setter Property='SelectionBrush' Value='#3d8ee8'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
            <Border x:Name='edge' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'><ScrollViewer x:Name='PART_ContentHost' Focusable='False'/></Border>
            <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#ababab'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#74b0f8'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
          <Style.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger></Style.Triggers>
        </Style>

        <Style TargetType='CheckBox'>
          <Setter Property='Foreground' Value='#f0f0f0'/><Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
            <Grid x:Name='all' Background='Transparent'><Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
              <Border x:Name='box' Width='15' Height='15' Margin='0,1,0,1' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' Background='#26282c' BorderBrush='#9a9fa7' BorderThickness='1'><Path x:Name='tick' Data='M 2.5,6.5 L 5.5,9.5 L 10.5,3.5' Stroke='White' StrokeThickness='1.8' Visibility='Collapsed'/></Border>
              <ContentPresenter Grid.Column='1' Margin='4,-1,0,0' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Grid>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#74b0f8'/></Trigger>
              <Trigger Property='IsChecked' Value='True'><Setter TargetName='tick' Property='Visibility' Value='Visible'/><Setter TargetName='box' Property='Background' Value='#1b64be'/></Trigger>
              <Trigger Property='IsEnabled' Value='False'><Setter TargetName='all' Property='Opacity' Value='0.5'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>

        <Style TargetType='RadioButton'>
          <Setter Property='Foreground' Value='#f0f0f0'/><Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
            <StackPanel x:Name='all' Orientation='Horizontal' Background='Transparent'>
              <Grid Width='15' Height='15' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'><Ellipse x:Name='ring' Fill='#26282c' Stroke='#9a9fa7'/><Ellipse x:Name='dot' Width='7' Height='7' Fill='#74b0f8' Visibility='Collapsed'/></Grid>
              <ContentPresenter Margin='4,-1,0,0' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></StackPanel>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='ring' Property='Stroke' Value='#74b0f8'/></Trigger>
              <Trigger Property='IsChecked' Value='True'><Setter TargetName='dot' Property='Visibility' Value='Visible'/><Setter TargetName='ring' Property='Stroke' Value='#74b0f8'/></Trigger>
              <Trigger Property='IsEnabled' Value='False'><Setter TargetName='all' Property='Opacity' Value='0.5'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>

        <Style TargetType='ComboBoxItem'>
          <Setter Property='Foreground' Value='#f0f0f0'/><Setter Property='Padding' Value='6,4,6,4'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
            <Border x:Name='row' Background='Transparent' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border>
            <ControlTemplate.Triggers><Trigger Property='IsSelected' Value='True'><Setter TargetName='row' Property='Background' Value='#1b64be'/></Trigger><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='row' Property='Background' Value='#2f5f96'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>

        <Style TargetType='ComboBox'>
          <Setter Property='Background' Value='#34373c'/><Setter Property='Foreground' Value='#f0f0f0'/><Setter Property='BorderBrush' Value='#6b7078'/><Setter Property='BorderThickness' Value='1'/><Setter Property='Padding' Value='6,3,5,3'/><Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
          <Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Auto'/><Setter Property='ScrollViewer.VerticalScrollBarVisibility' Value='Auto'/><Setter Property='ScrollViewer.CanContentScroll' Value='True'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'>
            <Grid x:Name='all'>
              <ToggleButton x:Name='open' Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'>
                <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
                  <Border x:Name='edge' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'><Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,6,0' Data='M 0,0 L 4,4 L 8,0' Stroke='#d0d0d0' StrokeThickness='1.3'/></Border>
                  <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#74b0f8'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template>
              </ToggleButton>
              <ContentPresenter x:Name='shown' IsHitTestVisible='False' Margin='{TemplateBinding Padding}' VerticalAlignment='Center' HorizontalAlignment='Left' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' ContentTemplateSelector='{TemplateBinding ItemTemplateSelector}' ContentStringFormat='{TemplateBinding SelectionBoxItemStringFormat}'/>
              <TextBox x:Name='PART_EditableTextBox' Visibility='Collapsed' Margin='1,1,20,1' BorderThickness='0' Padding='3,2,0,2' VerticalContentAlignment='Center' IsReadOnly='{TemplateBinding IsReadOnly}'/>
              <Popup x:Name='PART_Popup' AllowsTransparency='True' Placement='Bottom' Focusable='False' IsOpen='{TemplateBinding IsDropDownOpen}'>
                <Border MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}' Background='#2a2c30' BorderBrush='#6b7078' BorderThickness='1'><ScrollViewer><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Border>
              </Popup>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property='IsEditable' Value='True'><Setter Property='IsTabStop' Value='False'/><Setter TargetName='PART_EditableTextBox' Property='Visibility' Value='Visible'/><Setter TargetName='shown' Property='Visibility' Value='Collapsed'/></Trigger>
              <Trigger Property='IsEnabled' Value='False'><Setter TargetName='all' Property='Opacity' Value='0.5'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>

        <Style x:Key='Thumb' TargetType='Thumb'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Thumb'>
          <Border x:Name='bar' Background='#64686f' CornerRadius='4' Margin='4'/><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bar' Property='Background' Value='#8a8f97'/></Trigger><Trigger Property='IsDragging' Value='True'><Setter TargetName='bar' Property='Background' Value='#ababab'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
        <Style x:Key='Trough' TargetType='RepeatButton'><Setter Property='Focusable' Value='False'/><Setter Property='IsTabStop' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter></Style>
        <Style TargetType='ScrollBar'>
          <Setter Property='Width' Value='{DynamicResource {x:Static SystemParameters.VerticalScrollBarWidthKey}}'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Border Background='#202225'><Track x:Name='PART_Track' IsDirectionReversed='True'>
            <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Style='{StaticResource Trough}'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb Style='{StaticResource Thumb}'/></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Style='{StaticResource Trough}'/></Track.IncreaseRepeatButton></Track></Border></ControlTemplate></Setter.Value></Setter>
          <Style.Triggers><Trigger Property='Orientation' Value='Horizontal'>
            <Setter Property='Width' Value='Auto'/><Setter Property='Height' Value='{DynamicResource {x:Static SystemParameters.HorizontalScrollBarHeightKey}}'/>
            <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Border Background='#202225'><Track x:Name='PART_Track'>
              <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageLeftCommand' Style='{StaticResource Trough}'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb Style='{StaticResource Thumb}'/></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageRightCommand' Style='{StaticResource Trough}'/></Track.IncreaseRepeatButton></Track></Border></ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers>
        </Style>

        <Style TargetType='DataGrid'><Setter Property='Background' Value='#1f2124'/><Setter Property='RowBackground' Value='#1f2124'/><Setter Property='Foreground' Value='#f0f0f0'/><Setter Property='BorderBrush' Value='#6b7078'/></Style>
        <Style TargetType='DataGridColumnHeader'>
          <Setter Property='Background' Value='#2d2f33'/><Setter Property='Foreground' Value='#f0f0f0'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='DataGridColumnHeader'><Grid>
            <Border Background='{TemplateBinding Background}' BorderBrush='#4b4e54' BorderThickness='0,0,1,1' Padding='5,4,5,4'><ContentPresenter VerticalAlignment='Center'/></Border>
            <Thumb x:Name='PART_LeftHeaderGripper' HorizontalAlignment='Left' Width='6' Cursor='SizeWE' Opacity='0'/><Thumb x:Name='PART_RightHeaderGripper' HorizontalAlignment='Right' Width='6' Cursor='SizeWE' Opacity='0'/></Grid></ControlTemplate></Setter.Value></Setter>
        </Style>
        <Style TargetType='DataGridCell'><Style.Triggers><Trigger Property='IsSelected' Value='True'><Setter Property='Background' Value='#1b64be'/><Setter Property='Foreground' Value='White'/><Setter Property='BorderBrush' Value='#1b64be'/></Trigger></Style.Triggers></Style>
        <Style x:Key='GridText' TargetType='TextBox' BasedOn='{StaticResource {x:Type TextBox}}'><Setter Property='BorderThickness' Value='0'/><Setter Property='Padding' Value='0'/></Style>
        <Style x:Key='GridCheck' TargetType='CheckBox' BasedOn='{StaticResource {x:Type CheckBox}}'><Setter Property='IsHitTestVisible' Value='False'/><Setter Property='Focusable' Value='False'/><Setter Property='HorizontalAlignment' Value='Center'/><Setter Property='VerticalAlignment' Value='Top'/></Style>
        <Style x:Key='GridCheckEdit' TargetType='CheckBox' BasedOn='{StaticResource {x:Type CheckBox}}'><Setter Property='HorizontalAlignment' Value='Center'/><Setter Property='VerticalAlignment' Value='Top'/></Style>

        <Style TargetType='Expander'>
          <Setter Property='Foreground' Value='#f0f0f0'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Expander'><StackPanel>
            <ToggleButton FocusVisualStyle='{StaticResource Ring}' Foreground='{TemplateBinding Foreground}' HorizontalAlignment='Left' Content='{TemplateBinding Header}' IsChecked='{Binding IsExpanded, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
              <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><StackPanel Orientation='Horizontal' Background='Transparent'><Grid Width='19' Height='19' Margin='1'><Ellipse x:Name='ring' Stroke='#ababab' Fill='#26282c'/><Path x:Name='arrow' HorizontalAlignment='Center' VerticalAlignment='Center' Data='M 0,0 L 4,4 L 8,0' Stroke='#f0f0f0' StrokeThickness='1.5'/></Grid><ContentPresenter Margin='4,0,0,0' VerticalAlignment='Center'/></StackPanel>
                <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='ring' Property='Stroke' Value='#74b0f8'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='arrow' Property='Data' Value='M 0,4 L 4,0 L 8,4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton>
            <ContentPresenter x:Name='inside' Visibility='Collapsed'/></StackPanel>
            <ControlTemplate.Triggers><Trigger Property='IsExpanded' Value='True'><Setter TargetName='inside' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>

        <Style TargetType='ToolTip'><Setter Property='Foreground' Value='#f0f0f0'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'><Border Background='#2d2f33' BorderBrush='#6b7078' BorderThickness='1' Padding='8,5,8,5'><ContentPresenter/></Border></ControlTemplate></Setter.Value></Setter></Style>
        <Style TargetType='ProgressBar'><Setter Property='Background' Value='#3d3f43'/><Setter Property='Foreground' Value='#4c9cf5'/><Setter Property='BorderBrush' Value='#6b7078'/></Style>
        """;
}
