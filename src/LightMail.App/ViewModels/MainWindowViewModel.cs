using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LightMail.App.Services;
using LightMail.Core.Models;
using LightMail.Core.Theming;

namespace LightMail.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IRecipient<ThemeAppliedMessage>
{
    public MailWorkspaceViewModel MailWorkspace { get; }
    public AppearanceStudioViewModel AppearanceStudio { get; }
    public AccountsViewModel Accounts { get; }

    [ObservableProperty] private NavigationSection _activeSection = NavigationSection.Mail;
    [ObservableProperty] private string _globalSearchQuery = string.Empty;
    [ObservableProperty] private SidebarMode _sidebarMode = SidebarMode.Expanded;
    [ObservableProperty] private bool _isCompactSidebar;

    public MainWindowViewModel(
        MailWorkspaceViewModel mailWorkspace,
        AppearanceStudioViewModel appearanceStudio,
        AccountsViewModel accounts,
        ThemeRuntimeEngine themeEngine)
    {
        MailWorkspace = mailWorkspace;
        AppearanceStudio = appearanceStudio;
        Accounts = accounts;

        ApplyThemeState(themeEngine.CurrentTheme);
        WeakReferenceMessenger.Default.Register(this);
    }

    public async Task InitializeAsync()
    {
        await AppearanceStudio.InitializeAsync();
        await Accounts.InitializeAsync();
        await MailWorkspace.InitializeAsync();
    }

    public void Receive(ThemeAppliedMessage message) => ApplyThemeState(message.Value);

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
}
