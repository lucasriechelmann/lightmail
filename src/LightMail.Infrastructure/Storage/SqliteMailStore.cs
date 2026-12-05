using System.Text;
using System.Text.Json;
using Dapper;
using LightMail.Core.Contracts;
using LightMail.Core.Models;
using Microsoft.Data.Sqlite;

namespace LightMail.Infrastructure.Storage;

public sealed class SqliteMailStore : IMailStore
{
    private readonly string _databasePath;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _initialized;

    public SqliteMailStore(string? databasePath = null)
    {
        _databasePath = databasePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LightMail",
            "lightmail.db");

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        };
        _connectionString = builder.ConnectionString;
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (_initialized)
        {
            return;
        }

        await _initLock.WaitAsync(ct);
        try
        {
            if (_initialized)
            {
                return;
            }

            var directory = Path.GetDirectoryName(_databasePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var conn = await OpenConnectionAsync(ct);
            await conn.ExecuteAsync("""
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                PRAGMA foreign_keys = ON;

                CREATE TABLE IF NOT EXISTS Accounts (
                    Id TEXT PRIMARY KEY,
                    DisplayName TEXT NOT NULL,
                    EmailAddress TEXT NOT NULL,
                    Provider TEXT NOT NULL,
                    AccentHex TEXT NOT NULL,
                    ImapHost TEXT NOT NULL,
                    ImapPort INTEGER NOT NULL,
                    ImapUseSsl INTEGER NOT NULL,
                    SmtpHost TEXT NOT NULL,
                    SmtpPort INTEGER NOT NULL,
                    SmtpUseSsl INTEGER NOT NULL,
                    Username TEXT NOT NULL,
                    EncryptedSecret TEXT NOT NULL,
                    LastSyncUtc TEXT NULL,
                    IsEnabled INTEGER NOT NULL DEFAULT 1
                );

                CREATE TABLE IF NOT EXISTS Folders (
                    Id TEXT PRIMARY KEY,
                    AccountId TEXT NOT NULL,
                    Name TEXT NOT NULL,
                    RemoteName TEXT NOT NULL,
                    Kind TEXT NOT NULL,
                    UidValidity INTEGER NOT NULL DEFAULT 0,
                    UnreadCount INTEGER NOT NULL DEFAULT 0,
                    FOREIGN KEY (AccountId) REFERENCES Accounts(Id) ON DELETE CASCADE
                );

                CREATE TABLE IF NOT EXISTS Messages (
                    Id TEXT PRIMARY KEY,
                    AccountId TEXT NOT NULL,
                    AccountLabel TEXT NOT NULL,
                    AccountAccentHex TEXT NOT NULL,
                    FolderId TEXT NOT NULL,
                    RemoteFolderName TEXT NOT NULL,
                    RemoteUid INTEGER NOT NULL DEFAULT 0,
                    MessageIdHeader TEXT NOT NULL DEFAULT '',
                    SenderName TEXT NOT NULL,
                    SenderEmail TEXT NOT NULL,
                    RecipientsJson TEXT NOT NULL,
                    RecipientsText TEXT NOT NULL,
                    Subject TEXT NOT NULL,
                    PreviewSnippet TEXT NOT NULL,
                    PlainTextBody TEXT NOT NULL,
                    HtmlBody TEXT NULL,
                    ReceivedAtUtc TEXT NOT NULL,
                    IsUnread INTEGER NOT NULL DEFAULT 0,
                    IsFlagged INTEGER NOT NULL DEFAULT 0,
                    HasAttachments INTEGER NOT NULL DEFAULT 0,
                    AttachmentNamesJson TEXT NOT NULL,
                    AttachmentNamesText TEXT NOT NULL,
                    HasRemoteImages INTEGER NOT NULL DEFAULT 0,
                    HasComplexHtml INTEGER NOT NULL DEFAULT 0,
                    ThreadCount INTEGER NOT NULL DEFAULT 1,
                    SnoozedUntilUtc TEXT NULL,
                    FOREIGN KEY (AccountId) REFERENCES Accounts(Id) ON DELETE CASCADE,
                    FOREIGN KEY (FolderId) REFERENCES Folders(Id) ON DELETE CASCADE
                );

                CREATE INDEX IF NOT EXISTS IX_Messages_Folder_Date ON Messages(FolderId, ReceivedAtUtc DESC);
                CREATE INDEX IF NOT EXISTS IX_Messages_Account_Date ON Messages(AccountId, ReceivedAtUtc DESC);
                CREATE INDEX IF NOT EXISTS IX_Messages_Unread ON Messages(IsUnread, ReceivedAtUtc DESC);
                CREATE INDEX IF NOT EXISTS IX_Messages_Flagged ON Messages(IsFlagged, ReceivedAtUtc DESC);

                CREATE VIRTUAL TABLE IF NOT EXISTS MessagesFts USING fts5(
                    MessageId UNINDEXED,
                    Subject,
                    SenderName,
                    SenderEmail,
                    RecipientsText,
                    PlainTextBody,
                    AttachmentNamesText,
                    tokenize = 'unicode61 remove_diacritics 2'
                );

                CREATE TRIGGER IF NOT EXISTS Messages_AI AFTER INSERT ON Messages BEGIN
                    INSERT INTO MessagesFts(MessageId, Subject, SenderName, SenderEmail, RecipientsText, PlainTextBody, AttachmentNamesText)
                    VALUES (new.Id, new.Subject, new.SenderName, new.SenderEmail, new.RecipientsText, new.PlainTextBody, new.AttachmentNamesText);
                END;

                CREATE TRIGGER IF NOT EXISTS Messages_AD AFTER DELETE ON Messages BEGIN
                    DELETE FROM MessagesFts WHERE MessageId = old.Id;
                END;

                CREATE TRIGGER IF NOT EXISTS Messages_AU AFTER UPDATE ON Messages BEGIN
                    DELETE FROM MessagesFts WHERE MessageId = old.Id;
                    INSERT INTO MessagesFts(MessageId, Subject, SenderName, SenderEmail, RecipientsText, PlainTextBody, AttachmentNamesText)
                    VALUES (new.Id, new.Subject, new.SenderName, new.SenderEmail, new.RecipientsText, new.PlainTextBody, new.AttachmentNamesText);
                END;

                CREATE TABLE IF NOT EXISTS TrustedSenders (
                    SenderEmail TEXT PRIMARY KEY,
                    TrustedAtUtc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS MailRules (
                    Id TEXT PRIMARY KEY,
                    Name TEXT NOT NULL,
                    IsEnabled INTEGER NOT NULL DEFAULT 1,
                    MatchField TEXT NOT NULL,
                    MatchValue TEXT NOT NULL,
                    ActionKind TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Signatures (
                    AccountKey TEXT PRIMARY KEY,
                    SignatureText TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Contacts (
                    Id TEXT PRIMARY KEY,
                    DisplayName TEXT NOT NULL,
                    EmailAddress TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    PhoneNumber TEXT NOT NULL DEFAULT '',
                    Company TEXT NOT NULL DEFAULT '',
                    JobTitle TEXT NOT NULL DEFAULT '',
                    Notes TEXT NOT NULL DEFAULT '',
                    AvatarAccentHex TEXT NOT NULL DEFAULT '#4CC2FF',
                    IsFavorite INTEGER NOT NULL DEFAULT 0,
                    LastContactedUtc TEXT NULL
                );

                CREATE TABLE IF NOT EXISTS CalendarEvents (
                    Id TEXT PRIMARY KEY,
                    ExternalUid TEXT NOT NULL DEFAULT '',
                    Title TEXT NOT NULL,
                    StartUtc TEXT NOT NULL,
                    EndUtc TEXT NOT NULL,
                    IsAllDay INTEGER NOT NULL DEFAULT 0,
                    Location TEXT NOT NULL DEFAULT '',
                    Description TEXT NOT NULL DEFAULT '',
                    OrganizerEmail TEXT NOT NULL DEFAULT '',
                    AttendeesCsv TEXT NOT NULL DEFAULT '',
                    AccentHex TEXT NOT NULL DEFAULT '#4CC2FF',
                    RsvpStatus TEXT NOT NULL DEFAULT 'Accepted'
                );

                CREATE INDEX IF NOT EXISTS IX_CalendarEvents_StartUtc ON CalendarEvents(StartUtc);

                CREATE TABLE IF NOT EXISTS Drafts (
                    Id TEXT PRIMARY KEY,
                    AccountId TEXT NOT NULL DEFAULT '',
                    ToText TEXT NOT NULL DEFAULT '',
                    CcText TEXT NOT NULL DEFAULT '',
                    Subject TEXT NOT NULL DEFAULT '',
                    BodyText TEXT NOT NULL DEFAULT '',
                    UpdatedAtUtc TEXT NOT NULL
                );
                """);

            // Safe forward migration for existing LightMail databases created before v1.1
            var msgColumns = (await conn.QueryAsync<string>("SELECT name FROM pragma_table_info('Messages');")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!msgColumns.Contains("SnoozedUntilUtc"))
            {
                await conn.ExecuteAsync("ALTER TABLE Messages ADD COLUMN SnoozedUntilUtc TEXT NULL;");
            }

            _initialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task<IReadOnlyList<AccountEntity>> GetAccountsAsync(CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<AccountRow>("SELECT * FROM Accounts ORDER BY DisplayName COLLATE NOCASE;");
        return rows.Select(MapAccount).ToList();
    }

    public async Task<AccountEntity?> GetAccountByIdAsync(string accountId, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<AccountRow>(
            "SELECT * FROM Accounts WHERE Id = @Id;", new { Id = accountId });
        return row is null ? null : MapAccount(row);
    }

    public async Task UpsertAccountAsync(AccountEntity account, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("""
            INSERT INTO Accounts (
                Id, DisplayName, EmailAddress, Provider, AccentHex,
                ImapHost, ImapPort, ImapUseSsl,
                SmtpHost, SmtpPort, SmtpUseSsl,
                Username, EncryptedSecret, LastSyncUtc, IsEnabled
            )
            VALUES (
                @Id, @DisplayName, @EmailAddress, @Provider, @AccentHex,
                @ImapHost, @ImapPort, @ImapUseSsl,
                @SmtpHost, @SmtpPort, @SmtpUseSsl,
                @Username, @EncryptedSecret, @LastSyncUtc, @IsEnabled
            )
            ON CONFLICT(Id) DO UPDATE SET
                DisplayName = excluded.DisplayName,
                EmailAddress = excluded.EmailAddress,
                Provider = excluded.Provider,
                AccentHex = excluded.AccentHex,
                ImapHost = excluded.ImapHost,
                ImapPort = excluded.ImapPort,
                ImapUseSsl = excluded.ImapUseSsl,
                SmtpHost = excluded.SmtpHost,
                SmtpPort = excluded.SmtpPort,
                SmtpUseSsl = excluded.SmtpUseSsl,
                Username = excluded.Username,
                EncryptedSecret = excluded.EncryptedSecret,
                LastSyncUtc = excluded.LastSyncUtc,
                IsEnabled = excluded.IsEnabled;
            """, new
        {
            account.Id,
            account.DisplayName,
            account.EmailAddress,
            Provider = account.Provider.ToString(),
            account.AccentHex,
            account.ImapHost,
            account.ImapPort,
            ImapUseSsl = account.ImapUseSsl ? 1 : 0,
            account.SmtpHost,
            account.SmtpPort,
            SmtpUseSsl = account.SmtpUseSsl ? 1 : 0,
            account.Username,
            account.EncryptedSecret,
            LastSyncUtc = account.LastSyncUtc?.ToString("O"),
            IsEnabled = account.IsEnabled ? 1 : 0
        });
    }

    public async Task DeleteAccountAsync(string accountId, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("DELETE FROM Accounts WHERE Id = @Id;", new { Id = accountId });
    }

    public async Task<IReadOnlyList<MailFolder>> GetFoldersAsync(string? accountId = null, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);

        var sql = """
            SELECT f.Id, f.AccountId, f.Name, f.RemoteName, f.Kind, f.UidValidity,
                   (SELECT COUNT(*) FROM Messages m WHERE m.FolderId = f.Id AND m.IsUnread = 1) AS UnreadCount
            FROM Folders f
            """;

        if (!string.IsNullOrWhiteSpace(accountId))
        {
            sql += " WHERE f.AccountId = @AccountId";
        }

        sql += " ORDER BY CASE f.Kind WHEN 'Inbox' THEN 0 WHEN 'Sent' THEN 1 WHEN 'Drafts' THEN 2 WHEN 'Archive' THEN 3 WHEN 'Spam' THEN 4 WHEN 'Trash' THEN 5 ELSE 6 END, f.Name COLLATE NOCASE;";

        var rows = await conn.QueryAsync<FolderRow>(sql, new { AccountId = accountId });
        return rows.Select(r => new MailFolder(
            r.Id,
            r.AccountId,
            r.Name,
            Enum.TryParse<FolderKind>(r.Kind, true, out var kind) ? kind : FolderKind.Custom,
            r.UnreadCount,
            r.RemoteName,
            (uint)r.UidValidity)).ToList();
    }

    public async Task UpsertFoldersAsync(IEnumerable<MailFolder> folders, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        foreach (var f in folders)
        {
            if (string.IsNullOrWhiteSpace(f.AccountId))
            {
                continue;
            }

            await conn.ExecuteAsync("""
                INSERT INTO Folders (Id, AccountId, Name, RemoteName, Kind, UidValidity, UnreadCount)
                VALUES (@Id, @AccountId, @Name, @RemoteName, @Kind, @UidValidity, @UnreadCount)
                ON CONFLICT(Id) DO UPDATE SET
                    Name = excluded.Name,
                    RemoteName = excluded.RemoteName,
                    Kind = excluded.Kind,
                    UidValidity = excluded.UidValidity,
                    UnreadCount = excluded.UnreadCount;
                """, new
            {
                f.Id,
                f.AccountId,
                f.Name,
                f.RemoteName,
                Kind = f.Kind.ToString(),
                UidValidity = (long)f.UidValidity,
                f.UnreadCount
            }, tx);
        }

        await tx.CommitAsync(ct);
    }

    public async Task<HashSet<uint>> GetKnownRemoteUidsAsync(string folderId, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        var uids = await conn.QueryAsync<long>(
            "SELECT RemoteUid FROM Messages WHERE FolderId = @FolderId AND RemoteUid > 0;",
            new { FolderId = folderId });
        return uids.Select(u => (uint)u).ToHashSet();
    }

    public async Task UpsertMessagesAsync(IEnumerable<MailMessageItem> messages, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        foreach (var m in messages)
        {
            var recipientsJson = JsonSerializer.Serialize(m.Recipients);
            var recipientsText = string.Join(" ", m.Recipients);
            var attachmentsJson = JsonSerializer.Serialize(m.AttachmentNames);
            var attachmentsText = string.Join(" ", m.AttachmentNames);

            await conn.ExecuteAsync("""
                INSERT INTO Messages (
                    Id, AccountId, AccountLabel, AccountAccentHex, FolderId, RemoteFolderName,
                    RemoteUid, MessageIdHeader, SenderName, SenderEmail,
                    RecipientsJson, RecipientsText, Subject, PreviewSnippet, PlainTextBody, HtmlBody,
                    ReceivedAtUtc, IsUnread, IsFlagged, HasAttachments,
                    AttachmentNamesJson, AttachmentNamesText, HasRemoteImages, HasComplexHtml, ThreadCount
                )
                VALUES (
                    @Id, @AccountId, @AccountLabel, @AccountAccentHex, @FolderId, @RemoteFolderName,
                    @RemoteUid, @MessageIdHeader, @SenderName, @SenderEmail,
                    @RecipientsJson, @RecipientsText, @Subject, @PreviewSnippet, @PlainTextBody, @HtmlBody,
                    @ReceivedAtUtc, @IsUnread, @IsFlagged, @HasAttachments,
                    @AttachmentNamesJson, @AttachmentNamesText, @HasRemoteImages, @HasComplexHtml, @ThreadCount
                )
                ON CONFLICT(Id) DO UPDATE SET
                    FolderId = excluded.FolderId,
                    RemoteFolderName = excluded.RemoteFolderName,
                    IsUnread = excluded.IsUnread,
                    IsFlagged = excluded.IsFlagged,
                    Subject = excluded.Subject,
                    PreviewSnippet = excluded.PreviewSnippet,
                    PlainTextBody = excluded.PlainTextBody,
                    HtmlBody = excluded.HtmlBody;
                """, new
            {
                m.Id,
                m.AccountId,
                m.AccountLabel,
                m.AccountAccentHex,
                m.FolderId,
                m.RemoteFolderName,
                RemoteUid = (long)m.RemoteUid,
                m.MessageIdHeader,
                m.SenderName,
                m.SenderEmail,
                RecipientsJson = recipientsJson,
                RecipientsText = recipientsText,
                m.Subject,
                m.PreviewSnippet,
                m.PlainTextBody,
                m.HtmlBody,
                ReceivedAtUtc = m.ReceivedAt.UtcDateTime.ToString("O"),
                IsUnread = m.IsUnread ? 1 : 0,
                IsFlagged = m.IsFlagged ? 1 : 0,
                HasAttachments = m.HasAttachments ? 1 : 0,
                AttachmentNamesJson = attachmentsJson,
                AttachmentNamesText = attachmentsText,
                HasRemoteImages = m.HasRemoteImages ? 1 : 0,
                HasComplexHtml = m.HasComplexHtml ? 1 : 0,
                m.ThreadCount
            }, tx);
        }

        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<MailMessageItem>> QueryMessagesAsync(
        string? folderId = null,
        FolderKind? virtualKind = null,
        string? searchQuery = null,
        int limit = 250,
        CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);

        var parsed = SearchQueryParser.Parse(searchQuery);
        var sql = new StringBuilder();
        var parameters = new DynamicParameters();
        var where = new List<string>();

        if (!string.IsNullOrWhiteSpace(parsed.FtsMatchExpression))
        {
            sql.AppendLine("""
                SELECT m.*
                FROM Messages m
                INNER JOIN MessagesFts ON MessagesFts.MessageId = m.Id
                """);
            where.Add("MessagesFts MATCH @FtsQuery");
            parameters.Add("FtsQuery", parsed.FtsMatchExpression);
        }
        else
        {
            sql.AppendLine("SELECT m.* FROM Messages m");
        }

        var nowUtcIso = DateTimeOffset.UtcNow.ToString("O");
        if (virtualKind == FolderKind.UnifiedInbox)
        {
            sql.AppendLine("INNER JOIN Folders fl ON fl.Id = m.FolderId");
            where.Add("fl.Kind = 'Inbox'");
            where.Add("(m.SnoozedUntilUtc IS NULL OR m.SnoozedUntilUtc <= @NowUtc)");
            parameters.Add("NowUtc", nowUtcIso);
        }
        else if (virtualKind == FolderKind.Snoozed)
        {
            where.Add("m.SnoozedUntilUtc IS NOT NULL AND m.SnoozedUntilUtc > @NowUtc");
            parameters.Add("NowUtc", nowUtcIso);
        }
        else if (virtualKind == FolderKind.Unread)
        {
            where.Add("m.IsUnread = 1");
        }
        else if (virtualKind == FolderKind.Flagged)
        {
            where.Add("m.IsFlagged = 1");
        }
        else if (!string.IsNullOrWhiteSpace(folderId))
        {
            where.Add("m.FolderId = @FolderId");
            parameters.Add("FolderId", folderId);
        }

        if (!string.IsNullOrWhiteSpace(parsed.FromFilter))
        {
            where.Add("(m.SenderName LIKE @FromLike OR m.SenderEmail LIKE @FromLike)");
            parameters.Add("FromLike", $"%{parsed.FromFilter}%");
        }

        if (parsed.HasAttachment.HasValue)
        {
            where.Add("m.HasAttachments = @HasAttachments");
            parameters.Add("HasAttachments", parsed.HasAttachment.Value ? 1 : 0);
        }

        if (parsed.IsUnread.HasValue)
        {
            where.Add("m.IsUnread = @IsUnread");
            parameters.Add("IsUnread", parsed.IsUnread.Value ? 1 : 0);
        }

        if (parsed.IsFlagged.HasValue)
        {
            where.Add("m.IsFlagged = @IsFlagged");
            parameters.Add("IsFlagged", parsed.IsFlagged.Value ? 1 : 0);
        }

        if (where.Count > 0)
        {
            sql.Append("WHERE ").Append(string.Join(" AND ", where)).Append(' ');
        }

        sql.Append("ORDER BY m.ReceivedAtUtc DESC LIMIT @Limit;");
        parameters.Add("Limit", Math.Clamp(limit, 1, 1000));

        var rows = await conn.QueryAsync<MessageRow>(sql.ToString(), parameters);
        return rows.Select(MapMessage).ToList();
    }

    public async Task UpdateMessageFlagsAsync(string messageId, bool isUnread, bool isFlagged, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            "UPDATE Messages SET IsUnread = @IsUnread, IsFlagged = @IsFlagged WHERE Id = @Id;",
            new { Id = messageId, IsUnread = isUnread ? 1 : 0, IsFlagged = isFlagged ? 1 : 0 });
    }

    public async Task SnoozeMessageAsync(string messageId, DateTimeOffset? snoozeUntilUtc, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            "UPDATE Messages SET SnoozedUntilUtc = @SnoozedUntilUtc WHERE Id = @Id;",
            new { Id = messageId, SnoozedUntilUtc = snoozeUntilUtc?.UtcDateTime.ToString("O") });
    }

    public async Task<IReadOnlyList<MailDraftEntity>> GetDraftsAsync(CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<DraftRow>("SELECT * FROM Drafts ORDER BY UpdatedAtUtc DESC;");
        return rows.Select(r => new MailDraftEntity
        {
            Id = r.Id,
            AccountId = r.AccountId,
            ToText = r.ToText,
            CcText = r.CcText,
            Subject = r.Subject,
            BodyText = r.BodyText,
            UpdatedAtUtc = DateTimeOffset.TryParse(r.UpdatedAtUtc, out var dt) ? dt : DateTimeOffset.UtcNow
        }).ToList();
    }

    public async Task UpsertDraftAsync(MailDraftEntity draft, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("""
            INSERT INTO Drafts (Id, AccountId, ToText, CcText, Subject, BodyText, UpdatedAtUtc)
            VALUES (@Id, @AccountId, @ToText, @CcText, @Subject, @BodyText, @UpdatedAtUtc)
            ON CONFLICT(Id) DO UPDATE SET
                AccountId = excluded.AccountId,
                ToText = excluded.ToText,
                CcText = excluded.CcText,
                Subject = excluded.Subject,
                BodyText = excluded.BodyText,
                UpdatedAtUtc = excluded.UpdatedAtUtc;
            """, new
        {
            draft.Id,
            draft.AccountId,
            draft.ToText,
            draft.CcText,
            draft.Subject,
            draft.BodyText,
            UpdatedAtUtc = DateTimeOffset.UtcNow.ToString("O")
        });
    }

    public async Task DeleteDraftAsync(string draftId, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("DELETE FROM Drafts WHERE Id = @Id;", new { Id = draftId });
    }

    public async Task MoveMessageToFolderAsync(string messageId, string targetFolderId, string targetRemoteFolderName, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            "UPDATE Messages SET FolderId = @FolderId, RemoteFolderName = @RemoteFolderName WHERE Id = @Id;",
            new { Id = messageId, FolderId = targetFolderId, RemoteFolderName = targetRemoteFolderName });
    }

    public async Task DeleteMessageAsync(string messageId, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("DELETE FROM Messages WHERE Id = @Id;", new { Id = messageId });
    }

    public async Task<int> GetTotalMessageCountAsync(CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        return await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Messages;");
    }

    public async Task<bool> IsSenderTrustedAsync(string senderEmail, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        var count = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM TrustedSenders WHERE SenderEmail = @Email COLLATE NOCASE;",
            new { Email = senderEmail.Trim().ToLowerInvariant() });
        return count > 0;
    }

    public async Task TrustSenderAsync(string senderEmail, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("""
            INSERT OR REPLACE INTO TrustedSenders (SenderEmail, TrustedAtUtc)
            VALUES (@Email, @Now);
            """, new { Email = senderEmail.Trim().ToLowerInvariant(), Now = DateTimeOffset.UtcNow.ToString("O") });
    }

    public async Task<IReadOnlyList<MailFilterRule>> GetRulesAsync(CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<RuleRow>("SELECT * FROM MailRules ORDER BY Name COLLATE NOCASE;");
        return rows.Select(r => new MailFilterRule
        {
            Id = r.Id,
            Name = r.Name,
            IsEnabled = r.IsEnabled != 0,
            MatchField = Enum.TryParse<RuleMatchField>(r.MatchField, true, out var mf) ? mf : RuleMatchField.SenderContains,
            MatchValue = r.MatchValue,
            ActionKind = Enum.TryParse<RuleActionKind>(r.ActionKind, true, out var ak) ? ak : RuleActionKind.MarkAsRead
        }).ToList();
    }

    public async Task UpsertRuleAsync(MailFilterRule rule, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("""
            INSERT INTO MailRules (Id, Name, IsEnabled, MatchField, MatchValue, ActionKind)
            VALUES (@Id, @Name, @IsEnabled, @MatchField, @MatchValue, @ActionKind)
            ON CONFLICT(Id) DO UPDATE SET
                Name = excluded.Name,
                IsEnabled = excluded.IsEnabled,
                MatchField = excluded.MatchField,
                MatchValue = excluded.MatchValue,
                ActionKind = excluded.ActionKind;
            """, new
        {
            rule.Id,
            rule.Name,
            IsEnabled = rule.IsEnabled ? 1 : 0,
            MatchField = rule.MatchField.ToString(),
            rule.MatchValue,
            ActionKind = rule.ActionKind.ToString()
        });
    }

    public async Task DeleteRuleAsync(string ruleId, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("DELETE FROM MailRules WHERE Id = @Id;", new { Id = ruleId });
    }

    public async Task<string> GetSignatureAsync(string accountIdOrDefault = "default", CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        var key = string.IsNullOrWhiteSpace(accountIdOrDefault) ? "default" : accountIdOrDefault;
        var sig = await conn.ExecuteScalarAsync<string?>(
            "SELECT SignatureText FROM Signatures WHERE AccountKey = @Key;",
            new { Key = key });

        if (!string.IsNullOrWhiteSpace(sig) || key == "default")
        {
            return sig ?? string.Empty;
        }

        return await conn.ExecuteScalarAsync<string?>(
            "SELECT SignatureText FROM Signatures WHERE AccountKey = 'default';") ?? string.Empty;
    }

    public async Task SaveSignatureAsync(string accountIdOrDefault, string signatureText, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        var key = string.IsNullOrWhiteSpace(accountIdOrDefault) ? "default" : accountIdOrDefault;
        await conn.ExecuteAsync("""
            INSERT INTO Signatures (AccountKey, SignatureText)
            VALUES (@Key, @Text)
            ON CONFLICT(AccountKey) DO UPDATE SET SignatureText = excluded.SignatureText;
            """, new { Key = key, Text = signatureText ?? string.Empty });
    }

    public async Task<IReadOnlyList<ContactEntity>> GetContactsAsync(string? searchQuery = null, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);

        if (string.IsNullOrWhiteSpace(searchQuery))
        {
            var all = await conn.QueryAsync<ContactRow>(
                "SELECT * FROM Contacts ORDER BY IsFavorite DESC, DisplayName COLLATE NOCASE, EmailAddress COLLATE NOCASE;");
            return all.Select(MapContact).ToList();
        }

        var like = $"%{searchQuery.Trim()}%";
        var filtered = await conn.QueryAsync<ContactRow>("""
            SELECT * FROM Contacts
            WHERE DisplayName LIKE @Like OR EmailAddress LIKE @Like OR Company LIKE @Like OR Notes LIKE @Like
            ORDER BY IsFavorite DESC, DisplayName COLLATE NOCASE;
            """, new { Like = like });
        return filtered.Select(MapContact).ToList();
    }

    public async Task UpsertContactAsync(ContactEntity contact, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("""
            INSERT INTO Contacts (
                Id, DisplayName, EmailAddress, PhoneNumber, Company, JobTitle, Notes,
                AvatarAccentHex, IsFavorite, LastContactedUtc
            )
            VALUES (
                @Id, @DisplayName, @EmailAddress, @PhoneNumber, @Company, @JobTitle, @Notes,
                @AvatarAccentHex, @IsFavorite, @LastContactedUtc
            )
            ON CONFLICT(EmailAddress) DO UPDATE SET
                DisplayName = excluded.DisplayName,
                PhoneNumber = excluded.PhoneNumber,
                Company = excluded.Company,
                JobTitle = excluded.JobTitle,
                Notes = excluded.Notes,
                AvatarAccentHex = excluded.AvatarAccentHex,
                IsFavorite = excluded.IsFavorite,
                LastContactedUtc = COALESCE(excluded.LastContactedUtc, Contacts.LastContactedUtc);
            """, new
        {
            contact.Id,
            DisplayName = string.IsNullOrWhiteSpace(contact.DisplayName) ? contact.EmailAddress.Trim() : contact.DisplayName.Trim(),
            EmailAddress = contact.EmailAddress.Trim(),
            contact.PhoneNumber,
            contact.Company,
            contact.JobTitle,
            contact.Notes,
            contact.AvatarAccentHex,
            IsFavorite = contact.IsFavorite ? 1 : 0,
            LastContactedUtc = contact.LastContactedUtc?.UtcDateTime.ToString("O")
        });
    }

    public async Task UpsertAutoContactAsync(string displayName, string emailAddress, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(emailAddress) || !emailAddress.Contains('@'))
        {
            return;
        }

        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("""
            INSERT INTO Contacts (Id, DisplayName, EmailAddress, LastContactedUtc)
            VALUES (@Id, @DisplayName, @EmailAddress, @Now)
            ON CONFLICT(EmailAddress) DO UPDATE SET
                LastContactedUtc = @Now;
            """, new
        {
            Id = $"cnt-{Guid.NewGuid():N}"[..12],
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? emailAddress.Trim() : displayName.Trim(),
            EmailAddress = emailAddress.Trim(),
            Now = DateTimeOffset.UtcNow.ToString("O")
        });
    }

    public async Task DeleteContactAsync(string contactId, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("DELETE FROM Contacts WHERE Id = @Id;", new { Id = contactId });
    }

    public async Task<IReadOnlyList<CalendarEventEntity>> GetCalendarEventsAsync(
        DateTimeOffset rangeStart,
        DateTimeOffset rangeEnd,
        CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<CalendarEventRow>("""
            SELECT * FROM CalendarEvents
            WHERE EndUtc >= @StartUtc AND StartUtc <= @EndUtc
            ORDER BY StartUtc ASC;
            """, new
        {
            StartUtc = rangeStart.UtcDateTime.ToString("O"),
            EndUtc = rangeEnd.UtcDateTime.ToString("O")
        });
        return rows.Select(MapCalendarEvent).ToList();
    }

    public async Task UpsertCalendarEventAsync(CalendarEventEntity calendarEvent, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("""
            INSERT INTO CalendarEvents (
                Id, ExternalUid, Title, StartUtc, EndUtc, IsAllDay,
                Location, Description, OrganizerEmail, AttendeesCsv, AccentHex, RsvpStatus
            )
            VALUES (
                @Id, @ExternalUid, @Title, @StartUtc, @EndUtc, @IsAllDay,
                @Location, @Description, @OrganizerEmail, @AttendeesCsv, @AccentHex, @RsvpStatus
            )
            ON CONFLICT(Id) DO UPDATE SET
                ExternalUid = excluded.ExternalUid,
                Title = excluded.Title,
                StartUtc = excluded.StartUtc,
                EndUtc = excluded.EndUtc,
                IsAllDay = excluded.IsAllDay,
                Location = excluded.Location,
                Description = excluded.Description,
                OrganizerEmail = excluded.OrganizerEmail,
                AttendeesCsv = excluded.AttendeesCsv,
                AccentHex = excluded.AccentHex,
                RsvpStatus = excluded.RsvpStatus;
            """, new
        {
            calendarEvent.Id,
            calendarEvent.ExternalUid,
            calendarEvent.Title,
            StartUtc = calendarEvent.StartTime.UtcDateTime.ToString("O"),
            EndUtc = calendarEvent.EndTime.UtcDateTime.ToString("O"),
            IsAllDay = calendarEvent.IsAllDay ? 1 : 0,
            calendarEvent.Location,
            calendarEvent.Description,
            calendarEvent.OrganizerEmail,
            calendarEvent.AttendeesCsv,
            calendarEvent.AccentHex,
            RsvpStatus = calendarEvent.RsvpStatus.ToString()
        });
    }

    public async Task DeleteCalendarEventAsync(string eventId, CancellationToken ct = default)
    {
        await InitializeAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await conn.ExecuteAsync("DELETE FROM CalendarEvents WHERE Id = @Id;", new { Id = eventId });
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken ct)
    {
        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await conn.ExecuteAsync("PRAGMA foreign_keys = ON;");
        return conn;
    }

    private static AccountEntity MapAccount(AccountRow r) => new()
    {
        Id = r.Id,
        DisplayName = r.DisplayName,
        EmailAddress = r.EmailAddress,
        Provider = Enum.TryParse<MailProviderType>(r.Provider, true, out var p) ? p : MailProviderType.ImapSmtp,
        AccentHex = r.AccentHex,
        ImapHost = r.ImapHost,
        ImapPort = r.ImapPort,
        ImapUseSsl = r.ImapUseSsl != 0,
        SmtpHost = r.SmtpHost,
        SmtpPort = r.SmtpPort,
        SmtpUseSsl = r.SmtpUseSsl != 0,
        Username = r.Username,
        EncryptedSecret = r.EncryptedSecret,
        LastSyncUtc = DateTimeOffset.TryParse(r.LastSyncUtc, out var dt) ? dt : null,
        IsEnabled = r.IsEnabled != 0
    };

    private static MailMessageItem MapMessage(MessageRow r)
    {
        var recipients = JsonSerializer.Deserialize<List<string>>(r.RecipientsJson) ?? [];
        var attachments = JsonSerializer.Deserialize<List<string>>(r.AttachmentNamesJson) ?? [];
        var received = DateTimeOffset.TryParse(r.ReceivedAtUtc, out var dt) ? dt : DateTimeOffset.UtcNow;

        return new MailMessageItem(
            r.Id,
            r.AccountId,
            r.AccountLabel,
            r.AccountAccentHex,
            r.FolderId,
            r.SenderName,
            r.SenderEmail,
            recipients,
            r.Subject,
            r.PreviewSnippet,
            r.PlainTextBody,
            r.HtmlBody,
            received,
            r.IsUnread != 0,
            r.IsFlagged != 0,
            r.HasAttachments != 0,
            attachments,
            r.HasRemoteImages != 0,
            r.HasComplexHtml != 0,
            r.ThreadCount,
            (uint)r.RemoteUid,
            r.RemoteFolderName,
            r.MessageIdHeader,
            DateTimeOffset.TryParse(r.SnoozedUntilUtc, out var snz) ? snz : null);
    }

    private sealed class AccountRow
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string EmailAddress { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public string AccentHex { get; set; } = "#4CC2FF";
        public string ImapHost { get; set; } = string.Empty;
        public int ImapPort { get; set; }
        public int ImapUseSsl { get; set; }
        public string SmtpHost { get; set; } = string.Empty;
        public int SmtpPort { get; set; }
        public int SmtpUseSsl { get; set; }
        public string Username { get; set; } = string.Empty;
        public string EncryptedSecret { get; set; } = string.Empty;
        public string? LastSyncUtc { get; set; }
        public int IsEnabled { get; set; }
    }

    private sealed class FolderRow
    {
        public string Id { get; set; } = string.Empty;
        public string AccountId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string RemoteName { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public long UidValidity { get; set; }
        public int UnreadCount { get; set; }
    }

    private sealed class MessageRow
    {
        public string Id { get; set; } = string.Empty;
        public string AccountId { get; set; } = string.Empty;
        public string AccountLabel { get; set; } = string.Empty;
        public string AccountAccentHex { get; set; } = "#4CC2FF";
        public string FolderId { get; set; } = string.Empty;
        public string RemoteFolderName { get; set; } = string.Empty;
        public long RemoteUid { get; set; }
        public string MessageIdHeader { get; set; } = string.Empty;
        public string SenderName { get; set; } = string.Empty;
        public string SenderEmail { get; set; } = string.Empty;
        public string RecipientsJson { get; set; } = "[]";
        public string Subject { get; set; } = string.Empty;
        public string PreviewSnippet { get; set; } = string.Empty;
        public string PlainTextBody { get; set; } = string.Empty;
        public string? HtmlBody { get; set; }
        public string ReceivedAtUtc { get; set; } = string.Empty;
        public int IsUnread { get; set; }
        public int IsFlagged { get; set; }
        public int HasAttachments { get; set; }
        public string AttachmentNamesJson { get; set; } = "[]";
        public int HasRemoteImages { get; set; }
        public int HasComplexHtml { get; set; }
        public int ThreadCount { get; set; }
        public string? SnoozedUntilUtc { get; set; }
    }

    private sealed class DraftRow
    {
        public string Id { get; set; } = string.Empty;
        public string AccountId { get; set; } = string.Empty;
        public string ToText { get; set; } = string.Empty;
        public string CcText { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string BodyText { get; set; } = string.Empty;
        public string UpdatedAtUtc { get; set; } = string.Empty;
    }

    private static ContactEntity MapContact(ContactRow r) => new()
    {
        Id = r.Id,
        DisplayName = r.DisplayName,
        EmailAddress = r.EmailAddress,
        PhoneNumber = r.PhoneNumber,
        Company = r.Company,
        JobTitle = r.JobTitle,
        Notes = r.Notes,
        AvatarAccentHex = r.AvatarAccentHex,
        IsFavorite = r.IsFavorite != 0,
        LastContactedUtc = DateTimeOffset.TryParse(r.LastContactedUtc, out var dt) ? dt : null
    };

    private static CalendarEventEntity MapCalendarEvent(CalendarEventRow r) => new()
    {
        Id = r.Id,
        ExternalUid = r.ExternalUid,
        Title = r.Title,
        StartTime = DateTimeOffset.TryParse(r.StartUtc, out var s) ? s.ToLocalTime() : DateTimeOffset.Now,
        EndTime = DateTimeOffset.TryParse(r.EndUtc, out var e) ? e.ToLocalTime() : DateTimeOffset.Now.AddHours(1),
        IsAllDay = r.IsAllDay != 0,
        Location = r.Location,
        Description = r.Description,
        OrganizerEmail = r.OrganizerEmail,
        AttendeesCsv = r.AttendeesCsv,
        AccentHex = r.AccentHex,
        RsvpStatus = Enum.TryParse<CalendarRsvpStatus>(r.RsvpStatus, true, out var st) ? st : CalendarRsvpStatus.Accepted
    };

    private sealed class RuleRow
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int IsEnabled { get; set; }
        public string MatchField { get; set; } = string.Empty;
        public string MatchValue { get; set; } = string.Empty;
        public string ActionKind { get; set; } = string.Empty;
    }

    private sealed class ContactRow
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string EmailAddress { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public string Company { get; set; } = string.Empty;
        public string JobTitle { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public string AvatarAccentHex { get; set; } = "#4CC2FF";
        public int IsFavorite { get; set; }
        public string? LastContactedUtc { get; set; }
    }

    private sealed class CalendarEventRow
    {
        public string Id { get; set; } = string.Empty;
        public string ExternalUid { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string StartUtc { get; set; } = string.Empty;
        public string EndUtc { get; set; } = string.Empty;
        public int IsAllDay { get; set; }
        public string Location { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string OrganizerEmail { get; set; } = string.Empty;
        public string AttendeesCsv { get; set; } = string.Empty;
        public string AccentHex { get; set; } = "#4CC2FF";
        public string RsvpStatus { get; set; } = "Accepted";
    }
}
