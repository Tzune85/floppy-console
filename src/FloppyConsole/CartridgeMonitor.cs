using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FloppyConsole;

internal enum DriveState { Waiting, Reading, Ready, DiskError, ReaderError }

internal sealed record DriveUpdate(DriveState State, string Status, string? Message = null,
    Cartridge? Ready = null, string? MediaDescription = null)
{
    public bool IsDiskReadError => State == DriveState.DiskError;
}

internal sealed class CartridgeMonitor(MonitorOptions options, Action<DriveUpdate> report)
{
    // Pausing the worker does not count as ejecting a cartridge.
    public bool Handled { get; private set; }

    public async Task RunAsync(CancellationToken token)
    {
        // One attempt per insertion; reset only after two consecutive absent probes.
        int absentCount = 0;
        bool waitingReported = false;
        while (!token.IsCancellationRequested)
        {
            try
            {
                bool ready = options.IsSimulation ? Directory.Exists(options.Root) : DriveReady();
                if (!ready)
                {
                    absentCount = Math.Min(2, absentCount + 1);
                    if (absentCount == 2)
                    {
                        if (Handled) report(new(DriveState.Waiting, "CARTUCCIA ESPULSA", "Rimozione rilevata."));
                        Handled = false;
                    }
                    if (!Handled && !waitingReported)
                    {
                        report(new(DriveState.Waiting, "Inserisci un floppy"));
                        waitingReported = true;
                    }
                }
                else
                {
                    absentCount = 0;
                    waitingReported = false;
                    if (!Handled)
                    {
                        Handled = true;
                        report(new(DriveState.Reading, "LETTURA CARTUCCIA", "Supporto rilevato."));
                        var media = options.IsSimulation ? null : DriveMedia.ReadDescription(options.Root);
                        try
                        {
                            var cartridge = Cartridge.Read(options.Root);
                            token.ThrowIfCancellationRequested();
                            report(new(DriveState.Ready, cartridge.Title!, "Cartuccia pronta. Premi Avvia per giocare.", cartridge, media));
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            report(new(DriveState.DiskError, "DISK READ ERROR", ex.Message + " — espellere e reinserire per riprovare.", MediaDescription: media));
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                report(new(DriveState.ReaderError, "ERRORE LETTORE", ex.Message));
            }
            await Task.Delay(TimeSpan.FromSeconds(options.IsSimulation ? 1 : 5), token).ConfigureAwait(false);
        }
    }

    private bool DriveReady()
    {
        var drive = new DriveInfo(options.Root);
        // Do not probe a fixed or network drive as a physical floppy.
        return drive.DriveType == DriveType.Removable && drive.IsReady;
    }
}
