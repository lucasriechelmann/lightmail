using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightMail.App.Services;
using LightMail.Core.Calendar;
using LightMail.Core.Contracts;
using LightMail.Core.Models;
using Microsoft.Win32;

namespace LightMail.App.ViewModels;

public sealed partial class ContactsViewModel : ObservableObject
{
    private readonly IMailStore _mailStore;
    private readonly IComposeWindowService _composeWindowService;
    private readonly ICloudCalendarContactsSyncService _cloudSync;

    public ObservableCollection<ContactEntity> Contacts { get; } = [];

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private bool _favoritesOnly;
    [ObservableProperty] private ContactEntity? _selectedContact;

    // Editor fields
    [ObservableProperty] private string _editingId = string.Empty;
    [ObservableProperty] private string _displayName = string.Empty;
    [ObservableProperty] private string _emailAddress = string.Empty;
    [ObservableProperty] private string _phoneNumber = string.Empty;
    [ObservableProperty] private string _company = string.Empty;
    [ObservableProperty] private string _jobTitle = string.Empty;
    [ObservableProperty] private string _notes = string.Empty;
    [ObservableProperty] private string _avatarAccentHex = "#4CC2FF";
    [ObservableProperty] private bool _isFavorite;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public ContactsViewModel(
        IMailStore mailStore,
        IComposeWindowService composeWindowService,
        ICloudCalendarContactsSyncService cloudSync)
    {
        _mailStore = mailStore;
        _composeWindowService = composeWindowService;
        _cloudSync = cloudSync;
    }

    [RelayCommand]
    private async Task SyncCloudContactsAsync()
    {
        StatusMessage = "Syncing contacts from Google People & Microsoft Graph...";
        var result = await _cloudSync.SyncAllOAuthAccountsAsync();
        await RefreshContactsAsync();
        StatusMessage = result.Message;
    }

    [RelayCommand]
    private async Task ImportVCardAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import vCard (.vcf) Contacts",
            Filter = "vCard Files (*.vcf)|*.vcf|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true) return;
        var parsed = VCardParser.Parse(await File.ReadAllTextAsync(dialog.FileName));
        foreach (var contact in parsed)
        {
            await _mailStore.UpsertContactAsync(contact);
        }

        await RefreshContactsAsync();
        StatusMessage = $"Imported {parsed.Count} contact(s) from {Path.GetFileName(dialog.FileName)}.";
    }

    public async Task InitializeAsync()
    {
        await _mailStore.InitializeAsync();
        var existing = await _mailStore.GetContactsAsync();
        if (existing.Count == 0)
        {
            await SeedStarterContactsAsync();
        }

        await RefreshContactsAsync();
    }

    private async Task SeedStarterContactsAsync()
    {
        await _mailStore.UpsertContactAsync(new ContactEntity
        {
            DisplayName = "Elena Vance",
            EmailAddress = "elena.vance@contoso.dev",
            Company = "Contoso Engineering",
            JobTitle = "Principal Product Designer",
            AvatarAccentHex = "#4CC2FF",
            IsFavorite = true,
            Notes = "Design lead for Windows 11 Fluent Craft."
        });

        await _mailStore.UpsertContactAsync(new ContactEntity
        {
            DisplayName = "Marcus Chen",
            EmailAddress = "m.chen@contoso.dev",
            Company = "Contoso Engineering",
            JobTitle = "Staff Systems Engineer",
            AvatarAccentHex = "#818CF8",
            IsFavorite = true,
            Notes = "SQLite FTS5 and IMAP sync reviewer."
        });

        await _mailStore.UpsertContactAsync(new ContactEntity
        {
            DisplayName = "Sofia Almeida",
            EmailAddress = "sofia.almeida@gmail.com",
            Company = "Independent",
            JobTitle = "Frontend Architect",
            AvatarAccentHex = "#34D399",
            IsFavorite = false,
            Notes = "Loves sharing Midnight OLED LightMail themes."
        });
    }

    partial void OnSearchQueryChanged(string value) => _ = RefreshContactsAsync();
    partial void OnFavoritesOnlyChanged(bool value) => _ = RefreshContactsAsync();

    partial void OnSelectedContactChanged(ContactEntity? value)
    {
        if (value is null)
        {
            return;
        }

        EditingId = value.Id;
        DisplayName = value.DisplayName;
        EmailAddress = value.EmailAddress;
        PhoneNumber = value.PhoneNumber;
        Company = value.Company;
        JobTitle = value.JobTitle;
        Notes = value.Notes;
        AvatarAccentHex = value.AvatarAccentHex;
        IsFavorite = value.IsFavorite;
    }

    public async Task RefreshContactsAsync()
    {
        var items = await _mailStore.GetContactsAsync(SearchQuery);
        if (FavoritesOnly)
        {
            items = items.Where(c => c.IsFavorite).ToList();
        }

        var prevId = SelectedContact?.Id;
        Contacts.Clear();
        foreach (var c in items)
        {
            Contacts.Add(c);
        }

        SelectedContact = Contacts.FirstOrDefault(c => c.Id == prevId) ?? Contacts.FirstOrDefault();
    }

    [RelayCommand]
    private void NewContact()
    {
        SelectedContact = null;
        EditingId = $"cnt-{Guid.NewGuid():N}"[..12];
        DisplayName = string.Empty;
        EmailAddress = string.Empty;
        PhoneNumber = string.Empty;
        Company = string.Empty;
        JobTitle = string.Empty;
        Notes = string.Empty;
        AvatarAccentHex = "#4CC2FF";
        IsFavorite = false;
        StatusMessage = "Creating a new contact.";
    }

    [RelayCommand]
    private async Task SaveContactAsync()
    {
        if (string.IsNullOrWhiteSpace(EmailAddress) || !EmailAddress.Contains('@'))
        {
            StatusMessage = "Please enter a valid email address.";
            return;
        }

        var contact = new ContactEntity
        {
            Id = string.IsNullOrWhiteSpace(EditingId) ? $"cnt-{Guid.NewGuid():N}"[..12] : EditingId,
            DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? EmailAddress.Trim() : DisplayName.Trim(),
            EmailAddress = EmailAddress.Trim(),
            PhoneNumber = PhoneNumber.Trim(),
            Company = Company.Trim(),
            JobTitle = JobTitle.Trim(),
            Notes = Notes.Trim(),
            AvatarAccentHex = string.IsNullOrWhiteSpace(AvatarAccentHex) ? "#4CC2FF" : AvatarAccentHex.Trim(),
            IsFavorite = IsFavorite
        };

        await _mailStore.UpsertContactAsync(contact);
        await RefreshContactsAsync();
        SelectedContact = Contacts.FirstOrDefault(c => string.Equals(c.EmailAddress, contact.EmailAddress, StringComparison.OrdinalIgnoreCase));
        StatusMessage = $"Saved contact \"{contact.DisplayName}\".";
    }

    [RelayCommand]
    private async Task DeleteContactAsync(ContactEntity? contact)
    {
        var target = contact ?? SelectedContact;
        if (target is null)
        {
            return;
        }

        await _mailStore.DeleteContactAsync(target.Id);
        await RefreshContactsAsync();
        StatusMessage = $"Deleted contact \"{target.DisplayName}\".";
    }

    [RelayCommand]
    private Task EmailSelectedContactAsync(ContactEntity? contact)
    {
        var target = contact ?? SelectedContact;
        return target is null
            ? Task.CompletedTask
            : _composeWindowService.OpenComposeToRecipientAsync(target.EmailAddress);
    }
}
