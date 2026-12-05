using LightMail.Core.Theming;

namespace LightMail.Infrastructure.Theming;

public static class BuiltInThemePresets
{
    public static IReadOnlyList<ThemePackage> CreateAll() =>
    [
        CreateWindows11Dark(),
        CreateWindows11Light(),
        CreateMidnightOled(),
        CreateCompactPowerUser(),
        CreateWarmPaper()
    ];

    public static ThemePackage CreateWindows11Dark() => new()
    {
        SchemaVersion = ThemePackage.CurrentSchemaVersion,
        Scope = ThemeExportScope.Full,
        Metadata = new ThemeMetadata
        {
            Id = "win11-mica-dark",
            Name = "Windows 11 Mica Dark",
            Author = "LightMail",
            Description = "Native Windows 11 Fluent dark theme with translucent Mica backdrop and balanced spacing.",
            Version = "1.0.0",
            Tags = ["windows11", "mica", "dark", "default"],
            IsBuiltIn = true
        },
        BaseTheme = BaseThemeMode.Dark,
        Backdrop = new BackdropSettings { Material = BackdropMaterial.Mica, TintOpacity = 0.0 },
        Palette = new ThemePalette
        {
            UseSystemAccent = false,
            Accent = "#4CC2FF",
            WindowBackground = "#202020",
            TitleBarBackground = "#00000000",
            SidebarBackground = "#14FFFFFF",
            ListBackground = "#0DFFFFFF",
            ReadingPaneBackground = "#CC272727",
            CardBackground = "#18FFFFFF",
            SelectionBackground = "#2E4CC2FF",
            HoverBackground = "#12FFFFFF",
            Border = "#1FFFFFFF",
            TextPrimary = "#F3F3F3",
            TextSecondary = "#A6A6A6",
            UnreadIndicator = "#4CC2FF",
            CloseButtonHover = "#C42B1C"
        },
        Typography = new TypographySettings
        {
            UiFontFamily = "Segoe UI Variable Text",
            UiScale = 1.0,
            ReaderFontFamily = "Segoe UI Variable Text",
            ReaderFontSize = 14
        },
        Geometry = new GeometrySettings
        {
            Density = DensityMode.Comfortable,
            CornerRadius = 8,
            BorderThickness = 1
        },
        Chrome = new ChromeSettings
        {
            HideNativeTitleBar = true,
            TitleBarHeight = 40,
            WindowControlsStyle = WindowControlsStyle.Windows11,
            WindowControlsPosition = WindowControlsPosition.Right,
            ShowAppIcon = true,
            ShowAppTitle = true,
            ShowSearchInTitleBar = true,
            ShowQuickActionsInTitleBar = true
        },
        Layout = new LayoutSettings
        {
            ReadingPanePosition = ReadingPanePosition.Right,
            MessageRowStyle = MessageRowStyle.TwoLine,
            ShowAvatars = true,
            ShowHoverActions = true,
            SidebarMode = SidebarMode.Expanded
        }
    };

    public static ThemePackage CreateWindows11Light() => new()
    {
        SchemaVersion = ThemePackage.CurrentSchemaVersion,
        Scope = ThemeExportScope.Full,
        Metadata = new ThemeMetadata
        {
            Id = "win11-mica-light",
            Name = "Windows 11 Mica Light",
            Author = "LightMail",
            Description = "Clean daylight Windows 11 Fluent aesthetic with crisp white reading cards and Mica depth.",
            Version = "1.0.0",
            Tags = ["windows11", "mica", "light"],
            IsBuiltIn = true
        },
        BaseTheme = BaseThemeMode.Light,
        Backdrop = new BackdropSettings { Material = BackdropMaterial.Mica, TintOpacity = 0.0 },
        Palette = new ThemePalette
        {
            UseSystemAccent = false,
            Accent = "#0067C0",
            WindowBackground = "#F3F3F3",
            TitleBarBackground = "#00000000",
            SidebarBackground = "#99F7F7F7",
            ListBackground = "#CCFFFFFF",
            ReadingPaneBackground = "#F5FFFFFF",
            CardBackground = "#FFFFFFFF",
            SelectionBackground = "#1F0067C0",
            HoverBackground = "#0F000000",
            Border = "#1A000000",
            TextPrimary = "#1A1A1A",
            TextSecondary = "#5E5E5E",
            UnreadIndicator = "#0067C0",
            CloseButtonHover = "#C42B1C"
        },
        Typography = new TypographySettings
        {
            UiFontFamily = "Segoe UI Variable Text",
            UiScale = 1.0,
            ReaderFontFamily = "Segoe UI Variable Text",
            ReaderFontSize = 14
        },
        Geometry = new GeometrySettings
        {
            Density = DensityMode.Comfortable,
            CornerRadius = 8,
            BorderThickness = 1
        },
        Chrome = new ChromeSettings
        {
            HideNativeTitleBar = true,
            TitleBarHeight = 40,
            WindowControlsStyle = WindowControlsStyle.Windows11,
            WindowControlsPosition = WindowControlsPosition.Right,
            ShowAppIcon = true,
            ShowAppTitle = true,
            ShowSearchInTitleBar = true,
            ShowQuickActionsInTitleBar = true
        },
        Layout = new LayoutSettings
        {
            ReadingPanePosition = ReadingPanePosition.Right,
            MessageRowStyle = MessageRowStyle.TwoLine,
            ShowAvatars = true,
            ShowHoverActions = true,
            SidebarMode = SidebarMode.Expanded
        }
    };

