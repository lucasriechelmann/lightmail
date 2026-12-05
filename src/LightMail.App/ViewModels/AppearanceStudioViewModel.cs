using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightMail.App.Services;
using LightMail.Core.Contracts;
using LightMail.Core.Theming;
using Microsoft.Win32;

namespace LightMail.App.ViewModels;

public sealed partial class AppearanceStudioViewModel : ObservableObject
{
    private readonly IThemePackageService _themeService;
    private readonly ThemeRuntimeEngine _runtimeEngine;
    private bool _isLoadingDraft;

    public ObservableCollection<ThemePackage> BuiltInPresets { get; } = [];
    public ObservableCollection<ThemePackage> SavedUserThemes { get; } = [];

    public IReadOnlyList<BaseThemeMode> BaseThemeModes { get; } = Enum.GetValues<BaseThemeMode>();
    public IReadOnlyList<BackdropMaterial> BackdropMaterials { get; } = Enum.GetValues<BackdropMaterial>();
    public IReadOnlyList<DensityMode> DensityModes { get; } = Enum.GetValues<DensityMode>();
    public IReadOnlyList<WindowControlsStyle> WindowControlStyles { get; } = Enum.GetValues<WindowControlsStyle>();
    public IReadOnlyList<WindowControlsPosition> WindowControlPositions { get; } = Enum.GetValues<WindowControlsPosition>();
    public IReadOnlyList<ReadingPanePosition> ReadingPanePositions { get; } = Enum.GetValues<ReadingPanePosition>();
    public IReadOnlyList<MessageRowStyle> MessageRowStyles { get; } = Enum.GetValues<MessageRowStyle>();
    public IReadOnlyList<SidebarMode> SidebarModes { get; } = Enum.GetValues<SidebarMode>();
    public IReadOnlyList<ThemeExportScope> ExportScopes { get; } = Enum.GetValues<ThemeExportScope>();

    public IReadOnlyList<string> AccentSwatches { get; } =
    [
        "#4CC2FF", "#0067C0", "#818CF8", "#A855F7",
        "#EC4899", "#F43F5E", "#F97316", "#C25E28",
        "#EAB308", "#22C55E", "#2DD4BF", "#06B6D4"
    ];

    public IReadOnlyList<string> FontChoices { get; } =
    [
        "Segoe UI Variable Text",
        "Segoe UI Variable Small",
        "Segoe UI",
        "Cascadia Mono",
        "Calibri",
        "Georgia",
        "Consolas"
    ];

    // Metadata
    [ObservableProperty] private string _themeName = "Windows 11 Mica Dark";
    [ObservableProperty] private string _themeAuthor = "User";
    [ObservableProperty] private string _themeDescription = string.Empty;

    // Base & Backdrop
    [ObservableProperty] private BaseThemeMode _baseTheme = BaseThemeMode.Dark;
    [ObservableProperty] private BackdropMaterial _backdropMaterial = BackdropMaterial.Mica;
    [ObservableProperty] private double _tintOpacity = 0.0;
    [ObservableProperty] private bool _useGradientBackground;
    [ObservableProperty] private string _gradientStartHex = "#1E293B";
    [ObservableProperty] private string _gradientEndHex = "#0F172A";
    [ObservableProperty] private double _gradientAngle = 135.0;
    [ObservableProperty] private string _wallpaperImagePath = string.Empty;
    [ObservableProperty] private double _wallpaperBlurRadius = 12.0;
    [ObservableProperty] private double _wallpaperDimOpacity = 0.35;

