using System.Windows;
using LightMail.App.Services;
using LightMail.App.ViewModels;
using LightMail.Core.Contracts;
using LightMail.Infrastructure.Auth;
using LightMail.Infrastructure.Calendar;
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
        services.AddSingleton<IOAuthService, OAuthPkceService>();
        services.AddSingleton<IMailStore>(_ => new SqliteMailStore());
        services.AddSingleton<MailKitSyncService>();
        services.AddSingleton<IMailSyncService>(sp => sp.GetRequiredService<MailKitSyncService>());
        services.AddSingleton<IImapIdleService, ImapIdleMonitorService>();
        services.AddSingleton<ICloudCalendarContactsSyncService, CloudCalendarContactsSyncService>();

        // App Runtime Services
        services.AddSingleton<ThemeRuntimeEngine>();
        services.AddSingleton<IComposeWindowService, ComposeWindowService>();
        services.AddSingleton<TrayNotificationService>();
        services.AddSingleton<WindowsStartupService>();
        services.AddSingleton<DiagnosticsService>();

        // ViewModels
        services.AddTransient<ComposeViewModel>();
        services.AddSingleton<CommandPaletteViewModel>();
        services.AddSingleton<MailWorkspaceViewModel>();
        services.AddSingleton<AppearanceStudioViewModel>();
        services.AddSingleton<AccountsViewModel>();
        services.AddSingleton<CalendarViewModel>();
        services.AddSingleton<ContactsViewModel>();
        services.AddSingleton<MainWindowViewModel>();

        // Shell Window
        services.AddSingleton<MainWindow>();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var mainWindow = Services.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;

        var startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (startMinimized)
        {
            Services.GetRequiredService<TrayNotificationService>().HideToTray();
        }
        else
        {
            mainWindow.Show();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (Services.GetService<IImapIdleService>() is { } idleService)
        {
            _ = idleService.StopAsync();
        }

        Services.GetService<TrayNotificationService>()?.Dispose();
        base.OnExit(e);
    }
}
