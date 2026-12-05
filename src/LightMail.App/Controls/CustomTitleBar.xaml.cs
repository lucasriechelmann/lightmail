using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using LightMail.Core.Theming;

namespace LightMail.App.Controls;

public partial class CustomTitleBar : UserControl
{
    public static readonly DependencyProperty SearchQueryProperty =
        DependencyProperty.Register(
            nameof(SearchQuery),
            typeof(string),
            typeof(CustomTitleBar),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public string SearchQuery
    {
        get => (string)GetValue(SearchQueryProperty);
        set => SetValue(SearchQueryProperty, value);
    }

    public event EventHandler? OpenAppearanceRequested;
    public event EventHandler? ToggleQuickThemeRequested;
    public event EventHandler? SyncRequested;

    private Window? _hostWindow;
    private Button? _maximizeButton;
    private TextBlock? _maximizeGlyph;
    private ChromeSettings _currentChrome = new();

    public CustomTitleBar()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _hostWindow = Window.GetWindow(this);
        if (_hostWindow is not null)
        {
            _hostWindow.StateChanged -= OnHostStateChanged;
            _hostWindow.StateChanged += OnHostStateChanged;
            RebuildWindowControls();
            UpdateMaximizeGlyph();
        }
    }

    public void FocusSearch()
    {
        TitleSearchBox.Focus();
        TitleSearchBox.SelectAll();
    }

    public void ApplyTheme(ThemePackage theme)
    {
        _currentChrome = theme.Chrome.Clone();

        ActiveThemeLabel.Text = theme.Metadata.Name;
        AppTitleText.Text = string.IsNullOrWhiteSpace(_currentChrome.CustomAppTitle) ? "LightMail" : _currentChrome.CustomAppTitle;
        AppIconBadge.Visibility = _currentChrome.ShowAppIcon ? Visibility.Visible : Visibility.Collapsed;
        AppTitleText.Visibility = _currentChrome.ShowAppTitle ? Visibility.Visible : Visibility.Collapsed;
        ThemePill.Visibility = _currentChrome.ShowAppTitle ? Visibility.Visible : Visibility.Collapsed;
        TitleBarSearchContainer.Visibility = _currentChrome.ShowSearchInTitleBar ? Visibility.Visible : Visibility.Collapsed;
        QuickActionsPanel.Visibility = _currentChrome.ShowQuickActionsInTitleBar ? Visibility.Visible : Visibility.Collapsed;

        // If native title bar is restored, hide our custom caption buttons so there are no duplicate controls
        if (!_currentChrome.HideNativeTitleBar)
        {
            LeftControlsHost.Visibility = Visibility.Collapsed;
            RightControlsHost.Visibility = Visibility.Collapsed;
            _maximizeButton = null;
        }
        else
        {
            RebuildWindowControls();
        }
    }

    public Rect? GetMaximizeButtonScreenRect()
    {
        if (_maximizeButton is null || !_maximizeButton.IsVisible || PresentationSource.FromVisual(_maximizeButton) is null)
        {
            return null;
        }

        var topLeft = _maximizeButton.PointToScreen(new Point(0, 0));
        var bottomRight = _maximizeButton.PointToScreen(new Point(_maximizeButton.ActualWidth, _maximizeButton.ActualHeight));
        return new Rect(topLeft, bottomRight);
    }

    private void RebuildWindowControls()
    {
        var panel = BuildControlsPanel(_currentChrome.WindowControlsStyle, _currentChrome.WindowControlsPosition);

        if (_currentChrome.WindowControlsPosition == WindowControlsPosition.Left)
        {
            RightControlsHost.Content = null;
            RightControlsHost.Visibility = Visibility.Collapsed;
            LeftControlsHost.Content = panel;
            LeftControlsHost.Visibility = Visibility.Visible;
        }
        else
        {
            LeftControlsHost.Content = null;
            LeftControlsHost.Visibility = Visibility.Collapsed;
            RightControlsHost.Content = panel;
            RightControlsHost.Visibility = Visibility.Visible;
        }

        UpdateMaximizeGlyph();
    }

    private StackPanel BuildControlsPanel(WindowControlsStyle style, WindowControlsPosition position)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        var minBtn = CreateCaptionButton(style, "Minimize", "\uE921", "#FFBD2E", isClose: false, OnMinimizeClick);
        var maxBtn = CreateCaptionButton(style, "Maximize / Restore", "\uE922", "#27C93F", isClose: false, OnMaximizeRestoreClick);
        var closeBtn = CreateCaptionButton(style, "Close", "\uE8BB", "#FF5F56", isClose: true, OnCloseClick);

