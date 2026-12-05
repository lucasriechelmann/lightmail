using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightMail.Core.Contracts;
using LightMail.Core.Models;

namespace LightMail.Infrastructure.Auth;

public sealed class OAuthPkceService : IOAuthService
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(25) };

    public static (string CodeVerifier, string CodeChallenge) GeneratePkcePair()
    {
        var verifierBytes = RandomNumberGenerator.GetBytes(32);
        var verifier = Base64UrlEncode(verifierBytes);
        var challengeBytes = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        var challenge = Base64UrlEncode(challengeBytes);
        return (verifier, challenge);
    }

    public static string BuildAuthorizationUrl(
        OAuthSignInRequest request,
        string redirectUri,
        string codeChallenge,
        string state)
    {
        var (authEndpoint, scopes, extraParams) = GetProviderEndpoints(request.Provider, request.TenantId);
        var query = new Dictionary<string, string?>
        {
            ["client_id"] = request.ClientId.Trim(),
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = scopes,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
            ["state"] = state
        };

        if (!string.IsNullOrWhiteSpace(request.LoginHintEmail))
        {
            query["login_hint"] = request.LoginHintEmail.Trim();
        }

        foreach (var kv in extraParams)
        {
            query[kv.Key] = kv.Value;
        }

        var qs = string.Join("&", query
            .Where(kv => !string.IsNullOrEmpty(kv.Value))
            .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}"));

        return $"{authEndpoint}?{qs}";
    }

    public async Task<OAuthSignInResult> SignInInteractiveAsync(OAuthSignInRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.ClientId))
        {
            return new OAuthSignInResult(false, null, "Please enter your OAuth2 Desktop Client ID first.");
        }

        var port = GetAvailableLoopbackPort();
        var redirectUri = $"http://127.0.0.1:{port}/callback/";
        var (verifier, challenge) = GeneratePkcePair();
        var expectedState = Base64UrlEncode(RandomNumberGenerator.GetBytes(20));

        using var listener = new HttpListener();
        listener.Prefixes.Add(redirectUri);
        listener.Start();

        try
        {
            var authUrl = BuildAuthorizationUrl(request, redirectUri, challenge, expectedState);
            Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMinutes(3));

            var context = await listener.GetContextAsync().WaitAsync(timeoutCts.Token);
            var qs = context.Request.QueryString;
            var error = qs["error"];
            var state = qs["state"];
            var code = qs["code"];

            if (!string.IsNullOrWhiteSpace(error))
            {
                await WriteBrowserResultAsync(context.Response, false, $"Sign-in cancelled or denied: {error}");
                return new OAuthSignInResult(false, null, $"Provider returned error: {error}");
            }

            if (!string.Equals(state, expectedState, StringComparison.Ordinal))
            {
                await WriteBrowserResultAsync(context.Response, false, "Security state mismatch. Please retry from LightMail.");
                return new OAuthSignInResult(false, null, "OAuth2 state mismatch — aborted for security.");
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                await WriteBrowserResultAsync(context.Response, false, "Missing authorization code.");
                return new OAuthSignInResult(false, null, "Provider did not return an authorization code.");
            }

            var tokenBundle = await ExchangeCodeForTokenAsync(request, redirectUri, code, verifier, ct);
            await WriteBrowserResultAsync(context.Response, true, "Signed in to LightMail! You can close this browser tab.");
            return new OAuthSignInResult(true, tokenBundle, "OAuth2 sign-in succeeded!");
        }
        catch (OperationCanceledException)
        {
            return new OAuthSignInResult(false, null, "OAuth2 sign-in timed out or was cancelled.");
        }
        catch (Exception ex)
        {
            return new OAuthSignInResult(false, null, $"OAuth2 sign-in failed: {ex.Message}");
        }
        finally
        {
            if (listener.IsListening)
            {
                listener.Stop();
            }
        }
    }

    public async Task<OAuthTokenBundle> RefreshTokenAsync(OAuthTokenBundle current, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(current.RefreshToken))
        {
            throw new InvalidOperationException("No OAuth2 refresh token available. Please sign in again.");
        }

        var tokenEndpoint = GetTokenEndpoint(current.Provider, current.TenantId);
        var form = new Dictionary<string, string>
        {
            ["client_id"] = current.ClientId,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = current.RefreshToken
        };

        if (!string.IsNullOrWhiteSpace(current.ClientSecret))
        {
            form["client_secret"] = current.ClientSecret;
        }

        using var response = await SharedHttp.PostAsync(tokenEndpoint, new FormUrlEncodedContent(form), ct);
        var payload = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Token refresh failed ({(int)response.StatusCode}): {payload}");
        }

        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        var accessToken = root.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("Missing access_token in refresh response.");
        var expiresIn = root.TryGetProperty("expires_in", out var expProp) ? expProp.GetInt32() : 3600;
        var newRefresh = root.TryGetProperty("refresh_token", out var refProp) && !string.IsNullOrWhiteSpace(refProp.GetString())
            ? refProp.GetString()!
            : current.RefreshToken;

        return new OAuthTokenBundle
        {
            Provider = current.Provider,
            ClientId = current.ClientId,
            ClientSecret = current.ClientSecret,
            TenantId = current.TenantId,
            AccessToken = accessToken,
            RefreshToken = newRefresh,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(expiresIn)
        };
    }

    private static async Task<OAuthTokenBundle> ExchangeCodeForTokenAsync(
        OAuthSignInRequest request,
        string redirectUri,
        string code,
        string codeVerifier,
        CancellationToken ct)
    {
        var tokenEndpoint = GetTokenEndpoint(request.Provider, request.TenantId);
        var form = new Dictionary<string, string>
        {
            ["client_id"] = request.ClientId.Trim(),
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = codeVerifier
        };

        if (!string.IsNullOrWhiteSpace(request.ClientSecret))
        {
            form["client_secret"] = request.ClientSecret.Trim();
        }

        using var response = await SharedHttp.PostAsync(tokenEndpoint, new FormUrlEncodedContent(form), ct);
        var payload = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Token exchange failed ({(int)response.StatusCode}): {payload}");
        }

        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        var accessToken = root.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("Missing access_token in OAuth2 response.");
        var refreshToken = root.TryGetProperty("refresh_token", out var refProp) ? refProp.GetString() ?? string.Empty : string.Empty;
        var expiresIn = root.TryGetProperty("expires_in", out var expProp) ? expProp.GetInt32() : 3600;

        return new OAuthTokenBundle
        {
            Provider = request.Provider,
            ClientId = request.ClientId.Trim(),
            ClientSecret = request.ClientSecret?.Trim(),
            TenantId = string.IsNullOrWhiteSpace(request.TenantId) ? "common" : request.TenantId.Trim(),
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(expiresIn)
        };
    }

    private static (string AuthEndpoint, string Scopes, Dictionary<string, string> ExtraParams) GetProviderEndpoints(
        MailProviderType provider,
        string tenantId)
    {
        var tenant = string.IsNullOrWhiteSpace(tenantId) ? "common" : tenantId.Trim();
        return provider switch
        {
            MailProviderType.GmailOAuth2 => (
                "https://accounts.google.com/o/oauth2/v2/auth",
                "https://mail.google.com/ https://www.googleapis.com/auth/calendar https://www.googleapis.com/auth/contacts.readonly email profile",
                new Dictionary<string, string>
                {
                    ["access_type"] = "offline",
                    ["prompt"] = "consent"
                }),
            MailProviderType.Microsoft365OAuth2 => (
                $"https://login.microsoftonline.com/{tenant}/oauth2/v2.0/authorize",
                "offline_access https://outlook.office.com/IMAP.AccessAsUser.All https://outlook.office.com/SMTP.Send https://graph.microsoft.com/Calendars.ReadWrite https://graph.microsoft.com/Contacts.ReadWrite",
                new Dictionary<string, string>
                {
                    ["prompt"] = "select_account"
                }),
            _ => throw new NotSupportedException($"OAuth2 is not supported for provider '{provider}'.")
        };
    }

    private static string GetTokenEndpoint(MailProviderType provider, string tenantId)
    {
        var tenant = string.IsNullOrWhiteSpace(tenantId) ? "common" : tenantId.Trim();
        return provider switch
        {
            MailProviderType.GmailOAuth2 => "https://oauth2.googleapis.com/token",
            MailProviderType.Microsoft365OAuth2 => $"https://login.microsoftonline.com/{tenant}/oauth2/v2.0/token",
            _ => throw new NotSupportedException($"OAuth2 is not supported for provider '{provider}'.")
        };
    }

    private static int GetAvailableLoopbackPort()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        return ((IPEndPoint)tcp.LocalEndpoint).Port;
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task WriteBrowserResultAsync(HttpListenerResponse response, bool success, string message)
    {
        var color = success ? "#4CC2FF" : "#F87171";
        var html = $$"""
            <!DOCTYPE html>
            <html>
            <head><meta charset="utf-8" /><title>LightMail Sign-In</title></head>
            <body style="background:#181A1F;color:#F3F4F6;font-family:'Segoe UI',sans-serif;display:flex;align-items:center;justify-content:center;height:100vh;margin:0;">
              <div style="background:#23262C;border:1px solid #333842;border-radius:12px;padding:28px 36px;max-width:440px;text-align:center;">
                <h2 style="color:{{color}};margin-top:0;">LightMail</h2>
                <p style="line-height:1.5;">{{WebUtility.HtmlEncode(message)}}</p>
              </div>
            </body>
            </html>
            """;

        var buffer = Encoding.UTF8.GetBytes(html);
        response.ContentType = "text/html; charset=utf-8";
        response.ContentLength64 = buffer.Length;
        await response.OutputStream.WriteAsync(buffer);
        response.OutputStream.Close();
    }
}
