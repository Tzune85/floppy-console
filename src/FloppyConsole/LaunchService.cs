using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FloppyConsole;

internal interface ILauncher
{
    void Launch(ProcessStartInfo target);
}

internal sealed class GameLauncher : ILauncher
{
    public void Launch(ProcessStartInfo target)
    {
        using var process = Process.Start(target);
    }
}

internal sealed class LaunchService(DriveAccess access, ILauncher launcher, MonitorOptions options, GogLibrary? gog = null)
{
    internal static async Task<ProcessStartInfo> ValidateAsync(Cartridge expected,
        Func<CancellationToken, Task<Cartridge>> read, CancellationToken token, GogLibrary? gog = null)
    {
        token.ThrowIfCancellationRequested();
        expected.Validate();
        if (await read(token).ConfigureAwait(false) != expected)
            throw new InvalidDataException(UiText.Get("ChangedCartridge"));
        token.ThrowIfCancellationRequested();
        if (!expected.IsGog) return new ProcessStartInfo(expected.LaunchTarget) { UseShellExecute = true };
        var target = await Task.Run(() => (gog ?? new GogLibrary()).Resolve(expected.AppId), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return target;
    }

    public async Task RequestAsync(Cartridge expected, CancellationToken token)
    {
        var target = await ValidateAsync(expected, access.ReadCartridgeAsync, token, gog).ConfigureAwait(false);
        // Cancellation is honored until dispatch, never after the irreversible request.
        // A timed-out manifest read cannot launch anything in the background.
        await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            if (options.Live) launcher.Launch(target);
        }).ConfigureAwait(false);
    }
}
