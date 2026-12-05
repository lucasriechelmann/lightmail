# LightMail

A fast, lightweight, deeply customizable native **Windows 11** email client built with **C# / .NET 10 / WPF**, **CommunityToolkit.Mvvm**, and **WPF-UI (`Wpf.Ui`)** — designed as a lean native alternative to heavy web-wrapped Outlook.

## Highlights

- **Native Windows 11 Craft & Custom Chrome**: Replaces the native Windows header with a customizable title bar (`Windows11`, `MinimalDots`, `TrafficLights`, `OutlineSquare` controls, left or right placement, adjustable height, integrated `Ctrl+K` search) while preserving native **Windows 11 Snap Layouts** (`WM_NCHITTEST` `HTMAXBUTTON`).
- **Live Appearance Studio v2, Color Picker & Shareable Themes**: Customize Mica/MicaAlt/Acrylic backdrops, custom wallpaper images & gradient backdrops with live blur/dim scrim sliders, custom header title, all 14 color tokens via an interactive HSV + Alpha color picker, typography, density, corner radius, and pane layout live with zero restart. Export/import safe JSON packages (`.lmtheme.json`), copy/paste compressed `LMTHEME1:` share codes, or drag-and-drop theme files onto the window.
- **Daily-Driver Mail UX**: Expandable conversation threading (with flat-list toggle), row hover quick-actions, multi-select bulk actions, Compose local Drafts auto-save, and Snooze.
- **Command Palette (`Ctrl+K`), Shortcuts, Signatures & Local Rules**: Instant floating command/theme/folder launcher, single-key Mail shortcuts (`J`/`K`, `C`, `R`, `A`, `F`, `E`, `U`, `S`, `/`), automatic signatures, and zero-cloud-lock-in local mail filtering rules.
- **Calendar & Contacts + Cloud Sync**: Native Windows 11 Month + Agenda Calendar with color-coded events, RFC 5545 `.ics` import/export, 1-click `.ics` invite acceptance in Mail, searchable SQLite Contacts directory with Compose autocomplete & `.vcf` vCard support, plus Google Calendar/People, Microsoft Graph, CalDAV, and CardDAV sync.
- **Windows 11 ReadyToRun Packaging & Telemetry**: Native multi-size `.ico`, Start with Windows (`--minimized` in tray), live RAM / startup telemetry, and portable `win-x64` release publishing (`scripts/publish-win11.ps1`).
- **Local-First SQLite WAL + FTS5 Search**: Instant offline full-text search with filter operators (`from:`, `has:attachment`, `is:unread`, `is:flagged`).
- **MailKit IMAP/SMTP + OAuth2 PKCE + Windows DPAPI Security**: Standard IMAP/SMTP and modern browser OAuth2 PKCE (`XOAUTH2` with automatic token refresh for Gmail & Microsoft 365); credentials and tokens are encrypted per Windows user via DPAPI (`ProtectedData`).
- **Real-Time `IMAP IDLE` Push, System Tray & Memory Reclaim**: Keeps lightweight idle push sockets alive with automatic sleep/wake reconnect, displays Windows 11 notifications on new mail, and unloads idle WebView2 instances when minimized to tray.
- **Hybrid Reading Pane & Privacy Shield**: Native WPF `FlowDocument` renders plain/simple mail with **0 MB Chromium overhead**; a single lazy-initialized sandboxed `WebView2` (JS disabled, strict CSP, `1×1` tracking pixel removal) renders complex HTML newsletters on demand.

## Getting Started

Requires the **.NET 10 SDK** on Windows 10/11.

```powershell
dotnet restore LightMail.slnx
dotnet test LightMail.slnx
dotnet run --project src/LightMail.App
```

## Solution Layout

- `src/LightMail.Core` — Domain models, theme/layout schema & validator, HTML privacy sanitizer, contracts.
- `src/LightMail.Infrastructure` — SQLite + FTS5 store, MailKit IMAP/SMTP engine, DPAPI secret protector, theme JSON/share-code service.
- `src/LightMail.App` — WPF Windows 11 UI, custom chrome, `DynamicResource` theme runtime engine, Appearance Studio, Hybrid Reader, Compose window.
- `tests/LightMail.Core.Tests` — Unit and integration tests (xUnit).

## License

Licensed under the [MIT License](LICENSE).
