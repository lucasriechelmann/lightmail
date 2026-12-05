using System.Text.RegularExpressions;

namespace LightMail.Core.Privacy;

public sealed record EmailRenderOptions(
    bool AllowRemoteImages,
    bool IsDarkTheme,
    string BackgroundHex,
    string TextHex,
    string AccentHex,
    string FontFamily,
    double FontSizePt);

public sealed record SanitizedHtmlResult(
    string DocumentHtml,
    int TrackersBlockedCount,
    int ScriptsRemovedCount);

public static partial class HtmlEmailSanitizer
{
    [GeneratedRegex(@"<script\b[^>]*>[\s\S]*?</script>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ScriptTagRegex();

    [GeneratedRegex(@"<iframe\b[^>]*>[\s\S]*?</iframe>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex IframeTagRegex();

    [GeneratedRegex(@"<object\b[^>]*>[\s\S]*?</object>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ObjectTagRegex();

    [GeneratedRegex(@"<meta[^>]+http-equiv\s*=\s*[""']?refresh[""']?[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex MetaRefreshRegex();

    [GeneratedRegex(@"\s+on[a-z]+\s*=\s*([""'][\s\S]*?[""']|[^\s>]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex InlineEventHandlerRegex();

    [GeneratedRegex(@"javascript\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex JavaScriptUriRegex();

    // Matches classic 1x1 / 0x0 hidden tracking pixels in <img> tags
    [GeneratedRegex(@"<img\b[^>]*(?:(?:width\s*=\s*[""']?[01](?:px)?[""']?[^>]*height\s*=\s*[""']?[01](?:px)?[""']?)|(?:height\s*=\s*[""']?[01](?:px)?[""']?[^>]*width\s*=\s*[""']?[01](?:px)?[""']?)|(?:display\s*:\s*none)|(?:visibility\s*:\s*hidden))[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex TrackingPixelRegex();

    [GeneratedRegex(@"<base\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex BaseTagRegex();

    public static SanitizedHtmlResult BuildSandboxedDocument(string rawHtml, EmailRenderOptions options)
    {
        var html = rawHtml ?? string.Empty;
        var scriptsRemoved = 0;
        var trackersBlocked = 0;

        html = ScriptTagRegex().Replace(html, _ => { scriptsRemoved++; return string.Empty; });
        html = IframeTagRegex().Replace(html, _ => { scriptsRemoved++; return string.Empty; });
        html = ObjectTagRegex().Replace(html, _ => { scriptsRemoved++; return string.Empty; });
        html = MetaRefreshRegex().Replace(html, string.Empty);
        html = BaseTagRegex().Replace(html, string.Empty);
        html = InlineEventHandlerRegex().Replace(html, _ => { scriptsRemoved++; return string.Empty; });
        html = JavaScriptUriRegex().Replace(html, "blocked:");

        // Always strip 1x1 / invisible tracking pixels even if user allows normal images
        html = TrackingPixelRegex().Replace(html, _ => { trackersBlocked++; return string.Empty; });

        var imgPolicy = options.AllowRemoteImages
            ? "img-src data: cid: https: http:;"
            : "img-src data: cid:;";

        var csp = $"default-src 'none'; {imgPolicy} style-src 'unsafe-inline'; font-src data:;";
        var colorScheme = options.IsDarkTheme ? "dark" : "light";

        var headInjection = $$"""
            <meta charset="utf-8" />
            <meta http-equiv="Content-Security-Policy" content="{{csp}}" />
            <meta name="color-scheme" content="{{colorScheme}}" />
            <style>
                :root { color-scheme: {{colorScheme}}; }
                html, body {
                    margin: 0;
                    padding: 12px 14px;
                    background-color: {{SafeCssColor(options.BackgroundHex, options.IsDarkTheme ? "#1E2127" : "#FFFFFF")}};
                    color: {{SafeCssColor(options.TextHex, options.IsDarkTheme ? "#F3F4F6" : "#1A1A1A")}};
                    font-family: '{{SafeCssFont(options.FontFamily)}}', 'Segoe UI', sans-serif;
                    font-size: {{options.FontSizePt:F1}}px;
                    line-height: 1.55;
                    overflow-wrap: break-word;
                    word-wrap: break-word;
                }
                a { color: {{SafeCssColor(options.AccentHex, "#4CC2FF")}}; }
                img { max-width: 100%; height: auto; }
                table { max-width: 100%; }
                pre, code { white-space: pre-wrap; font-family: 'Cascadia Mono', Consolas, monospace; }
                blockquote {
                    border-left: 3px solid {{SafeCssColor(options.AccentHex, "#4CC2FF")}};
                    margin: 8px 0;
                    padding: 4px 12px;
                    opacity: 0.85;
                }
            </style>
            """;

        string fullDoc;
        if (html.Contains("<head", StringComparison.OrdinalIgnoreCase))
        {
            fullDoc = Regex.Replace(html, @"<head\b[^>]*>", m => $"{m.Value}\n{headInjection}", RegexOptions.IgnoreCase);
        }
        else if (html.Contains("<html", StringComparison.OrdinalIgnoreCase))
        {
            fullDoc = Regex.Replace(html, @"<html\b[^>]*>", m => $"{m.Value}\n<head>{headInjection}</head>", RegexOptions.IgnoreCase);
        }
        else
        {
            fullDoc = $"<!DOCTYPE html><html><head>{headInjection}</head><body>{html}</body></html>";
        }

        return new SanitizedHtmlResult(fullDoc, trackersBlocked, scriptsRemoved);
    }

    private static string SafeCssColor(string? hex, string fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        var trimmed = hex.Trim();
        // Convert WPF #AARRGGBB to CSS #RRGGBBAA or strip alpha for solid readability
        if (trimmed.Length == 9 && trimmed[0] == '#')
        {
            return $"#{trimmed[3..9]}";
        }

        return trimmed.Length is 4 or 7 && trimmed[0] == '#' ? trimmed : fallback;
    }

    private static string SafeCssFont(string? font)
    {
        if (string.IsNullOrWhiteSpace(font))
        {
            return "Segoe UI Variable Text";
        }

        return font.Replace("'", string.Empty).Replace("\"", string.Empty).Trim();
    }
}
