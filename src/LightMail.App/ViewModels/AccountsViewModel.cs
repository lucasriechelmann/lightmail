using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using LightMail.Core.Contracts;
using LightMail.Core.Models;

namespace LightMail.App.ViewModels;

public sealed class MailDataChangedMessage() : ValueChangedMessage<bool>(true);

public sealed partial class AccountsViewModel : ObservableObject
{
    private readonly IMailStore _mailStore;
    private readonly IMailSyncService _syncService;
    private readonly ISecretProtector _secretProtector;

    public ObservableCollection<AccountEntity> Accounts { get; } = [];
    public IReadOnlyList<ProviderPreset> ProviderPresets { get; }

    [ObservableProperty] private ProviderPreset? _selectedPreset;
    [ObservableProperty] private string _displayName = string.Empty;
    [ObservableProperty] private string _emailAddress = string.Empty;
    [ObservableProperty] private string _username = string.Empty;
    [ObservableProperty] private string _imapHost = string.Empty;
    [ObservableProperty] private int _imapPort = 993;
    [ObservableProperty] private bool _imapUseSsl = true;
    [ObservableProperty] private string _smtpHost = string.Empty;
    [ObservableProperty] private int _smtpPort = 465;
    [ObservableProperty] private bool _smtpUseSsl = true;
    [ObservableProperty] private string _accentHex = "#4CC2FF";
    [ObservableProperty] private string _providerHint = string.Empty;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _statusIsError;
    [ObservableProperty] private int _cachedMessageCount;

    public AccountsViewModel(
        IMailStore mailStore,
        IMailSyncService syncService,
        ISecretProtector secretProtector)
    {
        _mailStore = mailStore;
        _syncService = syncService;
        _secretProtector = secretProtector;

        ProviderPresets = _syncService.GetProviderPresets();
        SelectedPreset = ProviderPresets.FirstOrDefault();
    }

    partial void OnSelectedPresetChanged(ProviderPreset? value)
    {
        if (value is null)
        {
            return;
        }

        ImapHost = value.ImapHost;
        ImapPort = value.ImapPort;
        ImapUseSsl = value.ImapUseSsl;
        SmtpHost = value.SmtpHost;
        SmtpPort = value.SmtpPort;
        SmtpUseSsl = value.SmtpUseSsl;
        AccentHex = value.DefaultAccentHex;
        ProviderHint = value.SetupHint;
    }

    public async Task InitializeAsync()
    {
        await _mailStore.InitializeAsync();
        await RefreshAccountsAsync();
    }

    public async Task RefreshAccountsAsync()
    {
        var accounts = await _mailStore.GetAccountsAsync();
        Accounts.Clear();
        foreach (var account in accounts)
        {
            Accounts.Add(account);
        }

        CachedMessageCount = await _mailStore.GetTotalMessageCountAsync();
    }

