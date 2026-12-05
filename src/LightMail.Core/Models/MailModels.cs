namespace LightMail.Core.Models;

public enum NavigationSection
{
    Mail,
    Calendar,
    Contacts,
    Appearance,
    Settings
}

public enum MailProviderType
{
    ImapSmtp,
    GmailOAuth2,
    Microsoft365OAuth2
}

public enum FolderKind
{
    UnifiedInbox,
    Inbox,
    Unread,
    Flagged,
    Snoozed,
    Sent,
    Drafts,
    Archive,
    Spam,
    Trash,
    Custom
}

public sealed record ProviderPreset(
    string Key,
    string Name,
    MailProviderType ProviderType,
    string ImapHost,
    int ImapPort,
    bool ImapUseSsl,
    string SmtpHost,
    int SmtpPort,
    bool SmtpUseSsl,
    string DefaultAccentHex,
    string SetupHint);

public sealed class AccountEntity
{
    public string Id { get; set; } = $"acc-{Guid.NewGuid():N}"[..12];
    public string DisplayName { get; set; } = string.Empty;
    public string EmailAddress { get; set; } = string.Empty;
    public MailProviderType Provider { get; set; } = MailProviderType.ImapSmtp;
    public string AccentHex { get; set; } = "#4CC2FF";

    public string ImapHost { get; set; } = string.Empty;
    public int ImapPort { get; set; } = 993;
    public bool ImapUseSsl { get; set; } = true;

    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 465;
    public bool SmtpUseSsl { get; set; } = true;

    public string Username { get; set; } = string.Empty;
    public string EncryptedSecret { get; set; } = string.Empty;

    public DateTimeOffset? LastSyncUtc { get; set; }
    public bool IsEnabled { get; set; } = true;
}

public sealed record MailAccount(
    string Id,
    string DisplayName,
    string EmailAddress,
    MailProviderType Provider,
    string AccentHex,
    int UnreadCount);

public sealed record MailFolder(
    string Id,
    string? AccountId,
    string Name,
    FolderKind Kind,
    int UnreadCount,
    string RemoteName = "",
    uint UidValidity = 0);

public sealed record MailMessageItem(
    string Id,
    string AccountId,
    string AccountLabel,
    string AccountAccentHex,
    string FolderId,
    string SenderName,
    string SenderEmail,
    IReadOnlyList<string> Recipients,
    string Subject,
    string PreviewSnippet,
    string PlainTextBody,
    string? HtmlBody,
    DateTimeOffset ReceivedAt,
    bool IsUnread,
    bool IsFlagged,
    bool HasAttachments,
    IReadOnlyList<string> AttachmentNames,
    bool HasRemoteImages,
    bool HasComplexHtml,
    int ThreadCount = 1,
    uint RemoteUid = 0,
    string RemoteFolderName = "",
    string MessageIdHeader = "",
    DateTimeOffset? SnoozedUntilUtc = null)
{
    public string SenderInitials
    {
        get
        {
            var parts = SenderName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return "?";
            }

            if (parts.Length == 1)
            {
                return parts[0][0].ToString().ToUpperInvariant();
            }

            return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}";
        }
    }
}

public sealed record OutgoingEmailRequest(
    string AccountId,
    IReadOnlyList<string> To,
    IReadOnlyList<string> Cc,
    string Subject,
    string PlainTextBody,
    string? HtmlBody = null,
    string? InReplyToMessageId = null,
    IReadOnlyList<string>? AttachmentFilePaths = null);

public sealed record ConnectionTestResult(
    bool Success,
    string Message,
    int FolderCount = 0);

public sealed class MailDraftEntity
{
    public string Id { get; set; } = $"drf-{Guid.NewGuid():N}"[..12];
    public string AccountId { get; set; } = string.Empty;
    public string ToText { get; set; } = string.Empty;
    public string CcText { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string BodyText { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed record SyncProgressReport(
    string AccountId,
    string AccountEmail,
    string Stage,
    int SyncedMessages = 0,
    string? Error = null);
