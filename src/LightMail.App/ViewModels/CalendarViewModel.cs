using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightMail.Core.Calendar;
using LightMail.Core.Contracts;
using LightMail.Core.Models;
using Microsoft.Win32;

namespace LightMail.App.ViewModels;

public sealed partial class CalendarDayCell : ObservableObject
{
    public DateTime Date { get; init; }
    public bool IsCurrentMonth { get; init; }
    public bool IsToday => Date.Date == DateTime.Today;
    public int DayNumber => Date.Day;

    [ObservableProperty] private bool _isSelected;
    public ObservableCollection<CalendarEventEntity> Events { get; } = [];
}

public sealed partial class CalendarViewModel : ObservableObject
{
    private readonly IMailStore _mailStore;
    private readonly ICloudCalendarContactsSyncService _cloudSync;
    private List<CalendarEventEntity> _monthEvents = [];

    public ObservableCollection<CalendarDayCell> MonthCells { get; } = [];
    public ObservableCollection<CalendarEventEntity> SelectedDayEvents { get; } = [];
    public IReadOnlyList<CalendarRsvpStatus> RsvpStatuses { get; } = Enum.GetValues<CalendarRsvpStatus>();

    [ObservableProperty] private DateTime _displayedMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    [ObservableProperty] private DateTime _selectedDate = DateTime.Today;
    [ObservableProperty] private CalendarEventEntity? _selectedEvent;

    public string MonthTitle => DisplayedMonth.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
    public string SelectedDateHeading => SelectedDate.ToString("dddd, MMMM d", CultureInfo.CurrentCulture);

    // Event editor fields
    [ObservableProperty] private string _editingId = string.Empty;
    [ObservableProperty] private string _eventTitle = string.Empty;
    [ObservableProperty] private string _startTimeText = "09:00";
    [ObservableProperty] private string _endTimeText = "10:00";
    [ObservableProperty] private bool _isAllDay;
    [ObservableProperty] private string _location = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _accentHex = "#4CC2FF";
    [ObservableProperty] private CalendarRsvpStatus _rsvpStatus = CalendarRsvpStatus.Accepted;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public CalendarViewModel(IMailStore mailStore, ICloudCalendarContactsSyncService cloudSync)
    {
        _mailStore = mailStore;
        _cloudSync = cloudSync;
    }

    [RelayCommand]
    private async Task SyncCloudCalendarAsync()
    {
        StatusMessage = "Syncing cloud calendars (Google / Microsoft Graph)...";
        var result = await _cloudSync.SyncAllOAuthAccountsAsync();
        await RefreshMonthAsync();
        StatusMessage = result.Message;
    }

    public async Task InitializeAsync()
    {
        await _mailStore.InitializeAsync();
        var existing = await _mailStore.GetCalendarEventsAsync(
            DateTimeOffset.Now.AddMonths(-6),
            DateTimeOffset.Now.AddMonths(6));

        if (existing.Count == 0)
        {
            await SeedStarterEventsAsync();
        }

        await RefreshMonthAsync();
    }

    private async Task SeedStarterEventsAsync()
    {
        var today = DateTime.Today;
        await _mailStore.UpsertCalendarEventAsync(new CalendarEventEntity
        {
            Title = "LightMail Design & Architecture Review",
            StartTime = new DateTimeOffset(today.AddHours(10)),
            EndTime = new DateTimeOffset(today.AddHours(11)),
            Location = "Microsoft Teams / Room 4B",
            Description = "Review native Windows 11 Mica themes, SQLite FTS5 benchmarks, and Phase 5 Calendar.",
            OrganizerEmail = "elena.vance@contoso.dev",
            AccentHex = "#4CC2FF",
            RsvpStatus = CalendarRsvpStatus.Accepted
        });

        await _mailStore.UpsertCalendarEventAsync(new CalendarEventEntity
        {
            Title = "Weekly Engineering Sync",
            StartTime = new DateTimeOffset(today.AddDays(1).AddHours(14)),
            EndTime = new DateTimeOffset(today.AddDays(1).AddHours(15)),
            Location = "Conference Room A",
            Description = "IMAP IDLE reconnection, OAuth2 PKCE token refresh, and memory footprint profiling.",
            OrganizerEmail = "m.chen@contoso.dev",
            AccentHex = "#34D399",
            RsvpStatus = CalendarRsvpStatus.Accepted
        });
    }