    public static ThemePackage CreateMidnightOled() => new()
    {
        SchemaVersion = ThemePackage.CurrentSchemaVersion,
        Scope = ThemeExportScope.Full,
        Metadata = new ThemeMetadata
        {
            Id = "midnight-oled",
            Name = "Midnight OLED",
            Author = "LightMail",
            Description = "Ultra-low-glare deep obsidian surfaces with crisp borders and zero backdrop overhead.",
            Version = "1.0.0",
            Tags = ["oled", "dark", "minimal"],
            IsBuiltIn = true
        },
        BaseTheme = BaseThemeMode.Dark,
        Backdrop = new BackdropSettings { Material = BackdropMaterial.None, TintOpacity = 1.0 },
        Palette = new ThemePalette
        {
            UseSystemAccent = false,
            Accent = "#818CF8",
            WindowBackground = "#090B0E",
            TitleBarBackground = "#090B0E",
            SidebarBackground = "#0E1117",
            ListBackground = "#0B0E14",
            ReadingPaneBackground = "#11151D",
            CardBackground = "#161B26",
            SelectionBackground = "#2D818CF8",
            HoverBackground = "#14FFFFFF",
            Border = "#24FFFFFF",
            TextPrimary = "#F8FAFC",
            TextSecondary = "#94A3B8",
            UnreadIndicator = "#818CF8",
            CloseButtonHover = "#EF4444"
        },
        Typography = new TypographySettings
        {
            UiFontFamily = "Segoe UI Variable Text",
            UiScale = 1.0,
            ReaderFontFamily = "Segoe UI Variable Text",
            ReaderFontSize = 14
        },
        Geometry = new GeometrySettings
        {
            Density = DensityMode.Comfortable,
            CornerRadius = 10,
            BorderThickness = 1
        },
        Chrome = new ChromeSettings
        {
            HideNativeTitleBar = true,
            TitleBarHeight = 38,
            WindowControlsStyle = WindowControlsStyle.MinimalDots,
            WindowControlsPosition = WindowControlsPosition.Right,
            ShowAppIcon = true,
            ShowAppTitle = true,
            ShowSearchInTitleBar = true,
            ShowQuickActionsInTitleBar = true
        },
        Layout = new LayoutSettings
        {
            ReadingPanePosition = ReadingPanePosition.Right,
            MessageRowStyle = MessageRowStyle.TwoLine,
            ShowAvatars = true,
            ShowHoverActions = true,
            SidebarMode = SidebarMode.Expanded
        }
    };

