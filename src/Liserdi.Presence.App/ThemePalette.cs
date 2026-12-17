using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace Liserdi.Presence.App;

internal static class ThemePalette
{
    public const string DefaultPresetId = "classic-holiday";

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Palettes =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["day"] = Palette(
                ("WindowBrush", "#F5F8F8"), ("WindowGradientMid", "#EAF2F0"), ("WindowGradientEnd", "#DCE9EA"),
                ("SurfaceBrush", "#FFFFFF"), ("SurfaceGradientEnd", "#F3F8F8"),
                ("SurfaceSubtleBrush", "#EEF4F4"), ("SurfaceSubtleGradientEnd", "#E5EFF0"),
                ("SidebarBrush", "#E7F0F0"), ("SidebarGradientEnd", "#DDE9EA"),
                ("BorderBrush", "#D5E1E2"),
                ("PrimaryTextBrush", "#253545"), ("SecondaryTextBrush", "#526878"), ("MutedBrush", "#526B74"),
                ("AccentBrush", "#287E8D"), ("AccentHoverBrush", "#1C6573"), ("AccentSoftBrush", "#D9EFF0"),
                ("AccentButtonGradientEnd", "#145D6C"),
                ("AccentButtonTextBrush", "#FFFFFF"),
                ("StatusSuccessBrush", "#277A59"), ("StatusErrorBrush", "#A52F3B"),
                ("StatusNeutralBrush", "#526B74"), ("StatusPendingBrush", "#8A5A0B"),
                ("HoverBrush", "#E6F4F3"), ("ButtonHoverBorderBrush", "#BCD6D8"), ("ButtonPressedBrush", "#CDE5E6"),
                ("TextSelectionBrush", "#A9D4D9"), ("TabSelectedBorderBrush", "#BBD6D8"), ("TabHoverBrush", "#DCEBEB"),
                ("HolidayRedBrush", "#D45B68"), ("HolidayGreenBrush", "#3E9A86"), ("HolidayWhiteBrush", "#FFFFFF"),
                ("HolidayWireBrush", "#487A78"), ("HolidayBulbOutlineBrush", "#FFFFFF"),
                ("HolidayBulbLightOutlineBrush", "#6BA99F"), ("HolidaySnowBrush", "#A6C8CA"),
                ("HolidaySnowHighlightBrush", "#FFFFFF"), ("HolidayRedGlowColor", "#D45B68"),
                ("HolidayGreenGlowColor", "#3E9A86"),
                ("TextureColor", "#4C6870"), ("GlowColor", "#B4DCDD"),
                ("GlowSecondaryColor", "#D6C6E9"), ("ShadowColor", "#547780")),

            ["night"] = Palette(
                ("WindowBrush", "#0B1220"), ("WindowGradientMid", "#101B2B"), ("WindowGradientEnd", "#1B2B3D"),
                ("SurfaceBrush", "#172436"), ("SurfaceGradientEnd", "#1D3044"),
                ("SurfaceSubtleBrush", "#1C2B3E"), ("SurfaceSubtleGradientEnd", "#23384C"),
                ("SidebarBrush", "#101D2D"), ("SidebarGradientEnd", "#192C3E"),
                ("BorderBrush", "#30445A"),
                ("PrimaryTextBrush", "#ECF3FA"), ("SecondaryTextBrush", "#B6C8DA"), ("MutedBrush", "#A7BBD0"),
                ("AccentBrush", "#78D8C5"), ("AccentHoverBrush", "#98E5D7"), ("AccentSoftBrush", "#21434A"),
                ("AccentButtonGradientEnd", "#37A99C"),
                ("AccentButtonTextBrush", "#08232C"),
                ("StatusSuccessBrush", "#7CE4B8"), ("StatusErrorBrush", "#FF9BA5"),
                ("StatusNeutralBrush", "#A7BBD0"), ("StatusPendingBrush", "#F1CE82"),
                ("HoverBrush", "#263D50"), ("ButtonHoverBorderBrush", "#426174"), ("ButtonPressedBrush", "#2C4C5B"),
                ("TextSelectionBrush", "#3A6571"), ("TabSelectedBorderBrush", "#355568"), ("TabHoverBrush", "#24384B"),
                ("HolidayRedBrush", "#FF8A91"), ("HolidayGreenBrush", "#78D8C5"), ("HolidayWhiteBrush", "#D9EAF5"),
                ("HolidayWireBrush", "#668CA4"), ("HolidayBulbOutlineBrush", "#25394C"),
                ("HolidayBulbLightOutlineBrush", "#80B8C8"), ("HolidaySnowBrush", "#8FB8D0"),
                ("HolidaySnowHighlightBrush", "#E1F2FF"), ("HolidayRedGlowColor", "#FF7187"),
                ("HolidayGreenGlowColor", "#70DCC4"),
                ("TextureColor", "#B9D6E8"), ("GlowColor", "#2C7486"),
                ("GlowSecondaryColor", "#45356E"), ("ShadowColor", "#020814")),

