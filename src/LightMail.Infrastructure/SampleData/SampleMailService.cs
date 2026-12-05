using LightMail.Core.Contracts;
using LightMail.Core.Models;

namespace LightMail.Infrastructure.SampleData;

public sealed class SampleMailService : ISampleMailService
{
    public IReadOnlyList<MailAccount> GetAccounts() =>
    [
        new("acc-work", "Work (Microsoft 365)", "lucas@contoso.dev", MailProviderType.Microsoft365OAuth2, "#4CC2FF", 3),
        new("acc-personal", "Personal (Gmail)", "lucas.silva@gmail.com", MailProviderType.GmailOAuth2, "#34D399", 2),
        new("acc-fastmail", "Fastmail (IMAP)", "lucas@fastmail.com", MailProviderType.ImapSmtp, "#F59E0B", 1)
    ];

    public IReadOnlyList<MailFolder> GetFolders() =>
    [
        new("unified-inbox", null, "Unified Inbox", FolderKind.UnifiedInbox, 6),
        new("unified-unread", null, "Unread", FolderKind.Unread, 6),
        new("unified-flagged", null, "Flagged", FolderKind.Flagged, 2),
        new("unified-snoozed", null, "Snoozed", FolderKind.Snoozed, 0),
        new("work-inbox", "acc-work", "Inbox", FolderKind.Inbox, 3),
        new("work-sent", "acc-work", "Sent", FolderKind.Sent, 0),
        new("work-archive", "acc-work", "Archive", FolderKind.Archive, 0),
        new("personal-inbox", "acc-personal", "Inbox", FolderKind.Inbox, 2),
        new("personal-sent", "acc-personal", "Sent", FolderKind.Sent, 0),
        new("fastmail-inbox", "acc-fastmail", "Inbox", FolderKind.Inbox, 1)
    ];

