using System;
using System.Threading;
using System.Threading.Tasks;

namespace FloppyConsole;

// The configured reader and CLI simulation share the launcher's gate.
// Only an explicitly selected simulation folder uses a separate gate.
internal sealed class CartridgeSlot(string root, DriveAccess access,
    Func<Func<Task>, Task>? withMonitorStopped = null, Action? onCommitted = null,
    Func<string, uint>? checkVolume = null)
{
    public string Root { get; } = root;
    public bool IsPhysical => checkVolume is not null;

    public static CartridgeSlot Standalone(string root) =>
        new(root, new DriveAccess(new DriveProbe(new MonitorOptions(root, true, false))));

    public Task<Cartridge> ReadAsync(CancellationToken token) =>
        access.RunAsync(() => CartridgeFiles.Read(Root, checkVolume), token);

    public async Task<Cartridge> VerifyAsync(CancellationToken token, GogLibrary? gog = null)
    {
        var game = await ReadAsync(token);
        // Same second read as the launcher, with no route to a live dispatcher.
        await LaunchService.ValidateAsync(game, ReadAsync, token, gog);
        return game;
    }

    public Task<WritePlan> PrepareAsync(Cartridge game, CancellationToken token) =>
        access.RunAsync(() => CartridgeFiles.Prepare(Root, game, checkVolume), token);

    public async Task WriteAsync(WritePlan plan, CancellationToken token)
    {
        if (!string.Equals(plan.Root, System.IO.Path.TrimEndingDirectorySeparator(Root), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(UiText.Get("ChangedCartridge"));
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var writeToken = operation.Token;
        Task Commit() => access.RunAsync(() =>
        {
            CartridgeFiles.Write(plan, writeToken, onCommitted, checkVolume);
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
