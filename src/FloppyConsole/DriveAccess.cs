using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace FloppyConsole;

internal interface IDriveProbe
{
    bool IsReady();
    Cartridge ReadCartridge();
    string? ReadDescription();
}

internal sealed class DriveProbe(MonitorOptions options) : IDriveProbe
{
    public bool IsReady()
    {
        if (options.IsSimulation) return Directory.Exists(options.Root);
        var drive = new DriveInfo(options.Root);
        return drive.DriveType == DriveType.Removable && drive.IsReady;
    }

    public Cartridge ReadCartridge() => Cartridge.Read(options.Root);
    public string? ReadDescription() => options.IsSimulation ? null : DriveMedia.ReadDescription(options.Root);
}

// One outstanding synchronous I/O operation per monitored drive, shared by
// polling and launch validation. A timeout/cancellation stops waiting, not I/O.
// Keep the gate until the actual operation finishes; never pile up blocked workers.
internal sealed class DriveAccess(IDriveProbe probe, TimeSpan? timeout = null)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(10);

    public Task<bool> IsReadyAsync(CancellationToken token) => RunAsync(probe.IsReady, token);
    public Task<Cartridge> ReadCartridgeAsync(CancellationToken token) => RunAsync(probe.ReadCartridge, token);
    public Task<string?> ReadDescriptionAsync(CancellationToken token) => RunAsync(probe.ReadDescription, token);

    private async Task<T> RunAsync<T>(Func<T> operation, CancellationToken token)
    {
        long started = Stopwatch.GetTimestamp();
        if (!await _gate.WaitAsync(_timeout, token).ConfigureAwait(false))
            throw new TimeoutException("Il lettore è ancora occupato da una precedente operazione.");

        // Do not pass the token to Task.Run: even a canceled queued task must release the gate.
        var worker = Task.Run(() =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                if (Stopwatch.GetElapsedTime(started) >= _timeout)
                    throw new TimeoutException("Tempo massimo di attesa del lettore superato.");
                return operation();
            }
            finally { _gate.Release(); }
        });

        // Observe late failures even if the caller has already timed out or paused.
        _ = worker.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        TimeSpan remaining = _timeout - Stopwatch.GetElapsedTime(started);
        try
        {
            return await worker.WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, token).ConfigureAwait(false);
        }
        catch (TimeoutException ex)
        {
            throw new TimeoutException("Tempo massimo di attesa del lettore superato.", ex);
        }
    }
}