            ["classic-holiday"] = Palette(
                ("WindowBrush", "#F6F8F4"), ("WindowGradientMid", "#EEF3EA"), ("WindowGradientEnd", "#E1EADF"),
                ("SurfaceBrush", "#FFFFFF"), ("SurfaceGradientEnd", "#F7FAF6"),
                ("SurfaceSubtleBrush", "#F1F6F0"), ("SurfaceSubtleGradientEnd", "#E7F0E7"),
                ("SidebarBrush", "#EAF2EA"), ("SidebarGradientEnd", "#DDE9DF"),
                ("BorderBrush", "#D8E4D9"),
                ("PrimaryTextBrush", "#26372D"), ("SecondaryTextBrush", "#52675A"), ("MutedBrush", "#5B6F60"),
                ("AccentBrush", "#176B3A"), ("AccentHoverBrush", "#104F2D"), ("AccentSoftBrush", "#E0F0E4"),
                ("AccentButtonGradientEnd", "#0B4D2A"),
                ("AccentButtonTextBrush", "#FFFFFF"),
                ("StatusSuccessBrush", "#226C43"), ("StatusErrorBrush", "#A12637"),
                ("StatusNeutralBrush", "#5B6F60"), ("StatusPendingBrush", "#88570B"),
                ("HoverBrush", "#EAF4EC"), ("ButtonHoverBorderBrush", "#C5D8C9"), ("ButtonPressedBrush", "#DCE9DD"),
                ("TextSelectionBrush", "#B9D0B5"), ("TabSelectedBorderBrush", "#C9DDCB"), ("TabHoverBrush", "#E5EFE6"),
                ("HolidayRedBrush", "#CF263D"), ("HolidayGreenBrush", "#187A42"), ("HolidayWhiteBrush", "#FFFFFF"),
                ("HolidayWireBrush", "#285B3C"), ("HolidayBulbOutlineBrush", "#FFFFFF"),
                ("HolidayBulbLightOutlineBrush", "#91BD9D"), ("HolidaySnowBrush", "#A9C6B2"),
                ("HolidaySnowHighlightBrush", "#FFFFFF"), ("HolidayRedGlowColor", "#CF263D"),
                ("HolidayGreenGlowColor", "#187A42"),
                ("TextureColor", "#62816B"), ("GlowColor", "#B8D9C0"),
                ("GlowSecondaryColor", "#E7C6C9"), ("ShadowColor", "#355B40")),