    public IReadOnlyList<MailMessageItem> GetMessages()
    {
        var now = DateTimeOffset.Now;
        return
        [
            new(
                "msg-1",
                "acc-work",
                "Work",
                "#4CC2FF",
                "work-inbox",
                "Elena Vance",
                "elena.vance@contoso.dev",
                ["lucas@contoso.dev", "design-team@contoso.dev"],
                "LightMail Phase 0 Architecture Sign-off",
                "Everything looks razor-sharp — especially the custom Win11 header and shareable theme files...",
                """
                Hi Lucas,

                Everything looks razor-sharp — especially replacing the native window chrome with a custom Windows 11 title bar while preserving Snap Layouts.

                A few highlights the team loved:
                • Instant startup without Electron or heavy web wrappers
                • Live DynamicResource tokens so changing colors, density, or title bar controls never needs a restart
                • Safe .lmtheme.json files and copy-paste share codes for sharing presets across the team

                Let's move straight into Phase 1 (SQLite FTS5 + MailKit IMAP/SMTP) as soon as you've dialed in your favorite preset in Appearance Studio!

                Best,
                Elena
                """,
                null,
                now.AddMinutes(-12),
                IsUnread: true,
                IsFlagged: true,
                HasAttachments: true,
                ["LightMail-Tokens-v1.pdf", "win11-mica-compact.lmtheme.json"],
                HasRemoteImages: false,
                HasComplexHtml: false,
                ThreadCount: 3),

            new(
                "msg-2",
                "acc-personal",
                "Gmail",
                "#34D399",
                "personal-inbox",
                "GitHub Notifications",
                "notifications@github.com",
                ["lucas.silva@gmail.com"],
                "[WPF-UI / CommunityToolkit.Mvvm] Release notes & performance tips",
                "Source-generated ObservableProperty and RelayCommand cut startup allocations by 40%...",
                """
                CommunityToolkit.Mvvm 8.4 + .NET 10 WPF Performance Digest

                • Prefer [ObservableProperty] partial properties and [RelayCommand] for zero-reflection binding.
                • Keep VirtualizingStackPanel Recycling mode enabled on large mail lists.
                • Lazy-initialize a single shared WebView2 only when a message requires complex HTML rendering.

                View full changelog on GitHub.
                """,
                """
                <html>
                  <body>
                    <table style="width:100%; border-collapse:collapse; border:1px solid rgba(128,128,128,0.25); border-radius:8px;">
                      <tr>
                        <td style="padding:14px;">
                          <h2 style="margin-top:0;">CommunityToolkit.Mvvm 8.4 + .NET 10 WPF Digest</h2>
                          <p>This sample newsletter triggers LightMail's <strong>lazy single-instance Sandboxed WebView2</strong> (JavaScript disabled, strict CSP active, themed to match your active preset).</p>
                          <ul>
                            <li>Source-generated <code>[ObservableProperty]</code> &amp; <code>[RelayCommand]</code> cut allocations.</li>
                            <li>VirtualizingStackPanel Recycling keeps 50k rows silky smooth.</li>
                            <li>Plain emails stay on Native WPF FlowDocument with 0 MB Chromium.</li>
                          </ul>
                          <p><a href="https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/">Read MVVM Toolkit Documentation →</a></p>
                        </td>
                      </tr>
                    </table>
                  </body>
                </html>
                """,
                now.AddMinutes(-47),
                IsUnread: true,
                IsFlagged: false,
                HasAttachments: false,
                [],
                HasRemoteImages: true,
                HasComplexHtml: true,
                ThreadCount: 1),

            new(
                "msg-3",
                "acc-work",
                "Work",
                "#4CC2FF",
                "work-inbox",
                "Marcus Chen",
                "m.chen@contoso.dev",
                ["lucas@contoso.dev"],
                "Invitation: Weekly Engineering Sync (Thu 10:00)",
                "Attached calendar invite (.ics) — we'll review IMAP IDLE battery usage and FTS5 indexing...",
                """
                Hey Lucas,

                Sending over the invite for Thursday's sync. We'll walk through:
                1. SQLite WAL + FTS5 query benchmarks on 50,000 messages
                2. IMAP IDLE reconnection strategy after Windows sleep/wake
                3. OAuth2 PKCE loopback flow for Gmail and Microsoft 365

                See you then!
                Marcus
                """,
                null,
                now.AddHours(-2),
                IsUnread: true,
                IsFlagged: true,
                HasAttachments: true,
                ["weekly-sync.ics"],
                HasRemoteImages: false,
                HasComplexHtml: false,
                ThreadCount: 2),

            new(
                "msg-4",
                "acc-fastmail",
                "Fastmail",
                "#F59E0B",
                "fastmail-inbox",
                "Privacy Weekly",
                "newsletter@privacyweekly.org",
                ["lucas@fastmail.com"],
                "Why blocking 1x1 email tracking pixels matters in 2026",
                "Remote tracking pixels leaked open timestamps and IP geolocation in 68% of marketing emails...",
                """
                This week in Privacy Weekly:

                Remote images in newsletters frequently embed invisible 1x1 tracking pixels that report exactly when you opened an email, your approximate location, and your device.

                LightMail blocks remote images by default and lets you load images once or trust specific senders permanently.
                """,
                """
                <html>
                  <body>
                    <table style="width:100%; border-collapse:collapse;">
                      <tr>
                        <td style="padding:12px;">
                          <h2 style="margin-top:0;">Privacy Weekly — Email Tracking Report</h2>
                          <p>This message embeds a hidden <code>1×1</code> remote tracking pixel and an inline <code>&lt;script&gt;</code> attempt. LightMail strips both automatically before rendering!</p>
                          <img src="https://tracker.example/pixel.gif" width="1" height="1" />
                          <script>alert('blocked');</script>
                          <blockquote>Remote images remain blocked by CSP until you click <strong>Load once</strong> or <strong>Always trust sender</strong>.</blockquote>
                        </td>
                      </tr>
                    </table>
                  </body>
                </html>
                """,
                now.AddHours(-5),
                IsUnread: true,
                IsFlagged: false,
                HasAttachments: false,
                [],
                HasRemoteImages: true,
                HasComplexHtml: true,
                ThreadCount: 1),

            new(
                "msg-5",
                "acc-personal",
                "Gmail",
                "#34D399",
                "personal-inbox",
                "Sofia Almeida",
                "sofia.almeida@gmail.com",
                ["lucas.silva@gmail.com"],
                "Can you send me your Midnight OLED theme?",
                "Saw the screenshot of your new mail client — drop me the .lmtheme.json or share code!",
                """
                Hey!

                I saw the screenshot of LightMail — it looks SO much cleaner and faster than Outlook.
                Can you export your custom theme or paste the LMTHEME1 share code so I can import it too?

                Thanks!
                Sofia
                """,
                null,
                now.AddDays(-1),
                IsUnread: true,
                IsFlagged: false,
                HasAttachments: false,
                [],
                HasRemoteImages: false,
                HasComplexHtml: false,
                ThreadCount: 1),

            new(
                "msg-6",
                "acc-work",
                "Work",
                "#4CC2FF",
                "work-inbox",
                "Azure DevOps",
                "no-reply@dev.azure.com",
                ["lucas@contoso.dev"],
                "Build #1042 Succeeded: LightMail.Core.Tests (100% passed)",
                "All theme validation, share code compression, and security sandbox checks passed in 0.4s.",
                """
                Pipeline: LightMail CI
                Status: Succeeded
                Duration: 14 seconds

                • LightMail.Core.Tests: All unit tests passed.
                • Binary footprint: Lean & native .NET 10 WPF.
                """,
                null,
                now.AddDays(-1).AddHours(-3),
                IsUnread: true,
                IsFlagged: false,
                HasAttachments: false,
                [],
                HasRemoteImages: false,
                HasComplexHtml: false,
                ThreadCount: 1),

            new(
                "msg-7",
                "acc-work",
                "Work",
                "#4CC2FF",
                "work-sent",
                "Lucas (You)",
                "lucas@contoso.dev",
                ["elena.vance@contoso.dev"],
                "Re: LightMail Phase 0 Architecture Sign-off",
                "Sounds great! Starting the custom Win11 chrome and Appearance Studio build today.",
                """
                Sounds great! Starting the custom Win11 chrome and Appearance Studio build today.

                — Lucas
                """,
                null,
                now.AddDays(-2),
                IsUnread: false,
                IsFlagged: false,
                HasAttachments: false,
                [],
                HasRemoteImages: false,
                HasComplexHtml: false,
                ThreadCount: 1)
        ];
    }
}