    public async Task TestConnectionAsync(string rawPassword)
    {
        if (!ValidateForm(rawPassword, out var error))
        {
            SetStatus(error, isError: true);
            return;
        }

        IsBusy = true;
        SetStatus($"Testing IMAP connection to {ImapHost}:{ImapPort}...", isError: false);
        try
        {
            var draft = BuildDraftAccount(encryptedSecret: string.Empty);
            var result = await _syncService.TestConnectionAsync(draft, rawPassword);
            SetStatus(result.Message, isError: !result.Success);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SaveAndSyncAccountAsync(string rawPassword)
    {
        if (!ValidateForm(rawPassword, out var error))
        {
            SetStatus(error, isError: true);
            return;
        }

        IsBusy = true;
        SetStatus("Encrypting credentials with Windows DPAPI and saving account...", isError: false);
        try
        {
            var encrypted = _secretProtector.Protect(rawPassword);
            var account = BuildDraftAccount(encrypted);
            await _mailStore.UpsertAccountAsync(account);
            await RefreshAccountsAsync();

            var progress = new Progress<SyncProgressReport>(r =>
                SetStatus($"{r.AccountEmail}: {r.Stage}", isError: !string.IsNullOrEmpty(r.Error)));

            try
            {
                var count = await _syncService.SyncAccountAsync(account.Id, progress);
                SetStatus($"Account saved & synced! Downloaded {count} messages into SQLite FTS5.", isError: false);
            }
            catch (Exception ex)
            {
                SetStatus($"Account saved locally, but initial sync failed: {ex.Message}", isError: true);
            }

            await RefreshAccountsAsync();
            WeakReferenceMessenger.Default.Send(new MailDataChangedMessage());

            // Clear fields for next account
            DisplayName = string.Empty;
            EmailAddress = string.Empty;
            Username = string.Empty;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SyncAccountAsync(AccountEntity? account)
    {
        if (account is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        var progress = new Progress<SyncProgressReport>(r =>
            SetStatus($"{r.AccountEmail}: {r.Stage}", isError: !string.IsNullOrEmpty(r.Error)));

        try
        {
            var count = await _syncService.SyncAccountAsync(account.Id, progress);
            SetStatus($"Synced {account.EmailAddress}: {count} new messages.", isError: false);
            await RefreshAccountsAsync();
            WeakReferenceMessenger.Default.Send(new MailDataChangedMessage());
        }
        catch (Exception ex)
        {
            SetStatus($"Sync error ({account.EmailAddress}): {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SyncAllAccountsAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (Accounts.Count == 0)
        {
            SetStatus("Add an email account below before syncing.", isError: false);
            return;
        }

        IsBusy = true;
        var progress = new Progress<SyncProgressReport>(r =>
            SetStatus($"{r.AccountEmail}: {r.Stage}", isError: !string.IsNullOrEmpty(r.Error)));

        try
        {
            var count = await _syncService.SyncAllAccountsAsync(progress);
            SetStatus($"Synced all accounts: {count} new messages indexed in SQLite FTS5.", isError: false);
            await RefreshAccountsAsync();
            WeakReferenceMessenger.Default.Send(new MailDataChangedMessage());
        }
        catch (Exception ex)
        {
            SetStatus($"Sync failed: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DeleteAccountAsync(AccountEntity? account)
    {
        if (account is null || IsBusy)
        {
            return;
        }

        await _mailStore.DeleteAccountAsync(account.Id);
        await RefreshAccountsAsync();
        WeakReferenceMessenger.Default.Send(new MailDataChangedMessage());
        SetStatus($"Removed account {account.EmailAddress} and its cached local messages.", isError: false);
    }

    private AccountEntity BuildDraftAccount(string encryptedSecret)
    {
        var email = EmailAddress.Trim();
        return new AccountEntity
        {
            DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? email : DisplayName.Trim(),
            EmailAddress = email,
            Provider = SelectedPreset?.ProviderType ?? MailProviderType.ImapSmtp,
            AccentHex = string.IsNullOrWhiteSpace(AccentHex) ? "#4CC2FF" : AccentHex.Trim(),
            ImapHost = ImapHost.Trim(),
            ImapPort = ImapPort,
            ImapUseSsl = ImapUseSsl,
            SmtpHost = SmtpHost.Trim(),
            SmtpPort = SmtpPort,
            SmtpUseSsl = SmtpUseSsl,
            Username = string.IsNullOrWhiteSpace(Username) ? email : Username.Trim(),
            EncryptedSecret = encryptedSecret,
            IsEnabled = true
        };
    }

    private bool ValidateForm(string rawPassword, out string error)
    {
        if (string.IsNullOrWhiteSpace(EmailAddress) || !EmailAddress.Contains('@'))
        {
            error = "Please enter a valid email address.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(ImapHost) || ImapPort <= 0)
        {
            error = "Please enter a valid IMAP host and port.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(SmtpHost) || SmtpPort <= 0)
        {
            error = "Please enter a valid SMTP host and port.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(rawPassword))
        {
            error = "Please enter your password or app password.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private void SetStatus(string message, bool isError)
    {
        StatusIsError = isError;
        StatusMessage = message;
    }
}
