using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using LightMail.Core.Contracts;
using LightMail.Core.Models;
using MailKit;
using DomainMailStore = LightMail.Core.Contracts.IMailStore;

namespace LightMail.Infrastructure.Mail;

public sealed class ImapIdleMonitorService : IImapIdleService
{
    private static readonly TimeSpan IdleRenewInterval = TimeSpan.FromMinutes(9);

    private readonly DomainMailStore _mailStore;
    private readonly MailKitSyncService _syncService;
    private readonly ConcurrentDictionary<string, Task> _workerTasks = new();
    private CancellationTokenSource? _serviceCts;
    private int _activeConnections;

    public event EventHandler<NewMailArrivedEventArgs>? NewMailArrived;

    public int ActiveConnectionCount => Volatile.Read(ref _activeConnections);

    public ImapIdleMonitorService(DomainMailStore mailStore, MailKitSyncService syncService)
    {
        _mailStore = mailStore;
        _syncService = syncService;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
    }

    public async Task StartAsync(CancellationToken ct = default)
    {
        await StopAsync();

        _serviceCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var accounts = await _mailStore.GetAccountsAsync(_serviceCts.Token);

        foreach (var account in accounts.Where(a => a.IsEnabled && !string.IsNullOrWhiteSpace(a.EncryptedSecret)))
        {
            var token = _serviceCts.Token;
            _workerTasks[account.Id] = Task.Run(() => MonitorAccountLoopAsync(account, token), token);
        }
    }

    public async Task StopAsync()
    {
        var cts = _serviceCts;
        _serviceCts = null;
        if (cts is not null)
        {
            await cts.CancelAsync();
            cts.Dispose();
        }

        if (_workerTasks.Count > 0)
        {
            try
            {
                await Task.WhenAll(_workerTasks.Values).WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch
            {
                // Best-effort graceful stop on shutdown.
            }

            _workerTasks.Clear();
        }

        Interlocked.Exchange(ref _activeConnections, 0);
    }

    public Task RestartAsync(CancellationToken ct = default) => StartAsync(ct);

    private async Task MonitorAccountLoopAsync(AccountEntity account, CancellationToken ct)
    {
        var backoffSeconds = 5;

        while (!ct.IsCancellationRequested)
        {
            var connected = false;
            try
            {
                using var imap = await _syncService.ConnectImapAsync(account, 30_000, ct);
                connected = true;
                Interlocked.Increment(ref _activeConnections);
                backoffSeconds = 5;

                await imap.Inbox.OpenAsync(FolderAccess.ReadOnly, ct);
                var lastKnownCount = imap.Inbox.Count;

                while (!ct.IsCancellationRequested && imap.IsConnected)
                {
                    using var doneCts = new CancellationTokenSource(IdleRenewInterval);
                    var countChanged = false;

                    void OnCountChanged(object? sender, EventArgs e)
                    {
                        if (imap.Inbox.Count > lastKnownCount)
                        {
                            countChanged = true;
                            try { doneCts.Cancel(); } catch { }
                        }
                    }

                    imap.Inbox.CountChanged += OnCountChanged;
                    try
                    {
                        await imap.IdleAsync(doneCts.Token, ct);
                    }
                    catch (NotSupportedException)
                    {
                        // Server does not advertise RFC 2177 IDLE: gracefully poll every 2 minutes.
                        await Task.Delay(TimeSpan.FromMinutes(2), ct);
                        await imap.NoOpAsync(ct);
                        countChanged = imap.Inbox.Count > lastKnownCount;
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        // Normal wake from doneCts (new message arrived or 9-min renew).
                    }
                    finally
                    {
                        imap.Inbox.CountChanged -= OnCountChanged;
                    }

                    if (countChanged && !ct.IsCancellationRequested)
                    {
                        lastKnownCount = imap.Inbox.Count;
                        var added = await _syncService.SyncAccountAsync(account.Id, progress: null, ct);
                        if (added > 0)
                        {
                            var latest = (await _mailStore.QueryMessagesAsync(
                                virtualKind: FolderKind.UnifiedInbox,
                                limit: 1,
                                ct: ct)).FirstOrDefault(m => m.AccountId == account.Id);

                            NewMailArrived?.Invoke(this, new NewMailArrivedEventArgs(
                                account.Id,
                                account.DisplayName,
                                added,
                                latest));
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                // Transient socket/network error: exponential backoff before reconnect.
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                backoffSeconds = Math.Min(backoffSeconds * 2, 60);
            }
            finally
            {
                if (connected)
                {
                    Interlocked.Decrement(ref _activeConnections);
                }
            }
        }
    }

    private void OnNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (e.IsAvailable && _serviceCts is not null && !_serviceCts.IsCancellationRequested)
        {
            _ = RestartAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
        await StopAsync();
    }
}
