using LightMail.Core.Calendar;
using LightMail.Core.Models;
using LightMail.Infrastructure.Storage;
using Xunit;

namespace LightMail.Core.Tests;

public sealed class Phase5Tests
{
    [Fact]
    public void IcsCalendarParser_ParsesFoldedLinesEscapesAndAllDayEvents()
    {
        const string ics =
            "BEGIN:VCALENDAR\r\n" +
            "VERSION:2.0\r\n" +
            "BEGIN:VEVENT\r\n" +
            "UID:sync-42@contoso.dev\r\n" +
            "DTSTART:20261210T150000Z\r\n" +
            "DTEND:20261210T160000Z\r\n" +
            "SUMMARY:LightMail Weekly Sync\\, Team\r\n" +
            " A\r\n" +
            "LOCATION:Room 4B\\; Floor 2\r\n" +
            "DESCRIPTION:Line 1\\nLine 2\r\n" +
            "ORGANIZER:mailto:elena@contoso.dev\r\n" +
            "ATTENDEE:mailto:lucas@contoso.dev\r\n" +
            "END:VEVENT\r\n" +
            "BEGIN:VEVENT\r\n" +
            "UID:holiday-1@contoso.dev\r\n" +
            "DTSTART;VALUE=DATE:20261225\r\n" +
            "DTEND;VALUE=DATE:20261226\r\n" +
            "SUMMARY:Company Holiday\r\n" +
            "END:VEVENT\r\n" +
            "END:VCALENDAR\r\n";

        var events = IcsCalendarParser.Parse(ics);
        Assert.Equal(2, events.Count);

        var meeting = events[0];
        Assert.Equal("sync-42@contoso.dev", meeting.ExternalUid);
        Assert.Equal("LightMail Weekly Sync, TeamA", meeting.Title);
        Assert.Equal("Room 4B; Floor 2", meeting.Location);
        Assert.Equal("Line 1\nLine 2", meeting.Description);
        Assert.Equal("elena@contoso.dev", meeting.OrganizerEmail);
        Assert.Contains("lucas@contoso.dev", meeting.AttendeesCsv);
        Assert.False(meeting.IsAllDay);

        var holiday = events[1];
        Assert.True(holiday.IsAllDay);
        Assert.Equal("Company Holiday", holiday.Title);
    }

    [Fact]
    public void IcsCalendarParser_ExportAndReimportRoundTrip_PreservesFields()
    {
        var original = new CalendarEventEntity
        {
            ExternalUid = "roundtrip-1@lightmail.local",
            Title = "Architecture Review, Q1",
            StartTime = new DateTimeOffset(2026, 12, 15, 14, 0, 0, TimeSpan.Zero),
            EndTime = new DateTimeOffset(2026, 12, 15, 15, 30, 0, TimeSpan.Zero),
            Location = "Building 3; Conf B",
            Description = "Agenda:\n1. Benchmarks\n2. Release",
            OrganizerEmail = "lucas@contoso.dev",
            AttendeesCsv = "elena@contoso.dev, marcus@contoso.dev"
        };

        var exported = IcsCalendarParser.ExportToIcs(original);
        var reimported = IcsCalendarParser.Parse(exported);

        Assert.Single(reimported);
        var ev = reimported[0];
        Assert.Equal(original.ExternalUid, ev.ExternalUid);
        Assert.Equal(original.Title, ev.Title);
        Assert.Equal(original.Location, ev.Location);
        Assert.Equal(original.Description, ev.Description);
        Assert.Equal(original.OrganizerEmail, ev.OrganizerEmail);
        Assert.Equal(original.StartTime.ToUniversalTime(), ev.StartTime.ToUniversalTime());
        Assert.Equal(original.EndTime.ToUniversalTime(), ev.EndTime.ToUniversalTime());
    }

    [Fact]
    public async Task SqliteMailStore_ContactsAndCalendarEventsCrudAndRangeQueries_Work()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"lightmail_p5_{Guid.NewGuid():N}.db");
        try
        {
            var store = new SqliteMailStore(dbPath);
            await store.InitializeAsync();

            // Contacts CRUD + Search + Auto-collect
            var contact = new ContactEntity
            {
                DisplayName = "Elena Vance",
                EmailAddress = "elena@contoso.dev",
                Company = "Contoso",
                IsFavorite = true
            };
            await store.UpsertContactAsync(contact);
            await store.UpsertAutoContactAsync("Auto User", "auto@example.org");

            var allContacts = await store.GetContactsAsync();
            Assert.Equal(2, allContacts.Count);
            Assert.Equal("Elena Vance", allContacts[0].DisplayName); // Favorite sorted first

            var searchHits = await store.GetContactsAsync("Contoso");
            Assert.Single(searchHits);
            Assert.Equal("elena@contoso.dev", searchHits[0].EmailAddress);

            // Calendar CRUD + Date Range Query
            var dec10 = new CalendarEventEntity
            {
                Title = "December Demo",
                StartTime = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero),
                EndTime = new DateTimeOffset(2026, 12, 10, 11, 0, 0, TimeSpan.Zero),
                RsvpStatus = CalendarRsvpStatus.Accepted
            };
            var jan05 = new CalendarEventEntity
            {
                Title = "January Kickoff",
                StartTime = new DateTimeOffset(2027, 1, 5, 10, 0, 0, TimeSpan.Zero),
                EndTime = new DateTimeOffset(2027, 1, 5, 11, 0, 0, TimeSpan.Zero)
            };

            await store.UpsertCalendarEventAsync(dec10);
            await store.UpsertCalendarEventAsync(jan05);

            var decEvents = await store.GetCalendarEventsAsync(
                new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero));
            Assert.Single(decEvents);
            Assert.Equal("December Demo", decEvents[0].Title);

            await store.DeleteCalendarEventAsync(dec10.Id);
            await store.DeleteContactAsync(contact.Id);

            Assert.Empty(await store.GetCalendarEventsAsync(
                new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero)));
            Assert.Single(await store.GetContactsAsync());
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
}
