using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Violens.DesktopUi;

/// <summary>View &gt; Themes.</summary>
public enum AppTheme
{
    /// <summary>VioLens's own: dark navy with a cyan accent, matching the splash screen.</summary>
    Default,

    /// <summary>Light greys and blue, like Fiddler Classic.</summary>
    Light,

    /// <summary>Neutral dark greys with a blue accent.</summary>
    Dark,
}

/// <summary>
/// Switches the app's colours: Fluent's light or dark variant, its accent
/// colours, and the <c>App*Brush</c> resources every window uses through
/// <c>DynamicResource</c>, so open windows change straight away.
/// </summary>
public static class AppThemes
{
    private sealed record Palette(
        ThemeVariant Variant,
        string Accent,
        string[] AccentLight,
        string[] AccentDark,
        string Background,
        string Panel,
        string Border,
        string MutedText,
        string AccentText,
        string Success,
        string Error);

    private static readonly Palette DefaultPalette = new(
        ThemeVariant.Dark,
        "#2DD4E8", ["#5EE2F0", "#8CEBF5", "#BAF4FA"], ["#22B8CC", "#1897A8", "#0E7685"],
        Background: "#0B0E1A", Panel: "#131826", Border: "#232A3D", MutedText: "#8891A7",
        AccentText: "#2DD4E8", Success: "#34D399", Error: "#F87171");

    private static readonly Palette LightPalette = new(
        ThemeVariant.Light,
        "#0078D7", ["#3393DF", "#66AEE7", "#99C9EF"], ["#0063B1", "#004E8C", "#003A68"],
        Background: "#F0F0F0", Panel: "#FFFFFF", Border: "#C8C8C8", MutedText: "#5F5F5F",
        AccentText: "#0063B1", Success: "#107C10", Error: "#C42B1C");

    private static readonly Palette DarkPalette = new(
        ThemeVariant.Dark,
        "#3794FF", ["#5FA9FF", "#87BFFF", "#AFD4FF"], ["#1F7AE0", "#1863B8", "#124C8F"],
        Background: "#1E1E1E", Panel: "#252526", Border: "#3C3C3C", MutedText: "#9D9D9D",
        AccentText: "#4FA6FF", Success: "#89D185", Error: "#F48771");

    /// <summary>The theme last applied.</summary>
    public static AppTheme Current { get; private set; } = AppTheme.Default;

    /// <summary>Whether the current theme has a light background, for colours chosen in code.</summary>
    public static bool IsLight => Current == AppTheme.Light;

    public static void Apply(AppTheme theme)
    {
        Current = theme;
        if (Application.Current is not { } app)
        {
            return;
        }

        var palette = theme switch
        {
            AppTheme.Light => LightPalette,
            AppTheme.Dark => DarkPalette,
            _ => DefaultPalette,
        };

        app.RequestedThemeVariant = palette.Variant;
        var resources = app.Resources;
        resources["SystemAccentColor"] = Color.Parse(palette.Accent);
        for (var i = 0; i < 3; i++)
        {
            resources[$"SystemAccentColorLight{i + 1}"] = Color.Parse(palette.AccentLight[i]);
            resources[$"SystemAccentColorDark{i + 1}"] = Color.Parse(palette.AccentDark[i]);
        }

        resources["AppBackgroundBrush"] = Brush(palette.Background);
        resources["AppPanelBrush"] = Brush(palette.Panel);
        resources["AppBorderBrush"] = Brush(palette.Border);
        resources["AppMutedTextBrush"] = Brush(palette.MutedText);
        resources["AppAccentBrush"] = Brush(palette.AccentText);
        resources["AppSuccessBrush"] = Brush(palette.Success);
        resources["AppErrorBrush"] = Brush(palette.Error);
    }

    private static SolidColorBrush Brush(string color) => new(Color.Parse(color));
}
