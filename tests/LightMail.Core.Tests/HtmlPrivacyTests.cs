using LightMail.Core.Privacy;
using Xunit;

namespace LightMail.Core.Tests;

public sealed class HtmlPrivacyTests
{
    private static EmailRenderOptions CreateOptions(bool allowRemoteImages = false) => new(
        AllowRemoteImages: allowRemoteImages,
        IsDarkTheme: true,
        BackgroundHex: "#CC272727",
        TextHex: "#F3F3F3",
        AccentHex: "#4CC2FF",
        FontFamily: "Segoe UI Variable Text",
        FontSizePt: 14);

    [Fact]
    public void BuildSandboxedDocument_StripsScriptsIframesHandlersAndTrackingPixels()
    {
        const string malicious = """
            <html>
              <body>
                <p onclick="steal()">Hello</p>
                <script>alert('xss')</script>
                <iframe src="https://evil.test"></iframe>
                <a href="javascript:evil()">Click</a>
                <img src="https://tracker.test/open.gif" width="1" height="1" />
                <img src="https://cdn.test/banner.png" width="600" height="200" />
              </body>
            </html>
            """;

        var result = HtmlEmailSanitizer.BuildSandboxedDocument(malicious, CreateOptions(allowRemoteImages: false));

        Assert.DoesNotContain("<script", result.DocumentHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", result.DocumentHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick=", result.DocumentHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", result.DocumentHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tracker.test/open.gif", result.DocumentHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("img-src data: cid:;", result.DocumentHtml);
        Assert.Contains("background-color: #272727;", result.DocumentHtml);
        Assert.Equal(1, result.TrackersBlockedCount);
        Assert.True(result.ScriptsRemovedCount >= 3);
    }

    [Fact]
    public void BuildSandboxedDocument_AllowsHttpsImagesInCspOnlyWhenExplicitlyAllowed()
    {
        const string html = "<p>Newsletter</p><img src=\"https://cdn.test/photo.jpg\" width=\"400\" height=\"300\" />";

        var blocked = HtmlEmailSanitizer.BuildSandboxedDocument(html, CreateOptions(allowRemoteImages: false));
        var allowed = HtmlEmailSanitizer.BuildSandboxedDocument(html, CreateOptions(allowRemoteImages: true));

        Assert.Contains("img-src data: cid:;", blocked.DocumentHtml);
        Assert.DoesNotContain("https: http:;", blocked.DocumentHtml);
        Assert.Contains("img-src data: cid: https: http:;", allowed.DocumentHtml);
    }

    [Fact]
    public void SimpleMarkdownToHtml_FormatsMarkdownSafelyAndEscapesRawHtml()
    {
        const string input = """
            Hello **Lucas**, check *this* `snippet` and [LightMail](https://example.com).
            - Item one
            - Item <script>bad()</script>
            > Quoted reply
            """;

        var html = SimpleMarkdownToHtml.Convert(input);

        Assert.Contains("<strong>Lucas</strong>", html);
        Assert.Contains("<em>this</em>", html);
        Assert.Contains(">snippet</code>", html);
        Assert.Contains("<a href=\"https://example.com\">LightMail</a>", html);
        Assert.Contains("<ul><li>Item one</li>", html);
        Assert.Contains("&lt;script&gt;bad()&lt;/script&gt;", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("<blockquote", html);
    }
}
