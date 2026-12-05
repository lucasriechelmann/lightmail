using LightMail.Core.Models;
using LightMail.Core.Theming;

namespace LightMail.Core.Contracts;

public interface IThemePackageService
{
    IReadOnlyList<ThemePackage> GetBuiltInPresets();
    Task<IReadOnlyList<ThemePackage>> LoadUserThemesAsync(CancellationToken ct = default);
    Task SaveUserThemeAsync(ThemePackage theme, CancellationToken ct = default);
    Task DeleteUserThemeAsync(string themeId, CancellationToken ct = default);

    Task<ThemePackage> LoadActiveThemeAsync(CancellationToken ct = default);
    Task SaveActiveThemeAsync(ThemePackage theme, CancellationToken ct = default);

    string SerializeToJson(ThemePackage theme, ThemeExportScope scope = ThemeExportScope.Full);
    ThemeValidationResult DeserializeFromJson(string json, ThemePackage? baseToMerge = null);

    string EncodeShareCode(ThemePackage theme, ThemeExportScope scope = ThemeExportScope.Full);
    ThemeValidationResult DecodeShareCode(string shareCode, ThemePackage? baseToMerge = null);
}

public interface ISampleMailService
{
    IReadOnlyList<MailAccount> GetAccounts();
    IReadOnlyList<MailFolder> GetFolders();
    IReadOnlyList<MailMessageItem> GetMessages();
}

public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedPayload);
}

public interface IMailStore
{
    Task InitializeAsync(CancellationToken ct = default);

    Task<IReadOnlyList<AccountEntity>> GetAccountsAsync(CancellationToken ct = default);
    Task<AccountEntity?> GetAccountByIdAsync(string accountId, CancellationToken ct = default);
    Task UpsertAccountAsync(AccountEntity account, CancellationToken ct = default);
    Task DeleteAccountAsync(string accountId, CancellationToken ct = default);

    Task<IReadOnlyList<MailFolder>> GetFoldersAsync(string? accountId = null, CancellationToken ct = default);
    Task UpsertFoldersAsync(IEnumerable<MailFolder> folders, CancellationToken ct = default);

    Task<HashSet<uint>> GetKnownRemoteUidsAsync(string folderId, CancellationToken ct = default);
    Task UpsertMessagesAsync(IEnumerable<MailMessageItem> messages, CancellationToken ct = default);

    Task<IReadOnlyList<MailMessageItem>> QueryMessagesAsync(
        string? folderId = null,
        FolderKind? virtualKind = null,
        string? searchQuery = null,
        int limit = 250,
        CancellationToken ct = default);

    Task UpdateMessageFlagsAsync(string messageId, bool isUnread, bool isFlagged, CancellationToken ct = default);
    Task SnoozeMessageAsync(string messageId, DateTimeOffset? snoozeUntilUtc, CancellationToken ct = default);
    Task MoveMessageToFolderAsync(string messageId, string targetFolderId, string targetRemoteFolderName, CancellationToken ct = default);
    Task DeleteMessageAsync(string messageId, CancellationToken ct = default);
    Task<int> GetTotalMessageCountAsync(CancellationToken ct = default);

    Task<IReadOnlyList<MailDraftEntity>> GetDraftsAsync(CancellationToken ct = default);
    Task UpsertDraftAsync(MailDraftEntity draft, CancellationToken ct = default);
    Task DeleteDraftAsync(string draftId, CancellationToken ct = default);

    Task<bool> IsSenderTrustedAsync(string senderEmail, CancellationToken ct = default);
    Task TrustSenderAsync(string senderEmail, CancellationToken ct = default);

    Task<IReadOnlyList<MailFilterRule>> GetRulesAsync(CancellationToken ct = default);
    Task UpsertRuleAsync(MailFilterRule rule, CancellationToken ct = default);
    Task DeleteRuleAsync(string ruleId, CancellationToken ct = default);

    Task<string> GetSignatureAsync(string accountIdOrDefault = "default", CancellationToken ct = default);
    Task SaveSignatureAsync(string accountIdOrDefault, string signatureText, CancellationToken ct = default);

    Task<IReadOnlyList<ContactEntity>> GetContactsAsync(string? searchQuery = null, CancellationToken ct = default);
    Task UpsertContactAsync(ContactEntity contact, CancellationToken ct = default);
    Task UpsertAutoContactAsync(string displayName, string emailAddress, CancellationToken ct = default);
    Task DeleteContactAsync(string contactId, CancellationToken ct = default);

    Task<IReadOnlyList<CalendarEventEntity>> GetCalendarEventsAsync(DateTimeOffset rangeStart, DateTimeOffset rangeEnd, CancellationToken ct = default);
    Task UpsertCalendarEventAsync(CalendarEventEntity calendarEvent, CancellationToken ct = default);
    Task DeleteCalendarEventAsync(string eventId, CancellationToken ct = default);
}

public interface IMailSyncService
{
    IReadOnlyList<ProviderPreset> GetProviderPresets();
    Task<ConnectionTestResult> TestConnectionAsync(AccountEntity account, string rawPassword, CancellationToken ct = default);
    Task<int> SyncAccountAsync(string accountId, IProgress<SyncProgressReport>? progress = null, CancellationToken ct = default);
    Task<int> SyncAllAccountsAsync(IProgress<SyncProgressReport>? progress = null, CancellationToken ct = default);
    Task SendEmailAsync(OutgoingEmailRequest request, CancellationToken ct = default);
    Task<byte[]?> DownloadAttachmentAsync(MailMessageItem message, string attachmentFileName, CancellationToken ct = default);
    Task SetMessageFlagsAsync(MailMessageItem message, bool isUnread, bool isFlagged, CancellationToken ct = default);
    Task DeleteMessageAsync(MailMessageItem message, CancellationToken ct = default);
}

public interface IOAuthService
{
    Task<OAuthSignInResult> SignInInteractiveAsync(OAuthSignInRequest request, CancellationToken ct = default);
    Task<OAuthTokenBundle> RefreshTokenAsync(OAuthTokenBundle current, CancellationToken ct = default);
}

public interface IImapIdleService : IAsyncDisposable
{
    event EventHandler<NewMailArrivedEventArgs>? NewMailArrived;
    int ActiveConnectionCount { get; }
    Task StartAsync(CancellationToken ct = default);
    Task StopAsync();
    Task RestartAsync(CancellationToken ct = default);
}

public sealed record CloudSyncResult(
    bool Success,
    int EventsSynced,
    int ContactsSynced,
    string Message);

public interface ICloudCalendarContactsSyncService
{
    Task<CloudSyncResult> SyncAllOAuthAccountsAsync(CancellationToken ct = default);
    Task<CloudSyncResult> SyncCalDavAsync(string calDavUrl, string username, string password, CancellationToken ct = default);
    Task<CloudSyncResult> SyncCardDavAsync(string cardDavUrl, string username, string password, CancellationToken ct = default);
}
