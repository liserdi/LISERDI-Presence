using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace Liserdi.Presence.App;

internal static class ThemePalette
{
    public const string DefaultPresetId = "classic-holiday";

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Palettes =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["classic-holiday"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["WindowBrush"] = "#FAFCFA",
                ["SurfaceBrush"] = "#FFFFFF",
                ["SurfaceSubtleBrush"] = "#F8FBF8",
                ["SidebarBrush"] = "#F3F7F4",
                ["BorderBrush"] = "#E2EAE3",
                ["PrimaryTextBrush"] = "#26332B",
                ["SecondaryTextBrush"] = "#526158",
                ["MutedBrush"] = "#7C8980",
                ["AccentBrush"] = "#176B3A",
                ["AccentHoverBrush"] = "#104F2D",
                ["AccentSoftBrush"] = "#E5F3E9",
                ["HoverBrush"] = "#F0F7F2",
                ["ButtonHoverBorderBrush"] = "#CAD6CB",
                ["ButtonPressedBrush"] = "#E9EDE7",
                ["TextSelectionBrush"] = "#B9D0B5",
                ["TabSelectedBorderBrush"] = "#D8E5D7",
                ["TabHoverBrush"] = "#EEF1EA",
                ["HolidayRedBrush"] = "#CF263D",
                ["HolidayGreenBrush"] = "#187A42",
                ["HolidayWhiteBrush"] = "#FFFFFF",
                ["HolidayWireBrush"] = "#285B3C",
                ["HolidayBulbOutlineBrush"] = "#FFFFFF",
                ["HolidayBulbLightOutlineBrush"] = "#91BD9D",
                ["HolidaySnowBrush"] = "#A9C6B2",
                ["HolidaySnowHighlightBrush"] = "#FFFFFF",
                ["HolidayRedGlowColor"] = "#CF263D",
                ["HolidayGreenGlowColor"] = "#187A42"
            },
            ["frosty-winter"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["WindowBrush"] = "#F3F8FC",
                ["SurfaceBrush"] = "#FFFFFF",
                ["SurfaceSubtleBrush"] = "#F6FAFE",
                ["SidebarBrush"] = "#EAF2F9",
                ["BorderBrush"] = "#D9E6F1",
                ["PrimaryTextBrush"] = "#22374C",
                ["SecondaryTextBrush"] = "#536B83",
                ["MutedBrush"] = "#7C91A7",
                ["AccentBrush"] = "#2475A6",
                ["AccentHoverBrush"] = "#185B87",
                ["AccentSoftBrush"] = "#DCEFFA",
                ["HoverBrush"] = "#EEF7FC",
                ["ButtonHoverBorderBrush"] = "#CADDEB",
                ["ButtonPressedBrush"] = "#E7F0F6",
                ["TextSelectionBrush"] = "#B8D8EB",
                ["TabSelectedBorderBrush"] = "#C9DDEB",
                ["TabHoverBrush"] = "#EDF5FA",
                ["HolidayRedBrush"] = "#287DBA",
                ["HolidayGreenBrush"] = "#6DC5E8",
                ["HolidayWhiteBrush"] = "#FFFFFF",
                ["HolidayWireBrush"] = "#385D7F",
                ["HolidayBulbOutlineBrush"] = "#EAF7FF",
                ["HolidayBulbLightOutlineBrush"] = "#82B6D2",
                ["HolidaySnowBrush"] = "#AED5EA",
                ["HolidaySnowHighlightBrush"] = "#FFFFFF",
                ["HolidayRedGlowColor"] = "#287DBA",
                ["HolidayGreenGlowColor"] = "#6DC5E8"
            },
            ["golden-christmas"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["WindowBrush"] = "#FBF7EE",
                ["SurfaceBrush"] = "#FFFCF5",
                ["SurfaceSubtleBrush"] = "#F7F0E2",
                ["SidebarBrush"] = "#F1E5D1",
                ["BorderBrush"] = "#E2D2B7",
                ["PrimaryTextBrush"] = "#3D3024",
                ["SecondaryTextBrush"] = "#6C5944",
                ["MutedBrush"] = "#917E67",
                ["AccentBrush"] = "#A56A1D",
                ["AccentHoverBrush"] = "#805014",
                ["AccentSoftBrush"] = "#F3E5C8",
                ["HoverBrush"] = "#F9F0E0",
                ["ButtonHoverBorderBrush"] = "#E0CFAD",
                ["ButtonPressedBrush"] = "#F1E5D2",
                ["TextSelectionBrush"] = "#E8D0A2",
                ["TabSelectedBorderBrush"] = "#E5D4B6",
                ["TabHoverBrush"] = "#F6EEDD",
                ["HolidayRedBrush"] = "#B92F36",
                ["HolidayGreenBrush"] = "#C99A3C",
                ["HolidayWhiteBrush"] = "#FFF8E8",
                ["HolidayWireBrush"] = "#78613E",
                ["HolidayBulbOutlineBrush"] = "#FFF8E8",
                ["HolidayBulbLightOutlineBrush"] = "#D5AD62",
                ["HolidaySnowBrush"] = "#EBD9B6",
                ["HolidaySnowHighlightBrush"] = "#FFFDF6",
                ["HolidayRedGlowColor"] = "#B92F36",
                ["HolidayGreenGlowColor"] = "#C99A3C"
            }
        };

    public static string NormalizePresetId(string? presetId) =>
        !string.IsNullOrWhiteSpace(presetId) && Palettes.ContainsKey(presetId)
            ? presetId
            : DefaultPresetId;

    public static void Apply(ResourceDictionary resources, string? presetId)
    {
        ArgumentNullException.ThrowIfNull(resources);

        var selected = Palettes[NormalizePresetId(presetId)];
        foreach (var (key, hexColor) in selected)
        {
            var color = ParseColor(hexColor);
            resources[key] = key.EndsWith("GlowColor", StringComparison.Ordinal)
                ? color
                : new SolidColorBrush(color);
        }
    }

    private static MediaColor ParseColor(string hexColor)
    {
        var value = hexColor.TrimStart('#');
        return MediaColor.FromRgb(
            byte.Parse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(value[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(value[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }
}
