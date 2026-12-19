using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class MonitorAndLaunchTests
{
    private static readonly Cartridge Portal = new(1, "Portal", "steam", 400);
    private static readonly MonitorOptions Simulation = MonitorOptions.Parse(["--test-folder", "test-drive", "--dry-run"]);

    private sealed class Probe : IDriveProbe
    {
        public Func<bool> Ready = () => true;
        public Func<Cartridge> Read = () => Portal;
        public Func<string?> Description = () => null;
        public bool IsReady() => Ready();
        public Cartridge ReadCartridge() => Read();
        public string? ReadDescription() => Description();
    }

    private sealed class Launcher : ILauncher
    {
        public int Requests;
        public Action? OnLaunch;
        public void Launch(System.Diagnostics.ProcessStartInfo target)
        {
            Requests++;
            OnLaunch?.Invoke();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task OnlyAnObservedEmptyToReadyTransitionCountsAsNew(bool readerError)
    {
        var probe = new Probe { Ready = () => false };
        var reports = new List<DriveUpdate>();
        var monitor = new CartridgeMonitor(Simulation, reports.Add, new DriveAccess(probe));
        await monitor.PollAsync(default);
        if (readerError)
        {
            probe.Ready = () => throw new IOException("transient");
            await monitor.PollAsync(default);
        }
        probe.Ready = () => true;
        await monitor.PollAsync(default);
        await monitor.PollAsync(default);
        Assert.AreEqual(!readerError, reports.Single(r => r.State == DriveState.Ready).NewInsertion);
    }

    [TestMethod]
    public async Task ReaderErrorsDoNotRearmOrRepeatAndBreakConsecutiveAbsences()
    {
        var probe = new Probe();
        var reports = new List<DriveUpdate>();
        var monitor = new CartridgeMonitor(Simulation, reports.Add, new DriveAccess(probe));
        await monitor.PollAsync(default);
        probe.Ready = () => false;
        await monitor.PollAsync(default);
        probe.Ready = () => throw new IOException("transient");
        await monitor.PollAsync(default);
        await monitor.PollAsync(default);
        Assert.IsTrue(monitor.Handled);
        Assert.AreEqual(1, reports.Count(r => r.State == DriveState.ReaderError));
        probe.Ready = () => false;
        await monitor.PollAsync(default);
        Assert.IsTrue(monitor.Handled);
        await monitor.PollAsync(default);
        Assert.IsFalse(monitor.Handled);
        probe.Ready = () => true;
        await monitor.PollAsync(default);
        await monitor.PollAsync(default);
        Assert.AreEqual(2, reports.Count(r => r.State == DriveState.Ready));
        Assert.IsFalse(reports.First(r => r.State == DriveState.Ready).NewInsertion);
        Assert.IsTrue(reports.Last(r => r.State == DriveState.Ready).NewInsertion);
        Assert.AreEqual(1, reports.Count(r => r.State == DriveState.Ejected));
    }

    [TestMethod]
    public async Task OptionalDescriptionFailureDoesNotConsumeValidCartridge()
    {
        var probe = new Probe { Description = () => throw new InvalidOperationException("geometry") };
        var reports = new List<DriveUpdate>();
        var monitor = new CartridgeMonitor(Simulation, reports.Add, new DriveAccess(probe));
        await monitor.PollAsync(default);
        await monitor.PollAsync(default);
        Assert.AreEqual(Portal, reports.Single(r => r.State == DriveState.Ready).Ready);
        Assert.AreEqual(0, reports.Count(r => r.State == DriveState.ReaderError));
    }

    [TestMethod]
    public async Task InvalidDiskReportsOnceUntilObservedRemoval()
    {
        var probe = new Probe { Read = () => throw new FileNotFoundException() };
        var reports = new List<DriveUpdate>();
        var monitor = new CartridgeMonitor(Simulation, reports.Add, new DriveAccess(probe));
        await monitor.PollAsync(default);
        await monitor.PollAsync(default);
        Assert.AreEqual(1, reports.Count(r => r.State == DriveState.DiskError));
        Assert.IsTrue(monitor.Handled);
    }

    [TestMethod]
    public async Task LiveDefaultAndDryRunUseOnlyTheInjectedLauncher()
    {
        var access = new DriveAccess(new Probe());
        var launcher = new Launcher();
        await new LaunchService(access, launcher, MonitorOptions.Parse([])).RequestAsync(Portal, default);
        await new LaunchService(access, launcher, MonitorOptions.Parse(["--dry-run"])).RequestAsync(Portal, default);
        await new LaunchService(access, launcher, Simulation).RequestAsync(Portal, default);
        Assert.AreEqual(1, launcher.Requests);
    }

    [TestMethod]
    public async Task ChangedManifestNeverDispatches()
    {
        var probe = new Probe { Read = () => Portal with { AppId = 401 } };
        var launcher = new Launcher();
        var service = new LaunchService(new DriveAccess(probe), launcher, MonitorOptions.Parse([]));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => service.RequestAsync(Portal, default));
        Assert.AreEqual(0, launcher.Requests);
    }

    [TestMethod]
    public async Task MonitorPublishesSafeTitleAndPreservesRawCartridge()
    {
        var original = Portal with { Title = "\u202EPortal\r\n" };
        var probe = new Probe { Read = () => original };
        var reports = new List<DriveUpdate>();
        var monitor = new CartridgeMonitor(Simulation, reports.Add, new DriveAccess(probe));
        await monitor.PollAsync(default);
        var offer = reports.Single(r => r.State == DriveState.Ready);
        Assert.AreEqual("Portal", offer.Status);
        Assert.AreEqual(original, offer.Ready);
        Assert.AreEqual(400u, offer.Ready!.AppId);
    }

    [TestMethod]
    public async Task ChangedRawTitleWithIdenticalDisplayNeverDispatches()
    {
        var modified = Portal with { Title = "\u202EPortal" };
        Assert.AreEqual(Portal.DisplayTitle, modified.DisplayTitle);
        var probe = new Probe { Read = () => modified };
        var launcher = new Launcher();
        var service = new LaunchService(new DriveAccess(probe), launcher, MonitorOptions.Parse([]));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => service.RequestAsync(Portal, default));
        Assert.AreEqual(0, launcher.Requests);
    }

    [TestMethod]
    public async Task CancellationAfterDispatchDoesNotHideSuccessfulRequest()
    {
        using var stop = new CancellationTokenSource();
        var launcher = new Launcher { OnLaunch = stop.Cancel };
        var service = new LaunchService(new DriveAccess(new Probe()), launcher, MonitorOptions.Parse([]));
        await service.RequestAsync(Portal, stop.Token);
        Assert.IsTrue(stop.IsCancellationRequested);
        Assert.AreEqual(1, launcher.Requests);
    }

    [TestMethod]
    public async Task CanceledReadCannotDispatchAfterItEventuallyReturns()
    {
        using var stop = new CancellationTokenSource();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var probe = new Probe { Read = () => { started.TrySetResult(); release.Task.GetAwaiter().GetResult(); return Portal; } };
        var access = new DriveAccess(probe);
        var launcher = new Launcher();
        var service = new LaunchService(access, launcher, MonitorOptions.Parse([]));
        try
        {
            var request = service.RequestAsync(Portal, stop.Token);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            stop.Cancel();
            try { await request; Assert.Fail("Expected cancellation."); }
            catch (OperationCanceledException) { }
            Assert.AreEqual(0, launcher.Requests);
        }
        finally { release.TrySetResult(); }
        // The next probe waits for the abandoned worker to return, never overlaps it.
        Assert.IsTrue(await access.IsReadyAsync(default));
        Assert.AreEqual(0, launcher.Requests);
    }

    [TestMethod]
    public async Task PausingDuringFirstReadCancelsOfferWithoutConsumingInsertion()
    {
        using var stop = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var probe = new Probe { Read = () => { started.TrySetResult(); release.Task.GetAwaiter().GetResult(); return Portal; } };
        var reports = new List<DriveUpdate>();
        var monitor = new CartridgeMonitor(Simulation, reports.Add, new DriveAccess(probe));
        try
        {
            var poll = monitor.PollAsync(stop.Token);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            stop.Cancel();
            try { await poll; Assert.Fail("Expected cancellation."); }
            catch (OperationCanceledException) { }
            Assert.IsFalse(monitor.Handled);
            Assert.AreEqual(0, reports.Count(r => r.State == DriveState.Ready));
        }
        finally { release.TrySetResult(); }

        await monitor.PollAsync(default);
        await monitor.PollAsync(default);
        Assert.IsTrue(monitor.Handled);
        Assert.AreEqual(1, reports.Count(r => r.State == DriveState.Ready));
    }

    [TestMethod]
    public async Task TimeoutDoesNotStartConcurrentDeviceOperations()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int readyCalls = 0;
        var probe = new Probe
        {
            Read = () => { started.TrySetResult(); release.Task.GetAwaiter().GetResult(); return Portal; },
            Ready = () => { Interlocked.Increment(ref readyCalls); return true; }
        };
        var access = new DriveAccess(probe, TimeSpan.FromSeconds(1));
        try
        {
            var read = access.ReadCartridgeAsync(default);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => read);
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => access.IsReadyAsync(default));
            Assert.AreEqual(0, readyCalls);
        }
        finally { release.TrySetResult(); }
    }
}
