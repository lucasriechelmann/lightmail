using System.Text.Json;
using LightMail.Core.Contracts;
using LightMail.Core.Models;
using LightMail.Core.Rules;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using DomainMailFolder = LightMail.Core.Models.MailFolder;
using DomainMailStore = LightMail.Core.Contracts.IMailStore;

namespace LightMail.Infrastructure.Mail;

public sealed class MailKitSyncService : IMailSyncService
{
    private const int InitialMessagesPerFolder = 60;

    private readonly DomainMailStore _mailStore;
    private readonly ISecretProtector _secretProtector;
    private readonly IOAuthService _oauthService;

    public MailKitSyncService(
        DomainMailStore mailStore,
        ISecretProtector secretProtector,
        IOAuthService oauthService)
    {
        _mailStore = mailStore;
        _secretProtector = secretProtector;
        _oauthService = oauthService;
    }

    public IReadOnlyList<ProviderPreset> GetProviderPresets() => ProviderPresets.All;

    public async Task<ConnectionTestResult> TestConnectionAsync(
        AccountEntity account,
        string rawPassword,
        CancellationToken ct = default)
    {
        try
        {
            using var imap = new ImapClient { Timeout = 15_000 };
            var socketOptions = account.ImapUseSsl
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTlsWhenAvailable;

            await imap.ConnectAsync(account.ImapHost.Trim(), account.ImapPort, socketOptions, ct);
            var username = string.IsNullOrWhiteSpace(account.Username) ? account.EmailAddress : account.Username;

            if (account.Provider is MailProviderType.GmailOAuth2 or MailProviderType.Microsoft365OAuth2)
            {
                await imap.AuthenticateAsync(new SaslMechanismOAuth2(username.Trim(), rawPassword), ct);
            }
            else
            {
                await imap.AuthenticateAsync(username.Trim(), rawPassword, ct);
            }

            var personal = imap.GetFolder(imap.PersonalNamespaces[0]);
            var folders = await personal.GetSubfoldersAsync(false, ct);
            await imap.DisconnectAsync(true, ct);

            return new ConnectionTestResult(true, $"Connected to {account.ImapHost}! Found {folders.Count} folders.", folders.Count);
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Connection failed: {ex.Message}");
        }
    }

    public async Task<int> SyncAllAccountsAsync(IProgress<SyncProgressReport>? progress = null, CancellationToken ct = default)
    {
        var accounts = await _mailStore.GetAccountsAsync(ct);
        var total = 0;

        foreach (var account in accounts.Where(a => a.IsEnabled))
        {
            ct.ThrowIfCancellationRequested();
            total += await SyncAccountAsync(account.Id, progress, ct);
        }

        return total;
    }

