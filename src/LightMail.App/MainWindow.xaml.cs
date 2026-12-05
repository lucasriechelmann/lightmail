using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using CommunityToolkit.Mvvm.Messaging;
using LightMail.App.Services;
using LightMail.App.ViewModels;
using LightMail.Core.Contracts;
using LightMail.Core.Models;
using LightMail.Core.Theming;
using Wpf.Ui.Controls;

namespace LightMail.App;

public partial class MainWindow : FluentWindow, IRecipient<ThemeAppliedMessage>
{
    private const int WmNcHitTest = 0x0084;
    private const int HtMaxButton = 9;

    private readonly MainWindowViewModel _viewModel;
    private readonly ThemeRuntimeEngine _themeEngine;
    private readonly TrayNotificationService _trayService;
    private readonly IImapIdleService _idleService;
    private readonly DiagnosticsService _diagnostics;
    private HwndSource? _hwndSource;

    public MainWindow(
        MainWindowViewModel viewModel,
        ThemeRuntimeEngine themeEngine,
        TrayNotificationService trayService,
        IImapIdleService idleService,
        DiagnosticsService diagnostics)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _themeEngine = themeEngine;
        _trayService = trayService;
        _idleService = idleService;
        _diagnostics = diagnostics;
        DataContext = _viewModel;

        WeakReferenceMessenger.Default.Register(this);

