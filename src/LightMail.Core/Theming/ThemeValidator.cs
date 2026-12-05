using System.Text.RegularExpressions;

namespace LightMail.Core.Theming;

public sealed record ThemeValidationResult(
    bool IsValid,
    ThemePackage? Theme,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings)
{
    public static ThemeValidationResult Success(ThemePackage theme, IReadOnlyList<string>? warnings = null) =>
        new(true, theme, [], warnings ?? []);

    public static ThemeValidationResult Failure(params string[] errors) =>
        new(false, null, errors, []);
}

public static partial class ThemeValidator
{
    [GeneratedRegex("^#([0-9A-Fa-f]{3}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$", RegexOptions.Compiled)]
    private static partial Regex HexColorRegex();

    [GeneratedRegex("[^a-zA-Z0-9\\-_]", RegexOptions.Compiled)]
    private static partial Regex SafeIdRegex();

    public static bool IsValidHexColor(string? value) =>
        !string.IsNullOrWhiteSpace(value) && HexColorRegex().IsMatch(value.Trim());

    public static string SanitizeId(string? rawId, string fallbackName)
    {
        var source = string.IsNullOrWhiteSpace(rawId) ? fallbackName : rawId;
        var slug = SafeIdRegex().Replace(source.Trim().ToLowerInvariant().Replace(' ', '-'), string.Empty);
        return string.IsNullOrWhiteSpace(slug) ? $"theme-{Guid.NewGuid():N}"[..14] : slug[..Math.Min(slug.Length, 48)];
    }

    public static ThemeValidationResult ValidateAndNormalize(ThemePackage? raw)
    {
        if (raw is null)
        {
            return ThemeValidationResult.Failure("Theme payload is empty or invalid JSON.");
        }

        var errors = new List<string>();
        var warnings = new List<string>();

        if (raw.SchemaVersion <= 0 || raw.SchemaVersion > ThemePackage.CurrentSchemaVersion)
        {
            errors.Add($"Unsupported theme schemaVersion '{raw.SchemaVersion}'. Supported version is {ThemePackage.CurrentSchemaVersion}.");
        }

        var normalized = raw.Clone();
        normalized.Metadata ??= new ThemeMetadata();
        normalized.Backdrop ??= new BackdropSettings();
        normalized.Palette ??= new ThemePalette();
        normalized.Typography ??= new TypographySettings();
        normalized.Geometry ??= new GeometrySettings();
        normalized.Chrome ??= new ChromeSettings();
        normalized.Layout ??= new LayoutSettings();

        normalized.Metadata.Name = string.IsNullOrWhiteSpace(normalized.Metadata.Name)
            ? "Imported Theme"
            : normalized.Metadata.Name.Trim();
        normalized.Metadata.Author = string.IsNullOrWhiteSpace(normalized.Metadata.Author)
            ? "Community"
            : normalized.Metadata.Author.Trim();
        normalized.Metadata.Description = (normalized.Metadata.Description ?? string.Empty).Trim();
        normalized.Metadata.Version = string.IsNullOrWhiteSpace(normalized.Metadata.Version)
            ? "1.0.0"
            : normalized.Metadata.Version.Trim();
        normalized.Metadata.Id = SanitizeId(normalized.Metadata.Id, normalized.Metadata.Name);
        normalized.Metadata.Tags = normalized.Metadata.Tags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim().ToLowerInvariant())
            .Distinct()
            .Take(8)
            .ToList();

        ValidateColor(normalized.Palette.Accent, nameof(ThemePalette.Accent), errors);
        ValidateColor(normalized.Palette.WindowBackground, nameof(ThemePalette.WindowBackground), errors);
        ValidateColor(normalized.Palette.TitleBarBackground, nameof(ThemePalette.TitleBarBackground), errors);
        ValidateColor(normalized.Palette.SidebarBackground, nameof(ThemePalette.SidebarBackground), errors);
        ValidateColor(normalized.Palette.ListBackground, nameof(ThemePalette.ListBackground), errors);
        ValidateColor(normalized.Palette.ReadingPaneBackground, nameof(ThemePalette.ReadingPaneBackground), errors);
        ValidateColor(normalized.Palette.CardBackground, nameof(ThemePalette.CardBackground), errors);
        ValidateColor(normalized.Palette.SelectionBackground, nameof(ThemePalette.SelectionBackground), errors);
        ValidateColor(normalized.Palette.HoverBackground, nameof(ThemePalette.HoverBackground), errors);
        ValidateColor(normalized.Palette.Border, nameof(ThemePalette.Border), errors);
        ValidateColor(normalized.Palette.TextPrimary, nameof(ThemePalette.TextPrimary), errors);
        ValidateColor(normalized.Palette.TextSecondary, nameof(ThemePalette.TextSecondary), errors);
        ValidateColor(normalized.Palette.UnreadIndicator, nameof(ThemePalette.UnreadIndicator), errors);
        ValidateColor(normalized.Palette.CloseButtonHover, nameof(ThemePalette.CloseButtonHover), errors);

