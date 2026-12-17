using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FloppyConsole;

internal interface ILauncher
{
    void Launch(Cartridge cartridge);
}

internal sealed class SteamLauncher : ILauncher
{
    public void Launch(Cartridge cartridge)
    {
        using var process = Process.Start(new ProcessStartInfo(cartridge.LaunchUri) { UseShellExecute = true });
    }
}

internal sealed class LaunchService(DriveAccess access, ILauncher launcher, MonitorOptions options)
{
    internal static async Task ValidateAsync(Cartridge expected,
        Func<CancellationToken, Task<Cartridge>> read, CancellationToken token)
    {
        if (await read(token).ConfigureAwait(false) != expected)
            throw new InvalidDataException(UiText.Get("ChangedCartridge"));
        token.ThrowIfCancellationRequested();
    }

    public async Task RequestAsync(Cartridge expected, CancellationToken token)
    {
        await ValidateAsync(expected, access.ReadCartridgeAsync, token).ConfigureAwait(false);
        // Cancellation is honored until dispatch, never after the irreversible request.
        // A timed-out manifest read cannot launch anything in the background.
        await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            if (options.Live) launcher.Launch(expected);
        }).ConfigureAwait(false);
    }
}
