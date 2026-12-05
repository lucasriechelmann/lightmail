using LightMail.Core.Models;
using LightMail.Infrastructure.Auth;
using Xunit;

namespace LightMail.Core.Tests;

public sealed class OAuthPkceTests
{
    [Fact]
    public void GeneratePkcePair_ProducesValidBase64UrlVerifierAndChallenge()
    {
        var (verifier, challenge) = OAuthPkceService.GeneratePkcePair();

        Assert.True(verifier.Length >= 43);
        Assert.True(challenge.Length >= 43);
        Assert.NotEqual(verifier, challenge);
        Assert.DoesNotContain("+", verifier);
        Assert.DoesNotContain("/", verifier);
        Assert.DoesNotContain("=", verifier);
        Assert.DoesNotContain("+", challenge);
        Assert.DoesNotContain("/", challenge);
        Assert.DoesNotContain("=", challenge);
    }

    [Fact]
    public void BuildAuthorizationUrl_GmailAndMicrosoft_IncludePkceAndExpectedScopes()
    {
        var (_, challenge) = OAuthPkceService.GeneratePkcePair();

        var gmailReq = new OAuthSignInRequest(
            MailProviderType.GmailOAuth2,
            ClientId: "google-client-123",
            LoginHintEmail: "user@gmail.com");
        var gmailUrl = OAuthPkceService.BuildAuthorizationUrl(gmailReq, "http://127.0.0.1:5000/callback/", challenge, "state-1");

        Assert.StartsWith("https://accounts.google.com/o/oauth2/v2/auth?", gmailUrl);
        Assert.Contains("code_challenge_method=S256", gmailUrl);
        Assert.Contains("access_type=offline", gmailUrl);
        Assert.Contains("https%3A%2F%2Fmail.google.com%2F", gmailUrl);

        var msReq = new OAuthSignInRequest(
            MailProviderType.Microsoft365OAuth2,
            ClientId: "ms-client-456",
            TenantId: "organizations");
        var msUrl = OAuthPkceService.BuildAuthorizationUrl(msReq, "http://127.0.0.1:5001/callback/", challenge, "state-2");

        Assert.StartsWith("https://login.microsoftonline.com/organizations/oauth2/v2.0/authorize?", msUrl);
        Assert.Contains("code_challenge_method=S256", msUrl);
        Assert.Contains("IMAP.AccessAsUser.All", msUrl);
        Assert.Contains("SMTP.Send", msUrl);
    }

    [Fact]
    public void OAuthTokenBundle_ExpirationWindowChecksCorrectly()
    {
        var fresh = new OAuthTokenBundle { ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30) };
        var expiringSoon = new OAuthTokenBundle { ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(1) };

        Assert.False(fresh.IsExpiredOrExpiringSoon);
        Assert.True(expiringSoon.IsExpiredOrExpiringSoon);
    }
}
