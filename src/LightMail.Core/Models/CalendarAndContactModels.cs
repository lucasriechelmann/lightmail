namespace LightMail.Core.Models;

public enum CalendarRsvpStatus
{
    None,
    Accepted,
    Tentative,
    Declined
}

public sealed class ContactEntity
{
    public string Id { get; set; } = $"cnt-{Guid.NewGuid():N}"[..12];
    public string DisplayName { get; set; } = string.Empty;
    public string EmailAddress { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public string AvatarAccentHex { get; set; } = "#4CC2FF";
    public bool IsFavorite { get; set; }
    public DateTimeOffset? LastContactedUtc { get; set; }

    public string Initials
    {
        get
        {
            var source = string.IsNullOrWhiteSpace(DisplayName) ? EmailAddress : DisplayName;
            var parts = source.Split([' ', '.', '@'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            if (parts.Length == 1) return parts[0][0].ToString().ToUpperInvariant();
            return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}";
        }
    }
}

public sealed class CalendarEventEntity
{
    public string Id { get; set; } = $"evt-{Guid.NewGuid():N}"[..12];
    public string ExternalUid { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTimeOffset StartTime { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset EndTime { get; set; } = DateTimeOffset.Now.AddHours(1);
    public bool IsAllDay { get; set; }
    public string Location { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string OrganizerEmail { get; set; } = string.Empty;
    public string AttendeesCsv { get; set; } = string.Empty;
    public string AccentHex { get; set; } = "#4CC2FF";
    public CalendarRsvpStatus RsvpStatus { get; set; } = CalendarRsvpStatus.Accepted;

    public string TimeRangeDisplay => IsAllDay
        ? "All day"
        : $"{StartTime.ToLocalTime():HH:mm} – {EndTime.ToLocalTime():HH:mm}";
}
