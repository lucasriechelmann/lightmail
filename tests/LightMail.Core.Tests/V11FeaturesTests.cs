using LightMail.Core.Calendar;
using LightMail.Core.Models;
using LightMail.Core.Theming;
using LightMail.Core.Threading;
using LightMail.Infrastructure.Calendar;
using LightMail.Infrastructure.Storage;
using LightMail.Infrastructure.Theming;
using Xunit;
using DomainMailFolder = LightMail.Core.Models.MailFolder;

namespace LightMail.Core.Tests;

public sealed class V11FeaturesTests
{
    [Fact]
    public void ConversationThreader_GroupsRepliesAndNormalizesPrefixes()
    {
        var t0 = DateTimeOffset.UtcNow.AddHours(-2);
        var m1 = MakeMsg("m1", "acc-1", "Project Atlas Launch", t0, unread: false, flagged: false);
        var m2 = MakeMsg("m2", "acc-1", "Re: Project Atlas Launch", t0.AddMinutes(30), unread: true, flagged: true);
        var m3 = MakeMsg("m3", "acc-1", "Fwd: Re[2]: Project Atlas Launch", t0.AddMinutes(45), unread: false, flagged: false);
        var m4 = MakeMsg("m4", "acc-1", "Unrelated Invoice", t0.AddMinutes(10), unread: false, flagged: false);

        var threads = ConversationThreader.GroupIntoThreads([m1, m2, m3, m4]);

        Assert.Equal(2, threads.Count);
        var atlas = threads[0];
        Assert.Equal(3, atlas.Messages.Count);
        Assert.Equal("m3", atlas.LatestMessage.Id);
        Assert.True(atlas.HasUnread);
        Assert.True(atlas.HasFlagged);
        Assert.Equal(3, atlas.ToSummaryItem().ThreadCount);
    }

