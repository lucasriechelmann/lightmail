using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LightMail.Core.Contracts;
using LightMail.Core.Theming;

namespace LightMail.Infrastructure.Theming;

public sealed class ThemePackageService : IThemePackageService
{
    public const string ShareCodePrefix = "LMTHEME1:";
    private const int MaxDecompressedBytes = 256 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _themesDirectory;
    private readonly string _activeThemePath;
    private readonly IReadOnlyList<ThemePackage> _builtInPresets;

    public ThemePackageService(string? storageRoot = null)
    {
        var root = storageRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LightMail");

        _themesDirectory = Path.Combine(root, "Themes");
        _activeThemePath = Path.Combine(root, "active-theme.lmtheme.json");
        _builtInPresets = BuiltInThemePresets.CreateAll();
    }

    public IReadOnlyList<ThemePackage> GetBuiltInPresets() =>
        _builtInPresets.Select(p => p.Clone()).ToList();

    public async Task<IReadOnlyList<ThemePackage>> LoadUserThemesAsync(CancellationToken ct = default)
    {
        if (!Directory.Exists(_themesDirectory))
        {
            return [];
        }

        var results = new List<ThemePackage>();
        foreach (var file in Directory.EnumerateFiles(_themesDirectory, "*.lmtheme.json"))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var json = await File.ReadAllTextAsync(file, ct);
                var parsed = DeserializeFromJson(json);
                if (parsed.IsValid && parsed.Theme is not null)
                {
                    parsed.Theme.Metadata.IsBuiltIn = false;
                    results.Add(parsed.Theme);
                }
            }
            catch
            {
                // Ignore corrupted user theme files rather than blocking app startup.
            }
        }

        return results.OrderBy(t => t.Metadata.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task SaveUserThemeAsync(ThemePackage theme, CancellationToken ct = default)
    {
        var validation = ThemeValidator.ValidateAndNormalize(theme);
        if (!validation.IsValid || validation.Theme is null)
        {
            throw new InvalidOperationException(string.Join(" ", validation.Errors));
        }

        Directory.CreateDirectory(_themesDirectory);
        var toSave = validation.Theme;
        toSave.Metadata.IsBuiltIn = false;

        var filePath = Path.Combine(_themesDirectory, $"{toSave.Metadata.Id}.lmtheme.json");
        var json = SerializeToJson(toSave, ThemeExportScope.Full);
        await File.WriteAllTextAsync(filePath, json, Encoding.UTF8, ct);
    }

    public Task DeleteUserThemeAsync(string themeId, CancellationToken ct = default)
    {
        var safeId = ThemeValidator.SanitizeId(themeId, "theme");
        var filePath = Path.Combine(_themesDirectory, $"{safeId}.lmtheme.json");
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }

        return Task.CompletedTask;
    }

    public async Task<ThemePackage> LoadActiveThemeAsync(CancellationToken ct = default)
    {
        if (File.Exists(_activeThemePath))
        {
            try
            {
                var json = await File.ReadAllTextAsync(_activeThemePath, ct);
                var result = DeserializeFromJson(json);
                if (result.IsValid && result.Theme is not null)
                {
                    return result.Theme;
                }
            }
            catch
            {
                // Fall back to default theme if active theme file cannot be read.
            }
        }

        return BuiltInThemePresets.CreateWindows11Dark();
    }

    public async Task SaveActiveThemeAsync(ThemePackage theme, CancellationToken ct = default)
    {
        var validation = ThemeValidator.ValidateAndNormalize(theme);
        if (!validation.IsValid || validation.Theme is null)
        {
            throw new InvalidOperationException(string.Join(" ", validation.Errors));
        }

        var parentDir = Path.GetDirectoryName(_activeThemePath);
        if (!string.IsNullOrWhiteSpace(parentDir))
        {
            Directory.CreateDirectory(parentDir);
        }

        var json = SerializeToJson(validation.Theme, ThemeExportScope.Full);
        await File.WriteAllTextAsync(_activeThemePath, json, Encoding.UTF8, ct);
    }

    public string SerializeToJson(ThemePackage theme, ThemeExportScope scope = ThemeExportScope.Full)
    {
        return SerializeInternal(theme, scope, JsonOptions);
    }

    public ThemeValidationResult DeserializeFromJson(string json, ThemePackage? baseToMerge = null)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return ThemeValidationResult.Failure("Theme JSON is empty.");
        }

        try
        {
            var rootNode = JsonNode.Parse(json) as JsonObject;
            if (rootNode is null)
            {
                return ThemeValidationResult.Failure("Theme JSON must be a JSON object.");
            }

            if (rootNode.TryGetPropertyValue("schemaVersion", out var versionNode) && versionNode is not null)
            {
                var version = versionNode.GetValue<int>();
                if (version <= 0 || version > ThemePackage.CurrentSchemaVersion)
                {
                    return ThemeValidationResult.Failure(
                        $"Unsupported schemaVersion '{version}'. Supported version is {ThemePackage.CurrentSchemaVersion}.");
                }
            }

            var merged = (baseToMerge ?? BuiltInThemePresets.CreateWindows11Dark()).Clone();
            merged.Metadata.IsBuiltIn = false;

            if (TryDeserializeProperty<ThemeExportScope>(rootNode, "scope", out var scope))
            {
                merged.Scope = scope;
            }

            if (TryDeserializeProperty<ThemeMetadata>(rootNode, "metadata", out var metadata) && metadata is not null)
            {
                merged.Metadata = metadata;
                merged.Metadata.IsBuiltIn = false;
            }

            if (TryDeserializeProperty<BaseThemeMode>(rootNode, "baseTheme", out var baseTheme))
            {
                merged.BaseTheme = baseTheme;
            }

            if (TryDeserializeProperty<BackdropSettings>(rootNode, "backdrop", out var backdrop) && backdrop is not null)
            {
                merged.Backdrop = backdrop;
            }

            if (TryDeserializeProperty<ThemePalette>(rootNode, "palette", out var palette) && palette is not null)
            {
                merged.Palette = palette;
            }

            if (TryDeserializeProperty<TypographySettings>(rootNode, "typography", out var typography) && typography is not null)
            {
                merged.Typography = typography;
            }

            if (TryDeserializeProperty<GeometrySettings>(rootNode, "geometry", out var geometry) && geometry is not null)
            {
                merged.Geometry = geometry;
            }

            if (TryDeserializeProperty<ChromeSettings>(rootNode, "chrome", out var chrome) && chrome is not null)
            {
                merged.Chrome = chrome;
            }

            if (TryDeserializeProperty<LayoutSettings>(rootNode, "layout", out var layout) && layout is not null)
            {
                merged.Layout = layout;
            }

            return ThemeValidator.ValidateAndNormalize(merged);
        }
        catch (JsonException ex)
        {
            return ThemeValidationResult.Failure($"Invalid JSON syntax: {ex.Message}");
        }
        catch (Exception ex)
        {
            return ThemeValidationResult.Failure($"Failed to parse theme: {ex.Message}");
        }
    }

    public string EncodeShareCode(ThemePackage theme, ThemeExportScope scope = ThemeExportScope.Full)
    {
        var compactJson = SerializeInternal(theme, scope, CompactJsonOptions);
        var rawBytes = Encoding.UTF8.GetBytes(compactJson);

        using var ms = new MemoryStream();
        using (var gzip = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(rawBytes, 0, rawBytes.Length);
        }

        var base64Url = Convert.ToBase64String(ms.ToArray())
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        return $"{ShareCodePrefix}{base64Url}";
    }

    public ThemeValidationResult DecodeShareCode(string shareCode, ThemePackage? baseToMerge = null)
    {
        if (string.IsNullOrWhiteSpace(shareCode))
        {
            return ThemeValidationResult.Failure("Share code is empty.");
        }

        var trimmed = shareCode.Trim();
        if (!trimmed.StartsWith(ShareCodePrefix, StringComparison.Ordinal))
        {
            // Also accept raw pasted JSON for user convenience!
            if (trimmed.StartsWith('{'))
            {
                return DeserializeFromJson(trimmed, baseToMerge);
            }

            return ThemeValidationResult.Failure($"Share code must start with '{ShareCodePrefix}' or be valid theme JSON.");
        }

        try
        {
            var payload = trimmed[ShareCodePrefix.Length..]
                .Replace('-', '+')
                .Replace('_', '/');

            var padding = payload.Length % 4;
            if (padding > 0)
            {
                payload += new string('=', 4 - padding);
            }

            var compressed = Convert.FromBase64String(payload);
            using var input = new MemoryStream(compressed);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();

            var buffer = new byte[4096];
            int read;
            var total = 0;
            while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > MaxDecompressedBytes)
                {
                    return ThemeValidationResult.Failure("Share code exceeds the maximum allowed theme size (256 KB).");
                }

                output.Write(buffer, 0, read);
            }

            var json = Encoding.UTF8.GetString(output.ToArray());
            return DeserializeFromJson(json, baseToMerge);
        }
        catch (Exception ex)
        {
            return ThemeValidationResult.Failure($"Invalid share code: {ex.Message}");
        }
    }

    private static string SerializeInternal(ThemePackage theme, ThemeExportScope scope, JsonSerializerOptions options)
    {
        var copy = theme.Clone();
        copy.SchemaVersion = ThemePackage.CurrentSchemaVersion;
        copy.Scope = scope;

        var root = new JsonObject
        {
            ["schemaVersion"] = copy.SchemaVersion,
            ["scope"] = scope.ToString(),
            ["metadata"] = JsonSerializer.SerializeToNode(copy.Metadata, options)
        };

        if (scope is ThemeExportScope.Full or ThemeExportScope.ColorsAndBackdrop)
        {
            root["baseTheme"] = copy.BaseTheme.ToString();
            root["backdrop"] = JsonSerializer.SerializeToNode(copy.Backdrop, options);
            root["palette"] = JsonSerializer.SerializeToNode(copy.Palette, options);
        }

        if (scope is ThemeExportScope.Full or ThemeExportScope.LayoutAndChrome)
        {
            root["typography"] = JsonSerializer.SerializeToNode(copy.Typography, options);
            root["geometry"] = JsonSerializer.SerializeToNode(copy.Geometry, options);
            root["chrome"] = JsonSerializer.SerializeToNode(copy.Chrome, options);
            root["layout"] = JsonSerializer.SerializeToNode(copy.Layout, options);
        }

        return root.ToJsonString(options);
    }

    private static bool TryDeserializeProperty<T>(JsonObject root, string key, out T? value)
    {
        foreach (var kvp in root)
        {
            if (string.Equals(kvp.Key, key, StringComparison.OrdinalIgnoreCase) && kvp.Value is not null)
            {
                value = kvp.Value.Deserialize<T>(JsonOptions);
                return true;
            }
        }

        value = default;
        return false;
    }
}
