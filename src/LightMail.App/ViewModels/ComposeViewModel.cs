using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightMail.Core.Contracts;
using LightMail.Core.Models;
using LightMail.Core.Privacy;
using Microsoft.Win32;

namespace LightMail.App.ViewModels;

public enum ComposeMode
{
    New,
    Reply,
    ReplyAll,
    Forward
}

public sealed record AttachmentItem(string FilePath, string FileName, string DisplaySize);

public sealed partial class ComposeViewModel : ObservableObject
{
    private readonly IMailStore _mailStore;
    private readonly IMailSyncService _syncService;
    private string? _inReplyToMessageId;
    private string _draftId = $"drf-{Guid.NewGuid():N}"[..12];
    private bool _isInitializing = true;
    private CancellationTokenSource? _autoSaveCts;

    public ObservableCollection<AccountEntity> Accounts { get; } = [];
    public ObservableCollection<AttachmentItem> Attachments { get; } = [];
    public ObservableCollection<ContactEntity> RecipientSuggestions { get; } = [];
    private IReadOnlyList<ContactEntity> _cachedContacts = [];

    [ObservableProperty] private string _windowTitle = "New Message";
    [ObservableProperty] private AccountEntity? _selectedAccount;
    [ObservableProperty] private string _toText = string.Empty;
    [ObservableProperty] private string _ccText = string.Empty;
    [ObservableProperty] private string _subject = string.Empty;
    [ObservableProperty] private string _bodyText = string.Empty;
    [ObservableProperty] private bool _sendAsFormattedHtml = true;
    [ObservableProperty] private bool _isSending;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _statusIsError;

    public event EventHandler? SendSucceeded;

    public ComposeViewModel(IMailStore mailStore, IMailSyncService syncService)
    {
        _mailStore = mailStore;
        _syncService = syncService;
    }

    public async Task InitializeAsync(ComposeMode mode, MailMessageItem? sourceMessage = null)
    {
        _isInitializing = true;
        try
        {
            _cachedContacts = await _mailStore.GetContactsAsync();
            var accounts = await _mailStore.GetAccountsAsync();
            Accounts.Clear();
            foreach (var account in accounts)
            {
                Accounts.Add(account);
            }

            SelectedAccount = sourceMessage is not null
                ? Accounts.FirstOrDefault(a => a.Id == sourceMessage.AccountId) ?? Accounts.FirstOrDefault()
                : Accounts.FirstOrDefault();

            var signature = await _mailStore.GetSignatureAsync(SelectedAccount?.Id ?? "default");
            var signatureBlock = string.IsNullOrWhiteSpace(signature)
                ? string.Empty
                : $"\n\n--\n{signature.Trim()}";

            if (sourceMessage is null || mode == ComposeMode.New)
            {
                WindowTitle = "New Message";
                BodyText = signatureBlock;
                return;
            }

            _inReplyToMessageId = mode is ComposeMode.Reply or ComposeMode.ReplyAll
                ? sourceMessage.MessageIdHeader
                : null;

            var quoteHeader = $"{signatureBlock}\n\n---\nOn {sourceMessage.ReceivedAt.ToLocalTime():f}, {sourceMessage.SenderName} <{sourceMessage.SenderEmail}> wrote:\n";
            var quotedBody = string.Join(
                "\n",
                (sourceMessage.PlainTextBody ?? string.Empty)
                    .Replace("\r\n", "\n")
                    .Split('\n')
                    .Select(l => $"> {l}"));

            switch (mode)
            {
                case ComposeMode.Reply:
                    WindowTitle = $"Reply: {sourceMessage.Subject}";
                    ToText = sourceMessage.SenderEmail;
                    Subject = PrefixSubject(sourceMessage.Subject, "Re:");
                    BodyText = quoteHeader + quotedBody;
                    break;

                case ComposeMode.ReplyAll:
                    WindowTitle = $"Reply All: {sourceMessage.Subject}";
                    ToText = sourceMessage.SenderEmail;
                    var selfEmail = SelectedAccount?.EmailAddress;
                    var ccOthers = sourceMessage.Recipients
                        .Where(r => !string.Equals(r, sourceMessage.SenderEmail, StringComparison.OrdinalIgnoreCase) &&
                                    !string.Equals(r, selfEmail, StringComparison.OrdinalIgnoreCase))
                        .Distinct(StringComparer.OrdinalIgnoreCase);
                    CcText = string.Join(", ", ccOthers);
                    Subject = PrefixSubject(sourceMessage.Subject, "Re:");
                    BodyText = quoteHeader + quotedBody;
                    break;

                case ComposeMode.Forward:
                    WindowTitle = $"Forward: {sourceMessage.Subject}";
                    Subject = PrefixSubject(sourceMessage.Subject, "Fwd:");
                    BodyText = $"\n\n---------- Forwarded message ----------\nFrom: {sourceMessage.SenderName} <{sourceMessage.SenderEmail}>\nDate: {sourceMessage.ReceivedAt.ToLocalTime():f}\nSubject: {sourceMessage.Subject}\n\n{sourceMessage.PlainTextBody}";
                    break;
            }
        }
        finally
        {
            _isInitializing = false;
        }
    }