    // Palette
    [ObservableProperty] private bool _useSystemAccent;
    [ObservableProperty] private string _accentHex = "#4CC2FF";
    [ObservableProperty] private string _windowBackgroundHex = "#202020";
    [ObservableProperty] private string _titleBarBackgroundHex = "#00000000";
    [ObservableProperty] private string _sidebarBackgroundHex = "#14FFFFFF";
    [ObservableProperty] private string _listBackgroundHex = "#0DFFFFFF";
    [ObservableProperty] private string _readingPaneBackgroundHex = "#CC272727";
    [ObservableProperty] private string _cardBackgroundHex = "#18FFFFFF";
    [ObservableProperty] private string _selectionBackgroundHex = "#2E4CC2FF";
    [ObservableProperty] private string _hoverBackgroundHex = "#12FFFFFF";
    [ObservableProperty] private string _borderHex = "#1FFFFFFF";
    [ObservableProperty] private string _textPrimaryHex = "#F3F3F3";
    [ObservableProperty] private string _textSecondaryHex = "#A6A6A6";
    [ObservableProperty] private string _unreadIndicatorHex = "#4CC2FF";
    [ObservableProperty] private string _closeButtonHoverHex = "#C42B1C";

    // Typography & Geometry
    [ObservableProperty] private string _uiFontFamily = "Segoe UI Variable Text";
    [ObservableProperty] private double _uiScale = 1.0;
    [ObservableProperty] private string _readerFontFamily = "Segoe UI Variable Text";
    [ObservableProperty] private double _readerFontSize = 14.0;
    [ObservableProperty] private DensityMode _density = DensityMode.Comfortable;
    [ObservableProperty] private double _cornerRadius = 8.0;
    [ObservableProperty] private double _borderThickness = 1.0;

    // Custom Window Header / Chrome
    [ObservableProperty] private bool _hideNativeTitleBar = true;
    [ObservableProperty] private double _titleBarHeight = 40.0;
    [ObservableProperty] private string _customAppTitle = "LightMail";
    [ObservableProperty] private WindowControlsStyle _windowControlsStyle = WindowControlsStyle.Windows11;
    [ObservableProperty] private WindowControlsPosition _windowControlsPosition = WindowControlsPosition.Right;
    [ObservableProperty] private bool _showAppIcon = true;
    [ObservableProperty] private bool _showAppTitle = true;
    [ObservableProperty] private bool _showSearchInTitleBar = true;
    [ObservableProperty] private bool _showQuickActionsInTitleBar = true;

    // Layout
    [ObservableProperty] private ReadingPanePosition _readingPanePosition = ReadingPanePosition.Right;
    [ObservableProperty] private MessageRowStyle _messageRowStyle = MessageRowStyle.TwoLine;
    [ObservableProperty] private bool _showAvatars = true;
    [ObservableProperty] private bool _showHoverActions = true;
    [ObservableProperty] private SidebarMode _sidebarMode = SidebarMode.Expanded;

    // Export / Import / Share
    [ObservableProperty] private ThemeExportScope _exportScope = ThemeExportScope.Full;
    [ObservableProperty] private string _shareCodeInput = string.Empty;
    [ObservableProperty] private string _statusBannerText = string.Empty;
    [ObservableProperty] private bool _statusIsError;

    public AppearanceStudioViewModel(IThemePackageService themeService, ThemeRuntimeEngine runtimeEngine)
    {
        _themeService = themeService;
        _runtimeEngine = runtimeEngine;

        foreach (var preset in _themeService.GetBuiltInPresets())
        {
            BuiltInPresets.Add(preset);
        }

        LoadIntoEditor(_runtimeEngine.CurrentTheme, applyImmediately: false);
    }

    public async Task InitializeAsync()
    {
        var active = await _themeService.LoadActiveThemeAsync();
        LoadIntoEditor(active, applyImmediately: true);
        await RefreshSavedUserThemesAsync();
    }

    public async Task RefreshSavedUserThemesAsync()
    {
        var saved = await _themeService.LoadUserThemesAsync();
        SavedUserThemes.Clear();
        foreach (var item in saved)
        {
            SavedUserThemes.Add(item);
        }
    }

