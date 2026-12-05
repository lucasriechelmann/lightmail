using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using LightMail.Core.Theming;
using LightMail.Infrastructure.Theming;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace LightMail.App.Services;

public sealed class ThemeAppliedMessage(ThemePackage theme) : ValueChangedMessage<ThemePackage>(theme);

public sealed class ThemeRuntimeEngine
{
    private FluentWindow? _attachedWindow;

    public ThemePackage CurrentTheme { get; private set; } = BuiltInThemePresets.CreateWindows11Dark();

    public void AttachWindow(FluentWindow window)
    {
        _attachedWindow = window;
        ApplyTheme(CurrentTheme);
    }

    public void ApplyTheme(ThemePackage theme)
    {
        var validation = ThemeValidator.ValidateAndNormalize(theme);
        if (!validation.IsValid || validation.Theme is null)
        {
            return;
        }

        CurrentTheme = validation.Theme.Clone();
        var appTheme = ResolveApplicationTheme(CurrentTheme.BaseTheme);
        var backdrop = MapBackdrop(CurrentTheme.Backdrop.Material);

        ApplicationThemeManager.Apply(appTheme, backdrop, updateAccent: CurrentTheme.Palette.UseSystemAccent);

        if (!CurrentTheme.Palette.UseSystemAccent && TryParseColor(CurrentTheme.Palette.Accent, out var accentColor))
        {
            ApplicationAccentColorManager.Apply(accentColor, appTheme);
        }

        ApplyResourceTokens(CurrentTheme, appTheme);

        if (_attachedWindow is not null)
        {
            ApplyWindowChromeAndBackdrop(_attachedWindow, CurrentTheme, backdrop);
        }

        WeakReferenceMessenger.Default.Send(new ThemeAppliedMessage(CurrentTheme.Clone()));
    }

    private static void ApplyResourceTokens(ThemePackage theme, ApplicationTheme resolvedTheme)
    {
        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            return;
        }

        var p = theme.Palette;
        var accentHex = p.UseSystemAccent
            ? ApplicationAccentColorManager.SystemAccent.ToString()
            : p.Accent;

        SetBrush(resources, "LM.Brush.Accent", accentHex, "#4CC2FF");
        SetBrush(resources, "LM.Brush.WindowBackground", p.WindowBackground, "#202020",
            theme.Backdrop.Material == BackdropMaterial.None ? 1.0 : theme.Backdrop.TintOpacity);
        SetBrush(resources, "LM.Brush.TitleBarBackground", p.TitleBarBackground, "#00000000");
        SetBrush(resources, "LM.Brush.SidebarBackground", p.SidebarBackground, "#14FFFFFF");
        SetBrush(resources, "LM.Brush.ListBackground", p.ListBackground, "#0DFFFFFF");
        SetBrush(resources, "LM.Brush.ReadingPaneBackground", p.ReadingPaneBackground, "#CC272727");
        SetBrush(resources, "LM.Brush.CardBackground", p.CardBackground, "#18FFFFFF");
        SetBrush(resources, "LM.Brush.SelectionBackground", p.SelectionBackground, "#2E4CC2FF");
        SetBrush(resources, "LM.Brush.HoverBackground", p.HoverBackground, "#12FFFFFF");
        SetBrush(resources, "LM.Brush.Border", p.Border, "#1FFFFFFF");
        SetBrush(resources, "LM.Brush.TextPrimary", p.TextPrimary, resolvedTheme == ApplicationTheme.Dark ? "#F3F3F3" : "#1A1A1A");
        SetBrush(resources, "LM.Brush.TextSecondary", p.TextSecondary, resolvedTheme == ApplicationTheme.Dark ? "#A6A6A6" : "#5E5E5E");
        SetBrush(resources, "LM.Brush.UnreadIndicator", p.UnreadIndicator, accentHex);
        SetBrush(resources, "LM.Brush.CloseButtonHover", p.CloseButtonHover, "#C42B1C");

        var r = theme.Geometry.CornerRadius;
        resources["LM.Radius.Base"] = new CornerRadius(r);
        resources["LM.Radius.Small"] = new CornerRadius(Math.Max(2, r * 0.65));
        resources["LM.Radius.Pill"] = new CornerRadius(Math.Max(4, r * 1.4));
        resources["LM.Border.Thickness"] = new Thickness(theme.Geometry.BorderThickness);

