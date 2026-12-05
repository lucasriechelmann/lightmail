using System.Drawing;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using LightMail.Core.Models;
using WinForms = System.Windows.Forms;

namespace LightMail.App.Services;

public sealed class ReclaimWebViewMemoryMessage() : ValueChangedMessage<bool>(true);

public sealed class TrayNotificationService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly DispatcherTimer _memoryReclaimTimer;
    private Window? _mainWindow;
    private bool _isExplicitExit;

    public bool MinimizeToTrayOnClose { get; set; } = true;

    public event EventHandler? SyncNowRequested;
    public event EventHandler? ComposeRequested;

    public TrayNotificationService()
    {
        _notifyIcon = new WinForms.NotifyIcon
        {
            Text = "LightMail — Lightweight Windows 11 Mail",
            Icon = CreateAppTrayIcon(),
            Visible = true
        };

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Open LightMail", null, (_, _) => RestoreMainWindow());
        menu.Items.Add("New Mail", null, (_, _) =>
        {
            RestoreMainWindow();
            ComposeRequested?.Invoke(this, EventArgs.Empty);
        });
        menu.Items.Add("Sync Now", null, (_, _) => SyncNowRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Quit LightMail", null, (_, _) => ExitApplication());

        _notifyIcon.ContextMenuStrip = menu;
        _notifyIcon.DoubleClick += (_, _) => RestoreMainWindow();
        _notifyIcon.BalloonTipClicked += (_, _) => RestoreMainWindow();

        _memoryReclaimTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(2)
        };
        _memoryReclaimTimer.Tick += (_, _) =>
        {
            _memoryReclaimTimer.Stop();
            ReclaimIdleMemoryNow();
        };
    }

    public void AttachWindow(Window mainWindow)
    {
        _mainWindow = mainWindow;
    }

    public bool HandleWindowClosing()
    {
        if (_isExplicitExit || !MinimizeToTrayOnClose || _mainWindow is null)
        {
            return false;
        }

        HideToTray();
        return true;
    }

    public void HideToTray()
    {
        if (_mainWindow is null)
        {
            return;
        }

        _mainWindow.Hide();
        _memoryReclaimTimer.Stop();
        _memoryReclaimTimer.Start();
    }

    public void RestoreMainWindow()
    {
        _memoryReclaimTimer.Stop();
        if (_mainWindow is null)
        {
            return;
        }

        _mainWindow.Dispatcher.Invoke(() =>
        {
            _mainWindow.Show();
            if (_mainWindow.WindowState == WindowState.Minimized)
            {
                _mainWindow.WindowState = WindowState.Normal;
            }

            _mainWindow.Activate();
        });
    }

    public void ShowNewMailToast(NewMailArrivedEventArgs args)
    {
        var title = args.NewMessageCount == 1 && args.LatestMessage is not null
            ? $"New mail from {args.LatestMessage.SenderName}"
            : $"{args.NewMessageCount} new messages ({args.AccountDisplayName})";

        var body = args.LatestMessage is not null
            ? $"{args.LatestMessage.Subject}\n{args.LatestMessage.PreviewSnippet}"
            : $"Synced {args.NewMessageCount} new message(s).";

        _notifyIcon.ShowBalloonTip(5000, title, body, WinForms.ToolTipIcon.None);
    }

    public void ShowInfoToast(string title, string message)
    {
        _notifyIcon.ShowBalloonTip(4000, title, message, WinForms.ToolTipIcon.None);
    }

    public void ReclaimIdleMemoryNow()
    {
        WeakReferenceMessenger.Default.Send(new ReclaimWebViewMemoryMessage());
        GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
    }

    public void ExitApplication()
    {
        _isExplicitExit = true;
        _memoryReclaimTimer.Stop();
        _notifyIcon.Visible = false;
        Application.Current.Dispatcher.Invoke(() => Application.Current.Shutdown());
    }

    private static Icon CreateAppTrayIcon()
    {
        try
        {
            var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/lightmail.ico", UriKind.Absolute));
            if (res?.Stream is not null)
            {
                using var stream = res.Stream;
                return new Icon(stream, new System.Drawing.Size(32, 32));
            }
        }
        catch
        {
            // Fall back to procedural icon if resource cannot be loaded.
        }

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bgBrush = new SolidBrush(Color.FromArgb(255, 76, 194, 255));
            g.FillEllipse(bgBrush, 1, 1, 30, 30);

            using var pen = new Pen(Color.FromArgb(255, 10, 13, 18), 2.2f);
            g.DrawRectangle(pen, 7, 10, 18, 12);
            g.DrawLine(pen, 7, 10, 16, 17);
            g.DrawLine(pen, 25, 10, 16, 17);
        }

        var hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        _memoryReclaimTimer.Stop();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