    public void LoadIntoEditor(ThemePackage theme, bool applyImmediately = true)
    {
        _isLoadingDraft = true;
        try
        {
            ThemeName = theme.Metadata.Name;
            ThemeAuthor = theme.Metadata.Author;
            ThemeDescription = theme.Metadata.Description;

            BaseTheme = theme.BaseTheme;
            BackdropMaterial = theme.Backdrop.Material;
            TintOpacity = theme.Backdrop.TintOpacity;
            UseGradientBackground = theme.Backdrop.UseGradientBackground;
            GradientStartHex = theme.Backdrop.GradientStartHex;
            GradientEndHex = theme.Backdrop.GradientEndHex;
            GradientAngle = theme.Backdrop.GradientAngle;
            WallpaperImagePath = theme.Backdrop.WallpaperImagePath;
            WallpaperBlurRadius = theme.Backdrop.WallpaperBlurRadius;
            WallpaperDimOpacity = theme.Backdrop.WallpaperDimOpacity;

            UseSystemAccent = theme.Palette.UseSystemAccent;
            AccentHex = theme.Palette.Accent;
            WindowBackgroundHex = theme.Palette.WindowBackground;
            TitleBarBackgroundHex = theme.Palette.TitleBarBackground;
            SidebarBackgroundHex = theme.Palette.SidebarBackground;
            ListBackgroundHex = theme.Palette.ListBackground;
            ReadingPaneBackgroundHex = theme.Palette.ReadingPaneBackground;
            CardBackgroundHex = theme.Palette.CardBackground;
            SelectionBackgroundHex = theme.Palette.SelectionBackground;
            HoverBackgroundHex = theme.Palette.HoverBackground;
            BorderHex = theme.Palette.Border;
            TextPrimaryHex = theme.Palette.TextPrimary;
            TextSecondaryHex = theme.Palette.TextSecondary;
            UnreadIndicatorHex = theme.Palette.UnreadIndicator;
            CloseButtonHoverHex = theme.Palette.CloseButtonHover;

            UiFontFamily = theme.Typography.UiFontFamily;
            UiScale = theme.Typography.UiScale;
            ReaderFontFamily = theme.Typography.ReaderFontFamily;
            ReaderFontSize = theme.Typography.ReaderFontSize;

            Density = theme.Geometry.Density;
            CornerRadius = theme.Geometry.CornerRadius;
            BorderThickness = theme.Geometry.BorderThickness;

            HideNativeTitleBar = theme.Chrome.HideNativeTitleBar;
            TitleBarHeight = theme.Chrome.TitleBarHeight;
            CustomAppTitle = theme.Chrome.CustomAppTitle;
            WindowControlsStyle = theme.Chrome.WindowControlsStyle;
            WindowControlsPosition = theme.Chrome.WindowControlsPosition;
            ShowAppIcon = theme.Chrome.ShowAppIcon;
            ShowAppTitle = theme.Chrome.ShowAppTitle;
            ShowSearchInTitleBar = theme.Chrome.ShowSearchInTitleBar;
            ShowQuickActionsInTitleBar = theme.Chrome.ShowQuickActionsInTitleBar;

            ReadingPanePosition = theme.Layout.ReadingPanePosition;
            MessageRowStyle = theme.Layout.MessageRowStyle;
            ShowAvatars = theme.Layout.ShowAvatars;
            ShowHoverActions = theme.Layout.ShowHoverActions;
            SidebarMode = theme.Layout.SidebarMode;
        }
        finally
        {
            _isLoadingDraft = false;
        }

        if (applyImmediately)
        {
            ApplyDraftLive();
        }
    }

