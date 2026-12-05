using System.Diagnostics;
using System.IO;

namespace LightMail.App.Services;

public sealed record AppPerformanceSnapshot(
    long StartupElapsedMs,
    double WorkingSetMb,
    double ManagedHeapMb,
    double DatabaseSizeMb);

public sealed class DiagnosticsService
{
    private static readonly Stopwatch StartupTimer = Stopwatch.StartNew();
    private long _recordedStartupMs;

    public void MarkStartupCompleted()
    {
        if (_recordedStartupMs == 0)
        {
            _recordedStartupMs = StartupTimer.ElapsedMilliseconds;
        }
    }

    public AppPerformanceSnapshot CaptureSnapshot()
    {
        using var proc = Process.GetCurrentProcess();
        var workingSetMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1);
        var managedMb = Math.Round(GC.GetTotalMemory(forceFullCollection: false) / (1024.0 * 1024.0), 1);

        var dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LightMail",
            "lightmail.db");
        var dbSizeMb = File.Exists(dbPath)
            ? Math.Round(new FileInfo(dbPath).Length / (1024.0 * 1024.0), 2)
            : 0.0;

        return new AppPerformanceSnapshot(
            _recordedStartupMs > 0 ? _recordedStartupMs : StartupTimer.ElapsedMilliseconds,
            workingSetMb,
            managedMb,
            dbSizeMb);
    }
}