    public async Task InitializeFromDraftAsync(MailDraftEntity draft)
    {
        await InitializeAsync(ComposeMode.New);
        _isInitializing = true;
        try
        {
            _draftId = draft.Id;
            ToText = draft.ToText;
            CcText = draft.CcText;
            Subject = draft.Subject;
            BodyText = draft.BodyText;
            WindowTitle = string.IsNullOrWhiteSpace(draft.Subject) ? "Draft Message" : $"Draft: {draft.Subject}";
            if (!string.IsNullOrWhiteSpace(draft.AccountId))
            {
                SelectedAccount = Accounts.FirstOrDefault(a => a.Id == draft.AccountId) ?? SelectedAccount;
            }
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void ScheduleDraftAutoSave()
    {
        if (_isInitializing)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ToText) && string.IsNullOrWhiteSpace(Subject) && string.IsNullOrWhiteSpace(BodyText))
        {
            return;
        }

        _autoSaveCts?.Cancel();
        _autoSaveCts = new CancellationTokenSource();
        var token = _autoSaveCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(750, token);
                await _mailStore.UpsertDraftAsync(new MailDraftEntity
                {
                    Id = _draftId,
                    AccountId = SelectedAccount?.Id ?? string.Empty,
                    ToText = ToText,
                    CcText = CcText,
                    Subject = Subject,
                    BodyText = BodyText
                }, token);
                SetStatus("Draft auto-saved locally.", isError: false);
            }
            catch (OperationCanceledException) { }
            catch { }
        }, token);
    }

    partial void OnCcTextChanged(string value) => ScheduleDraftAutoSave();
    partial void OnSubjectChanged(string value) => ScheduleDraftAutoSave();
    partial void OnBodyTextChanged(string value) => ScheduleDraftAutoSave();

    [RelayCommand]
    private async Task DiscardDraftAsync()
    {
        _autoSaveCts?.Cancel();
        await _mailStore.DeleteDraftAsync(_draftId);
    }

    partial void OnToTextChanged(string value)
    {
        ScheduleDraftAutoSave();
        RecipientSuggestions.Clear();
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var currentToken = value.Split([',', ';']).LastOrDefault()?.Trim() ?? string.Empty;
        if (currentToken.Length < 1)
        {
            return;
        }

        var matches = _cachedContacts
            .Where(c => c.DisplayName.Contains(currentToken, StringComparison.OrdinalIgnoreCase) ||
                        c.EmailAddress.Contains(currentToken, StringComparison.OrdinalIgnoreCase))
            .Where(c => !string.Equals(c.EmailAddress, currentToken, StringComparison.OrdinalIgnoreCase))
            .Take(5);

        foreach (var m in matches)
        {
            RecipientSuggestions.Add(m);
        }
    }

    [RelayCommand]
    private void ApplyRecipientSuggestion(ContactEntity? contact)
    {
        if (contact is null)
        {
            return;
        }

        var parts = ToText.Split([',', ';'], StringSplitOptions.TrimEntries).ToList();
        if (parts.Count <= 1)
        {
            ToText = contact.EmailAddress;
        }
        else
        {
            parts[^1] = contact.EmailAddress;
            ToText = string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        }

        RecipientSuggestions.Clear();
    }

    [RelayCommand]
    private void AttachFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Attach files to email",
            Multiselect = true,
            Filter = "All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        foreach (var path in dialog.FileNames)
        {
            if (Attachments.Any(a => string.Equals(a.FilePath, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var info = new FileInfo(path);
            Attachments.Add(new AttachmentItem(path, info.Name, FormatSize(info.Length)));
        }
    }

    [RelayCommand]
    private void RemoveAttachment(AttachmentItem? item)
    {
        if (item is not null)
        {
            Attachments.Remove(item);
        }
    }

    [RelayCommand]
    private void InsertFormattingSnippet(string? token)
    {
        BodyText += token switch
        {
            "bold" => " **bold text**",
            "italic" => " *italic text*",
            "bullet" => "\n- List item",
            "quote" => "\n> Quoted note",
            "link" => " [Link text](https://example.com)",
            _ => string.Empty
        };
    }

    [RelayCommand]
    private async Task SendAsync()
    {
        if (IsSending)
        {
            return;
        }

        if (SelectedAccount is null)
        {
            SetStatus("No sending account configured yet. Add an IMAP/SMTP account in 'Accounts & Sync' first.", isError: true);
            return;
        }

        var toList = SplitAddresses(ToText);
        if (toList.Count == 0)
        {
            SetStatus("Please enter at least one recipient in the 'To' field.", isError: true);
            return;
        }

        var ccList = SplitAddresses(CcText);
        var htmlBody = SendAsFormattedHtml ? SimpleMarkdownToHtml.Convert(BodyText) : null;

        IsSending = true;
        SetStatus($"Sending via {SelectedAccount.SmtpHost}...", isError: false);

        try
        {
            var request = new OutgoingEmailRequest(
                AccountId: SelectedAccount.Id,
                To: toList,
                Cc: ccList,
                Subject: string.IsNullOrWhiteSpace(Subject) ? "(No Subject)" : Subject.Trim(),
                PlainTextBody: BodyText,
                HtmlBody: htmlBody,
                InReplyToMessageId: _inReplyToMessageId,
                AttachmentFilePaths: Attachments.Select(a => a.FilePath).ToList());

            await _syncService.SendEmailAsync(request);
            _autoSaveCts?.Cancel();
            await _mailStore.DeleteDraftAsync(_draftId);
            SetStatus("Message sent!", isError: false);
            SendSucceeded?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            SetStatus($"Failed to send: {ex.Message}", isError: true);
        }
        finally
        {
            IsSending = false;
        }
    }

    private static List<string> SplitAddresses(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string PrefixSubject(string subject, string prefix) =>
        subject.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? subject : $"{prefix} {subject}";

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
        _ => $"{bytes / (1024.0 * 1024.0):F1} MB"
    };

    private void SetStatus(string msg, bool isError)
    {
        StatusIsError = isError;
        StatusMessage = msg;
    }
}