    public ThemePackage BuildCurrentThemePackage() => new()
    {
        SchemaVersion = ThemePackage.CurrentSchemaVersion,
        Scope = ExportScope,
        Metadata = new ThemeMetadata
        {
            Id = ThemeValidator.SanitizeId(null, ThemeName),
            Name = ThemeName,
            Author = ThemeAuthor,
            Description = ThemeDescription,
            Version = "1.0.0"
        },
        BaseTheme = BaseTheme,
        Backdrop = new BackdropSettings
        {
            Material = BackdropMaterial,
            TintOpacity = TintOpacity,
            UseGradientBackground = UseGradientBackground,
            GradientStartHex = GradientStartHex,
            GradientEndHex = GradientEndHex,
            GradientAngle = GradientAngle,
            WallpaperImagePath = WallpaperImagePath,
            WallpaperBlurRadius = WallpaperBlurRadius,
            WallpaperDimOpacity = WallpaperDimOpacity
        },
        Palette = new ThemePalette
        {
            UseSystemAccent = UseSystemAccent,
            Accent = AccentHex,
            WindowBackground = WindowBackgroundHex,
            TitleBarBackground = TitleBarBackgroundHex,
            SidebarBackground = SidebarBackgroundHex,
            ListBackground = ListBackgroundHex,
            ReadingPaneBackground = ReadingPaneBackgroundHex,
            CardBackground = CardBackgroundHex,
            SelectionBackground = SelectionBackgroundHex,
            HoverBackground = HoverBackgroundHex,
            Border = BorderHex,
            TextPrimary = TextPrimaryHex,
            TextSecondary = TextSecondaryHex,
            UnreadIndicator = UnreadIndicatorHex,
            CloseButtonHover = CloseButtonHoverHex
        },
        Typography = new TypographySettings
        {
            UiFontFamily = UiFontFamily,
            UiScale = UiScale,
            ReaderFontFamily = ReaderFontFamily,
            ReaderFontSize = ReaderFontSize
        },
        Geometry = new GeometrySettings
        {
            Density = Density,
            CornerRadius = CornerRadius,
            BorderThickness = BorderThickness
        },
        Chrome = new ChromeSettings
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
        },
        Layout = new LayoutSettings
        {
            ReadingPanePosition = ReadingPanePosition,
            MessageRowStyle = MessageRowStyle,
            ShowAvatars = ShowAvatars,
            ShowHoverActions = ShowHoverActions,
            SidebarMode = SidebarMode
        }
    };

    private void ApplyDraftLive()
    {
        if (_isLoadingDraft)
        {
            return;
        }

        var draft = BuildCurrentThemePackage();
        var validation = ThemeValidator.ValidateAndNormalize(draft);
        if (!validation.IsValid || validation.Theme is null)
        {
            SetStatus(string.Join(" ", validation.Errors), isError: true);
            return;
        }

        _runtimeEngine.ApplyTheme(validation.Theme);
        _ = _themeService.SaveActiveThemeAsync(validation.Theme);
    }

    // Live-apply hooks on every editable property
    partial void OnThemeNameChanged(string value) => ApplyDraftLive();
    partial void OnBaseThemeChanged(BaseThemeMode value) => ApplyDraftLive();
    partial void OnBackdropMaterialChanged(BackdropMaterial value) => ApplyDraftLive();
    partial void OnTintOpacityChanged(double value) => ApplyDraftLive();
    partial void OnUseGradientBackgroundChanged(bool value) => ApplyDraftLive();
    partial void OnGradientStartHexChanged(string value) => ApplyDraftLive();
    partial void OnGradientEndHexChanged(string value) => ApplyDraftLive();
    partial void OnGradientAngleChanged(double value) => ApplyDraftLive();
    partial void OnWallpaperImagePathChanged(string value) => ApplyDraftLive();
    partial void OnWallpaperBlurRadiusChanged(double value) => ApplyDraftLive();
    partial void OnWallpaperDimOpacityChanged(double value) => ApplyDraftLive();
    partial void OnCustomAppTitleChanged(string value) => ApplyDraftLive();
    partial void OnUseSystemAccentChanged(bool value) => ApplyDraftLive();
    partial void OnAccentHexChanged(string value) => ApplyDraftLive();
    partial void OnWindowBackgroundHexChanged(string value) => ApplyDraftLive();
    partial void OnTitleBarBackgroundHexChanged(string value) => ApplyDraftLive();
    partial void OnSidebarBackgroundHexChanged(string value) => ApplyDraftLive();
    partial void OnListBackgroundHexChanged(string value) => ApplyDraftLive();
    partial void OnReadingPaneBackgroundHexChanged(string value) => ApplyDraftLive();
    partial void OnCardBackgroundHexChanged(string value) => ApplyDraftLive();
    partial void OnSelectionBackgroundHexChanged(string value) => ApplyDraftLive();
    partial void OnHoverBackgroundHexChanged(string value) => ApplyDraftLive();
    partial void OnBorderHexChanged(string value) => ApplyDraftLive();
    partial void OnTextPrimaryHexChanged(string value) => ApplyDraftLive();
    partial void OnTextSecondaryHexChanged(string value) => ApplyDraftLive();
    partial void OnUnreadIndicatorHexChanged(string value) => ApplyDraftLive();
    partial void OnCloseButtonHoverHexChanged(string value) => ApplyDraftLive();
    partial void OnUiFontFamilyChanged(string value) => ApplyDraftLive();
    partial void OnUiScaleChanged(double value) => ApplyDraftLive();
    partial void OnReaderFontFamilyChanged(string value) => ApplyDraftLive();
    partial void OnReaderFontSizeChanged(double value) => ApplyDraftLive();
    partial void OnDensityChanged(DensityMode value) => ApplyDraftLive();
    partial void OnCornerRadiusChanged(double value) => ApplyDraftLive();
    partial void OnBorderThicknessChanged(double value) => ApplyDraftLive();
    partial void OnHideNativeTitleBarChanged(bool value) => ApplyDraftLive();
    partial void OnTitleBarHeightChanged(double value) => ApplyDraftLive();
    partial void OnWindowControlsStyleChanged(WindowControlsStyle value) => ApplyDraftLive();
    partial void OnWindowControlsPositionChanged(WindowControlsPosition value) => ApplyDraftLive();
    partial void OnShowAppIconChanged(bool value) => ApplyDraftLive();
    partial void OnShowAppTitleChanged(bool value) => ApplyDraftLive();
    partial void OnShowSearchInTitleBarChanged(bool value) => ApplyDraftLive();
    partial void OnShowQuickActionsInTitleBarChanged(bool value) => ApplyDraftLive();
    partial void OnReadingPanePositionChanged(ReadingPanePosition value) => ApplyDraftLive();
    partial void OnMessageRowStyleChanged(MessageRowStyle value) => ApplyDraftLive();
    partial void OnShowAvatarsChanged(bool value) => ApplyDraftLive();
    partial void OnShowHoverActionsChanged(bool value) => ApplyDraftLive();
    partial void OnSidebarModeChanged(SidebarMode value) => ApplyDraftLive();

    [RelayCommand]
    private void SelectPreset(ThemePackage? preset)
    {
        if (preset is null)
        {
            return;
        }

        LoadIntoEditor(preset, applyImmediately: true);
        SetStatus($"Applied preset \"{preset.Metadata.Name}\".", isError: false);
    }

    [RelayCommand]
    private void PickAccentSwatch(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return;
        }

        UseSystemAccent = false;
        AccentHex = hex;
        UnreadIndicatorHex = hex;
        SelectionBackgroundHex = $"#2E{hex.TrimStart('#')}";
    }

    [RelayCommand]
    private async Task SaveAsUserThemeAsync()
    {
        var draft = BuildCurrentThemePackage();
        var validation = ThemeValidator.ValidateAndNormalize(draft);
        if (!validation.IsValid || validation.Theme is null)
        {
            SetStatus(string.Join(" ", validation.Errors), isError: true);
            return;
        }

        await _themeService.SaveUserThemeAsync(validation.Theme);
        await RefreshSavedUserThemesAsync();
        SetStatus($"Saved custom theme \"{validation.Theme.Metadata.Name}\" locally.", isError: false);
    }

    [RelayCommand]
    private async Task DeleteUserThemeAsync(ThemePackage? theme)
    {
        if (theme is null || theme.Metadata.IsBuiltIn)
        {
            return;
        }

        await _themeService.DeleteUserThemeAsync(theme.Metadata.Id);
        await RefreshSavedUserThemesAsync();
        SetStatus($"Deleted custom theme \"{theme.Metadata.Name}\".", isError: false);
    }

    [RelayCommand]
    private async Task ExportThemeToFileAsync()
    {
        var draft = BuildCurrentThemePackage();
        var validation = ThemeValidator.ValidateAndNormalize(draft);
        if (!validation.IsValid || validation.Theme is null)
        {
            SetStatus(string.Join(" ", validation.Errors), isError: true);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export LightMail Theme Package",
            Filter = "LightMail Theme (*.lmtheme.json)|*.lmtheme.json|JSON Files (*.json)|*.json",
            FileName = $"{validation.Theme.Metadata.Id}.lmtheme.json",
            DefaultExt = ".lmtheme.json"
        };

        if (dialog.ShowDialog() == true)
        {
            var json = _themeService.SerializeToJson(validation.Theme, ExportScope);
            await File.WriteAllTextAsync(dialog.FileName, json);
            SetStatus($"Exported \"{validation.Theme.Metadata.Name}\" ({ExportScope}) to {Path.GetFileName(dialog.FileName)}.", isError: false);
        }
    }

    [RelayCommand]
    private async Task ImportThemeFromFileAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import LightMail Theme Package",
            Filter = "LightMail Theme (*.lmtheme.json;*.json)|*.lmtheme.json;*.json|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            await ImportFilePathAsync(dialog.FileName);
        }
    }

    public async Task ImportFilePathAsync(string filePath)
    {
        try
        {
            var json = await File.ReadAllTextAsync(filePath);
            var currentBase = BuildCurrentThemePackage();
            var result = _themeService.DeserializeFromJson(json, currentBase);
            if (!result.IsValid || result.Theme is null)
            {
                SetStatus(string.Join(" ", result.Errors), isError: true);
                return;
            }

            LoadIntoEditor(result.Theme, applyImmediately: true);
            await _themeService.SaveUserThemeAsync(result.Theme);
            await RefreshSavedUserThemesAsync();
            SetStatus($"Imported and applied \"{result.Theme.Metadata.Name}\" by {result.Theme.Metadata.Author}!", isError: false);
        }
        catch (Exception ex)
        {
            SetStatus($"Could not import file: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void CopyShareCode()
    {
        var draft = BuildCurrentThemePackage();
        var validation = ThemeValidator.ValidateAndNormalize(draft);
        if (!validation.IsValid || validation.Theme is null)
        {
            SetStatus(string.Join(" ", validation.Errors), isError: true);
            return;
        }

        var code = _themeService.EncodeShareCode(validation.Theme, ExportScope);
        Clipboard.SetText(code);
        ShareCodeInput = code;
        SetStatus($"Copied share code ({ExportScope}, {code.Length} chars) to clipboard — paste to share!", isError: false);
    }

    [RelayCommand]
    private async Task ImportShareCodeAsync()
    {
        var input = string.IsNullOrWhiteSpace(ShareCodeInput) && Clipboard.ContainsText()
            ? Clipboard.GetText()
            : ShareCodeInput;

        var result = _themeService.DecodeShareCode(input, BuildCurrentThemePackage());
        if (!result.IsValid || result.Theme is null)
        {
            SetStatus(string.Join(" ", result.Errors), isError: true);
            return;
        }

        LoadIntoEditor(result.Theme, applyImmediately: true);
        await _themeService.SaveUserThemeAsync(result.Theme);
        await RefreshSavedUserThemesAsync();
        SetStatus($"Imported shared theme \"{result.Theme.Metadata.Name}\"!", isError: false);
    }

    [RelayCommand]
    private void BrowseWallpaper()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose Background Wallpaper Image",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            WallpaperImagePath = dialog.FileName;
            SetStatus($"Applied wallpaper: {Path.GetFileName(dialog.FileName)}.", isError: false);
        }
    }

    [RelayCommand]
    private void ClearWallpaper()
    {
        WallpaperImagePath = string.Empty;
        SetStatus("Cleared background wallpaper.", isError: false);
    }

    [RelayCommand]
    private void ResetToDefault()
    {
        var win11Default = BuiltInPresets.First();
        LoadIntoEditor(win11Default, applyImmediately: true);
        SetStatus("Reset to Windows 11 Mica Dark default.", isError: false);
    }

    private void SetStatus(string message, bool isError)
    {
        StatusIsError = isError;
        StatusBannerText = message;
    }
}
