using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using LightMail.App.Services;
using LightMail.Core.Contracts;
using LightMail.Core.Models;

namespace LightMail.App.ViewModels;

public sealed class MailDataChangedMessage() : ValueChangedMessage<bool>(true);

public sealed partial class AccountsViewModel : ObservableObject
{
    private readonly IMailStore _mailStore;
    private readonly IMailSyncService _syncService;
    private readonly ISecretProtector _secretProtector;
    private readonly IOAuthService _oauthService;
    private readonly IImapIdleService _idleService;
    private readonly TrayNotificationService _trayService;
    private readonly WindowsStartupService _startupService;
    private readonly DiagnosticsService _diagnostics;

    public ObservableCollection<AccountEntity> Accounts { get; } = [];
    public ObservableCollection<MailFilterRule> FilterRules { get; } = [];
    public IReadOnlyList<ProviderPreset> ProviderPresets { get; }
    public IReadOnlyList<RuleMatchField> RuleMatchFields { get; } = Enum.GetValues<RuleMatchField>();
    public IReadOnlyList<RuleActionKind> RuleActionKinds { get; } = Enum.GetValues<RuleActionKind>();

    [ObservableProperty] private ProviderPreset? _selectedPreset;
    [ObservableProperty] private bool _isOAuthProvider;
    [ObservableProperty] private bool _isMicrosoftOAuth;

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

    // OAuth2 PKCE Desktop credentials
    [ObservableProperty] private string _oauthClientId = string.Empty;
    [ObservableProperty] private string _oauthClientSecret = string.Empty;
    [ObservableProperty] private string _oauthTenantId = "common";

    // Tray, Auto-Start & Diagnostics state
    [ObservableProperty] private bool _minimizeToTrayOnClose = true;
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private int _activeIdleConnections;
    [ObservableProperty] private string _diagnosticsSummary = string.Empty;

    // Default Email Signature & Local Filter Rule editor
    [ObservableProperty] private string _defaultSignature = string.Empty;
    [ObservableProperty] private string _newRuleName = string.Empty;
    [ObservableProperty] private RuleMatchField _newRuleMatchField = RuleMatchField.SenderContains;
    [ObservableProperty] private string _newRuleMatchValue = string.Empty;
    [ObservableProperty] private RuleActionKind _newRuleActionKind = RuleActionKind.MarkAsRead;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _statusIsError;
    [ObservableProperty] private int _cachedMessageCount;

    public AccountsViewModel(
        IMailStore mailStore,
        IMailSyncService syncService,
        ISecretProtector secretProtector,
        IOAuthService oauthService,
        IImapIdleService idleService,
        TrayNotificationService trayService,
        WindowsStartupService startupService,
        DiagnosticsService diagnostics)
    {
        _mailStore = mailStore;
        _syncService = syncService;
        _secretProtector = secretProtector;
        _oauthService = oauthService;
        _idleService = idleService;
        _trayService = trayService;
        _startupService = startupService;
        _diagnostics = diagnostics;

        _startWithWindows = _startupService.IsStartWithWindowsEnabled();
        ProviderPresets = _syncService.GetProviderPresets();
        SelectedPreset = ProviderPresets.FirstOrDefault();
    }

