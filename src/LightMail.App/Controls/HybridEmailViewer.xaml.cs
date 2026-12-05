using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Messaging;
using LightMail.App.Services;
using LightMail.Core.Models;
using LightMail.Core.Privacy;
using LightMail.Core.Theming;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace LightMail.App.Controls;

public partial class HybridEmailViewer :
    UserControl,
    IRecipient<ThemeAppliedMessage>,
    IRecipient<ReclaimWebViewMemoryMessage>
{
    public static readonly DependencyProperty MessageProperty =
        DependencyProperty.Register(
            nameof(Message),
            typeof(MailMessageItem),
            typeof(HybridEmailViewer),
            new PropertyMetadata(null, OnRenderInputsChanged));

    public static readonly DependencyProperty AllowRemoteImagesProperty =
        DependencyProperty.Register(
            nameof(AllowRemoteImages),
            typeof(bool),
            typeof(HybridEmailViewer),
            new PropertyMetadata(false, OnRenderInputsChanged));

    public static readonly DependencyProperty PreferPlainTextProperty =
        DependencyProperty.Register(
            nameof(PreferPlainText),
            typeof(bool),
            typeof(HybridEmailViewer),
            new PropertyMetadata(false, OnRenderInputsChanged));

    public static readonly DependencyProperty ActiveEngineDescriptionProperty =
        DependencyProperty.Register(
            nameof(ActiveEngineDescription),
            typeof(string),
            typeof(HybridEmailViewer),
            new PropertyMetadata("Native WPF Reader (0 MB Chromium)"));

    private static readonly Regex UrlRegex = new(
        @"https?://[^\s<>""'\)\]]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private WebView2? _webView;
    private bool _webViewInitialized;
    private bool _webViewUnavailable;
    private ThemePackage _currentTheme = new();

    public MailMessageItem? Message
    {
        get => (MailMessageItem?)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public bool AllowRemoteImages
    {
        get => (bool)GetValue(AllowRemoteImagesProperty);
        set => SetValue(AllowRemoteImagesProperty, value);
    }

    public bool PreferPlainText
    {
        get => (bool)GetValue(PreferPlainTextProperty);
        set => SetValue(PreferPlainTextProperty, value);
    }

    public string ActiveEngineDescription
    {
        get => (string)GetValue(ActiveEngineDescriptionProperty);
        private set => SetValue(ActiveEngineDescriptionProperty, value);
    }

    public HybridEmailViewer()
    {
        InitializeComponent();
        WeakReferenceMessenger.Default.Register<ThemeAppliedMessage>(this);
        WeakReferenceMessenger.Default.Register<ReclaimWebViewMemoryMessage>(this);
        Unloaded += (_, _) => WeakReferenceMessenger.Default.UnregisterAll(this);
    }

    public void Receive(ThemeAppliedMessage message)
    {
        _currentTheme = message.Value;
        _ = RenderCurrentMessageAsync();
    }

    public void Receive(ReclaimWebViewMemoryMessage message)
    {
        Dispatcher.Invoke(UnloadWebViewForMemoryReclaim);
    }

    public void UnloadWebViewForMemoryReclaim()
    {
        if (_webView is null)
        {
            return;
        }

        WebViewHost.Content = null;
        WebViewHost.Visibility = Visibility.Collapsed;
        _webView.Dispose();
        _webView = null;
        _webViewInitialized = false;
    }

    private static void OnRenderInputsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is HybridEmailViewer viewer)
        {
            _ = viewer.RenderCurrentMessageAsync();
        }
    }

    private async Task RenderCurrentMessageAsync()
    {
        var msg = Message;
        if (msg is null)
        {
            NativeReader.Document = new FlowDocument();
            NativeReader.Visibility = Visibility.Visible;
            WebViewHost.Visibility = Visibility.Collapsed;
            ActiveEngineDescription = "Native WPF Reader (0 MB Chromium)";
            return;
        }

        var shouldUseRichHtml = !PreferPlainText
                                && !_webViewUnavailable
                                && msg.HasComplexHtml
                                && !string.IsNullOrWhiteSpace(msg.HtmlBody);

        if (!shouldUseRichHtml)
        {
            RenderNativeFlowDocument(msg);
            return;
        }

        var ready = await EnsureWebViewInitializedAsync();
        if (!ready || _webView?.CoreWebView2 is null)
        {
            RenderNativeFlowDocument(msg);
            return;
        }

        var isDark = _currentTheme.BaseTheme != BaseThemeMode.Light;
        var renderOptions = new EmailRenderOptions(
            AllowRemoteImages: AllowRemoteImages,
            IsDarkTheme: isDark,
            BackgroundHex: _currentTheme.Palette.ReadingPaneBackground,
            TextHex: _currentTheme.Palette.TextPrimary,
            AccentHex: _currentTheme.Palette.Accent,
            FontFamily: _currentTheme.Typography.ReaderFontFamily,
            FontSizePt: _currentTheme.Typography.ReaderFontSize);

        var sanitized = HtmlEmailSanitizer.BuildSandboxedDocument(msg.HtmlBody!, renderOptions);

        NativeReader.Visibility = Visibility.Collapsed;
        WebViewHost.Visibility = Visibility.Visible;
        _webView.NavigateToString(sanitized.DocumentHtml);

        var trackerNote = sanitized.TrackersBlockedCount > 0
            ? $" · {sanitized.TrackersBlockedCount} tracker(s) stripped"
            : string.Empty;
        ActiveEngineDescription = $"Sandboxed WebView2 (JS Off · Strict CSP{trackerNote})";
    }

    private void RenderNativeFlowDocument(MailMessageItem msg)
    {
        WebViewHost.Visibility = Visibility.Collapsed;
        NativeReader.Visibility = Visibility.Visible;

        var doc = new FlowDocument
        {
            PagePadding = new Thickness(4),
            LineHeight = 22
        };
        doc.SetResourceReference(FlowDocument.FontFamilyProperty, "LM.Font.ReaderFamily");
        doc.SetResourceReference(FlowDocument.FontSizeProperty, "LM.Font.ReaderSize");
        doc.SetResourceReference(FlowDocument.ForegroundProperty, "LM.Brush.TextPrimary");

        var text = msg.PlainTextBody ?? string.Empty;
        var lines = text.Replace("\r\n", "\n").Split('\n');

        foreach (var line in lines)
        {
            var isQuote = line.TrimStart().StartsWith('>');
            var paragraph = new Paragraph
            {
                Margin = new Thickness(isQuote ? 10 : 0, 0, 0, string.IsNullOrWhiteSpace(line) ? 8 : 3)
            };

            if (isQuote)
            {
                paragraph.BorderThickness = new Thickness(2.5, 0, 0, 0);
                paragraph.Padding = new Thickness(10, 1, 0, 1);
                paragraph.SetResourceReference(Paragraph.BorderBrushProperty, "LM.Brush.Accent");
                paragraph.SetResourceReference(Paragraph.ForegroundProperty, "LM.Brush.TextSecondary");
            }

            AppendInlinesWithLinks(paragraph, line);
            doc.Blocks.Add(paragraph);
        }

        NativeReader.Document = doc;
        ActiveEngineDescription = _webViewUnavailable && msg.HasComplexHtml
            ? "Native WPF Reader (WebView2 Runtime unavailable)"
            : "Native WPF Flow Reader (0 MB Chromium)";
    }

    private static void AppendInlinesWithLinks(Paragraph paragraph, string line)
    {
        var lastIndex = 0;
        foreach (Match match in UrlRegex.Matches(line))
        {
            if (match.Index > lastIndex)
            {
                paragraph.Inlines.Add(new Run(line[lastIndex..match.Index]));
            }

            var url = match.Value;
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                var link = new Hyperlink(new Run(url))
                {
                    NavigateUri = uri
                };
                link.SetResourceReference(Hyperlink.ForegroundProperty, "LM.Brush.Accent");
                link.RequestNavigate += (_, e) =>
                {
                    OpenExternalUri(e.Uri.AbsoluteUri);
                    e.Handled = true;
                };
                paragraph.Inlines.Add(link);
            }
            else
            {
                paragraph.Inlines.Add(new Run(url));
            }

            lastIndex = match.Index + match.Length;
        }

        if (lastIndex < line.Length)
        {
            paragraph.Inlines.Add(new Run(line[lastIndex..]));
        }
    }

    private async Task<bool> EnsureWebViewInitializedAsync()
    {
        if (_webViewInitialized && _webView?.CoreWebView2 is not null)
        {
            return true;
        }

        try
        {
            if (_webView is null)
            {
                _webView = new WebView2
                {
                    DefaultBackgroundColor = System.Drawing.Color.Transparent
                };
                WebViewHost.Content = _webView;
            }

            var userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LightMail",
                "WebView2Data");
            Directory.CreateDirectory(userDataDir);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
            await _webView.EnsureCoreWebView2Async(env);

            var core = _webView.CoreWebView2;
            core.Settings.IsScriptEnabled = false;
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = true;

            core.NavigationStarting += (_, args) =>
            {
                if (args.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    args.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                    args.Uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
                {
                    args.Cancel = true;
                    OpenExternalUri(args.Uri);
                }
            };

            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (!string.IsNullOrWhiteSpace(args.Uri))
                {
                    OpenExternalUri(args.Uri);
                }
            };

            _webViewInitialized = true;
            return true;
        }
        catch
        {
            _webViewUnavailable = true;
            UnloadWebViewForMemoryReclaim();
            return false;
        }
    }

    private static void OpenExternalUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors on malformed URIs.
        }
    }
}