        var scale = theme.Typography.UiScale;
        resources["LM.Font.UiFamily"] = new FontFamily(theme.Typography.UiFontFamily);
        resources["LM.Font.ReaderFamily"] = new FontFamily(theme.Typography.ReaderFontFamily);
        resources["LM.Font.ReaderSize"] = theme.Typography.ReaderFontSize;
        resources["LM.Font.UiBodySize"] = Math.Round(13.0 * scale, 1);
        resources["LM.Font.UiSmallSize"] = Math.Round(11.5 * scale, 1);
        resources["LM.Font.UiSubtitleSize"] = Math.Round(15.0 * scale, 1);
        resources["LM.Font.UiTitleSize"] = Math.Round(20.0 * scale, 1);

        var (itemPad, panePad, rowGap) = theme.Geometry.Density switch
        {
            DensityMode.Compact => (new Thickness(8, 5, 8, 5), new Thickness(10), 2.0),
            DensityMode.Spacious => (new Thickness(14, 12, 14, 12), new Thickness(18), 6.0),
            _ => (new Thickness(11, 8, 11, 8), new Thickness(14), 4.0)
        };

        resources["LM.Density.ItemPadding"] = itemPad;
        resources["LM.Density.PanePadding"] = panePad;
        resources["LM.Density.RowGap"] = new Thickness(0, 0, 0, rowGap);
        resources["LM.Chrome.TitleBarHeight"] = theme.Chrome.TitleBarHeight;
    }

    private static void ApplyWindowChromeAndBackdrop(FluentWindow window, ThemePackage theme, WindowBackdropType backdrop)
    {
        window.WindowCornerPreference = WindowCornerPreference.Round;
        window.WindowBackdropType = backdrop;

        if (window.IsLoaded)
        {
            if (backdrop == WindowBackdropType.None)
            {
                WindowBackdrop.RemoveBackdrop(window);
            }
            else
            {
                WindowBackdrop.ApplyBackdrop(window, backdrop);
            }
        }

        // Apply custom borderless header vs native Windows header
        window.ExtendsContentIntoTitleBar = theme.Chrome.HideNativeTitleBar;
        if (!theme.Chrome.HideNativeTitleBar)
        {
            window.WindowStyle = WindowStyle.SingleBorderWindow;
        }
    }

    private static void SetBrush(ResourceDictionary resources, string key, string hex, string fallbackHex, double? opacityOverride = null)
    {
        if (!TryParseColor(hex, out var color) && !TryParseColor(fallbackHex, out color))
        {
            color = Colors.Transparent;
        }

        if (opacityOverride is >= 0.0 and <= 1.0 && opacityOverride.Value < 0.999)
        {
            color = Color.FromArgb((byte)(color.A * opacityOverride.Value), color.R, color.G, color.B);
        }

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }

    private static bool TryParseColor(string hex, out Color color)
    {
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color parsed)
            {
                color = parsed;
                return true;
            }
        }
        catch
        {
            // Ignore malformed colors; caller falls back safely.
        }

        color = default;
        return false;
    }

    private static ApplicationTheme ResolveApplicationTheme(BaseThemeMode mode) => mode switch
    {
        BaseThemeMode.Light => ApplicationTheme.Light,
        BaseThemeMode.Dark => ApplicationTheme.Dark,
        _ => IsWindowsLightTheme() ? ApplicationTheme.Light : ApplicationTheme.Dark
    };

    private static bool IsWindowsLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 1;
        }
        catch
        {
            return false;
        }
    }

    private static WindowBackdropType MapBackdrop(BackdropMaterial material) => material switch
    {
        BackdropMaterial.Mica => WindowBackdropType.Mica,
        BackdropMaterial.MicaAlt => WindowBackdropType.Tabbed,
        BackdropMaterial.Tabbed => WindowBackdropType.Tabbed,
        BackdropMaterial.Acrylic => WindowBackdropType.Acrylic,
        _ => WindowBackdropType.None
    };
}
