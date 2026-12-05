using System.Text.Json.Serialization;

namespace LightMail.Core.Theming;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BaseThemeMode
{
    System,
    Light,
    Dark
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BackdropMaterial
{
    Mica,
    MicaAlt,
    Acrylic,
    Tabbed,
    None
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DensityMode
{
    Compact,
    Comfortable,
    Spacious
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WindowControlsStyle
{
    Windows11,
    MinimalDots,
    TrafficLights,
    OutlineSquare
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WindowControlsPosition
{
    Right,
    Left
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReadingPanePosition
{
    Right,
    Bottom,
    Hidden
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MessageRowStyle
{
    OneLine,
    TwoLine,
    ThreeLine
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SidebarMode
{
    Expanded,
    CompactRail
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ThemeExportScope
{
    Full,
    ColorsAndBackdrop,
    LayoutAndChrome
}

public sealed class ThemeMetadata
{
    public string Id { get; set; } = "custom-theme";
    public string Name { get; set; } = "Custom Theme";
    public string Author { get; set; } = "User";
    public string Description { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public List<string> Tags { get; set; } = [];

    [JsonIgnore]
    public bool IsBuiltIn { get; set; }

    public ThemeMetadata Clone() => new()
    {
        Id = Id,
        Name = Name,
        Author = Author,
        Description = Description,
        Version = Version,
        Tags = [.. Tags],
        IsBuiltIn = IsBuiltIn
    };
}

public sealed class BackdropSettings
{
    public BackdropMaterial Material { get; set; } = BackdropMaterial.Mica;
    public double TintOpacity { get; set; } = 0.0;
    public bool UseGradientBackground { get; set; }
    public string GradientStartHex { get; set; } = "#1E293B";
    public string GradientEndHex { get; set; } = "#0F172A";
    public double GradientAngle { get; set; } = 135.0;
    public string WallpaperImagePath { get; set; } = string.Empty;
    public double WallpaperBlurRadius { get; set; } = 12.0;
    public double WallpaperDimOpacity { get; set; } = 0.35;

    public BackdropSettings Clone() => new()
    {
        Material = Material,
        TintOpacity = TintOpacity,
        UseGradientBackground = UseGradientBackground,
        GradientStartHex = GradientStartHex,
        GradientEndHex = GradientEndHex,
        GradientAngle = GradientAngle,
        WallpaperImagePath = WallpaperImagePath,
        WallpaperBlurRadius = WallpaperBlurRadius,
        WallpaperDimOpacity = WallpaperDimOpacity
    };
}

public sealed class ThemePalette
{
    public bool UseSystemAccent { get; set; } = false;
    public string Accent { get; set; } = "#38BDF8";
    public string WindowBackground { get; set; } = "#181A1F";
    public string TitleBarBackground { get; set; } = "#00000000";
    public string SidebarBackground { get; set; } = "#14FFFFFF";
    public string ListBackground { get; set; } = "#0CFFFFFF";
    public string ReadingPaneBackground { get; set; } = "#CC1E2127";
    public string CardBackground { get; set; } = "#1AFFFFFF";
    public string SelectionBackground { get; set; } = "#2E38BDF8";
    public string HoverBackground { get; set; } = "#16FFFFFF";
    public string Border { get; set; } = "#22FFFFFF";
    public string TextPrimary { get; set; } = "#F3F4F6";
    public string TextSecondary { get; set; } = "#9CA3AF";
    public string UnreadIndicator { get; set; } = "#38BDF8";
    public string CloseButtonHover { get; set; } = "#E81123";

    public ThemePalette Clone() => new()
    {
        UseSystemAccent = UseSystemAccent,
        Accent = Accent,
        WindowBackground = WindowBackground,
        TitleBarBackground = TitleBarBackground,
        SidebarBackground = SidebarBackground,
        ListBackground = ListBackground,
        ReadingPaneBackground = ReadingPaneBackground,
        CardBackground = CardBackground,
        SelectionBackground = SelectionBackground,
        HoverBackground = HoverBackground,
        Border = Border,
        TextPrimary = TextPrimary,
        TextSecondary = TextSecondary,
        UnreadIndicator = UnreadIndicator,
        CloseButtonHover = CloseButtonHover
    };
}

public sealed class TypographySettings
{
    public string UiFontFamily { get; set; } = "Segoe UI Variable Text";
    public double UiScale { get; set; } = 1.0;
    public string ReaderFontFamily { get; set; } = "Segoe UI Variable Text";
    public double ReaderFontSize { get; set; } = 14.0;

    public TypographySettings Clone() => new()
    {
        UiFontFamily = UiFontFamily,
        UiScale = UiScale,
        ReaderFontFamily = ReaderFontFamily,
        ReaderFontSize = ReaderFontSize
    };
}

public sealed class GeometrySettings
{
    public DensityMode Density { get; set; } = DensityMode.Comfortable;
    public double CornerRadius { get; set; } = 8.0;
    public double BorderThickness { get; set; } = 1.0;

    public GeometrySettings Clone() => new()
    {
        Density = Density,
        CornerRadius = CornerRadius,
        BorderThickness = BorderThickness
    };
}

public sealed class ChromeSettings
{
    public bool HideNativeTitleBar { get; set; } = true;
    public double TitleBarHeight { get; set; } = 40.0;
    public string CustomAppTitle { get; set; } = "LightMail";
    public WindowControlsStyle WindowControlsStyle { get; set; } = WindowControlsStyle.Windows11;
    public WindowControlsPosition WindowControlsPosition { get; set; } = WindowControlsPosition.Right;
    public bool ShowAppIcon { get; set; } = true;
    public bool ShowAppTitle { get; set; } = true;
    public bool ShowSearchInTitleBar { get; set; } = true;
    public bool ShowQuickActionsInTitleBar { get; set; } = true;

    public ChromeSettings Clone() => new()
    {
        HideNativeTitleBar = HideNativeTitleBar,
        TitleBarHeight = TitleBarHeight,
        CustomAppTitle = CustomAppTitle,
        WindowControlsStyle = WindowControlsStyle,
        WindowControlsPosition = WindowControlsPosition,
        ShowAppIcon = ShowAppIcon,
        ShowAppTitle = ShowAppTitle,
        ShowSearchInTitleBar = ShowSearchInTitleBar,
        ShowQuickActionsInTitleBar = ShowQuickActionsInTitleBar
    };
}

public sealed class LayoutSettings
{
    public ReadingPanePosition ReadingPanePosition { get; set; } = ReadingPanePosition.Right;
    public MessageRowStyle MessageRowStyle { get; set; } = MessageRowStyle.TwoLine;
    public bool ShowAvatars { get; set; } = true;
    public bool ShowHoverActions { get; set; } = true;
    public SidebarMode SidebarMode { get; set; } = SidebarMode.Expanded;

    public LayoutSettings Clone() => new()
    {
        ReadingPanePosition = ReadingPanePosition,
        MessageRowStyle = MessageRowStyle,
        ShowAvatars = ShowAvatars,
        ShowHoverActions = ShowHoverActions,
        SidebarMode = SidebarMode
    };
}

public sealed class ThemePackage
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public ThemeExportScope Scope { get; set; } = ThemeExportScope.Full;
    public ThemeMetadata Metadata { get; set; } = new();
    public BaseThemeMode BaseTheme { get; set; } = BaseThemeMode.Dark;
    public BackdropSettings Backdrop { get; set; } = new();
    public ThemePalette Palette { get; set; } = new();
    public TypographySettings Typography { get; set; } = new();
    public GeometrySettings Geometry { get; set; } = new();
    public ChromeSettings Chrome { get; set; } = new();
    public LayoutSettings Layout { get; set; } = new();

    public ThemePackage Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        Scope = Scope,
        Metadata = Metadata.Clone(),
        BaseTheme = BaseTheme,
        Backdrop = Backdrop.Clone(),
        Palette = Palette.Clone(),
        Typography = Typography.Clone(),
        Geometry = Geometry.Clone(),
        Chrome = Chrome.Clone(),
        Layout = Layout.Clone()
    };
}
