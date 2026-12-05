using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using LightMail.App.Services;
using LightMail.Core.Calendar;
using LightMail.Core.Contracts;
using LightMail.Core.Models;
using LightMail.Core.Theming;
using LightMail.Core.Threading;
using Microsoft.Win32;

namespace LightMail.App.ViewModels;

public sealed class AddCalendarEventMessage(CalendarEventEntity calendarEvent)
    : ValueChangedMessage<CalendarEventEntity>(calendarEvent);

public sealed partial class MailWorkspaceViewModel :
    ObservableObject,
    IRecipient<ThemeAppliedMessage>,
    IRecipient<MailDataChangedMessage>
{
    private readonly IMailStore _mailStore;
    private readonly IMailSyncService _syncService;
    private readonly ISampleMailService _sampleMailService;
    private readonly IComposeWindowService _composeWindowService;
    private List<MailMessageItem> _sampleMessages;
    private Dictionary<string, ConversationThread> _threadLookup = [];
    private List<MailMessageItem> _bulkSelection = [];
    private bool _usingRealStore;

    public ObservableCollection<MailFolder> Folders { get; } = [];
    public ObservableCollection<MailMessageItem> FilteredMessages { get; } = [];
    public ObservableCollection<MailMessageItem> SelectedThreadMessages { get; } = [];

    [ObservableProperty] private MailFolder? _selectedFolder;
    [ObservableProperty] private MailMessageItem? _selectedMessage;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string _quickReplyText = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _remoteImagesAllowedForSelected;
    [ObservableProperty] private bool _preferPlainTextMode;
    [ObservableProperty] private bool _enableConversationThreading = true;
    [ObservableProperty] private int _bulkSelectionCount;
    [ObservableProperty] private bool _hasBulkSelection;
    [ObservableProperty] private bool _isSyncing;
    [ObservableProperty] private bool _isPreviewMode = true;

    public bool HasMultipleThreadMessages => SelectedThreadMessages.Count > 1;

    public bool SelectedMessageHasCalendarInvite =>
        SelectedMessage?.AttachmentNames.Any(n => n.EndsWith(".ics", StringComparison.OrdinalIgnoreCase)) == true;

    // Live layout tokens from ThemePackage
    [ObservableProperty] private ReadingPanePosition _readingPanePosition = ReadingPanePosition.Right;
    [ObservableProperty] private MessageRowStyle _messageRowStyle = MessageRowStyle.TwoLine;
    [ObservableProperty] private bool _showAvatars = true;
    [ObservableProperty] private bool _showHoverActions = true;

    public MailWorkspaceViewModel(
        IMailStore mailStore,
        IMailSyncService syncService,
        ISampleMailService sampleMailService,
        IComposeWindowService composeWindowService,
        ThemeRuntimeEngine themeEngine)
    {
        _mailStore = mailStore;
        _syncService = syncService;
        _sampleMailService = sampleMailService;
        _composeWindowService = composeWindowService;
        _sampleMessages = _sampleMailService.GetMessages().ToList();

        ApplyLayoutFromTheme(themeEngine.CurrentTheme);
        WeakReferenceMessenger.Default.Register<ThemeAppliedMessage>(this);
        WeakReferenceMessenger.Default.Register<MailDataChangedMessage>(this);

        LoadSampleFoldersAndMessages();
    }

    public async Task InitializeAsync()
    {
        await _mailStore.InitializeAsync();
        await ReloadFromStoreOrSampleAsync();
    }

    public void Receive(ThemeAppliedMessage message) => ApplyLayoutFromTheme(message.Value);

    public void Receive(MailDataChangedMessage message) => _ = ReloadFromStoreOrSampleAsync();

    private void ApplyLayoutFromTheme(ThemePackage theme)
    {
        ReadingPanePosition = theme.Layout.ReadingPanePosition;
        MessageRowStyle = theme.Layout.MessageRowStyle;
        ShowAvatars = theme.Layout.ShowAvatars;
        ShowHoverActions = theme.Layout.ShowHoverActions;
    }

    private void LoadSampleFoldersAndMessages()
    {
        _usingRealStore = false;
        IsPreviewMode = true;
        Folders.Clear();
        foreach (var f in _sampleMailService.GetFolders())
        {
            Folders.Add(f);
        }

        SelectedFolder = Folders.FirstOrDefault();
    }

    public async Task ReloadFromStoreOrSampleAsync()
    {
        var accounts = await _mailStore.GetAccountsAsync();
        if (accounts.Count == 0)
        {
            LoadSampleFoldersAndMessages();
            return;
        }

        _usingRealStore = true;
        IsPreviewMode = false;

        var dbFolders = await _mailStore.GetFoldersAsync();
        var totalInboxUnread = dbFolders.Where(f => f.Kind == FolderKind.Inbox).Sum(f => f.UnreadCount);
        var totalUnread = dbFolders.Sum(f => f.UnreadCount);
        var previousFolderId = SelectedFolder?.Id;

        Folders.Clear();
        Folders.Add(new MailFolder("virtual:unified", null, "Unified Inbox", FolderKind.UnifiedInbox, totalInboxUnread));
        Folders.Add(new MailFolder("virtual:unread", null, "Unread", FolderKind.Unread, totalUnread));
        Folders.Add(new MailFolder("virtual:flagged", null, "Flagged", FolderKind.Flagged, 0));
        Folders.Add(new MailFolder("virtual:snoozed", null, "Snoozed", FolderKind.Snoozed, 0));

        var accountLookup = accounts.ToDictionary(a => a.Id, a => a.DisplayName);
        foreach (var folder in dbFolders)
        {
            var label = folder.AccountId is not null && accountLookup.TryGetValue(folder.AccountId, out var accName)
                ? $"{folder.Name} · {accName}"
                : folder.Name;
            Folders.Add(folder with { Name = label });
        }

        SelectedFolder = Folders.FirstOrDefault(f => f.Id == previousFolderId) ?? Folders.FirstOrDefault();
        await RefreshFilteredMessagesAsync();
    }

    partial void OnSelectedFolderChanged(MailFolder? value) => _ = RefreshFilteredMessagesAsync();

    partial void OnSearchQueryChanged(string value) => _ = RefreshFilteredMessagesAsync();

    partial void OnEnableConversationThreadingChanged(bool value) => _ = RefreshFilteredMessagesAsync();

    partial void OnSelectedMessageChanged(MailMessageItem? value)
    {
        QuickReplyText = string.Empty;
        StatusMessage = string.Empty;
        RemoteImagesAllowedForSelected = false;
        OnPropertyChanged(nameof(SelectedMessageHasCalendarInvite));

        SelectedThreadMessages.Clear();
        if (value is not null && EnableConversationThreading && _threadLookup.TryGetValue(value.Id, out var thread))
        {
            foreach (var tm in thread.Messages)
            {
                SelectedThreadMessages.Add(tm);
            }
        }
        OnPropertyChanged(nameof(HasMultipleThreadMessages));

        if (value is not null && value.HasRemoteImages)
        {
            _ = CheckTrustedSenderAsync(value.SenderEmail);
        }
    }

    public void UpdateBulkSelection(IReadOnlyList<MailMessageItem> selectedItems)
    {
        _bulkSelection = selectedItems.ToList();
        BulkSelectionCount = _bulkSelection.Count;
        HasBulkSelection = _bulkSelection.Count > 1;
    }

    private async Task CheckTrustedSenderAsync(string senderEmail)
    {
        if (await _mailStore.IsSenderTrustedAsync(senderEmail))
        {
            RemoteImagesAllowedForSelected = true;
        }
    }

    private async Task RefreshFilteredMessagesAsync()
    {
        var previousSelectedId = SelectedMessage?.Id;
        IReadOnlyList<MailMessageItem> results;

        if (_usingRealStore)
        {
            var isVirtual = SelectedFolder?.Kind is FolderKind.UnifiedInbox or FolderKind.Unread or FolderKind.Flagged or FolderKind.Snoozed;
            results = await _mailStore.QueryMessagesAsync(
                folderId: isVirtual ? null : SelectedFolder?.Id,
                virtualKind: isVirtual ? SelectedFolder?.Kind : null,
                searchQuery: SearchQuery);
        }
        else
        {
            results = QuerySampleMessages();
        }

        _threadLookup.Clear();
        IReadOnlyList<MailMessageItem> displayItems;
        if (EnableConversationThreading)
        {
            var threads = ConversationThreader.GroupIntoThreads(results);
            var list = new List<MailMessageItem>(threads.Count);
            foreach (var thread in threads)
            {
                var summary = thread.ToSummaryItem();
                _threadLookup[summary.Id] = thread;
                list.Add(summary);
            }

            displayItems = list;
        }
        else
        {
            displayItems = results;
        }

        FilteredMessages.Clear();
        foreach (var item in displayItems)
        {
            FilteredMessages.Add(item);
        }

        SelectedMessage = FilteredMessages.FirstOrDefault(m => m.Id == previousSelectedId)
                          ?? FilteredMessages.FirstOrDefault();
    }

    private List<MailMessageItem> QuerySampleMessages()
    {
        var now = DateTimeOffset.UtcNow;
        IEnumerable<MailMessageItem> query = _sampleMessages;
        if (SelectedFolder is not null)
        {
            query = SelectedFolder.Kind switch
            {
                FolderKind.UnifiedInbox => query.Where(m => m.FolderId.EndsWith("-inbox", StringComparison.OrdinalIgnoreCase) && (m.SnoozedUntilUtc is null || m.SnoozedUntilUtc <= now)),
                FolderKind.Snoozed => query.Where(m => m.SnoozedUntilUtc is not null && m.SnoozedUntilUtc > now),
                FolderKind.Unread => query.Where(m => m.IsUnread),
                FolderKind.Flagged => query.Where(m => m.IsFlagged),
                _ => query.Where(m => string.Equals(m.FolderId, SelectedFolder.Id, StringComparison.OrdinalIgnoreCase))
            };
        }

        if (!string.IsNullOrWhiteSpace(SearchQuery))
        {
            var term = SearchQuery.Trim();
            query = query.Where(m =>
                m.Subject.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                m.SenderName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                m.SenderEmail.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                m.PlainTextBody.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        return query.OrderByDescending(m => m.ReceivedAt).ToList();
    }

    [RelayCommand]
    private async Task SyncNowAsync()
    {
        if (IsSyncing)
        {
            return;
        }

        if (!_usingRealStore)
        {
            StatusMessage = "Preview Mode — add an IMAP/SMTP account under 'Accounts & Sync' to sync real mail.";
            return;
        }

        IsSyncing = true;
        var progress = new Progress<SyncProgressReport>(r =>
            StatusMessage = string.IsNullOrEmpty(r.Error) ? $"{r.AccountEmail}: {r.Stage}" : $"Sync error: {r.Error}");

        try
        {
            var count = await _syncService.SyncAllAccountsAsync(progress);
            await ReloadFromStoreOrSampleAsync();
            StatusMessage = $"Sync complete — {count} new messages indexed.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Sync failed: {ex.Message}";
        }
        finally
        {
            IsSyncing = false;
        }
    }

    [RelayCommand]
    private async Task ToggleReadAsync(MailMessageItem? item)
    {
        var target = item ?? SelectedMessage;
        if (target is null)
        {
            return;
        }

        var updated = target with { IsUnread = !target.IsUnread };
        if (_usingRealStore)
        {
            await _syncService.SetMessageFlagsAsync(target, updated.IsUnread, updated.IsFlagged);
            await ReloadFromStoreOrSampleAsync();
        }
        else
        {
            ReplaceSampleMessage(target, updated);
        }
    }

    [RelayCommand]
    private async Task ToggleFlagAsync(MailMessageItem? item)
    {
        var target = item ?? SelectedMessage;
        if (target is null)
        {
            return;
        }

        var updated = target with { IsFlagged = !target.IsFlagged };
        if (_usingRealStore)
        {
            await _syncService.SetMessageFlagsAsync(target, updated.IsUnread, updated.IsFlagged);
            await RefreshFilteredMessagesAsync();
        }
        else
        {
            ReplaceSampleMessage(target, updated);
        }
    }

    [RelayCommand]
    private async Task ArchiveMessageAsync(MailMessageItem? item)
    {
        var target = item ?? SelectedMessage;
        if (target is null)
        {
            return;
        }

        if (_usingRealStore)
        {
            var archiveFolder = (await _mailStore.GetFoldersAsync(target.AccountId))
                .FirstOrDefault(f => f.Kind == FolderKind.Archive);
            if (archiveFolder is not null)
            {
                await _mailStore.MoveMessageToFolderAsync(target.Id, archiveFolder.Id, archiveFolder.RemoteName);
                await ReloadFromStoreOrSampleAsync();
                StatusMessage = $"Archived \"{target.Subject}\".";
            }
            else
            {
                StatusMessage = "No Archive folder found for this account.";
            }
        }
        else
        {
            var updated = target with { FolderId = "work-archive", IsUnread = false };
            ReplaceSampleMessage(target, updated);
            StatusMessage = $"Archived \"{target.Subject}\".";
        }
    }

    [RelayCommand]
    private async Task DeleteMessageAsync(MailMessageItem? item)
    {
        var target = item ?? SelectedMessage;
        if (target is null)
        {
            return;
        }

        if (_usingRealStore)
        {
            await _syncService.DeleteMessageAsync(target);
            await ReloadFromStoreOrSampleAsync();
        }
        else
        {
            _sampleMessages.Remove(target);
            await RefreshFilteredMessagesAsync();
        }

        StatusMessage = $"Deleted \"{target.Subject}\".";
    }

    [RelayCommand]
    private async Task SnoozeMessageAsync(MailMessageItem? item)
    {
        var target = item ?? SelectedMessage;
        if (target is null) return;

        var tomorrowMorning = new DateTimeOffset(DateTime.Today.AddDays(1).AddHours(9)).ToUniversalTime();
        if (_usingRealStore)
        {
            await _mailStore.SnoozeMessageAsync(target.Id, tomorrowMorning);
            await ReloadFromStoreOrSampleAsync();
        }
        else
        {
            ReplaceSampleMessage(target, target with { SnoozedUntilUtc = tomorrowMorning });
        }

        StatusMessage = $"Snoozed \"{target.Subject}\" until tomorrow at 09:00.";
    }

    [RelayCommand]
    private async Task BulkMarkReadAsync()
    {
        if (_bulkSelection.Count == 0) return;
        foreach (var msg in _bulkSelection.ToList())
        {
            if (_usingRealStore)
            {
                await _syncService.SetMessageFlagsAsync(msg, isUnread: false, msg.IsFlagged);
            }
            else
            {
                ReplaceSampleMessage(msg, msg with { IsUnread = false });
            }
        }

        if (_usingRealStore) await ReloadFromStoreOrSampleAsync();
        StatusMessage = $"Marked {_bulkSelection.Count} messages as read.";
    }

    [RelayCommand]
    private async Task BulkArchiveAsync()
    {
        if (_bulkSelection.Count == 0) return;
        var count = _bulkSelection.Count;
        foreach (var msg in _bulkSelection.ToList())
        {
            await ArchiveMessageAsync(msg);
        }

        StatusMessage = $"Archived {count} messages.";
    }

    [RelayCommand]
    private async Task BulkDeleteAsync()
    {
        if (_bulkSelection.Count == 0) return;
        var count = _bulkSelection.Count;
        foreach (var msg in _bulkSelection.ToList())
        {
            await DeleteMessageAsync(msg);
        }

        StatusMessage = $"Deleted {count} messages.";
    }

    [RelayCommand]
    private void SelectThreadMessage(MailMessageItem? message)
    {
        if (message is not null)
        {
            SelectedMessage = message;
        }
    }

    [RelayCommand]
    private void ToggleConversationThreading()
    {
        EnableConversationThreading = !EnableConversationThreading;
    }

    [RelayCommand]
    private void AllowRemoteImagesOnce()
    {
        RemoteImagesAllowedForSelected = true;
        StatusMessage = "Remote images unlocked for this message (sandboxed).";
    }

    [RelayCommand]
    private async Task AlwaysTrustSenderAsync()
    {
        if (SelectedMessage is null)
        {
            return;
        }

        await _mailStore.TrustSenderAsync(SelectedMessage.SenderEmail);
        RemoteImagesAllowedForSelected = true;
        StatusMessage = $"Added {SelectedMessage.SenderEmail} to your trusted senders list.";
    }

    [RelayCommand]
    private void TogglePlainTextMode()
    {
        PreferPlainTextMode = !PreferPlainTextMode;
        StatusMessage = PreferPlainTextMode
            ? "Switched to Native WPF Plain Text reader (0 MB Chromium)."
            : "Switched to Hybrid HTML reader (Sandboxed WebView2 when needed).";
    }

    [RelayCommand]
    private void SelectNextMessage()
    {
        if (FilteredMessages.Count == 0)
        {
            return;
        }

        var idx = SelectedMessage is null ? -1 : FilteredMessages.IndexOf(SelectedMessage);
        SelectedMessage = FilteredMessages[Math.Min(idx + 1, FilteredMessages.Count - 1)];
    }

    [RelayCommand]
    private void SelectPreviousMessage()
    {
        if (FilteredMessages.Count == 0)
        {
            return;
        }

        var idx = SelectedMessage is null ? 1 : FilteredMessages.IndexOf(SelectedMessage);
        SelectedMessage = FilteredMessages[Math.Max(idx - 1, 0)];
    }

    [RelayCommand]
    private Task ComposeNewAsync() => _composeWindowService.OpenComposeAsync(ComposeMode.New);

    [RelayCommand]
    private Task ReplyToSelectedAsync() =>
        SelectedMessage is null
            ? Task.CompletedTask
            : _composeWindowService.OpenComposeAsync(ComposeMode.Reply, SelectedMessage);

    [RelayCommand]
    private Task ReplyAllToSelectedAsync() =>
        SelectedMessage is null
            ? Task.CompletedTask
            : _composeWindowService.OpenComposeAsync(ComposeMode.ReplyAll, SelectedMessage);

    [RelayCommand]
    private Task ForwardSelectedAsync() =>
        SelectedMessage is null
            ? Task.CompletedTask
            : _composeWindowService.OpenComposeAsync(ComposeMode.Forward, SelectedMessage);

    [RelayCommand]
    private async Task AddInviteToCalendarAsync()
    {
        if (SelectedMessage is null)
        {
            return;
        }

        var icsName = SelectedMessage.AttachmentNames
            .FirstOrDefault(n => n.EndsWith(".ics", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(icsName))
        {
            return;
        }

        CalendarEventEntity? parsedEvent = null;
        if (_usingRealStore)
        {
            try
            {
                var bytes = await _syncService.DownloadAttachmentAsync(SelectedMessage, icsName);
                if (bytes is not null)
                {
                    parsedEvent = IcsCalendarParser.Parse(Encoding.UTF8.GetString(bytes)).FirstOrDefault();
                }
            }
            catch
            {
                // Fall back to metadata event if IMAP attachment fetch fails.
            }
        }

        parsedEvent ??= new CalendarEventEntity
        {
            Title = SelectedMessage.Subject.Replace("Invitation:", string.Empty, StringComparison.OrdinalIgnoreCase).Trim(),
            StartTime = new DateTimeOffset(DateTime.Today.AddDays(1).AddHours(10)),
            EndTime = new DateTimeOffset(DateTime.Today.AddDays(1).AddHours(11)),
            OrganizerEmail = SelectedMessage.SenderEmail,
            Description = SelectedMessage.PlainTextBody,
            AccentHex = SelectedMessage.AccountAccentHex,
            RsvpStatus = CalendarRsvpStatus.Accepted
        };

        WeakReferenceMessenger.Default.Send(new AddCalendarEventMessage(parsedEvent));
        StatusMessage = $"Added \"{parsedEvent.Title}\" to Calendar.";
    }

    [RelayCommand]
    private async Task DownloadAttachmentAsync(string? fileName)
    {
        if (SelectedMessage is null || string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        if (!_usingRealStore)
        {
            StatusMessage = $"Preview Mode: \"{fileName}\" downloads directly from IMAP when an account is connected.";
            return;
        }

        try
        {
            StatusMessage = $"Downloading \"{fileName}\" from IMAP...";
            var bytes = await _syncService.DownloadAttachmentAsync(SelectedMessage, fileName);
            if (bytes is null)
            {
                StatusMessage = $"Attachment \"{fileName}\" was not found on the server.";
                return;
            }

            var saveDialog = new SaveFileDialog
            {
                Title = "Save Attachment",
                FileName = fileName,
                Filter = "All Files (*.*)|*.*"
            };

            if (saveDialog.ShowDialog() == true)
            {
                await File.WriteAllBytesAsync(saveDialog.FileName, bytes);
                StatusMessage = $"Saved \"{fileName}\" ({bytes.Length / 1024.0:F1} KB).";
            }
            else
            {
                StatusMessage = string.Empty;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Attachment download failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SendQuickReplyAsync()
    {
        if (SelectedMessage is null || string.IsNullOrWhiteSpace(QuickReplyText))
        {
            return;
        }

        var replyBody = QuickReplyText.Trim();
        var subject = SelectedMessage.Subject.StartsWith("Re:", StringComparison.OrdinalIgnoreCase)
            ? SelectedMessage.Subject
            : $"Re: {SelectedMessage.Subject}";

        if (!_usingRealStore)
        {
            StatusMessage = $"Preview Mode: Quick reply to {SelectedMessage.SenderName} ready once an SMTP account is connected.";
            QuickReplyText = string.Empty;
            return;
        }

        try
        {
            StatusMessage = $"Sending reply to {SelectedMessage.SenderEmail}...";
            var request = new OutgoingEmailRequest(
                AccountId: SelectedMessage.AccountId,
                To: [SelectedMessage.SenderEmail],
                Cc: [],
                Subject: subject,
                PlainTextBody: replyBody,
                InReplyToMessageId: SelectedMessage.MessageIdHeader);

            await _syncService.SendEmailAsync(request);
            QuickReplyText = string.Empty;
            StatusMessage = $"Reply sent to {SelectedMessage.SenderEmail} via SMTP!";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to send reply: {ex.Message}";
        }
    }

    private void ReplaceSampleMessage(MailMessageItem oldItem, MailMessageItem newItem)
    {
        var idx = _sampleMessages.IndexOf(oldItem);
        if (idx >= 0)
        {
            _sampleMessages[idx] = newItem;
        }

        var keepSelected = SelectedMessage?.Id == oldItem.Id;
        _ = RefreshFilteredMessagesAsync();
        if (keepSelected)
        {
            SelectedMessage = FilteredMessages.FirstOrDefault(m => m.Id == newItem.Id) ?? SelectedMessage;
        }
    }
}