    public async Task<int> SyncAccountAsync(
        string accountId,
        IProgress<SyncProgressReport>? progress = null,
        CancellationToken ct = default)
    {
        var account = await _mailStore.GetAccountByIdAsync(accountId, ct);
        if (account is null || !account.IsEnabled)
        {
            return 0;
        }

        var newlySynced = 0;
        progress?.Report(new SyncProgressReport(account.Id, account.EmailAddress, "Connecting to IMAP..."));

        try
        {
            using var imap = await ConnectImapAsync(account, 25_000, ct);

            progress?.Report(new SyncProgressReport(account.Id, account.EmailAddress, "Discovering folders..."));
            var discoveredFolders = await DiscoverAndSaveFoldersAsync(imap, account, ct);

            var activeRules = await _mailStore.GetRulesAsync(ct);
            var archiveFolder = discoveredFolders.FirstOrDefault(f => f.Kind == FolderKind.Archive);

            var foldersToSync = discoveredFolders
                .Where(f => f.Kind is FolderKind.Inbox or FolderKind.Sent or FolderKind.Drafts or FolderKind.Archive)
                .ToList();

            foreach (var folder in foldersToSync)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(new SyncProgressReport(account.Id, account.EmailAddress, $"Syncing {folder.Name}..."));

                IMailFolder remoteFolder;
                try
                {
                    remoteFolder = await imap.GetFolderAsync(folder.RemoteName, ct);
                    await remoteFolder.OpenAsync(FolderAccess.ReadOnly, ct);
                }
                catch
                {
                    continue;
                }

                if (remoteFolder.Count == 0)
                {
                    continue;
                }

                var startIndex = Math.Max(0, remoteFolder.Count - InitialMessagesPerFolder);
                var summaries = await remoteFolder.FetchAsync(
                    startIndex,
                    remoteFolder.Count - 1,
                    MessageSummaryItems.UniqueId | MessageSummaryItems.Flags,
                    ct);

                var knownUids = await _mailStore.GetKnownRemoteUidsAsync(folder.Id, ct);
                var newBatch = new List<MailMessageItem>();

                foreach (var summary in summaries.OrderByDescending(s => s.UniqueId.Id))
                {
                    ct.ThrowIfCancellationRequested();
                    var flags = summary.Flags ?? MessageFlags.None;

                    if (knownUids.Contains(summary.UniqueId.Id))
                    {
                        var existingId = $"{account.Id}:{folder.Id}:{summary.UniqueId.Id}";
                        await _mailStore.UpdateMessageFlagsAsync(
                            existingId,
                            isUnread: !flags.HasFlag(MessageFlags.Seen),
                            isFlagged: flags.HasFlag(MessageFlags.Flagged),
                            ct);
                        continue;
                    }

                    var mime = await remoteFolder.GetMessageAsync(summary.UniqueId, ct);
                    var mapped = MimeMessageMapper.Map(mime, account, folder, summary.UniqueId, flags);

                    if (folder.Kind == FolderKind.Inbox && activeRules.Count > 0)
                    {
                        var eval = MailRulesEngine.Evaluate(mapped, activeRules);
                        if (eval.ShouldDelete)
                        {
                            continue;
                        }

                        mapped = eval.Message;
                        if (eval.ShouldMoveToArchive && archiveFolder is not null)
                        {
                            mapped = mapped with
                            {
                                FolderId = archiveFolder.Id,
                                RemoteFolderName = archiveFolder.RemoteName
                            };
                        }
                    }

                    newBatch.Add(mapped);
                }

                if (newBatch.Count > 0)
                {
                    await _mailStore.UpsertMessagesAsync(newBatch, ct);
                    newlySynced += newBatch.Count;
                }
            }

            account.LastSyncUtc = DateTimeOffset.UtcNow;
            await _mailStore.UpsertAccountAsync(account, ct);

            await imap.DisconnectAsync(true, ct);
            progress?.Report(new SyncProgressReport(account.Id, account.EmailAddress, "Sync complete", newlySynced));
            return newlySynced;
        }
        catch (Exception ex)
        {
            progress?.Report(new SyncProgressReport(account.Id, account.EmailAddress, "Sync failed", newlySynced, ex.Message));
            throw;
        }
    }

    public async Task SendEmailAsync(OutgoingEmailRequest request, CancellationToken ct = default)
    {
        var account = await _mailStore.GetAccountByIdAsync(request.AccountId, ct)
            ?? throw new InvalidOperationException("Selected sending account was not found.");

        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(account.DisplayName, account.EmailAddress));
        foreach (var to in request.To.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            mime.To.Add(MailboxAddress.Parse(to.Trim()));
        }

        foreach (var cc in request.Cc.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            mime.Cc.Add(MailboxAddress.Parse(cc.Trim()));
        }

        mime.Subject = request.Subject;
        if (!string.IsNullOrWhiteSpace(request.InReplyToMessageId))
        {
            mime.InReplyTo = request.InReplyToMessageId;
            mime.References.Add(request.InReplyToMessageId);
        }

        var bodyBuilder = new BodyBuilder { TextBody = request.PlainTextBody };
        if (!string.IsNullOrWhiteSpace(request.HtmlBody))
        {
            bodyBuilder.HtmlBody = request.HtmlBody;
        }

        if (request.AttachmentFilePaths is not null)
        {
            foreach (var filePath in request.AttachmentFilePaths.Where(File.Exists))
            {
                await bodyBuilder.Attachments.AddAsync(filePath, ct);
            }
        }

        mime.Body = bodyBuilder.ToMessageBody();

        using var smtp = new SmtpClient { Timeout = 20_000 };
        var socketOptions = account.SmtpUseSsl
            ? SecureSocketOptions.SslOnConnect
            : SecureSocketOptions.StartTlsWhenAvailable;

        await smtp.ConnectAsync(account.SmtpHost.Trim(), account.SmtpPort, socketOptions, ct);
        await AuthenticateClientAsync(smtp, account, ct);
        await smtp.SendAsync(mime, ct);
        await smtp.DisconnectAsync(true, ct);

        foreach (var recipient in request.To.Concat(request.Cc))
        {
            await _mailStore.UpsertAutoContactAsync(string.Empty, recipient, ct);
        }
    }

    public async Task<byte[]?> DownloadAttachmentAsync(
        MailMessageItem message,
        string attachmentFileName,
        CancellationToken ct = default)
    {
        if (message.RemoteUid == 0 || string.IsNullOrWhiteSpace(message.RemoteFolderName))
        {
            return null;
        }

        var account = await _mailStore.GetAccountByIdAsync(message.AccountId, ct);
        if (account is null || string.IsNullOrWhiteSpace(account.EncryptedSecret))
        {
            return null;
        }

        using var imap = await ConnectImapAsync(account, 20_000, ct);
        var folder = await imap.GetFolderAsync(message.RemoteFolderName, ct);
        await folder.OpenAsync(FolderAccess.ReadOnly, ct);
        var mime = await folder.GetMessageAsync(new UniqueId(message.RemoteUid), ct);
        await imap.DisconnectAsync(true, ct);

        var targetPart = mime.Attachments
            .OfType<MimePart>()
            .FirstOrDefault(p => string.Equals(p.FileName, attachmentFileName, StringComparison.OrdinalIgnoreCase));

        if (targetPart?.Content is null)
        {
            return null;
        }

        using var ms = new MemoryStream();
        await targetPart.Content.DecodeToAsync(ms, ct);
        return ms.ToArray();
    }

    public async Task SetMessageFlagsAsync(MailMessageItem message, bool isUnread, bool isFlagged, CancellationToken ct = default)
    {
        await _mailStore.UpdateMessageFlagsAsync(message.Id, isUnread, isFlagged, ct);

        if (message.RemoteUid == 0 || string.IsNullOrWhiteSpace(message.RemoteFolderName))
        {
            return;
        }

        var account = await _mailStore.GetAccountByIdAsync(message.AccountId, ct);
        if (account is null || string.IsNullOrWhiteSpace(account.EncryptedSecret))
        {
            return;
        }

        try
        {
            using var imap = await ConnectImapAsync(account, 15_000, ct);
            var folder = await imap.GetFolderAsync(message.RemoteFolderName, ct);
            await folder.OpenAsync(FolderAccess.ReadWrite, ct);
            var uid = new UniqueId(message.RemoteUid);

            if (isUnread)
            {
                await folder.RemoveFlagsAsync(uid, MessageFlags.Seen, silent: true, ct);
            }
            else
            {
                await folder.AddFlagsAsync(uid, MessageFlags.Seen, silent: true, ct);
            }

            if (isFlagged)
            {
                await folder.AddFlagsAsync(uid, MessageFlags.Flagged, silent: true, ct);
            }
            else
            {
                await folder.RemoveFlagsAsync(uid, MessageFlags.Flagged, silent: true, ct);
            }

            await imap.DisconnectAsync(true, ct);
        }
        catch
        {
            // Keep local optimistic update even if offline; next sync reconciles.
        }
    }

    public async Task DeleteMessageAsync(MailMessageItem message, CancellationToken ct = default)
    {
        await _mailStore.DeleteMessageAsync(message.Id, ct);

        if (message.RemoteUid == 0 || string.IsNullOrWhiteSpace(message.RemoteFolderName))
        {
            return;
        }

        var account = await _mailStore.GetAccountByIdAsync(message.AccountId, ct);
        if (account is null || string.IsNullOrWhiteSpace(account.EncryptedSecret))
        {
            return;
        }

        try
        {
            using var imap = await ConnectImapAsync(account, 15_000, ct);
            var folder = await imap.GetFolderAsync(message.RemoteFolderName, ct);
            await folder.OpenAsync(FolderAccess.ReadWrite, ct);
            var uid = new UniqueId(message.RemoteUid);

            var trash = SafeGetSpecial(imap, SpecialFolder.Trash);
            if (trash is not null && !string.Equals(trash.FullName, folder.FullName, StringComparison.OrdinalIgnoreCase))
            {
                await folder.MoveToAsync(uid, trash, ct);
            }
            else
            {
                await folder.AddFlagsAsync(uid, MessageFlags.Deleted, silent: true, ct);
                await folder.ExpungeAsync(ct);
            }

            await imap.DisconnectAsync(true, ct);
        }
        catch
        {
            // Keep local deletion responsive if offline.
        }
    }

    internal async Task<ImapClient> ConnectImapAsync(AccountEntity account, int timeoutMs, CancellationToken ct)
    {
        var imap = new ImapClient { Timeout = timeoutMs };
        var socketOptions = account.ImapUseSsl
            ? SecureSocketOptions.SslOnConnect
            : SecureSocketOptions.StartTlsWhenAvailable;

        await imap.ConnectAsync(account.ImapHost.Trim(), account.ImapPort, socketOptions, ct);
        await AuthenticateClientAsync(imap, account, ct);
        return imap;
    }

    private async Task AuthenticateClientAsync(MailService client, AccountEntity account, CancellationToken ct)
    {
        var username = (string.IsNullOrWhiteSpace(account.Username) ? account.EmailAddress : account.Username).Trim();
        var decrypted = _secretProtector.Unprotect(account.EncryptedSecret);

        if (account.Provider is MailProviderType.GmailOAuth2 or MailProviderType.Microsoft365OAuth2)
        {
            var tokenBundle = JsonSerializer.Deserialize<OAuthTokenBundle>(decrypted)
                ?? throw new InvalidOperationException("Stored OAuth2 token payload is invalid.");

            if (tokenBundle.IsExpiredOrExpiringSoon)
            {
                tokenBundle = await _oauthService.RefreshTokenAsync(tokenBundle, ct);
                account.EncryptedSecret = _secretProtector.Protect(JsonSerializer.Serialize(tokenBundle));
                await _mailStore.UpsertAccountAsync(account, ct);
            }

            await client.AuthenticateAsync(new SaslMechanismOAuth2(username, tokenBundle.AccessToken), ct);
        }
        else
        {
            await client.AuthenticateAsync(username, decrypted, ct);
        }
    }

    private async Task<List<DomainMailFolder>> DiscoverAndSaveFoldersAsync(
        ImapClient imap,
        AccountEntity account,
        CancellationToken ct)
    {
        var folders = new List<DomainMailFolder>();
        var addedRemoteNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(IMailFolder? remote, FolderKind kind, string? overrideName = null)
        {
            if (remote is null || remote.Attributes.HasFlag(FolderAttributes.NoSelect))
            {
                return;
            }

            if (!addedRemoteNames.Add(remote.FullName))
            {
                return;
            }

            var safeFolderKey = remote.FullName.ToLowerInvariant().Replace('/', '_').Replace(' ', '_');
            folders.Add(new DomainMailFolder(
                Id: $"{account.Id}:{safeFolderKey}",
                AccountId: account.Id,
                Name: overrideName ?? remote.Name,
                Kind: kind,
                UnreadCount: 0,
                RemoteName: remote.FullName,
                UidValidity: remote.UidValidity));
        }

        TryAdd(imap.Inbox, FolderKind.Inbox, "Inbox");
        TryAdd(SafeGetSpecial(imap, SpecialFolder.Sent), FolderKind.Sent, "Sent");
        TryAdd(SafeGetSpecial(imap, SpecialFolder.Drafts), FolderKind.Drafts, "Drafts");
        TryAdd(SafeGetSpecial(imap, SpecialFolder.Archive), FolderKind.Archive, "Archive");
        TryAdd(SafeGetSpecial(imap, SpecialFolder.Junk), FolderKind.Spam, "Spam");
        TryAdd(SafeGetSpecial(imap, SpecialFolder.Trash), FolderKind.Trash, "Trash");

        if (imap.PersonalNamespaces.Count > 0)
        {
            var root = imap.GetFolder(imap.PersonalNamespaces[0]);
            var subs = await root.GetSubfoldersAsync(false, ct);
            foreach (var sub in subs.Take(20))
            {
                TryAdd(sub, ClassifyFolder(sub));
            }
        }

        await _mailStore.UpsertFoldersAsync(folders, ct);
        return folders;
    }

    private static IMailFolder? SafeGetSpecial(ImapClient imap, SpecialFolder special)
    {
        try
        {
            return imap.GetFolder(special);
        }
        catch
        {
            return null;
        }
    }

    private static FolderKind ClassifyFolder(IMailFolder folder)
    {
        if (folder.Attributes.HasFlag(FolderAttributes.Sent)) return FolderKind.Sent;
        if (folder.Attributes.HasFlag(FolderAttributes.Drafts)) return FolderKind.Drafts;
        if (folder.Attributes.HasFlag(FolderAttributes.Archive)) return FolderKind.Archive;
        if (folder.Attributes.HasFlag(FolderAttributes.Junk)) return FolderKind.Spam;
        if (folder.Attributes.HasFlag(FolderAttributes.Trash)) return FolderKind.Trash;

        return folder.Name.ToLowerInvariant() switch
        {
            "inbox" => FolderKind.Inbox,
            "sent" or "sent mail" or "sent items" => FolderKind.Sent,
            "drafts" => FolderKind.Drafts,
            "archive" or "all mail" => FolderKind.Archive,
            "spam" or "junk" => FolderKind.Spam,
            "trash" or "deleted items" => FolderKind.Trash,
            _ => FolderKind.Custom
        };
    }
}