    partial void OnDisplayedMonthChanged(DateTime value)
    {
        OnPropertyChanged(nameof(MonthTitle));
        _ = RefreshMonthAsync();
    }

    partial void OnSelectedDateChanged(DateTime value)
    {
        OnPropertyChanged(nameof(SelectedDateHeading));
        foreach (var cell in MonthCells)
        {
            cell.IsSelected = cell.Date.Date == value.Date;
        }

        RefreshSelectedDayEvents();
    }

    partial void OnSelectedEventChanged(CalendarEventEntity? value)
    {
        if (value is null)
        {
            return;
        }

        EditingId = value.Id;
        EventTitle = value.Title;
        StartTimeText = value.StartTime.ToLocalTime().ToString("HH:mm");
        EndTimeText = value.EndTime.ToLocalTime().ToString("HH:mm");
        IsAllDay = value.IsAllDay;
        Location = value.Location;
        Description = value.Description;
        AccentHex = value.AccentHex;
        RsvpStatus = value.RsvpStatus;
    }

    public async Task RefreshMonthAsync()
    {
        var firstOfMonth = new DateTime(DisplayedMonth.Year, DisplayedMonth.Month, 1);
        var gridStart = firstOfMonth.AddDays(-(int)firstOfMonth.DayOfWeek);
        var gridEnd = gridStart.AddDays(42);

        _monthEvents = (await _mailStore.GetCalendarEventsAsync(
            new DateTimeOffset(gridStart.AddDays(-1)),
            new DateTimeOffset(gridEnd.AddDays(1)))).ToList();

        MonthCells.Clear();
        for (var i = 0; i < 42; i++)
        {
            var day = gridStart.AddDays(i);
            var cell = new CalendarDayCell
            {
                Date = day,
                IsCurrentMonth = day.Month == DisplayedMonth.Month,
                IsSelected = day.Date == SelectedDate.Date
            };

            foreach (var ev in _monthEvents.Where(e => OccursOnDate(e, day)).Take(3))
            {
                cell.Events.Add(ev);
            }

            MonthCells.Add(cell);
        }

        RefreshSelectedDayEvents();
    }

    private void RefreshSelectedDayEvents()
    {
        var prevId = SelectedEvent?.Id;
        SelectedDayEvents.Clear();
        foreach (var ev in _monthEvents.Where(e => OccursOnDate(e, SelectedDate)).OrderBy(e => e.StartTime))
        {
            SelectedDayEvents.Add(ev);
        }

        SelectedEvent = SelectedDayEvents.FirstOrDefault(e => e.Id == prevId) ?? SelectedDayEvents.FirstOrDefault();
    }

    private static bool OccursOnDate(CalendarEventEntity ev, DateTime date)
    {
        var startDate = ev.StartTime.ToLocalTime().Date;
        var endLocal = ev.EndTime.ToLocalTime();
        var endDate = ev.IsAllDay && endLocal.TimeOfDay == TimeSpan.Zero && endLocal.Date > startDate
            ? endLocal.Date.AddDays(-1)
            : endLocal.Date;

        return date.Date >= startDate && date.Date <= endDate;
    }

    [RelayCommand]
    private void PreviousMonth() => DisplayedMonth = DisplayedMonth.AddMonths(-1);

    [RelayCommand]
    private void NextMonth() => DisplayedMonth = DisplayedMonth.AddMonths(1);

    [RelayCommand]
    private void GoToToday()
    {
        DisplayedMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        SelectedDate = DateTime.Today;
    }

    [RelayCommand]
    private void SelectDay(CalendarDayCell? cell)
    {
        if (cell is null) return;
        SelectedDate = cell.Date;
    }

    [RelayCommand]
    private void NewEvent()
    {
        SelectedEvent = null;
        EditingId = $"evt-{Guid.NewGuid():N}"[..12];
        EventTitle = string.Empty;
        StartTimeText = "09:00";
        EndTimeText = "10:00";
        IsAllDay = false;
        Location = string.Empty;
        Description = string.Empty;
        AccentHex = "#4CC2FF";
        RsvpStatus = CalendarRsvpStatus.Accepted;
        StatusMessage = $"Creating new event on {SelectedDate:MMM d, yyyy}.";
    }

