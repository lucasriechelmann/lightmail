using System.Globalization;
using System.Text;
using LightMail.Core.Models;

namespace LightMail.Core.Calendar;

public static class IcsCalendarParser
{
    public static IReadOnlyList<CalendarEventEntity> Parse(string icsContent)
    {
        if (string.IsNullOrWhiteSpace(icsContent))
        {
            return [];
        }

        // RFC 5545 line unfolding: CRLF/LF followed by single space or tab
        var unfolded = icsContent
            .Replace("\r\n ", string.Empty)
            .Replace("\r\n\t", string.Empty)
            .Replace("\n ", string.Empty)
            .Replace("\n\t", string.Empty);

        var lines = unfolded.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
        var events = new List<CalendarEventEntity>();

        CalendarEventEntity? current = null;
        var attendees = new List<string>();

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                current = new CalendarEventEntity { RsvpStatus = CalendarRsvpStatus.None };
                attendees.Clear();
                continue;
            }

            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase) && current is not null)
            {
                if (attendees.Count > 0)
                {
                    current.AttendeesCsv = string.Join(", ", attendees);
                }

                if (current.EndTime <= current.StartTime)
                {
                    current.EndTime = current.IsAllDay
                        ? current.StartTime.AddDays(1)
                        : current.StartTime.AddHours(1);
                }

                if (string.IsNullOrWhiteSpace(current.Title))
                {
                    current.Title = "(Untitled Event)";
                }

                events.Add(current);
                current = null;
                continue;
            }

            if (current is null)
            {
                continue;
            }

            var colonIndex = line.IndexOf(':');
            if (colonIndex <= 0)
            {
                continue;
            }

            var left = line[..colonIndex];
            var value = line[(colonIndex + 1)..];
            var propParts = left.Split(';');
            var propName = propParts[0].ToUpperInvariant();
            var isDateOnly = propParts.Any(p => p.Equals("VALUE=DATE", StringComparison.OrdinalIgnoreCase));

            switch (propName)
            {
                case "UID":
                    current.ExternalUid = value.Trim();
                    break;
                case "SUMMARY":
                    current.Title = UnescapeIcsText(value);
                    break;
                case "LOCATION":
                    current.Location = UnescapeIcsText(value);
                    break;
                case "DESCRIPTION":
                    current.Description = UnescapeIcsText(value);
                    break;
                case "ORGANIZER":
                    current.OrganizerEmail = StripMailto(value);
                    break;
                case "ATTENDEE":
                    var email = StripMailto(value);
                    if (!string.IsNullOrWhiteSpace(email))
                    {
                        attendees.Add(email);
                    }
                    break;
                case "DTSTART":
                    if (TryParseIcsDateTime(value, isDateOnly, out var start, out var allDayStart))
                    {
                        current.StartTime = start;
                        if (allDayStart)
                        {
                            current.IsAllDay = true;
                        }
                    }
                    break;
                case "DTEND":
                    if (TryParseIcsDateTime(value, isDateOnly, out var end, out _))
                    {
                        current.EndTime = end;
                    }
                    break;
            }
        }

        return events;
    }

    public static string ExportToIcs(CalendarEventEntity ev)
    {
        var uid = string.IsNullOrWhiteSpace(ev.ExternalUid)
            ? $"{ev.Id}@lightmail.local"
            : ev.ExternalUid;

        var sb = new StringBuilder();
        sb.AppendLine("BEGIN:VCALENDAR");
        sb.AppendLine("VERSION:2.0");
        sb.AppendLine("PRODID:-//LightMail//Windows 11 Client//EN");
        sb.AppendLine("BEGIN:VEVENT");
        sb.AppendLine($"UID:{uid}");
        sb.AppendLine($"DTSTAMP:{DateTimeOffset.UtcNow:yyyyMMdd'T'HHmmss'Z'}");

        if (ev.IsAllDay)
        {
            sb.AppendLine($"DTSTART;VALUE=DATE:{ev.StartTime.ToLocalTime():yyyyMMdd}");
            var endDate = ev.EndTime.Date <= ev.StartTime.Date ? ev.StartTime.AddDays(1) : ev.EndTime;
            sb.AppendLine($"DTEND;VALUE=DATE:{endDate.ToLocalTime():yyyyMMdd}");
        }
        else
        {
            sb.AppendLine($"DTSTART:{ev.StartTime.ToUniversalTime():yyyyMMdd'T'HHmmss'Z'}");
            sb.AppendLine($"DTEND:{ev.EndTime.ToUniversalTime():yyyyMMdd'T'HHmmss'Z'}");
        }

        sb.AppendLine($"SUMMARY:{EscapeIcsText(ev.Title)}");
        if (!string.IsNullOrWhiteSpace(ev.Location))
        {
            sb.AppendLine($"LOCATION:{EscapeIcsText(ev.Location)}");
        }

        if (!string.IsNullOrWhiteSpace(ev.Description))
        {
            sb.AppendLine($"DESCRIPTION:{EscapeIcsText(ev.Description)}");
        }

        if (!string.IsNullOrWhiteSpace(ev.OrganizerEmail))
        {
            sb.AppendLine($"ORGANIZER:mailto:{ev.OrganizerEmail.Trim()}");
        }

        foreach (var attendee in ev.AttendeesCsv.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            sb.AppendLine($"ATTENDEE:mailto:{attendee}");
        }

        sb.AppendLine("END:VEVENT");
        sb.AppendLine("END:VCALENDAR");
        return sb.ToString();
    }

    private static bool TryParseIcsDateTime(string raw, bool isDateOnlyParam, out DateTimeOffset result, out bool isAllDay)
    {
        var s = raw.Trim();
        isAllDay = isDateOnlyParam || s.Length == 8;

        if (isAllDay && DateTime.TryParseExact(s[..Math.Min(8, s.Length)], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dateOnly))
        {
            result = new DateTimeOffset(dateOnly);
            return true;
        }

        if (s.EndsWith('Z') && DateTime.TryParseExact(s, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utcDt))
        {
            result = new DateTimeOffset(utcDt, TimeSpan.Zero).ToLocalTime();
            return true;
        }

        if (DateTime.TryParseExact(s, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var localDt))
        {
            result = new DateTimeOffset(localDt);
            return true;
        }

        result = DateTimeOffset.Now;
        return false;
    }

    private static string StripMailto(string value)
    {
        var trimmed = value.Trim();
        return trimmed.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
            ? trimmed[7..].Trim()
            : trimmed;
    }

    private static string UnescapeIcsText(string value) =>
        value.Replace(@"\n", "\n")
             .Replace(@"\N", "\n")
             .Replace(@"\,", ",")
             .Replace(@"\;", ";")
             .Replace(@"\\", @"\");

    private static string EscapeIcsText(string? value) =>
        (value ?? string.Empty)
            .Replace(@"\", @"\\")
            .Replace(";", @"\;")
            .Replace(",", @"\,")
            .Replace("\r\n", @"\n")
            .Replace("\n", @"\n");
}
