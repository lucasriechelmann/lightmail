using LightMail.Core.Models;
using LightMail.Infrastructure.Mail;
using LightMail.Infrastructure.Security;
using LightMail.Infrastructure.Storage;
using MailKit;
using MimeKit;
using Xunit;
using DomainMailFolder = LightMail.Core.Models.MailFolder;

namespace LightMail.Core.Tests;

public sealed class MailInfrastructureTests
{
    [Fact]
    public void DpapiSecretProtector_EncryptsAndDecryptsRoundTrip()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var protector = new DpapiSecretProtector();
        const string secret = "super-secret-app-password-1234";

        var encrypted = protector.Protect(secret);
        Assert.NotEqual(secret, encrypted);
        Assert.StartsWith("DPAPI1:", encrypted);

        var decrypted = protector.Unprotect(encrypted);
        Assert.Equal(secret, decrypted);
    }

    [Fact]
    public async Task SqliteMailStore_Fts5SearchFilterTokensAndCascadeDelete_WorkCorrectly()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"lightmail_test_{Guid.NewGuid():N}.db");
        try
        {
            var store = new SqliteMailStore(dbPath);
            await store.InitializeAsync();

            var account = new AccountEntity
            {
                Id = "acc-1",
                DisplayName = "Work",
                EmailAddress = "lucas@contoso.dev",
                ImapHost = "imap.contoso.dev",
                SmtpHost = "smtp.contoso.dev",
                Username = "lucas@contoso.dev",
                EncryptedSecret = "DPAPI1:mock"
            };
            await store.UpsertAccountAsync(account);

            var inbox = new DomainMailFolder("acc-1:inbox", "acc-1", "Inbox", FolderKind.Inbox, 0, "INBOX");
            var sent = new DomainMailFolder("acc-1:sent", "acc-1", "Sent", FolderKind.Sent, 0, "Sent");
            await store.UpsertFoldersAsync([inbox, sent]);

            var m1 = new MailMessageItem(
                "msg-1", "acc-1", "Work", "#4CC2FF", inbox.Id,
                "Elena Vance", "elena@contoso.dev", ["lucas@contoso.dev"],
                "Quarterly Budget Review", "Attached budget spreadsheet for Q4...",
                "Please review the attached quarterly spreadsheet before Friday.",
                null, DateTimeOffset.UtcNow.AddMinutes(-10),
                IsUnread: true, IsFlagged: true, HasAttachments: true, ["Q4-Budget.xlsx"],
                HasRemoteImages: false, HasComplexHtml: false, RemoteUid: 101, RemoteFolderName: "INBOX");

            var m2 = new MailMessageItem(
                "msg-2", "acc-1", "Work", "#4CC2FF", inbox.Id,
                "Newsletter Bot", "news@example.org", ["lucas@contoso.dev"],
                "Weekly Rust & C# Digest", "Latest .NET 10 performance notes...",
                "Deep dive into WPF virtualization and SQLite FTS5 indexing.",
                "<html><body><table><tr><td>Digest</td></tr></table></body></html>",
                DateTimeOffset.UtcNow.AddMinutes(-5),
                IsUnread: false, IsFlagged: false, HasAttachments: false, [],
                HasRemoteImages: true, HasComplexHtml: true, RemoteUid: 102, RemoteFolderName: "INBOX");

            await store.UpsertMessagesAsync([m1, m2]);

            // FTS5 body search
            var ftsHits = await store.QueryMessagesAsync(virtualKind: FolderKind.UnifiedInbox, searchQuery: "FTS5");
            Assert.Single(ftsHits);
            Assert.Equal("msg-2", ftsHits[0].Id);

            // Combined filter tokens + FTS5 attachment name search
            var combinedHits = await store.QueryMessagesAsync(searchQuery: "from:elena has:attachment is:unread Budget");
            Assert.Single(combinedHits);
            Assert.Equal("msg-1", combinedHits[0].Id);

            // Known remote UIDs check for delta sync
            var knownUids = await store.GetKnownRemoteUidsAsync(inbox.Id);
            Assert.Contains((uint)101, knownUids);
            Assert.Contains((uint)102, knownUids);

            // Trusted senders persistence
            Assert.False(await store.IsSenderTrustedAsync("news@example.org"));
            await store.TrustSenderAsync("NEWS@example.org");
            Assert.True(await store.IsSenderTrustedAsync("news@example.org"));

            // Flag update & unread count recalculation
            await store.UpdateMessageFlagsAsync("msg-1", isUnread: false, isFlagged: false);
            var unreadResults = await store.QueryMessagesAsync(virtualKind: FolderKind.Unread);
            Assert.Empty(unreadResults);

            // Cascade delete removes messages + FTS entries cleanly
            await store.DeleteAccountAsync("acc-1");
            Assert.Equal(0, await store.GetTotalMessageCountAsync());
            Assert.Empty(await store.QueryMessagesAsync(searchQuery: "Budget"));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                File.Delete(dbPath);
            }
        }
    }

    [Fact]
    public void MimeMessageMapper_DetectsRemoteImagesComplexHtmlAndExtractsPlainText()
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress("Privacy Weekly", "digest@privacy.test"));
        mime.To.Add(new MailboxAddress("Lucas", "lucas@contoso.dev"));
        mime.Subject = "Newsletter with Tracker";

        var builder = new BodyBuilder
        {
            HtmlBody = """
                <html>
                  <head><style>body { color: #333; }</style></head>
                  <body>
                    <table><tr><td><p>Hello <b>Lucas</b>!</p><img src="https://track.example.com/1x1.gif" width="1" height="1" /></td></tr></table>
                  </body>
                </html>
                """
        };
        mime.Body = builder.ToMessageBody();

        var account = new AccountEntity { Id = "acc-1", DisplayName = "Work", EmailAddress = "lucas@contoso.dev" };
        var folder = new DomainMailFolder("acc-1:inbox", "acc-1", "Inbox", FolderKind.Inbox, 0, "INBOX");

        var mapped = MimeMessageMapper.Map(mime, account, folder, new UniqueId(42), MessageFlags.None);

        Assert.Equal("Privacy Weekly", mapped.SenderName);
        Assert.Equal("digest@privacy.test", mapped.SenderEmail);
        Assert.True(mapped.IsUnread);
        Assert.True(mapped.HasRemoteImages);
        Assert.True(mapped.HasComplexHtml);
        Assert.Contains("Hello Lucas!", mapped.PlainTextBody);
        Assert.DoesNotContain("<table", mapped.PlainTextBody);
    }

    [Fact]
    public void SearchQueryParser_ParsesFilterOperatorsAndSanitizesFtsTokens()
    {
        var parsed = SearchQueryParser.Parse("from:alice has:attachment is:flagged \"C#\" invoice-2026");

        Assert.Equal("alice", parsed.FromFilter);
        Assert.True(parsed.HasAttachment);
        Assert.True(parsed.IsFlagged);
        Assert.NotNull(parsed.FtsMatchExpression);
        Assert.Contains("\"C\"*", parsed.FtsMatchExpression);
        Assert.Contains("\"invoice-2026\"*", parsed.FtsMatchExpression);
    }
}
