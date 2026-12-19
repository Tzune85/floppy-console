using System;
using System.Threading;
using System.Threading.Tasks;

namespace FloppyConsole;

// A standalone folder has its own gate. The CLI simulation shares the
// launcher's gate and stops its monitor only during a confirmed write.
internal sealed class SimulatedSlot(string root, DriveAccess access,
    Func<Func<Task>, Task>? withMonitorStopped = null, Action? onCommitted = null)
{
    public string Root { get; } = root;

    public static SimulatedSlot Standalone(string root) =>
        new(root, new DriveAccess(new DriveProbe(new MonitorOptions(root, true, false))));

    public Task<Cartridge> ReadAsync(CancellationToken token) =>
        access.RunAsync(() => FolderCartridges.Read(Root), token);

    public async Task<Cartridge> VerifyAsync(CancellationToken token)
    {
        var game = await ReadAsync(token);
        // Same second read as the launcher, with no route to a live dispatcher.
        await LaunchService.ValidateAsync(game, ReadAsync, token);
        return game;
    }

    public Task<WritePlan> PrepareAsync(Cartridge game, CancellationToken token) =>
        access.RunAsync(() => FolderCartridges.Prepare(Root, game), token);

    public async Task WriteAsync(WritePlan plan, CancellationToken token)
    {
        if (!string.Equals(plan.Root, System.IO.Path.TrimEndingDirectorySeparator(Root), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(UiText.Get("ChangedCartridge"));
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var writeToken = operation.Token;
        Task Commit() => access.RunAsync(() =>
        {
            FolderCartridges.Write(plan, writeToken, onCommitted);
            return true;
        }, writeToken);
        try
        {
            if (withMonitorStopped is null) await Commit();
            else await withMonitorStopped(Commit);
        }
        catch (TimeoutException ex)
        {
            throw new TimeoutException(UiText.Get("WriteTimeout"), ex);
        }
        finally { operation.Cancel(); }
    }
}