        _trayService.AttachWindow(this);
        _trayService.SyncNowRequested += (_, _) =>
            Dispatcher.Invoke(() => _viewModel.MailWorkspace.SyncNowCommand.Execute(null));
        _trayService.ComposeRequested += (_, _) =>
            Dispatcher.Invoke(() => _viewModel.MailWorkspace.ComposeNewCommand.Execute(null));
        _idleService.NewMailArrived += OnNewMailArrived;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
        Closed += OnClosed;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WndProc);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _diagnostics.MarkStartupCompleted();
        _themeEngine.AttachWindow(this);
        await _viewModel.InitializeAsync();
        await _idleService.StartAsync();
        await _viewModel.Accounts.RefreshAccountsAsync();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_trayService.HandleWindowClosing())
        {
            e.Cancel = true;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _idleService.NewMailArrived -= OnNewMailArrived;
        _hwndSource?.RemoveHook(WndProc);
        WeakReferenceMessenger.Default.UnregisterAll(this);
    }

    private void OnNewMailArrived(object? sender, NewMailArrivedEventArgs args)
    {
        _trayService.ShowNewMailToast(args);
        Dispatcher.Invoke(() => WeakReferenceMessenger.Default.Send(new MailDataChangedMessage()));
    }

    public void Receive(ThemeAppliedMessage message)
    {
        var theme = message.Value;
        AppTitleBar.ApplyTheme(theme);
        ApplyCustomBackdropLayers(theme.Backdrop);
        SidebarColumn.Width = theme.Layout.SidebarMode == SidebarMode.CompactRail
            ? new GridLength(60)
            : new GridLength(236);

        if (theme.Chrome.HideNativeTitleBar)
        {
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = theme.Chrome.TitleBarHeight,
                ResizeBorderThickness = new Thickness(6),
                CornerRadius = new CornerRadius(0),
                GlassFrameThickness = new Thickness(-1),
                UseAeroCaptionButtons = false
            });
        }
        else
        {
            WindowChrome.SetWindowChrome(this, null);
        }
    }

    private void ApplyCustomBackdropLayers(BackdropSettings backdrop)
    {
        // Gradient Layer
        if (backdrop.UseGradientBackground &&
            ColorMath.TryParseHex(backdrop.GradientStartHex, out var g1) &&
            ColorMath.TryParseHex(backdrop.GradientEndHex, out var g2))
        {
            var rad = backdrop.GradientAngle * Math.PI / 180.0;
            var dx = Math.Cos(rad) * 0.5;
            var dy = Math.Sin(rad) * 0.5;
            GradientBackdropLayer.Background = new LinearGradientBrush(
                Color.FromArgb(g1.A, g1.R, g1.G, g1.B),
                Color.FromArgb(g2.A, g2.R, g2.G, g2.B),
                new Point(0.5 - dx, 0.5 - dy),
                new Point(0.5 + dx, 0.5 + dy));
            GradientBackdropLayer.Visibility = Visibility.Visible;
        }
        else
        {
            GradientBackdropLayer.Visibility = Visibility.Collapsed;
        }

        // Wallpaper Image + Blur + Dim Layer
        if (!string.IsNullOrWhiteSpace(backdrop.WallpaperImagePath) && File.Exists(backdrop.WallpaperImagePath))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(backdrop.WallpaperImagePath, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();

                WallpaperImageLayer.Source = bitmap;
                WallpaperImageLayer.Effect = backdrop.WallpaperBlurRadius > 0.5
                    ? new BlurEffect { Radius = backdrop.WallpaperBlurRadius, RenderingBias = RenderingBias.Performance }
                    : null;
                WallpaperImageLayer.Visibility = Visibility.Visible;

                WallpaperDimLayer.Opacity = backdrop.WallpaperDimOpacity;
                WallpaperDimLayer.Visibility = Visibility.Visible;
            }
            catch
            {
                WallpaperImageLayer.Visibility = Visibility.Collapsed;
                WallpaperDimLayer.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            WallpaperImageLayer.Source = null;
            WallpaperImageLayer.Visibility = Visibility.Collapsed;
            WallpaperDimLayer.Visibility = backdrop.UseGradientBackground && backdrop.WallpaperDimOpacity > 0.01
                ? Visibility.Visible
                : Visibility.Collapsed;
            WallpaperDimLayer.Opacity = backdrop.WallpaperDimOpacity;
        }
    }

    // Enables native Windows 11 Snap Layouts when hovering over our custom Maximize button
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmNcHitTest && _themeEngine.CurrentTheme.Chrome.HideNativeTitleBar)
        {
            var maxRect = AppTitleBar.GetMaximizeButtonScreenRect();
            if (maxRect.HasValue)
            {
                var x = (short)(lParam.ToInt64() & 0xFFFF);
                var y = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
                if (maxRect.Value.Contains(new Point(x, y)))
                {
                    handled = true;
                    return new IntPtr(HtMaxButton);
                }
            }
        }

        return IntPtr.Zero;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Ctrl+K or Ctrl+P toggles Command Palette
        if ((e.Key == Key.K || e.Key == Key.P) && Keyboard.Modifiers == ModifierKeys.Control)
        {
            _viewModel.ToggleCommandPaletteCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // Ignore single-key shortcuts when Command Palette is open or user is typing in a text/input control
        if (_viewModel.CommandPalette.IsOpen ||
            Keyboard.Modifiers != ModifierKeys.None ||
            IsTextInputFocused())
        {
            return;
        }

        if (e.Key == Key.OemQuestion) // '/' focuses search bar
        {
            AppTitleBar.FocusSearch();
            e.Handled = true;
            return;
        }

        if (_viewModel.ActiveSection != NavigationSection.Mail)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.J:
                _viewModel.MailWorkspace.SelectNextMessageCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.K:
                _viewModel.MailWorkspace.SelectPreviousMessageCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.C:
                _viewModel.MailWorkspace.ComposeNewCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.R:
                _viewModel.MailWorkspace.ReplyToSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.A:
                _viewModel.MailWorkspace.ReplyAllToSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.F:
                _viewModel.MailWorkspace.ForwardSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.E:
                _viewModel.MailWorkspace.ArchiveMessageCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Delete:
                _viewModel.MailWorkspace.DeleteMessageCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.U:
                _viewModel.MailWorkspace.ToggleReadCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.S:
                _viewModel.MailWorkspace.ToggleFlagCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private static bool IsTextInputFocused() =>
        Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase
            or System.Windows.Controls.PasswordBox
            or ComboBox;

    private void OnOpenAppearanceRequested(object? sender, EventArgs e) =>
        _viewModel.NavigateToCommand.Execute(NavigationSection.Appearance);

    private void OnToggleQuickThemeRequested(object? sender, EventArgs e) =>
        _viewModel.ToggleQuickLightDarkCommand.Execute(null);

    private void OnSyncRequested(object? sender, EventArgs e) =>
        _viewModel.MailWorkspace.SyncNowCommand.Execute(null);

    private void OnFolderSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewModel.ActiveSection != NavigationSection.Mail && e.AddedItems.Count > 0)
        {
            _viewModel.NavigateToCommand.Execute(NavigationSection.Mail);
        }
    }

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
            if (files?.Any(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) == true)
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
                return;
            }
        }

        e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
        var themeFile = files?.FirstOrDefault(f =>
            File.Exists(f) && f.EndsWith(".json", StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(themeFile))
        {
            _viewModel.NavigateToCommand.Execute(NavigationSection.Appearance);
            await _viewModel.AppearanceStudio.ImportFilePathAsync(themeFile);
        }
    }
}