    public static ThemePackage CreateCompactPowerUser() => new()
    {
        SchemaVersion = ThemePackage.CurrentSchemaVersion,
        Scope = ThemeExportScope.Full,
        Metadata = new ThemeMetadata
        {
            Id = "compact-power-user",
            Name = "Compact Power User",
            Author = "LightMail",
            Description = "High-density inbox with slim 34px custom header, 1-line rows, and crisp 4px geometry.",
            Version = "1.0.0",
            Tags = ["compact", "productivity", "dark"],
            IsBuiltIn = true
        },
        BaseTheme = BaseThemeMode.Dark,
        Backdrop = new BackdropSettings { Material = BackdropMaterial.MicaAlt, TintOpacity = 0.20 },
        Palette = new ThemePalette
        {
            UseSystemAccent = false,
            Accent = "#2DD4BF",
            WindowBackground = "#16191D",
            TitleBarBackground = "#00000000",
            SidebarBackground = "#18FFFFFF",
            ListBackground = "#10FFFFFF",
            ReadingPaneBackground = "#E01C2026",
            CardBackground = "#1EFFFFFF",
            SelectionBackground = "#2A2DD4BF",
            HoverBackground = "#14FFFFFF",
            Border = "#26FFFFFF",
            TextPrimary = "#F1F5F9",
            TextSecondary = "#94A3B8",
            UnreadIndicator = "#2DD4BF",
            CloseButtonHover = "#E11D48"
        },
        Typography = new TypographySettings
        {
            UiFontFamily = "Segoe UI Variable Small",
            UiScale = 0.94,
            ReaderFontFamily = "Segoe UI Variable Text",
            ReaderFontSize = 13.5
        },
        Geometry = new GeometrySettings
        {
            Density = DensityMode.Compact,
            CornerRadius = 4,
            BorderThickness = 1
        },
        Chrome = new ChromeSettings
        {
            HideNativeTitleBar = true,
            TitleBarHeight = 34,
            WindowControlsStyle = WindowControlsStyle.TrafficLights,
            WindowControlsPosition = WindowControlsPosition.Left,
            ShowAppIcon = false,
            ShowAppTitle = true,
            ShowSearchInTitleBar = true,
            ShowQuickActionsInTitleBar = true
        },
        Layout = new LayoutSettings
        {
            ReadingPanePosition = ReadingPanePosition.Right,
            MessageRowStyle = MessageRowStyle.OneLine,
            ShowAvatars = false,
            ShowHoverActions = true,
            SidebarMode = SidebarMode.CompactRail
        }
    };

    public static ThemePackage CreateWarmPaper() => new()
    {
        SchemaVersion = ThemePackage.CurrentSchemaVersion,
        Scope = ThemeExportScope.Full,
        Metadata = new ThemeMetadata
        {
            Id = "warm-paper",
            Name = "Warm Paper",
            Author = "LightMail",
            Description = "Soft sepia-tinted paper surfaces built for fatigue-free long reading sessions.",
            Version = "1.0.0",
            Tags = ["light", "warm", "reading"],
            IsBuiltIn = true
        },
        BaseTheme = BaseThemeMode.Light,
        Backdrop = new BackdropSettings { Material = BackdropMaterial.None, TintOpacity = 1.0 },
        Palette = new ThemePalette
        {
            UseSystemAccent = false,
            Accent = "#C25E28",
            WindowBackground = "#F5EFE6",
            TitleBarBackground = "#EFE7DC",
            SidebarBackground = "#EDE4D8",
            ListBackground = "#F8F3EC",
            ReadingPaneBackground = "#FCF9F4",
            CardBackground = "#FFFDF9",
            SelectionBackground = "#24C25E28",
            HoverBackground = "#12423426",
            Border = "#22423426",
            TextPrimary = "#2B241D",
            TextSecondary = "#6F6254",
            UnreadIndicator = "#C25E28",
            CloseButtonHover = "#B91C1C"
        },
        Typography = new TypographySettings
        {
            UiFontFamily = "Segoe UI Variable Text",
            UiScale = 1.02,
            ReaderFontFamily = "Georgia",
            ReaderFontSize = 15
        },
        Geometry = new GeometrySettings
        {
            Density = DensityMode.Spacious,
            CornerRadius = 10,
            BorderThickness = 1
        },
        Chrome = new ChromeSettings
        {
            HideNativeTitleBar = true,
            TitleBarHeight = 42,
            WindowControlsStyle = WindowControlsStyle.OutlineSquare,
            WindowControlsPosition = WindowControlsPosition.Right,
            ShowAppIcon = true,
            ShowAppTitle = true,
            ShowSearchInTitleBar = true,
            ShowQuickActionsInTitleBar = true
        },
        Layout = new LayoutSettings
        {
            ReadingPanePosition = ReadingPanePosition.Right,
            MessageRowStyle = MessageRowStyle.ThreeLine,
            ShowAvatars = true,
            ShowHoverActions = true,
            SidebarMode = SidebarMode.Expanded
        }
    };
}