    partial void OnMinimizeToTrayOnCloseChanged(bool value)
    {
        _trayService.MinimizeToTrayOnClose = value;
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_startupService.SetStartWithWindows(value))
        {
            SetStatus(value ? "Enabled Start with Windows (minimized to tray)." : "Disabled Start with Windows.", isError: false);
        }
        else
        {
            SetStatus("Could not update Windows Startup registry entry.", isError: true);
        }
    }

    partial void OnSelectedPresetChanged(ProviderPreset? value)
    {
        if (value is null)
        {
            return;
        }

        IsOAuthProvider = value.ProviderType is MailProviderType.GmailOAuth2 or MailProviderType.Microsoft365OAuth2;
        IsMicrosoftOAuth = value.ProviderType == MailProviderType.Microsoft365OAuth2;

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
        ActiveIdleConnections = _idleService.ActiveConnectionCount;
        RefreshDiagnostics();
        DefaultSignature = await _mailStore.GetSignatureAsync("default");

        var rules = await _mailStore.GetRulesAsync();
        FilterRules.Clear();
        foreach (var rule in rules)
        {
            FilterRules.Add(rule);
        }
    }

    public async Task TestConnectionAsync(string rawPassword)
    {
        if (!ValidateForm(rawPassword, requirePassword: true, out var error))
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
        if (!ValidateForm(rawPassword, requirePassword: true, out var error))
        {
            SetStatus(error, isError: true);
            return;
        }

        IsBusy = true;
        SetStatus("Encrypting credentials with Windows DPAPI and saving account...", isError: false);
        try
        {
            var encrypted = _secretProtector.Protect(rawPassword);
            await PersistAndInitialSyncAsync(encrypted);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SignInWithOAuthAsync()
    {
        if (IsBusy || SelectedPreset is null)
        {
            return;
        }

        if (!ValidateForm(rawPassword: string.Empty, requirePassword: false, out var error))
        {
            SetStatus(error, isError: true);
            return;
        }

        if (string.IsNullOrWhiteSpace(OauthClientId))
        {
            SetStatus("Enter your Desktop OAuth2 Client ID (from Google Cloud Console or Microsoft Entra ID).", isError: true);
            return;
        }

        IsBusy = true;
        SetStatus("Opening your browser for OAuth2 PKCE sign-in...", isError: false);
        try
        {
            var req = new OAuthSignInRequest(
                Provider: SelectedPreset.ProviderType,
                ClientId: OauthClientId.Trim(),
                ClientSecret: string.IsNullOrWhiteSpace(OauthClientSecret) ? null : OauthClientSecret.Trim(),
                TenantId: string.IsNullOrWhiteSpace(OauthTenantId) ? "common" : OauthTenantId.Trim(),
                LoginHintEmail: EmailAddress.Trim());

            var result = await _oauthService.SignInInteractiveAsync(req);
            if (!result.Success || result.TokenBundle is null)
            {
                SetStatus(result.Message, isError: true);
                return;
            }

            var encryptedJson = _secretProtector.Protect(JsonSerializer.Serialize(result.TokenBundle));
            await PersistAndInitialSyncAsync(encryptedJson);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task PersistAndInitialSyncAsync(string encryptedSecret)
    {
        var account = BuildDraftAccount(encryptedSecret);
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

        await _idleService.RestartAsync();
        await RefreshAccountsAsync();
        WeakReferenceMessenger.Default.Send(new MailDataChangedMessage());

        DisplayName = string.Empty;
        EmailAddress = string.Empty;
        Username = string.Empty;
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
        await _idleService.RestartAsync();
        await RefreshAccountsAsync();
        WeakReferenceMessenger.Default.Send(new MailDataChangedMessage());
        SetStatus($"Removed account {account.EmailAddress} and its cached local messages.", isError: false);
    }

    [RelayCommand]
    private void TestNotification()
    {
        _trayService.ShowInfoToast("LightMail Notifications Ready", "Background IMAP IDLE push will notify you here when new mail arrives.");
        SetStatus("Sent a test Windows 11 notification to Action Center.", isError: false);
    }

    [RelayCommand]
    private void ReclaimMemoryNow()
    {
        _trayService.ReclaimIdleMemoryNow();
        RefreshDiagnostics();
        SetStatus("Unloaded idle WebView2 instance and reclaimed memory.", isError: false);
    }

    [RelayCommand]
    private void RefreshDiagnostics()
    {
        var snap = _diagnostics.CaptureSnapshot();
        DiagnosticsSummary = $"Startup: {snap.StartupElapsedMs} ms  ·  RAM (Working Set): {snap.WorkingSetMb:F1} MB  ·  Managed Heap: {snap.ManagedHeapMb:F1} MB  ·  SQLite DB: {snap.DatabaseSizeMb:F2} MB";
    }

    [RelayCommand]
    private async Task SaveSignatureAsync()
    {
        await _mailStore.SaveSignatureAsync("default", DefaultSignature);
        SetStatus("Saved default email signature (automatically included in Compose & Replies).", isError: false);
    }

    [RelayCommand]
    private async Task AddFilterRuleAsync()
    {
        if (NewRuleMatchField != RuleMatchField.HasAttachments && string.IsNullOrWhiteSpace(NewRuleMatchValue))
        {
            SetStatus("Enter a keyword/text to match for this rule.", isError: true);
            return;
        }

        var rule = new MailFilterRule
        {
            Name = string.IsNullOrWhiteSpace(NewRuleName)
                ? $"{NewRuleMatchField}: {NewRuleMatchValue}"
                : NewRuleName.Trim(),
            IsEnabled = true,
            MatchField = NewRuleMatchField,
            MatchValue = NewRuleMatchValue.Trim(),
            ActionKind = NewRuleActionKind
        };

        await _mailStore.UpsertRuleAsync(rule);
        NewRuleName = string.Empty;
        NewRuleMatchValue = string.Empty;
        await RefreshAccountsAsync();
        SetStatus($"Added local mail rule \"{rule.Name}\".", isError: false);
    }

    [RelayCommand]
    private async Task DeleteFilterRuleAsync(MailFilterRule? rule)
    {
        if (rule is null)
        {
            return;
        }

        await _mailStore.DeleteRuleAsync(rule.Id);
        await RefreshAccountsAsync();
        SetStatus($"Deleted rule \"{rule.Name}\".", isError: false);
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

    private bool ValidateForm(string rawPassword, bool requirePassword, out string error)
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

        if (requirePassword && string.IsNullOrWhiteSpace(rawPassword))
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
