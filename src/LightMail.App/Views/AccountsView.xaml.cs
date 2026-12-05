using System.Windows;
using System.Windows.Controls;
using LightMail.App.ViewModels;

namespace LightMail.App.Views;

public partial class AccountsView : UserControl
{
    public AccountsView()
    {
        InitializeComponent();
    }

    private async void OnTestConnectionClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is AccountsViewModel vm)
        {
            await vm.TestConnectionAsync(AccountPasswordBox.Password);
        }
    }

    private async void OnSaveAndSyncClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is AccountsViewModel vm)
        {
            var password = AccountPasswordBox.Password;
            await vm.SaveAndSyncAccountAsync(password);
            if (!vm.StatusIsError)
            {
                AccountPasswordBox.Clear();
            }
        }
    }
}
