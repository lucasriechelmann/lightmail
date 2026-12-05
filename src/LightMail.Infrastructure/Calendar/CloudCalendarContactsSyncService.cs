using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using LightMail.Core.Calendar;
using LightMail.Core.Contracts;
using LightMail.Core.Models;
using DomainMailStore = LightMail.Core.Contracts.IMailStore;

namespace LightMail.Infrastructure.Calendar;

public sealed class CloudCalendarContactsSyncService : ICloudCalendarContactsSyncService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    private readonly DomainMailStore _mailStore;
    private readonly ISecretProtector _secretProtector;
    private readonly IOAuthService _oauthService;

    public CloudCalendarContactsSyncService(
        DomainMailStore mailStore,
        ISecretProtector secretProtector,
        IOAuthService oauthService)
    {
        _mailStore = mailStore;
        _secretProtector = secretProtector;
        _oauthService = oauthService;
    }

    public async Task<CloudSyncResult> SyncAllOAuthAccountsAsync(CancellationToken ct = default)
    {
        var accounts = await _mailStore.GetAccountsAsync(ct);
        var oauthAccounts = accounts
            .Where(a => a.IsEnabled && a.Provider is MailProviderType.GmailOAuth2 or MailProviderType.Microsoft365OAuth2)
            .ToList();

        if (oauthAccounts.Count == 0)
        {
            return new CloudSyncResult(false, 0, 0, "No OAuth2 (Google or Microsoft 365) accounts connected yet. Add one in Accounts & Sync or use CalDAV/CardDAV.");
        }

        var totalEvents = 0;
        var totalContacts = 0;
        var errors = new List<string>();

        foreach (var account in oauthAccounts)
        {
            try
            {
                var token = await GetValidAccessTokenAsync(account, ct);
                if (account.Provider == MailProviderType.GmailOAuth2)
                {
                    totalEvents += await SyncGoogleCalendarAsync(token, account.AccentHex, ct);
                    totalContacts += await SyncGoogleContactsAsync(token, account.AccentHex, ct);
                }
                else
                {
                    totalEvents += await SyncMicrosoftGraphCalendarAsync(token, account.AccentHex, ct);
                    totalContacts += await SyncMicrosoftGraphContactsAsync(token, account.AccentHex, ct);
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{account.EmailAddress}: {ex.Message}");
            }
        }

        var summary = errors.Count == 0
            ? $"Synced {totalEvents} calendar event(s) and {totalContacts} contact(s) from {oauthAccounts.Count} cloud account(s)."
            : $"Synced {totalEvents} event(s), {totalContacts} contact(s) with warnings: {string.Join(" | ", errors)}";

        return new CloudSyncResult(errors.Count == 0, totalEvents, totalContacts, summary);
    }

    public async Task<CloudSyncResult> SyncCalDavAsync(string calDavUrl, string username, string password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(calDavUrl))
        {
            return new CloudSyncResult(false, 0, 0, "Please enter a CalDAV calendar URL.");
        }

        try
        {
            const string reportXml = """
                <?xml version="1.0" encoding="utf-8" ?>
                <c:calendar-query xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">
                  <d:prop>
                    <d:getetag />
                    <c:calendar-data />
                  </d:prop>
                  <c:filter>
                    <c:comp-filter name="VCALENDAR">
                      <c:comp-filter name="VEVENT" />
                    </c:comp-filter>
                  </c:filter>
                </c:calendar-query>
                """;

            using var req = new HttpRequestMessage(new HttpMethod("REPORT"), calDavUrl.Trim());
            req.Headers.Add("Depth", "1");
            ApplyBasicAuth(req, username, password);
            req.Content = new StringContent(reportXml, Encoding.UTF8, "application/xml");

            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new CloudSyncResult(false, 0, 0, $"CalDAV server returned HTTP {(int)resp.StatusCode}.");
            }

            var events = ExtractCalDavEventsFromXml(body);
            foreach (var ev in events)
            {
                await _mailStore.UpsertCalendarEventAsync(ev, ct);
            }

            return new CloudSyncResult(true, events.Count, 0, $"CalDAV sync imported {events.Count} event(s).");
        }
        catch (Exception ex)
        {
            return new CloudSyncResult(false, 0, 0, $"CalDAV sync failed: {ex.Message}");
        }
    }

    public async Task<CloudSyncResult> SyncCardDavAsync(string cardDavUrl, string username, string password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cardDavUrl))
        {
            return new CloudSyncResult(false, 0, 0, "Please enter a CardDAV addressbook URL.");
        }

        try
        {
            const string reportXml = """
                <?xml version="1.0" encoding="utf-8" ?>
                <card:addressbook-query xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav">
                  <d:prop>
                    <d:getetag />
                    <card:address-data />
                  </d:prop>
                </card:addressbook-query>
                """;

            using var req = new HttpRequestMessage(new HttpMethod("REPORT"), cardDavUrl.Trim());
            req.Headers.Add("Depth", "1");
            ApplyBasicAuth(req, username, password);
            req.Content = new StringContent(reportXml, Encoding.UTF8, "application/xml");

            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new CloudSyncResult(false, 0, 0, $"CardDAV server returned HTTP {(int)resp.StatusCode}.");
            }

            var contacts = ExtractCardDavContactsFromXml(body);
            foreach (var contact in contacts)
            {
                await _mailStore.UpsertContactAsync(contact, ct);
            }

            return new CloudSyncResult(true, 0, contacts.Count, $"CardDAV sync imported {contacts.Count} contact(s).");
        }
        catch (Exception ex)
        {
            return new CloudSyncResult(false, 0, 0, $"CardDAV sync failed: {ex.Message}");
        }
    }

    public static IReadOnlyList<CalendarEventEntity> ExtractCalDavEventsFromXml(string xmlResponse)
    {
        var doc = XDocument.Parse(xmlResponse);
        var results = new List<CalendarEventEntity>();
        foreach (var node in doc.Descendants().Where(e => e.Name.LocalName.Equals("calendar-data", StringComparison.OrdinalIgnoreCase)))
        {
            results.AddRange(IcsCalendarParser.Parse(node.Value));
        }

        return results;
    }

    public static IReadOnlyList<ContactEntity> ExtractCardDavContactsFromXml(string xmlResponse)
    {
        var doc = XDocument.Parse(xmlResponse);
        var results = new List<ContactEntity>();
        foreach (var node in doc.Descendants().Where(e => e.Name.LocalName.Equals("address-data", StringComparison.OrdinalIgnoreCase)))
        {
            results.AddRange(VCardParser.Parse(node.Value));
        }

        return results;
    }

    private async Task<int> SyncGoogleCalendarAsync(string accessToken, string accentHex, CancellationToken ct)
    {
        var timeMin = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddMonths(-1).ToString("O"));
        var url = $"https://www.googleapis.com/calendar/v3/calendars/primary/events?singleEvents=true&maxResults=100&timeMin={timeMin}";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var resp = await Http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (!doc.RootElement.TryGetProperty("items", out var items))
        {
            return 0;
        }

        var count = 0;
        foreach (var item in items.EnumerateArray())
        {
            var id = item.TryGetProperty("id", out var idEl) ? $"gcal-{idEl.GetString()}" : $"evt-{Guid.NewGuid():N}"[..12];
            var summary = item.TryGetProperty("summary", out var sEl) ? sEl.GetString() ?? "(Untitled)" : "(Untitled)";
            var location = item.TryGetProperty("location", out var lEl) ? lEl.GetString() ?? string.Empty : string.Empty;
            var description = item.TryGetProperty("description", out var dEl) ? dEl.GetString() ?? string.Empty : string.Empty;

            var (start, isAllDay) = ParseGoogleTime(item.GetProperty("start"));
            var (end, _) = ParseGoogleTime(item.GetProperty("end"));

            await _mailStore.UpsertCalendarEventAsync(new CalendarEventEntity
            {
                Id = id,
                ExternalUid = id,
                Title = summary,
                StartTime = start,
                EndTime = end,
                IsAllDay = isAllDay,
                Location = location,
                Description = description,
                AccentHex = accentHex
            }, ct);
            count++;
        }

        return count;
    }

    private async Task<int> SyncGoogleContactsAsync(string accessToken, string accentHex, CancellationToken ct)
    {
        const string url = "https://people.googleapis.com/v1/people/me/connections?personFields=names,emailAddresses,phoneNumbers,organizations&pageSize=200";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var resp = await Http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (!doc.RootElement.TryGetProperty("connections", out var list))
        {
            return 0;
        }

        var count = 0;
        foreach (var person in list.EnumerateArray())
        {
            var email = person.TryGetProperty("emailAddresses", out var emails) && emails.GetArrayLength() > 0
                ? emails[0].GetProperty("value").GetString()
                : null;
            if (string.IsNullOrWhiteSpace(email)) continue;

            var name = person.TryGetProperty("names", out var names) && names.GetArrayLength() > 0
                ? names[0].GetProperty("displayName").GetString() ?? email
                : email;
            var phone = person.TryGetProperty("phoneNumbers", out var phones) && phones.GetArrayLength() > 0
                ? phones[0].GetProperty("value").GetString() ?? string.Empty
                : string.Empty;
            var company = person.TryGetProperty("organizations", out var orgs) && orgs.GetArrayLength() > 0 && orgs[0].TryGetProperty("name", out var orgName)
                ? orgName.GetString() ?? string.Empty
                : string.Empty;

            await _mailStore.UpsertContactAsync(new ContactEntity
            {
                DisplayName = name,
                EmailAddress = email,
                PhoneNumber = phone,
                Company = company,
                AvatarAccentHex = accentHex
            }, ct);
            count++;
        }

        return count;
    }

    private async Task<int> SyncMicrosoftGraphCalendarAsync(string accessToken, string accentHex, CancellationToken ct)
    {
        const string url = "https://graph.microsoft.com/v1.0/me/events?$top=100&$select=id,subject,start,end,isAllDay,location,bodyPreview";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var resp = await Http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (!doc.RootElement.TryGetProperty("value", out var items))
        {
            return 0;
        }

        var count = 0;
        foreach (var item in items.EnumerateArray())
        {
            var id = item.TryGetProperty("id", out var idEl) ? $"mscal-{idEl.GetString()?[..Math.Min(16, idEl.GetString()!.Length)]}" : $"evt-{Guid.NewGuid():N}"[..12];
            var subject = item.TryGetProperty("subject", out var sEl) ? sEl.GetString() ?? "(Untitled)" : "(Untitled)";
            var isAllDay = item.TryGetProperty("isAllDay", out var allDayEl) && allDayEl.GetBoolean();
            var location = item.TryGetProperty("location", out var lEl) && lEl.TryGetProperty("displayName", out var ld)
                ? ld.GetString() ?? string.Empty
                : string.Empty;
            var body = item.TryGetProperty("bodyPreview", out var bEl) ? bEl.GetString() ?? string.Empty : string.Empty;

            var start = DateTimeOffset.TryParse(item.GetProperty("start").GetProperty("dateTime").GetString(), out var st) ? st : DateTimeOffset.Now;
            var end = DateTimeOffset.TryParse(item.GetProperty("end").GetProperty("dateTime").GetString(), out var en) ? en : start.AddHours(1);

            await _mailStore.UpsertCalendarEventAsync(new CalendarEventEntity
            {
                Id = id,
                ExternalUid = id,
                Title = subject,
                StartTime = start,
                EndTime = end,
                IsAllDay = isAllDay,
                Location = location,
                Description = body,
                AccentHex = accentHex
            }, ct);
            count++;
        }

        return count;
    }

    private async Task<int> SyncMicrosoftGraphContactsAsync(string accessToken, string accentHex, CancellationToken ct)
    {
        const string url = "https://graph.microsoft.com/v1.0/me/contacts?$top=200&$select=displayName,emailAddresses,mobilePhone,companyName,jobTitle";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var resp = await Http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (!doc.RootElement.TryGetProperty("value", out var list))
        {
            return 0;
        }

        var count = 0;
        foreach (var item in list.EnumerateArray())
        {
            var email = item.TryGetProperty("emailAddresses", out var emails) && emails.GetArrayLength() > 0 && emails[0].TryGetProperty("address", out var addr)
                ? addr.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(email)) continue;

            var name = item.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? email : email;
            var phone = item.TryGetProperty("mobilePhone", out var ph) ? ph.GetString() ?? string.Empty : string.Empty;
            var company = item.TryGetProperty("companyName", out var co) ? co.GetString() ?? string.Empty : string.Empty;
            var title = item.TryGetProperty("jobTitle", out var jt) ? jt.GetString() ?? string.Empty : string.Empty;

            await _mailStore.UpsertContactAsync(new ContactEntity
            {
                DisplayName = name,
                EmailAddress = email,
                PhoneNumber = phone,
                Company = company,
                JobTitle = title,
                AvatarAccentHex = accentHex
            }, ct);
            count++;
        }

        return count;
    }

    private async Task<string> GetValidAccessTokenAsync(AccountEntity account, CancellationToken ct)
    {
        var decrypted = _secretProtector.Unprotect(account.EncryptedSecret);
        var bundle = JsonSerializer.Deserialize<OAuthTokenBundle>(decrypted)
            ?? throw new InvalidOperationException("Invalid stored OAuth2 token.");

        if (bundle.IsExpiredOrExpiringSoon)
        {
            bundle = await _oauthService.RefreshTokenAsync(bundle, ct);
            account.EncryptedSecret = _secretProtector.Protect(JsonSerializer.Serialize(bundle));
            await _mailStore.UpsertAccountAsync(account, ct);
        }

        return bundle.AccessToken;
    }

    private static (DateTimeOffset Time, bool IsAllDay) ParseGoogleTime(JsonElement el)
    {
        if (el.TryGetProperty("dateTime", out var dt) && DateTimeOffset.TryParse(dt.GetString(), out var parsed))
        {
            return (parsed, false);
        }

        if (el.TryGetProperty("date", out var d) && DateTime.TryParse(d.GetString(), out var dateOnly))
        {
            return (new DateTimeOffset(dateOnly), true);
        }

        return (DateTimeOffset.Now, false);
    }

    private static void ApplyBasicAuth(HttpRequestMessage req, string username, string password)
    {
        if (!string.IsNullOrWhiteSpace(username))
        {
            var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", encoded);
        }
    }
}