            ["frosty-winter"] = Palette(
                ("WindowBrush", "#F1F7FC"), ("WindowGradientMid", "#E5F1F9"), ("WindowGradientEnd", "#D4E7F2"),
                ("SurfaceBrush", "#FFFFFF"), ("SurfaceGradientEnd", "#F3F9FD"),
                ("SurfaceSubtleBrush", "#EDF5FB"), ("SurfaceSubtleGradientEnd", "#E0EDF7"),
                ("SidebarBrush", "#E5F0F8"), ("SidebarGradientEnd", "#D6E7F3"),
                ("BorderBrush", "#D0E1ED"),
                ("PrimaryTextBrush", "#21384C"), ("SecondaryTextBrush", "#536E85"), ("MutedBrush", "#526B80"),
                ("AccentBrush", "#2475A6"), ("AccentHoverBrush", "#185B87"), ("AccentSoftBrush", "#DCEFFA"),
                ("AccentButtonGradientEnd", "#164F7C"),
                ("AccentButtonTextBrush", "#FFFFFF"),
                ("StatusSuccessBrush", "#1E765B"), ("StatusErrorBrush", "#A32D3D"),
                ("StatusNeutralBrush", "#526B80"), ("StatusPendingBrush", "#8D5A0A"),
                ("HoverBrush", "#E5F2FA"), ("ButtonHoverBorderBrush", "#BBD5E6"), ("ButtonPressedBrush", "#D3E7F3"),
                ("TextSelectionBrush", "#B8D8EB"), ("TabSelectedBorderBrush", "#C1D9E9"), ("TabHoverBrush", "#E1EDF6"),
                ("HolidayRedBrush", "#287DBA"), ("HolidayGreenBrush", "#6DC5E8"), ("HolidayWhiteBrush", "#FFFFFF"),
                ("HolidayWireBrush", "#385D7F"), ("HolidayBulbOutlineBrush", "#EAF7FF"),
                ("HolidayBulbLightOutlineBrush", "#82B6D2"), ("HolidaySnowBrush", "#AED5EA"),
                ("HolidaySnowHighlightBrush", "#FFFFFF"), ("HolidayRedGlowColor", "#287DBA"),
                ("HolidayGreenGlowColor", "#6DC5E8"),
                ("TextureColor", "#5F91B4"), ("GlowColor", "#B2E1F5"),
                ("GlowSecondaryColor", "#D0DDF4"), ("ShadowColor", "#355A73")),

            ["golden-christmas"] = Palette(
                ("WindowBrush", "#FBF7EE"), ("WindowGradientMid", "#F7EEDC"), ("WindowGradientEnd", "#EADABF"),
                ("SurfaceBrush", "#FFFCF5"), ("SurfaceGradientEnd", "#FAF3E6"),
                ("SurfaceSubtleBrush", "#F7F0E2"), ("SurfaceSubtleGradientEnd", "#F0E4D0"),
                ("SidebarBrush", "#F1E5D1"), ("SidebarGradientEnd", "#E7D6BA"),
                ("BorderBrush", "#E2D2B7"),
                ("PrimaryTextBrush", "#3D3024"), ("SecondaryTextBrush", "#6C5944"), ("MutedBrush", "#715C40"),
                ("AccentBrush", "#A56A1D"), ("AccentHoverBrush", "#805014"), ("AccentSoftBrush", "#F3E5C8"),
                ("AccentButtonGradientEnd", "#78450F"),
                ("AccentButtonTextBrush", "#FFFFFF"),
                ("StatusSuccessBrush", "#4F732F"), ("StatusErrorBrush", "#A12831"),
                ("StatusNeutralBrush", "#715C40"), ("StatusPendingBrush", "#86510A"),
                ("HoverBrush", "#F9F0E0"), ("ButtonHoverBorderBrush", "#DCC8A4"), ("ButtonPressedBrush", "#EBDDCA"),
                ("TextSelectionBrush", "#E8D0A2"), ("TabSelectedBorderBrush", "#E0CBA7"), ("TabHoverBrush", "#F3EAD8"),
                ("HolidayRedBrush", "#B92F36"), ("HolidayGreenBrush", "#C99A3C"), ("HolidayWhiteBrush", "#FFF8E8"),
                ("HolidayWireBrush", "#78613E"), ("HolidayBulbOutlineBrush", "#FFF8E8"),
                ("HolidayBulbLightOutlineBrush", "#D5AD62"), ("HolidaySnowBrush", "#EBD9B6"),
                ("HolidaySnowHighlightBrush", "#FFFDF6"), ("HolidayRedGlowColor", "#B92F36"),
                ("HolidayGreenGlowColor", "#C99A3C"),
                ("TextureColor", "#9A7C48"), ("GlowColor", "#EED7A0"),
                ("GlowSecondaryColor", "#EBC2A4"), ("ShadowColor", "#7C5A31"))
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
            if (IsPaletteMetadata(key))
            {
                continue;
            }

