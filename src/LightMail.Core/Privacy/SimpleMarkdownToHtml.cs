using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace LightMail.Core.Privacy;

public static partial class SimpleMarkdownToHtml
{
    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex BoldRegex();

    [GeneratedRegex(@"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)")]
    private static partial Regex ItalicRegex();

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex InlineCodeRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\((https?://[^\s\)]+)\)")]
    private static partial Regex LinkRegex();

    public static string Convert(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.Append("<div style=\"font-family:'Segoe UI',sans-serif;font-size:14px;line-height:1.55;\">");

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var inList = false;

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.TrimStart();
            if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
            {
                if (!inList)
                {
                    sb.Append("<ul>");
                    inList = true;
                }

                sb.Append("<li>").Append(FormatInline(trimmed[2..])).Append("</li>");
                continue;
            }

            if (inList)
            {
                sb.Append("</ul>");
                inList = false;
            }

            if (string.IsNullOrWhiteSpace(rawLine))
            {
                sb.Append("<br/>");
            }
            else if (trimmed.StartsWith("> ", StringComparison.Ordinal))
            {
                sb.Append("<blockquote style=\"border-left:3px solid #4CC2FF;margin:6px 0;padding:2px 10px;opacity:0.85;\">")
                  .Append(FormatInline(trimmed[2..]))
                  .Append("</blockquote>");
            }
            else
            {
                sb.Append("<p style=\"margin:0 0 8px 0;\">").Append(FormatInline(rawLine)).Append("</p>");
            }
        }

        if (inList)
        {
            sb.Append("</ul>");
        }

        sb.Append("</div>");
        return sb.ToString();
    }

    private static string FormatInline(string text)
    {
        var encoded = WebUtility.HtmlEncode(text);
        encoded = LinkRegex().Replace(encoded, "<a href=\"$2\">$1</a>");
        encoded = BoldRegex().Replace(encoded, "<strong>$1</strong>");
        encoded = ItalicRegex().Replace(encoded, "<em>$1</em>");
        encoded = InlineCodeRegex().Replace(encoded, "<code style=\"background:rgba(128,128,128,0.18);padding:1px 4px;border-radius:3px;\">$1</code>");
        return encoded;
    }
}
