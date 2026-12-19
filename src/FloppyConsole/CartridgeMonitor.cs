using System;
using System.Threading;
using System.Threading.Tasks;

namespace FloppyConsole;

internal enum DriveState { Waiting, Reading, Ready, DiskError, ReaderError, Ejected }

internal sealed record DriveUpdate(DriveState State, string Status, string? Message = null,
    Cartridge? Ready = null, string? MediaDescription = null, bool NewInsertion = false)
{
    public bool IsDiskReadError => State == DriveState.DiskError;
}

internal sealed class CartridgeMonitor
{
    private readonly DriveAccess _access;
    private readonly Action<DriveUpdate> _report;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _clock;
    private volatile bool _handled;
    private int _absentCount;
    private bool _waitingReported;
    private string? _lastReaderError;

    public CartridgeMonitor(MonitorOptions options, Action<DriveUpdate> report,
        DriveAccess? access = null, TimeSpan? interval = null, TimeProvider? clock = null)
    {
        _access = access ?? new DriveAccess(new DriveProbe(options));
        _report = report;
        _interval = interval ?? TimeSpan.FromSeconds(options.IsSimulation ? 1 : 5);
        _clock = clock ?? TimeProvider.System;
    }

    // Pausing does not rearm. Only a committed write consumes a new insertion.
    public bool Handled => _handled;

    // Called by the writer under the shared gate, even if polling has resumed
    // after a timeout. The next readiness probe cannot pass the gate before this.
    internal void SuppressWrittenInsertion() => _handled = true;

    public async Task RunAsync(CancellationToken token, Action<DriveUpdate>? receiver = null)
    {
        _absentCount = 0;
        _waitingReported = false;
        _lastReaderError = null;
        while (!token.IsCancellationRequested)
        {
            await PollAsync(token, receiver).ConfigureAwait(false);
            await Task.Delay(_interval, _clock, token).ConfigureAwait(false);
        }
    }

    // Single iteration, also used by deterministic tests without polling sleeps.
    // Callers must not run multiple iterations concurrently.
    internal async Task PollAsync(CancellationToken token, Action<DriveUpdate>? receiver = null)
    {
        void Publish(DriveUpdate update)
        {
            token.ThrowIfCancellationRequested();
            (receiver ?? _report)(update);
        }

        bool ready;
        try
        {
            ready = await _access.IsReadyAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An error is not proof of ejection. Keep any existing offer.
            _absentCount = 0;
            _waitingReported = false;
            if (_lastReaderError != ex.Message)
            {
                _lastReaderError = ex.Message;
                Publish(new(DriveState.ReaderError, UiText.Get("ReaderError"), ex.Message));
            }
            return;
        }

        _lastReaderError = null;
        if (!ready)
        {
            _absentCount = Math.Min(2, _absentCount + 1);
            if (_absentCount == 2 && _handled)
            {
                _handled = false;
                Publish(new(DriveState.Ejected, UiText.Get("Ejected"), UiText.Get("RemovalDetected")));
            }
            if (!_handled && !_waitingReported)
            {
                Publish(new(DriveState.Waiting, UiText.Get("Insert")));
                _waitingReported = true;
            }
            return;
        }

        // A ready first probe at startup or resume is not a new insertion.
        // A previously handled disk still needs two absent probes to rearm.
        bool newInsertion = _absentCount > 0;
        _absentCount = 0;
        _waitingReported = false;
        if (_handled) return;
        Publish(new(DriveState.Reading, UiText.Get("Reading"), UiText.Get("MediaDetected")));
        Cartridge cartridge;
        try
        {
            cartridge = await _access.ReadCartridgeAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            _handled = true;
            Publish(new(DriveState.DiskError, "DISK READ ERROR", ex.Message + UiText.Get("RetryRead")));
            return;
        }

        string? media = null;
        // Optional geometry must never invalidate a successfully read manifest.
        try { media = await _access.ReadDescriptionAsync(token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
        token.ThrowIfCancellationRequested();
        _handled = true;
        Publish(new(DriveState.Ready, cartridge.DisplayTitle, UiText.Get("CartridgeReady"), cartridge, media, newInsertion));
    }
}