    [Fact]
    public async Task SqliteMailStore_DraftsAndSnoozeWorkflow_WorksCorrectly()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"lightmail_v11_{Guid.NewGuid():N}.db");
        try
        {
            var store = new SqliteMailStore(dbPath);
            await store.InitializeAsync();

            var draft = new MailDraftEntity
            {
                ToText = "elena@contoso.dev",
                Subject = "Draft Proposal",
                BodyText = "Work in progress..."
            };
            await store.UpsertDraftAsync(draft);

            var drafts = await store.GetDraftsAsync();
            Assert.Single(drafts);
            Assert.Equal("Draft Proposal", drafts[0].Subject);

            await store.DeleteDraftAsync(draft.Id);
            Assert.Empty(await store.GetDraftsAsync());

            // Snooze test
            await store.UpsertAccountAsync(new AccountEntity
            {
                Id = "acc-s",
                DisplayName = "Work",
                EmailAddress = "u@contoso.dev",
                ImapHost = "imap.test",
                SmtpHost = "smtp.test",
                Username = "u@contoso.dev",
                EncryptedSecret = "DPAPI1:x"
            });
            await store.UpsertFoldersAsync([new DomainMailFolder("acc-s:inbox", "acc-s", "Inbox", FolderKind.Inbox, 0, "INBOX")]);
            var msg = MakeMsg("snz-1", "acc-s", "Follow up tomorrow", DateTimeOffset.UtcNow, unread: true, flagged: false, folderId: "acc-s:inbox");
            await store.UpsertMessagesAsync([msg]);

            Assert.Single(await store.QueryMessagesAsync(virtualKind: FolderKind.UnifiedInbox));

            await store.SnoozeMessageAsync(msg.Id, DateTimeOffset.UtcNow.AddDays(1));
            Assert.Empty(await store.QueryMessagesAsync(virtualKind: FolderKind.UnifiedInbox));
            Assert.Single(await store.QueryMessagesAsync(virtualKind: FolderKind.Snoozed));

            await store.SnoozeMessageAsync(msg.Id, null);
            Assert.Single(await store.QueryMessagesAsync(virtualKind: FolderKind.UnifiedInbox));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }

    [Fact]
    public void VCardAndCalDavCardDavXmlExtraction_ParsesCorrectly()
    {
        var original = new ContactEntity
        {
            DisplayName = "Lucas Riechelmann",
            EmailAddress = "lucas@lightmail.dev",
            Company = "LightMail",
            JobTitle = "Creator",
            PhoneNumber = "+1-555-0100"
        };

        var vcf = VCardParser.Export(original);
        var parsed = VCardParser.Parse(vcf);
        Assert.Single(parsed);
        Assert.Equal("Lucas Riechelmann", parsed[0].DisplayName);
        Assert.Equal("lucas@lightmail.dev", parsed[0].EmailAddress);
        Assert.Equal("LightMail", parsed[0].Company);

        var calDavXml = """
            <d:multistatus xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">
              <d:response>
                <d:propstat>
                  <d:prop>
                    <c:calendar-data>BEGIN:VCALENDAR
            BEGIN:VEVENT
            UID:caldav-1
            DTSTART:20261220T100000Z
            DTEND:20261220T110000Z
            SUMMARY:CalDAV Standup
            END:VEVENT
            END:VCALENDAR</c:calendar-data>
                  </d:prop>
                </d:propstat>
              </d:response>
            </d:multistatus>
            """;

        var calEvents = CloudCalendarContactsSyncService.ExtractCalDavEventsFromXml(calDavXml);
        Assert.Single(calEvents);
        Assert.Equal("CalDAV Standup", calEvents[0].Title);

        var cardDavXml = $"""
            <d:multistatus xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav">
              <d:response>
                <d:propstat>
                  <d:prop>
                    <card:address-data>{vcf}</card:address-data>
                  </d:prop>
                </d:propstat>
              </d:response>
            </d:multistatus>
            """;

        var cardContacts = CloudCalendarContactsSyncService.ExtractCardDavContactsFromXml(cardDavXml);
        Assert.Single(cardContacts);
        Assert.Equal("lucas@lightmail.dev", cardContacts[0].EmailAddress);
    }

    [Fact]
    public void AppearanceStudioV2_GradientWallpaperAndCustomTitle_ValidateAndRoundTrip()
    {
        var theme = BuiltInThemePresets.CreateWindows11Dark();
        theme.Chrome.CustomAppTitle = "Lucas Mail";
        theme.Backdrop.UseGradientBackground = true;
        theme.Backdrop.GradientStartHex = "#1E293B";
        theme.Backdrop.GradientEndHex = "#0F172A";
        theme.Backdrop.GradientAngle = 450; // out of range -> clamps to 360
        theme.Backdrop.WallpaperBlurRadius = 99; // out of range -> clamps to 40
        theme.Backdrop.WallpaperDimOpacity = 0.45;

        var service = new ThemePackageService(Path.Combine(Path.GetTempPath(), $"lm_v11_{Guid.NewGuid():N}"));
        var code = service.EncodeShareCode(theme);
        var decoded = service.DecodeShareCode(code);

        Assert.True(decoded.IsValid);
        Assert.NotNull(decoded.Theme);
        Assert.Equal("Lucas Mail", decoded.Theme.Chrome.CustomAppTitle);
        Assert.True(decoded.Theme.Backdrop.UseGradientBackground);
        Assert.Equal(360, decoded.Theme.Backdrop.GradientAngle);
        Assert.Equal(40, decoded.Theme.Backdrop.WallpaperBlurRadius);
        Assert.Equal(0.45, decoded.Theme.Backdrop.WallpaperDimOpacity);
    }

    private static MailMessageItem MakeMsg(
        string id,
        string accountId,
        string subject,
        DateTimeOffset receivedAt,
        bool unread,
        bool flagged,
        string folderId = "inbox") => new(
            id, accountId, "Work", "#4CC2FF", folderId,
            "Sender", "sender@test.dev", ["me@test.dev"],
            subject, "Preview", "Body text", null,
            receivedAt, unread, flagged, false, [], false, false);
}
