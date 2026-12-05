using System.Windows;
using LightMail.App.ViewModels;
using LightMail.App.Views;
using LightMail.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace LightMail.App.Services;

public interface IComposeWindowService
{
    Task OpenComposeAsync(ComposeMode mode, MailMessageItem? sourceMessage = null);
}

public sealed class ComposeWindowService : IComposeWindowService
{
    private readonly IServiceProvider _services;

    public ComposeWindowService(IServiceProvider services)
    {
        _services = services;
    }

    public async Task OpenComposeAsync(ComposeMode mode, MailMessageItem? sourceMessage = null)
    {
        var vm = _services.GetRequiredService<ComposeViewModel>();
        await vm.InitializeAsync(mode, sourceMessage);

        var window = new ComposeWindow(vm)
        {
            Owner = Application.Current.MainWindow
        };
        window.Show();
    }
}
