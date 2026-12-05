using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LightMail.Core.Theming;

namespace LightMail.App.Controls;

public partial class ColorPickerField : UserControl
{
    public static readonly DependencyProperty HexColorProperty =
        DependencyProperty.Register(
            nameof(HexColor),
            typeof(string),
            typeof(ColorPickerField),
            new FrameworkPropertyMetadata(
                "#4CC2FF",
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnHexColorChanged));

    public static readonly DependencyProperty AllowAlphaProperty =
        DependencyProperty.Register(
            nameof(AllowAlpha),
            typeof(bool),
            typeof(ColorPickerField),
            new PropertyMetadata(true, OnAllowAlphaChanged));

    private static readonly string[] PresetSwatches =
    [
        "#4CC2FF", "#0067C0", "#818CF8", "#A855F7", "#EC4899", "#EF4444", "#F97316", "#22C55E", "#2DD4BF",
        "#FFFFFF", "#F3F3F3", "#9CA3AF", "#272727", "#181A1F", "#090B0E", "#14FFFFFF", "#1FFFFFFF", "#00000000"
    ];

    private bool _isInitialized;
    private bool _suppressUpdates;
    private bool _isDraggingSv;
    private double _hue = 200;
    private double _saturation = 0.7;
    private double _value = 1.0;
    private byte _alpha = 255;

    public string HexColor
    {
        get => (string)GetValue(HexColorProperty);
        set => SetValue(HexColorProperty, value);
    }

    public bool AllowAlpha
    {
        get => (bool)GetValue(AllowAlphaProperty);
        set => SetValue(AllowAlphaProperty, value);
    }

    public ColorPickerField()
    {
        InitializeComponent();
        _isInitialized = true;
        BuildQuickSwatches();
        Loaded += (_, _) => SyncFromHex(HexColor);
    }

    private static void OnHexColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColorPickerField picker && picker._isInitialized && !picker._suppressUpdates)
        {
            picker.SyncFromHex(e.NewValue as string);
        }
    }

    private static void OnAllowAlphaChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColorPickerField picker && picker._isInitialized && picker.AlphaSection is not null)
        {
            picker.AlphaSection.Visibility = picker.AllowAlpha ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void BuildQuickSwatches()
    {
        QuickSwatchesPanel.Children.Clear();
        foreach (var hex in PresetSwatches)
        {
            if (!ColorMath.TryParseHex(hex, out var rgba))
            {
                continue;
            }

            var btn = new Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 4, 4),
                Padding = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = hex == "#00000000" ? "Transparent (#00000000)" : hex,
                Style = (Style)FindResource("LM.Button.Ghost")
            };

            var inner = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(rgba.A, rgba.R, rgba.G, rgba.B))
            };
            inner.SetResourceReference(Border.BorderBrushProperty, "LM.Brush.Border");
            btn.Content = inner;

            btn.Click += (_, _) =>
            {
                var target = AllowAlpha ? hex : ColorMath.ToHex(rgba with { A = 255 });
                HexColor = target;
                SyncFromHex(target);
            };

            QuickSwatchesPanel.Children.Add(btn);
        }
    }

    private void SyncFromHex(string? hex)
    {
        if (!_isInitialized || !ColorMath.TryParseHex(hex, out var rgba))
        {
            return;
        }

        if (!AllowAlpha)
        {
            rgba = rgba with { A = 255 };
        }

        var hsv = ColorMath.RgbToHsv(rgba);
        _suppressUpdates = true;
        try
        {
            _hue = hsv.Hue;
            _saturation = hsv.Saturation;
            _value = hsv.Value;
            _alpha = rgba.A;

            HueSlider.Value = _hue;
            AlphaSlider.Value = _alpha;
            AlphaSection.Visibility = AllowAlpha ? Visibility.Visible : Visibility.Collapsed;
            UpdateVisuals(rgba);
        }
        finally
        {
            _suppressUpdates = false;
        }
    }

    private void CommitFromHsv()
    {
        var rgba = ColorMath.HsvToRgb(new HsvColor(_hue, _saturation, _value, AllowAlpha ? _alpha : (byte)255));
        var hex = ColorMath.ToHex(rgba);

        _suppressUpdates = true;
        try
        {
            HexColor = hex;
            UpdateVisuals(rgba);
        }
        finally
        {
            _suppressUpdates = false;
        }
    }

    private void UpdateVisuals(RgbaColor rgba)
    {
        if (!_isInitialized || PopupPreviewSwatch is null || SwatchPreviewBorder is null)
        {
            return;
        }

        var pureHue = ColorMath.HsvToRgb(new HsvColor(_hue, 1.0, 1.0, 255));
        HueBaseRect.Fill = new SolidColorBrush(Color.FromRgb(pureHue.R, pureHue.G, pureHue.B));

        var brush = new SolidColorBrush(Color.FromArgb(rgba.A, rgba.R, rgba.G, rgba.B));
        SwatchPreviewBorder.Background = brush;
        PopupPreviewSwatch.Background = brush;

        AlphaPercentText.Text = $"{Math.Round(rgba.A / 255.0 * 100)}%";
        AlphaGradientOverlay.Background = new LinearGradientBrush(
            Color.FromArgb(0, rgba.R, rgba.G, rgba.B),
            Color.FromArgb(255, rgba.R, rgba.G, rgba.B),
            new Point(0, 0.5),
            new Point(1, 0.5));

        PopupHexLabel.Text = ColorMath.ToHex(rgba);
        PositionSvThumb();
    }

    private void PositionSvThumb()
    {
        var w = SvCanvas.ActualWidth > 0 ? SvCanvas.ActualWidth : 238;
        var h = SvCanvas.ActualHeight > 0 ? SvCanvas.ActualHeight : 136;
        Canvas.SetLeft(SvThumb, Math.Clamp(_saturation * w - 7, -7, w - 7));
        Canvas.SetTop(SvThumb, Math.Clamp((1.0 - _value) * h - 7, -7, h - 7));
    }

    private void OnSwatchClick(object sender, RoutedEventArgs e)
    {
        SyncFromHex(HexColor);
        PickerPopup.IsOpen = !PickerPopup.IsOpen;
        if (PickerPopup.IsOpen)
        {
            Dispatcher.BeginInvoke(PositionSvThumb);
        }
    }

    private void OnDoneClick(object sender, RoutedEventArgs e) => PickerPopup.IsOpen = false;

    private void OnHueSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_isInitialized || _suppressUpdates) return;
        _hue = e.NewValue;
        CommitFromHsv();
    }

    private void OnAlphaSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_isInitialized || _suppressUpdates) return;
        _alpha = (byte)Math.Round(e.NewValue);
        CommitFromHsv();
    }

    private void OnSvMouseDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSv = true;
        SvCanvas.CaptureMouse();
        UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void OnSvMouseMove(object sender, MouseEventArgs e)
    {
        if (_isDraggingSv && e.LeftButton == MouseButtonState.Pressed)
        {
            UpdateSvFromPoint(e.GetPosition(SvCanvas));
        }
    }

    private void OnSvMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingSv)
        {
            _isDraggingSv = false;
            SvCanvas.ReleaseMouseCapture();
        }
    }

    private void UpdateSvFromPoint(Point pt)
    {
        var w = Math.Max(1, SvCanvas.ActualWidth);
        var h = Math.Max(1, SvCanvas.ActualHeight);
        _saturation = Math.Clamp(pt.X / w, 0.0, 1.0);
        _value = Math.Clamp(1.0 - (pt.Y / h), 0.0, 1.0);
        CommitFromHsv();
    }
}