        _maximizeButton = maxBtn;
        _maximizeGlyph = maxBtn.Content as TextBlock;

        if (position == WindowControlsPosition.Left && style == WindowControlsStyle.TrafficLights)
        {
            panel.Margin = new Thickness(12, 0, 4, 0);
            panel.Children.Add(closeBtn);
            panel.Children.Add(minBtn);
            panel.Children.Add(maxBtn);
        }
        else
        {
            if (style is WindowControlsStyle.TrafficLights or WindowControlsStyle.MinimalDots or WindowControlsStyle.OutlineSquare)
            {
                panel.Margin = new Thickness(6, 0, 10, 0);
            }

            panel.Children.Add(minBtn);
            panel.Children.Add(maxBtn);
            panel.Children.Add(closeBtn);
        }

        return panel;
    }

    private Button CreateCaptionButton(
        WindowControlsStyle style,
        string tooltip,
        string win11Glyph,
        string trafficColorHex,
        bool isClose,
        RoutedEventHandler handler)
    {
        var btn = new Button
        {
            ToolTip = tooltip,
            Focusable = false
        };
        WindowChrome.SetIsHitTestVisibleInChrome(btn, true);
        btn.Click += handler;

        switch (style)
        {
            case WindowControlsStyle.TrafficLights:
                btn.Style = (Style)FindResource("LM.Button.Ghost");
                btn.Width = 24;
                btn.Height = 24;
                btn.Padding = new Thickness(0);
                btn.Margin = new Thickness(2, 0, 2, 0);
                btn.Content = new Ellipse
                {
                    Width = 12,
                    Height = 12,
                    Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(trafficColorHex))
                };
                break;

            case WindowControlsStyle.MinimalDots:
                btn.Style = (Style)FindResource("LM.Button.Ghost");
                btn.Width = 28;
                btn.Height = 28;
                btn.Padding = new Thickness(0);
                btn.Margin = new Thickness(1, 0, 1, 0);
                var dot = new Ellipse
                {
                    Width = isClose ? 9 : 8,
                    Height = isClose ? 9 : 8
                };
                dot.SetResourceReference(Shape.FillProperty, isClose ? "LM.Brush.CloseButtonHover" : "LM.Brush.TextSecondary");
                btn.Content = dot;
                break;

            case WindowControlsStyle.OutlineSquare:
                btn.Style = (Style)FindResource(isClose ? "LM.CaptionButton.Close" : "LM.Button.Subtle");
                btn.Width = 30;
                btn.Height = 26;
                btn.Padding = new Thickness(0);
                btn.Margin = new Thickness(3, 0, 0, 0);
                btn.Content = new TextBlock
                {
                    Text = win11Glyph,
                    FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    FontSize = 10,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                break;

            default:
                btn.Style = (Style)FindResource(isClose ? "LM.CaptionButton.Close" : "LM.CaptionButton");
                btn.Content = new TextBlock
                {
                    Text = win11Glyph,
                    FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    FontSize = 10
                };
                break;
        }

        return btn;
    }

    private void OnHostStateChanged(object? sender, EventArgs e) => UpdateMaximizeGlyph();

    private void UpdateMaximizeGlyph()
    {
        if (_hostWindow is null || _maximizeGlyph is null)
        {
            return;
        }

        _maximizeGlyph.Text = _hostWindow.WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        if (_hostWindow is not null)
        {
            SystemCommands.MinimizeWindow(_hostWindow);
        }
    }

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        if (_hostWindow is null)
        {
            return;
        }

        if (_hostWindow.WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(_hostWindow);
        }
        else
        {
            SystemCommands.MaximizeWindow(_hostWindow);
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        if (_hostWindow is not null)
        {
            SystemCommands.CloseWindow(_hostWindow);
        }
    }

    private void OnOpenAppearanceClick(object sender, RoutedEventArgs e) =>
        OpenAppearanceRequested?.Invoke(this, EventArgs.Empty);

    private void OnToggleQuickThemeClick(object sender, RoutedEventArgs e) =>
        ToggleQuickThemeRequested?.Invoke(this, EventArgs.Empty);

    private void OnSyncClick(object sender, RoutedEventArgs e) =>
        SyncRequested?.Invoke(this, EventArgs.Empty);
}
