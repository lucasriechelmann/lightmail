using System.Net;
using System.Text.RegularExpressions;
using LightMail.Core.Models;
using MailKit;
using MimeKit;
using DomainMailFolder = LightMail.Core.Models.MailFolder;

namespace LightMail.Infrastructure.Mail;

public static partial class MimeMessageMapper
{
    [GeneratedRegex(@"<img[^>]+src\s*=\s*[""']?\s*https?://", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex RemoteImgTagRegex();

    [GeneratedRegex(@"url\(\s*[""']?\s*https?://", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex RemoteCssUrlRegex();

    [GeneratedRegex(@"<(table|style|svg|iframe|img|canvas)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ComplexHtmlTagRegex();

    [GeneratedRegex(@"<(script|style)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ScriptStyleBlockRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex MultiWhitespaceRegex();

    public static MailMessageItem Map(
        MimeMessage mime,
        AccountEntity account,
        DomainMailFolder folder,
        UniqueId uid,
        MessageFlags flags)
    {
        var sender = mime.From.Mailboxes.FirstOrDefault();
        var senderEmail = sender?.Address ?? "unknown@sender";
        var senderName = !string.IsNullOrWhiteSpace(sender?.Name) ? sender.Name : senderEmail;

        var recipients = mime.To.Mailboxes
            .Concat(mime.Cc.Mailboxes)
            .Select(m => m.Address)
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var htmlBody = mime.HtmlBody;
        var plainText = !string.IsNullOrWhiteSpace(mime.TextBody)
            ? mime.TextBody.Trim()
            : StripHtmlToPlainText(htmlBody);

        var snippet = BuildSnippet(plainText);

        var attachments = mime.Attachments
            .OfType<MimePart>()
            .Select(a => a.FileName)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n!)
            .ToList();

        var hasRemoteImages = DetectRemoteImages(htmlBody);
        var hasComplexHtml = DetectComplexHtml(htmlBody);

        var isUnread = !flags.HasFlag(MessageFlags.Seen);
        var isFlagged = flags.HasFlag(MessageFlags.Flagged);

        var accountLabel = string.IsNullOrWhiteSpace(account.DisplayName)
            ? account.EmailAddress
            : account.DisplayName;

        var id = $"{account.Id}:{folder.Id}:{uid.Id}";

        return new MailMessageItem(
            Id: id,
            AccountId: account.Id,
            AccountLabel: accountLabel,
            AccountAccentHex: account.AccentHex,
            FolderId: folder.Id,
            SenderName: senderName,
            SenderEmail: senderEmail,
            Recipients: recipients,
            Subject: string.IsNullOrWhiteSpace(mime.Subject) ? "(No Subject)" : mime.Subject.Trim(),
            PreviewSnippet: snippet,
            PlainTextBody: plainText,
            HtmlBody: htmlBody,
            ReceivedAt: mime.Date == DateTimeOffset.MinValue ? DateTimeOffset.UtcNow : mime.Date,
            IsUnread: isUnread,
            IsFlagged: isFlagged,
            HasAttachments: attachments.Count > 0,
            AttachmentNames: attachments,
            HasRemoteImages: hasRemoteImages,
            HasComplexHtml: hasComplexHtml,
            ThreadCount: 1,
            RemoteUid: uid.Id,
            RemoteFolderName: folder.RemoteName,
            MessageIdHeader: mime.MessageId ?? string.Empty);
    }

    public static bool DetectRemoteImages(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return false;
        }

        return RemoteImgTagRegex().IsMatch(html) || RemoteCssUrlRegex().IsMatch(html);
    }

    public static bool DetectComplexHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return false;
        }

        return ComplexHtmlTagRegex().IsMatch(html);
    }

    public static string StripHtmlToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var withoutScripts = ScriptStyleBlockRegex().Replace(html, " ");
        var withBreaks = withoutScripts
            .Replace("<br>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br/>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br />", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("</p>", "\n\n", StringComparison.OrdinalIgnoreCase)
            .Replace("</div>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("</tr>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("</td>", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("</li>", "\n", StringComparison.OrdinalIgnoreCase);

        var stripped = HtmlTagRegex().Replace(withBreaks, string.Empty);
        var decoded = WebUtility.HtmlDecode(stripped);

        var lines = decoded
            .Split('\n')
            .Select(line => MultiWhitespaceRegex().Replace(line, " ").Trim());

        return string.Join(Environment.NewLine, lines).Trim();
    }

    private static string BuildSnippet(string plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
        {
            return string.Empty;
        }

        var compact = MultiWhitespaceRegex().Replace(plainText, " ").Trim();
        return compact.Length <= 140 ? compact : $"{compact[..137]}...";
    }
}