            MediaBrush? brush = key switch
            {
                "WindowBrush" => CreateGradient(hexColor, selected["WindowGradientMid"], selected["WindowGradientEnd"]),
                "SurfaceBrush" => CreateGradient(hexColor, selected["SurfaceGradientEnd"]),
                "SurfaceSubtleBrush" => CreateGradient(hexColor, selected["SurfaceSubtleGradientEnd"]),
                "SidebarBrush" => CreateGradient(hexColor, selected["SidebarGradientEnd"]),
                _ => null
            };

            if (key.EndsWith("GlowColor", StringComparison.Ordinal))
            {
                resources[key] = ParseColor(hexColor);
            }
            else
            {
                resources[key] = brush ?? new SolidColorBrush(ParseColor(hexColor));
            }
        }

        resources["AccentButtonBrush"] = CreateGradient(
            selected["AccentBrush"],
            selected["AccentButtonGradientEnd"],
            vertical: true);
        resources["WindowTextureBrush"] = CreateTextureBrush(selected["TextureColor"]);
        resources["AmbientGlowBrush"] = CreateRadialGlow(selected["GlowColor"]);
        resources["AmbientGlowSecondaryBrush"] = CreateRadialGlow(selected["GlowSecondaryColor"]);
        resources["PanelShadowEffect"] = new DropShadowEffect
        {
            Color = ParseColor(selected["ShadowColor"]),
            BlurRadius = 26,
            ShadowDepth = 5,
            Direction = 270,
            Opacity = 0.19
        };
    }

    private static IReadOnlyDictionary<string, string> Palette(params (string Key, string Value)[] values) =>
        values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static bool IsPaletteMetadata(string key) =>
        key.Contains("Gradient", StringComparison.Ordinal)
        || key is "TextureColor" or "GlowColor" or "GlowSecondaryColor" or "ShadowColor";

    private static LinearGradientBrush CreateGradient(string start, string end, bool vertical = false) =>
        CreateGradient(start, end, end, vertical);

    private static LinearGradientBrush CreateGradient(string start, string middle, string end, bool vertical = false)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new MediaPoint(0, 0),
            EndPoint = vertical ? new MediaPoint(0, 1) : new MediaPoint(1, 1)
        };
        brush.GradientStops.Add(new GradientStop(ParseColor(start), 0));
        if (!string.Equals(middle, end, StringComparison.OrdinalIgnoreCase))
        {
            brush.GradientStops.Add(new GradientStop(ParseColor(middle), 0.56));
        }
        brush.GradientStops.Add(new GradientStop(ParseColor(end), 1));
        return brush;
    }

    private static DrawingBrush CreateTextureBrush(string hexColor)
    {
        var color = ParseColor(hexColor);
        var textureInk = new SolidColorBrush(MediaColor.FromArgb(17, color.R, color.G, color.B));
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(
            null,
            new MediaPen(textureInk, 0.65),
            Geometry.Parse("M 0,28 L 28,0 M -7,7 L 7,-7 M 21,35 L 35,21")));
        drawing.Children.Add(new GeometryDrawing(
            textureInk,
            null,
            new EllipseGeometry(new MediaPoint(7, 7), 0.8, 0.8)));

        return new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 28, 28),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 28, 28),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.Fill
        };
    }

    private static RadialGradientBrush CreateRadialGlow(string hexColor)
    {
        var color = ParseColor(hexColor);
        var glow = MediaColor.FromArgb(52, color.R, color.G, color.B);
        var transparent = MediaColor.FromArgb(0, color.R, color.G, color.B);
        var brush = new RadialGradientBrush
        {
            Center = new MediaPoint(0.5, 0.5),
            GradientOrigin = new MediaPoint(0.32, 0.28),
            RadiusX = 0.78,
            RadiusY = 0.78
        };
        brush.GradientStops.Add(new GradientStop(glow, 0));
        brush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(18, color.R, color.G, color.B), 0.48));
        brush.GradientStops.Add(new GradientStop(transparent, 1));
        return brush;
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