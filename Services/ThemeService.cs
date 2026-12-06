using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace Rdr2ModManager.Services;

public enum AppTheme
{
    Dark,
    Light
}

public static class ThemeService
{
    private static readonly ConditionalWeakTable<Brush, string> BrushKeys = new();

    public static AppTheme Current { get; private set; } = AppTheme.Dark;

    public static string CurrentName => Current == AppTheme.Light ? "light" : "dark";

    public static event Action? Changed;

    private static readonly Dictionary<string, (string Dark, string Light)> Palette = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Bg"] = ("#14100D", "#F5EEE5"),
        ["Surface"] = ("#1D1814", "#FCF8F2"),
        ["Surface2"] = ("#251F1A", "#F4ECE2"),
        ["Surface3"] = ("#2C251F", "#ECE2D5"),
        ["Border"] = ("#332A23", "#E0D3C2"),
        ["BorderStrong"] = ("#4B3B2F", "#C8B6A2"),
        ["Text"] = ("#F1E8DE", "#2A2119"),
        ["TextMuted"] = ("#B4A697", "#6D5C4B"),
        ["TextDim"] = ("#84786B", "#9A8975"),
        ["Accent"] = ("#D97742", "#C2672F"),
        ["AccentHover"] = ("#E58950", "#D0773B"),
        ["AccentPressed"] = ("#C46636", "#A8571F"),
        ["AccentSoft"] = ("#33D97742", "#33C2672F"),
        ["AccentGhost"] = ("#1FD97742", "#26C2672F"),
        ["Success"] = ("#8FBF6F", "#557F35"),
        ["SuccessSoft"] = ("#268FBF6F", "#26557F35"),
        ["Warning"] = ("#E0B45C", "#A8761A"),
        ["Danger"] = ("#D35B45", "#B04432"),
        ["DangerSoft"] = ("#33D35B45", "#33B04432"),
        ["Info"] = ("#7FA8C9", "#3F6F94"),
        ["InfoSoft"] = ("#227FA8C9", "#223F6F94"),
        ["LmlAccent"] = ("#E0A84C", "#A8721C"),
        ["LmlSoft"] = ("#26E0A84C", "#26A8721C"),
        ["AsiAccent"] = ("#8FB6D6", "#3F6F94"),
        ["AsiSoft"] = ("#227FA8C9", "#223F6F94"),
        ["ChipBg"] = ("#1AFFFFFF", "#14000000"),
        ["HoverOverlay"] = ("#12FFFFFF", "#0F000000"),
        ["InkOnAccent"] = ("#1B120B", "#FFF8F0"),
        ["ScrollThumb"] = ("#55473A", "#CDBCA9"),
        ["ScrollThumbHover"] = ("#7A6450", "#B9A48D"),
        ["ScrollThumbDrag"] = ("#8C7259", "#A78F76"),
        ["CheckBoxBg"] = ("#10FFFFFF", "#0C000000"),
        ["CheckBoxBorder"] = ("#6B5A4B", "#B39C84"),
        ["OverlayHover"] = ("#14FFFFFF", "#10000000"),
        ["OverlayPressed"] = ("#22000000", "#1C000000"),
        ["BadgeBorder"] = ("#4DD97742", "#4DC2672F"),
        ["DangerBorder"] = ("#4DD35B45", "#4DB04432"),
        ["CategoryAccent"] = ("#C9A76A", "#96701F"),
        ["SoftAll"] = ("#26D97742", "#26C2672F"),
        ["SoftLml"] = ("#26E0A84C", "#26A8721C"),
        ["SoftAsi"] = ("#228FB6D6", "#223F6F94"),
        ["SoftDanger"] = ("#26D35B45", "#26B04432"),
        ["SoftMuted"] = ("#1AFFFFFF", "#12000000"),
        ["SoftCategory"] = ("#1FC9A76A", "#1FA8721C")
    };

    public static void Apply(AppTheme theme)
    {
        var resources = Application.Current?.Resources;
        if (resources != null)
        {
            var target = resources.MergedDictionaries.FirstOrDefault() ?? resources;
            foreach (var (key, colors) in Palette)
            {
                var hex = theme == AppTheme.Light ? colors.Light : colors.Dark;
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                BrushKeys.AddOrUpdate(brush, key);
                target[key] = brush;
            }
        }

        Current = theme;
        Changed?.Invoke();
    }

    public static Brush GetBrush(string key)
    {
        if (Application.Current?.TryFindResource(key) is Brush brush) return brush;
        return Brushes.Transparent;
    }

    public static string? GetKey(Brush brush) =>
        BrushKeys.TryGetValue(brush, out var key) ? key : null;
}
