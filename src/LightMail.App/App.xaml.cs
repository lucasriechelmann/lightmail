using System.Windows;
using LightMail.App.Services;
using LightMail.App.ViewModels;
using LightMail.Core.Contracts;
using LightMail.Infrastructure.Mail;
using LightMail.Infrastructure.SampleData;
using LightMail.Infrastructure.Security;
using LightMail.Infrastructure.Storage;
using LightMail.Infrastructure.Theming;
using Microsoft.Extensions.DependencyInjection;

namespace LightMail.App;

public partial class App : Application
{
    public IServiceProvider Services { get; }

    public App()
    {
        var services = new ServiceCollection();
        ConfigureServices(services);
        Services = services.BuildServiceProvider();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        // Core & Infrastructure
        services.AddSingleton<IThemePackageService>(_ => new ThemePackageService());
        services.AddSingleton<ISampleMailService, SampleMailService>();
        services.AddSingleton<ISecretProtector, DpapiSecretProtector>();
        services.AddSingleton<IMailStore>(_ => new SqliteMailStore());
        services.AddSingleton<IMailSyncService, MailKitSyncService>();

        // App Runtime Services
        services.AddSingleton<ThemeRuntimeEngine>();
        services.AddSingleton<IComposeWindowService, ComposeWindowService>();

        // ViewModels
        services.AddTransient<ComposeViewModel>();
        services.AddSingleton<MailWorkspaceViewModel>();
        services.AddSingleton<AppearanceStudioViewModel>();
        services.AddSingleton<AccountsViewModel>();
        services.AddSingleton<MainWindowViewModel>();

        // Shell Window
        services.AddSingleton<MainWindow>();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var mainWindow = Services.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
