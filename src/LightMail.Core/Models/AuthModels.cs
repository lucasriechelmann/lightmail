using System.Text.Json.Serialization;

namespace LightMail.Core.Models;

public sealed class OAuthTokenBundle
{
    public MailProviderType Provider { get; set; } = MailProviderType.GmailOAuth2;
    public string ClientId { get; set; } = string.Empty;
    public string? ClientSecret { get; set; }
    public string TenantId { get; set; } = "common";
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAtUtc { get; set; } = DateTimeOffset.UtcNow;

    [JsonIgnore]
    public bool IsExpiredOrExpiringSoon => ExpiresAtUtc <= DateTimeOffset.UtcNow.AddMinutes(3);
}

public sealed record OAuthSignInRequest(
    MailProviderType Provider,
    string ClientId,
    string? ClientSecret = null,
    string TenantId = "common",
    string? LoginHintEmail = null);

public sealed record OAuthSignInResult(
    bool Success,
    OAuthTokenBundle? TokenBundle,
    string Message);

public sealed record NewMailArrivedEventArgs(
    string AccountId,
    string AccountDisplayName,
    int NewMessageCount,
    MailMessageItem? LatestMessage);
