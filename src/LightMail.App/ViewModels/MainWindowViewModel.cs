using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LightMail.App.Services;
using LightMail.Core.Models;
using LightMail.Core.Theming;

namespace LightMail.App.ViewModels;

public sealed partial class MainWindowViewModel :
    ObservableObject,
    IRecipient<ThemeAppliedMessage>,
    IRecipient<AddCalendarEventMessage>,
    IRecipient<NavigateSectionMessage>
{
    public MailWorkspaceViewModel MailWorkspace { get; }
    public AppearanceStudioViewModel AppearanceStudio { get; }
    public AccountsViewModel Accounts { get; }
    public CalendarViewModel Calendar { get; }
    public ContactsViewModel Contacts { get; }
    public CommandPaletteViewModel CommandPalette { get; }

    [ObservableProperty] private NavigationSection _activeSection = NavigationSection.Mail;
    [ObservableProperty] private string _globalSearchQuery = string.Empty;
    [ObservableProperty] private SidebarMode _sidebarMode = SidebarMode.Expanded;
    [ObservableProperty] private bool _isCompactSidebar;

    public MainWindowViewModel(
        MailWorkspaceViewModel mailWorkspace,
        AppearanceStudioViewModel appearanceStudio,
        AccountsViewModel accounts,
        CalendarViewModel calendar,
        ContactsViewModel contacts,
        CommandPaletteViewModel commandPalette,
        ThemeRuntimeEngine themeEngine)
    {
        MailWorkspace = mailWorkspace;
        AppearanceStudio = appearanceStudio;
        Accounts = accounts;
        Calendar = calendar;
        Contacts = contacts;
        CommandPalette = commandPalette;

        ApplyThemeState(themeEngine.CurrentTheme);
        WeakReferenceMessenger.Default.Register<ThemeAppliedMessage>(this);
        WeakReferenceMessenger.Default.Register<AddCalendarEventMessage>(this);
        WeakReferenceMessenger.Default.Register<NavigateSectionMessage>(this);
    }

    public async Task InitializeAsync()
    {
        await AppearanceStudio.InitializeAsync();
        await Accounts.InitializeAsync();
        await MailWorkspace.InitializeAsync();
        await Calendar.InitializeAsync();
        await Contacts.InitializeAsync();
    }

    public void Receive(ThemeAppliedMessage message) => ApplyThemeState(message.Value);

    public void Receive(AddCalendarEventMessage message)
    {
        ActiveSection = NavigationSection.Calendar;
        _ = Calendar.AddImportedEventAsync(message.Value);
    }

    public void Receive(NavigateSectionMessage message)
    {
        ActiveSection = message.Value;
    }

    private void ApplyThemeState(ThemePackage theme)
    {
        SidebarMode = theme.Layout.SidebarMode;
        IsCompactSidebar = theme.Layout.SidebarMode == SidebarMode.CompactRail;
    }

    partial void OnGlobalSearchQueryChanged(string value)
    {
        MailWorkspace.SearchQuery = value;
        if (!string.IsNullOrWhiteSpace(value) && ActiveSection != NavigationSection.Mail)
        {
            ActiveSection = NavigationSection.Mail;
        }
    }

    [RelayCommand]
    private void NavigateTo(NavigationSection section) => ActiveSection = section;

    [RelayCommand]
    private void ToggleSidebarMode()
    {
        AppearanceStudio.SidebarMode = AppearanceStudio.SidebarMode == SidebarMode.Expanded
            ? SidebarMode.CompactRail
            : SidebarMode.Expanded;
    }

    [RelayCommand]
    private void ToggleQuickLightDark()
    {
        var presets = AppearanceStudio.BuiltInPresets;
        var targetId = AppearanceStudio.BaseTheme == BaseThemeMode.Dark
            ? "win11-mica-light"
            : "win11-mica-dark";
        var target = presets.FirstOrDefault(p => p.Metadata.Id == targetId);
        if (target is not null)
        {
            AppearanceStudio.SelectPresetCommand.Execute(target);
        }
    }

    [RelayCommand]
    private void ToggleCommandPalette()
    {
        if (CommandPalette.IsOpen)
        {
            CommandPalette.Close();
            return;
        }

        var items = new List<CommandPaletteItem>
        {
            new("Compose New Mail", "Action", "Open the Compose window", "C", () => MailWorkspace.ComposeNewCommand.Execute(null)),
            new("Sync All Accounts", "Action", "Fetch latest mail via IMAP", "", () => MailWorkspace.SyncNowCommand.Execute(null)),
            new("Toggle Light / Dark Theme", "Theme", "Switch between Windows 11 Mica Dark & Light", "", () => ToggleQuickLightDark()),
            new("Toggle Compact Sidebar", "Layout", "Collapse or expand the left navigation rail", "", () => ToggleSidebarMode()),
            new("Open Appearance Studio", "Navigate", "Customize colors, custom header, layout & share themes", "", () => ActiveSection = NavigationSection.Appearance),
            new("Open Accounts & Sync", "Navigate", "Manage IMAP/SMTP, OAuth2, rules, signatures & tray", "", () => ActiveSection = NavigationSection.Settings),
            new("Go to Mail", "Navigate", "Switch to the 3-pane Mail workspace", "", () => ActiveSection = NavigationSection.Mail),
            new("Go to Calendar", "Navigate", "Switch to Calendar view", "", () => ActiveSection = NavigationSection.Calendar),
            new("Go to Contacts", "Navigate", "Switch to Contacts directory", "", () => ActiveSection = NavigationSection.Contacts),
            new("Reclaim WebView2 Memory", "System", "Unload idle HTML renderer to minimize RAM", "", () => Accounts.ReclaimMemoryNowCommand.Execute(null))
        };

        foreach (var folder in MailWorkspace.Folders)
        {
            var targetFolder = folder;
            items.Add(new CommandPaletteItem(
                $"Folder: {targetFolder.Name}",
                "Folder",
                $"{targetFolder.UnreadCount} unread",
                string.Empty,
                () =>
                {
                    ActiveSection = NavigationSection.Mail;
                    MailWorkspace.SelectedFolder = targetFolder;
                }));
        }

        foreach (var theme in AppearanceStudio.BuiltInPresets.Concat(AppearanceStudio.SavedUserThemes))
        {
            var targetTheme = theme;
            items.Add(new CommandPaletteItem(
                $"Theme: {targetTheme.Metadata.Name}",
                "Theme",
                targetTheme.Metadata.Description,
                string.Empty,
                () => AppearanceStudio.SelectPresetCommand.Execute(targetTheme)));
        }

        CommandPalette.Open(items, query => () =>
        {
            ActiveSection = NavigationSection.Mail;
            GlobalSearchQuery = query;
        });
    }
}