    [RelayCommand]
    private async Task SaveEventAsync()
    {
        if (string.IsNullOrWhiteSpace(EventTitle))
        {
            StatusMessage = "Please enter an event title.";
            return;
        }

        var startSpan = TimeSpan.TryParse(StartTimeText, out var st) ? st : TimeSpan.FromHours(9);
        var endSpan = TimeSpan.TryParse(EndTimeText, out var et) ? et : startSpan.Add(TimeSpan.FromHours(1));
        if (endSpan <= startSpan && !IsAllDay)
        {
            endSpan = startSpan.Add(TimeSpan.FromHours(1));
        }

        var startDto = IsAllDay
            ? new DateTimeOffset(SelectedDate.Date)
            : new DateTimeOffset(SelectedDate.Date.Add(startSpan));
        var endDto = IsAllDay
            ? new DateTimeOffset(SelectedDate.Date.AddDays(1))
            : new DateTimeOffset(SelectedDate.Date.Add(endSpan));

        var ev = new CalendarEventEntity
        {
            Id = string.IsNullOrWhiteSpace(EditingId) ? $"evt-{Guid.NewGuid():N}"[..12] : EditingId,
            Title = EventTitle.Trim(),
            StartTime = startDto,
            EndTime = endDto,
            IsAllDay = IsAllDay,
            Location = Location.Trim(),
            Description = Description.Trim(),
            AccentHex = string.IsNullOrWhiteSpace(AccentHex) ? "#4CC2FF" : AccentHex.Trim(),
            RsvpStatus = RsvpStatus
        };

        await _mailStore.UpsertCalendarEventAsync(ev);
        await RefreshMonthAsync();
        SelectedEvent = SelectedDayEvents.FirstOrDefault(e => e.Id == ev.Id);
        StatusMessage = $"Saved event \"{ev.Title}\".";
    }

    [RelayCommand]
    private async Task DeleteEventAsync(CalendarEventEntity? ev)
    {
        var target = ev ?? SelectedEvent;
        if (target is null) return;

        await _mailStore.DeleteCalendarEventAsync(target.Id);
        await RefreshMonthAsync();
        StatusMessage = $"Deleted event \"{target.Title}\".";
    }

    [RelayCommand]
    private async Task ImportIcsFileAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import iCalendar (.ics) File",
            Filter = "iCalendar Files (*.ics)|*.ics|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var content = await File.ReadAllTextAsync(dialog.FileName);
            var parsed = IcsCalendarParser.Parse(content);
            if (parsed.Count == 0)
            {
                StatusMessage = "No VEVENT entries found in that .ics file.";
                return;
            }

            foreach (var ev in parsed)
            {
                await _mailStore.UpsertCalendarEventAsync(ev);
            }

            var first = parsed[0];
            DisplayedMonth = new DateTime(first.StartTime.LocalDateTime.Year, first.StartTime.LocalDateTime.Month, 1);
            SelectedDate = first.StartTime.LocalDateTime.Date;
            await RefreshMonthAsync();
            StatusMessage = $"Imported {parsed.Count} event(s) from {Path.GetFileName(dialog.FileName)}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to import .ics: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportSelectedEventToIcsAsync()
    {
        if (SelectedEvent is null)
        {
            StatusMessage = "Select an event first to export as .ics.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export Calendar Event (.ics)",
            Filter = "iCalendar File (*.ics)|*.ics",
            FileName = $"{SelectedEvent.Id}.ics",
            DefaultExt = ".ics"
        };

        if (dialog.ShowDialog() == true)
        {
            var ics = IcsCalendarParser.ExportToIcs(SelectedEvent);
            await File.WriteAllTextAsync(dialog.FileName, ics);
            StatusMessage = $"Exported \"{SelectedEvent.Title}\" to {Path.GetFileName(dialog.FileName)}.";
        }
    }

    public async Task AddImportedEventAsync(CalendarEventEntity ev)
    {
        await _mailStore.UpsertCalendarEventAsync(ev);
        DisplayedMonth = new DateTime(ev.StartTime.LocalDateTime.Year, ev.StartTime.LocalDateTime.Month, 1);
        SelectedDate = ev.StartTime.LocalDateTime.Date;
        await RefreshMonthAsync();
        SelectedEvent = SelectedDayEvents.FirstOrDefault(e => e.Id == ev.Id);
        StatusMessage = $"Added \"{ev.Title}\" to your Calendar!";
    }
}