        if (errors.Count > 0)
        {
            return new ThemeValidationResult(false, null, errors, warnings);
        }

        normalized.Backdrop.TintOpacity = ClampWithWarning(normalized.Backdrop.TintOpacity, 0.0, 1.0, "backdrop.tintOpacity", warnings);
        normalized.Backdrop.GradientAngle = ClampWithWarning(normalized.Backdrop.GradientAngle, 0.0, 360.0, "backdrop.gradientAngle", warnings);
        normalized.Backdrop.WallpaperBlurRadius = ClampWithWarning(normalized.Backdrop.WallpaperBlurRadius, 0.0, 40.0, "backdrop.wallpaperBlurRadius", warnings);
        normalized.Backdrop.WallpaperDimOpacity = ClampWithWarning(normalized.Backdrop.WallpaperDimOpacity, 0.0, 0.95, "backdrop.wallpaperDimOpacity", warnings);
        if (!IsValidHexColor(normalized.Backdrop.GradientStartHex)) normalized.Backdrop.GradientStartHex = "#1E293B";
        if (!IsValidHexColor(normalized.Backdrop.GradientEndHex)) normalized.Backdrop.GradientEndHex = "#0F172A";
        normalized.Backdrop.WallpaperImagePath = (normalized.Backdrop.WallpaperImagePath ?? string.Empty).Trim();
        normalized.Chrome.CustomAppTitle = string.IsNullOrWhiteSpace(normalized.Chrome.CustomAppTitle)
            ? "LightMail"
            : normalized.Chrome.CustomAppTitle.Trim();
        normalized.Typography.UiScale = ClampWithWarning(normalized.Typography.UiScale, 0.85, 1.30, "typography.uiScale", warnings);
        normalized.Typography.ReaderFontSize = ClampWithWarning(normalized.Typography.ReaderFontSize, 11.0, 24.0, "typography.readerFontSize", warnings);
        normalized.Geometry.CornerRadius = ClampWithWarning(normalized.Geometry.CornerRadius, 0.0, 16.0, "geometry.cornerRadius", warnings);
        normalized.Geometry.BorderThickness = ClampWithWarning(normalized.Geometry.BorderThickness, 0.0, 2.0, "geometry.borderThickness", warnings);
        normalized.Chrome.TitleBarHeight = ClampWithWarning(normalized.Chrome.TitleBarHeight, 28.0, 56.0, "chrome.titleBarHeight", warnings);

        normalized.Typography.UiFontFamily = SanitizeFont(normalized.Typography.UiFontFamily, "Segoe UI Variable Text");
        normalized.Typography.ReaderFontFamily = SanitizeFont(normalized.Typography.ReaderFontFamily, "Segoe UI Variable Text");

        return ThemeValidationResult.Success(normalized, warnings);
    }

    private static void ValidateColor(string? color, string fieldName, List<string> errors)
    {
        if (!IsValidHexColor(color))
        {
            errors.Add($"Invalid hex color for '{fieldName}': '{color ?? "(null)"}'. Expected #RGB, #RRGGBB, or #AARRGGBB.");
        }
    }

    private static double ClampWithWarning(double value, double min, double max, string field, List<string> warnings)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            warnings.Add($"'{field}' was invalid and reset to {min}.");
            return min;
        }

        var clamped = Math.Clamp(value, min, max);
        if (Math.Abs(clamped - value) > 0.0001)
        {
            warnings.Add($"'{field}' ({value}) was clamped to [{min}, {max}].");
        }

        return clamped;
    }

    private static string SanitizeFont(string? font, string fallback)
    {
        if (string.IsNullOrWhiteSpace(font))
        {
            return fallback;
        }

        var cleaned = font.Trim();
        return cleaned.Length > 80 ? cleaned[..80] : cleaned;
    }
}
