using LightMail.Core.Theming;
using LightMail.Infrastructure.Theming;
using Xunit;

namespace LightMail.Core.Tests;

public sealed class ThemePackageServiceTests
{
    [Fact]
    public void BuiltInPresets_AllValidateCleanly()
    {
        var service = new ThemePackageService(CreateTempDir());
        var presets = service.GetBuiltInPresets();

        Assert.NotEmpty(presets);
        foreach (var preset in presets)
        {
            var result = ThemeValidator.ValidateAndNormalize(preset);
            Assert.True(result.IsValid, $"Preset '{preset.Metadata.Name}' failed: {string.Join(", ", result.Errors)}");
            Assert.NotNull(result.Theme);
        }
    }

    [Fact]
    public void FullJsonRoundTrip_PreservesCustomHeaderAndLayoutSettings()
    {
        var service = new ThemePackageService(CreateTempDir());
        var original = BuiltInThemePresets.CreateCompactPowerUser();
        original.Metadata.Name = "My Shared Setup";
        original.Metadata.Author = "Lucas";
        original.Chrome.HideNativeTitleBar = true;
        original.Chrome.TitleBarHeight = 36;
        original.Chrome.WindowControlsStyle = WindowControlsStyle.TrafficLights;
        original.Chrome.WindowControlsPosition = WindowControlsPosition.Left;
        original.Layout.ReadingPanePosition = ReadingPanePosition.Bottom;

        var json = service.SerializeToJson(original, ThemeExportScope.Full);
        var imported = service.DeserializeFromJson(json);

        Assert.True(imported.IsValid);
        Assert.NotNull(imported.Theme);
        Assert.Equal("My Shared Setup", imported.Theme.Metadata.Name);
        Assert.Equal("Lucas", imported.Theme.Metadata.Author);
        Assert.Equal(36, imported.Theme.Chrome.TitleBarHeight);
        Assert.Equal(WindowControlsStyle.TrafficLights, imported.Theme.Chrome.WindowControlsStyle);
        Assert.Equal(WindowControlsPosition.Left, imported.Theme.Chrome.WindowControlsPosition);
        Assert.Equal(ReadingPanePosition.Bottom, imported.Theme.Layout.ReadingPanePosition);
    }

    [Fact]
    public void ScopedExport_ColorsAndBackdrop_PreservesExistingChromeAndLayoutWhenMerged()
    {
        var service = new ThemePackageService(CreateTempDir());
        var warm = BuiltInThemePresets.CreateWarmPaper();
        var userBase = BuiltInThemePresets.CreateCompactPowerUser();

        var partialJson = service.SerializeToJson(warm, ThemeExportScope.ColorsAndBackdrop);
        var merged = service.DeserializeFromJson(partialJson, userBase);

        Assert.True(merged.IsValid);
        Assert.NotNull(merged.Theme);
        // Colors updated from Warm Paper
        Assert.Equal(warm.Palette.Accent, merged.Theme.Palette.Accent);
        Assert.Equal(BaseThemeMode.Light, merged.Theme.BaseTheme);
        // Chrome & Layout preserved from user's Compact Power User base
        Assert.Equal(userBase.Chrome.WindowControlsStyle, merged.Theme.Chrome.WindowControlsStyle);
        Assert.Equal(userBase.Layout.MessageRowStyle, merged.Theme.Layout.MessageRowStyle);
    }

    [Fact]
    public void ShareCodeRoundTrip_EncodesAndDecodesSuccessfully()
    {
        var service = new ThemePackageService(CreateTempDir());
        var original = BuiltInThemePresets.CreateMidnightOled();
        original.Metadata.Name = "Midnight Share Test";

        var code = service.EncodeShareCode(original, ThemeExportScope.Full);
        Assert.StartsWith(ThemePackageService.ShareCodePrefix, code);

        var decoded = service.DecodeShareCode(code);
        Assert.True(decoded.IsValid);
        Assert.NotNull(decoded.Theme);
        Assert.Equal("Midnight Share Test", decoded.Theme.Metadata.Name);
        Assert.Equal(original.Palette.Accent, decoded.Theme.Palette.Accent);
        Assert.Equal(original.Chrome.WindowControlsStyle, decoded.Theme.Chrome.WindowControlsStyle);
    }

    [Fact]
    public void Validator_RejectsInvalidHexColorAndClampsOutOfRangeValues()
    {
        var badTheme = BuiltInThemePresets.CreateWindows11Dark();
        badTheme.Palette.Accent = "not-a-color";

        var invalidResult = ThemeValidator.ValidateAndNormalize(badTheme);
        Assert.False(invalidResult.IsValid);
        Assert.NotEmpty(invalidResult.Errors);

        var outOfRange = BuiltInThemePresets.CreateWindows11Dark();
        outOfRange.Chrome.TitleBarHeight = 999;
        outOfRange.Geometry.CornerRadius = -10;

        var clampedResult = ThemeValidator.ValidateAndNormalize(outOfRange);
        Assert.True(clampedResult.IsValid);
        Assert.Equal(56, clampedResult.Theme!.Chrome.TitleBarHeight);
        Assert.Equal(0, clampedResult.Theme.Geometry.CornerRadius);
        Assert.NotEmpty(clampedResult.Warnings);
    }

    [Fact]
    public async Task UserThemePersistence_SavesLoadsAndDeletesCleanly()
    {
        var tempRoot = CreateTempDir();
        try
        {
            var service = new ThemePackageService(tempRoot);
            var custom = BuiltInThemePresets.CreateWindows11Dark();
            custom.Metadata.Name = "My Team Theme";

            await service.SaveUserThemeAsync(custom);
            await service.SaveActiveThemeAsync(custom);

            var loadedList = await service.LoadUserThemesAsync();
            var active = await service.LoadActiveThemeAsync();

            Assert.Single(loadedList);
            Assert.Equal("My Team Theme", loadedList[0].Metadata.Name);
            Assert.Equal("My Team Theme", active.Metadata.Name);

            await service.DeleteUserThemeAsync(loadedList[0].Metadata.Id);
            var afterDelete = await service.LoadUserThemesAsync();
            Assert.Empty(afterDelete);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), $"LightMailTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
