using LightMail.Core.Models;

namespace LightMail.Infrastructure.Mail;

public static class ProviderPresets
{
    public static IReadOnlyList<ProviderPreset> All { get; } =
    [
        new(
            "gmail-oauth",
            "Gmail (OAuth2 Browser Sign-In)",
            MailProviderType.GmailOAuth2,
            "imap.gmail.com", 993, true,
            "smtp.gmail.com", 465, true,
            "#34D399",
            "Signs in via your default browser using OAuth2 PKCE (XOAUTH2). Provide your Google Desktop OAuth Client ID."),

        new(
            "outlook-oauth",
            "Outlook.com / Microsoft 365 (OAuth2 Browser Sign-In)",
            MailProviderType.Microsoft365OAuth2,
            "outlook.office365.com", 993, true,
            "smtp.office365.com", 587, false,
            "#4CC2FF",
            "Signs in via Microsoft Entra ID using OAuth2 PKCE (XOAUTH2). Provide your Entra Desktop/Public Client ID."),

        new(
            "gmail",
            "Gmail (IMAP + App Password)",
            MailProviderType.ImapSmtp,
            "imap.gmail.com", 993, true,
            "smtp.gmail.com", 465, true,
            "#34D399",
            "Use a Google App Password (myaccount.google.com/apppasswords). Works immediately with zero OAuth setup."),

        new(
            "fastmail",
            "Fastmail",
            MailProviderType.ImapSmtp,
            "imap.fastmail.com", 993, true,
            "smtp.fastmail.com", 465, true,
            "#F59E0B",
            "Generate an App Password under Settings → Privacy & Security → Integrations."),

        new(
            "icloud",
            "iCloud Mail",
            MailProviderType.ImapSmtp,
            "imap.mail.me.com", 993, true,
            "smtp.mail.me.com", 587, false,
            "#60A5FA",
            "Generate an app-specific password at appleid.apple.com."),

        new(
            "yahoo",
            "Yahoo Mail",
            MailProviderType.ImapSmtp,
            "imap.mail.yahoo.com", 993, true,
            "smtp.mail.yahoo.com", 465, true,
            "#A855F7",
            "Generate a Yahoo App Password under Account Security."),

        new(
            "custom",
            "Custom IMAP / SMTP Server",
            MailProviderType.ImapSmtp,
            "", 993, true,
            "", 587, false,
            "#818CF8",
            "Works with Proton Mail Bridge, Dovecot, Stalwart, Postfix, or any standard IMAP/SMTP server.")
    ];
}
