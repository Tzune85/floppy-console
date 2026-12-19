using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class FolderCartridgesTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("cartridge-manager-");
    private static readonly Cartridge First = new(1, "Città / 東京: Test", "steam", 123);
    private static readonly Cartridge Second = new(1, "Portal", "steam", 400);
    private string Slot => Path.Combine(_root.FullName, "slot");
    private string Manifest => Path.Combine(Slot, "cartridge.json");

    [TestCleanup]
    public void Cleanup() => _root.Delete(recursive: true);

    [TestMethod]
    public void ExportSkipsExistingFilesAndContinuesAfterErrors()
    {
        var path = Path.Combine(_root.FullName, "exports");
        var result = FolderCartridges.Export(path, [First], Slot, default);
        Assert.AreEqual(new ExportResult(1, 0, 0), result);
        var folder = Path.Combine(path, "Città _ 東京_ Test [123]");
        Assert.AreEqual(First, Cartridge.Read(folder));
        var file = Path.Combine(folder, "cartridge.json");
        Assert.IsFalse(File.ReadAllBytes(file).AsSpan().StartsWith(Encoding.UTF8.Preamble));
        File.WriteAllText(file, "preserve");
        File.WriteAllText(Path.Combine(path, "Blocked [12]"), "file");
        result = FolderCartridges.Export(path, [First, new(1, "Blocked", "steam", 12), Second], Slot, default);
        Assert.AreEqual(new ExportResult(1, 1, 1), result);
        Assert.AreEqual("preserve", File.ReadAllText(file));
        Assert.AreEqual(Second, Cartridge.Read(Path.Combine(path, "Portal [400]")));
        Assert.IsFalse(Directory.Exists(Slot));
    }

    [TestMethod]
    public void ExportNamesAreBoundedAndDoNotSplitSurrogates()
    {
        var title = new string('a', 59);
        Assert.AreEqual(title + " [123]", FolderCartridges.ExportName(First with { Title = title + "🎮!" }));
        Assert.AreEqual("Game [123]", FolderCartridges.ExportName(First with { Title = ".\u202e." }));
    }

    [TestMethod]
    public void RejectsUnsafePathsAndExportInsideSlot()
    {
        foreach (var path in new[] { "relative", @"\\host\share", @"\\?\C:\temp", Path.GetPathRoot(Slot)!, Slot + ":stream" })
            Assert.ThrowsExactly<InvalidDataException>(() => FolderCartridges.Prepare(path, First));
        Assert.ThrowsExactly<InvalidDataException>(() =>
            FolderCartridges.Export(Path.Combine(Slot, "out"), [First], Slot, default));
        Assert.IsFalse(Directory.Exists(Slot));
    }

    [TestMethod]
    public async Task WritesThenReadsAndVerifiesWithoutLaunching()
    {
        var slot = SimulatedSlot.Standalone(Slot);
        var create = await slot.PrepareAsync(First, default);
        Assert.IsNull(create.Original);
        Assert.IsFalse(Directory.Exists(Slot));
        await slot.WriteAsync(create, default);
        Assert.AreEqual(First, await slot.ReadAsync(default));
        Assert.AreEqual(First, await slot.VerifyAsync(default));
        File.WriteAllText(Path.Combine(Slot, "other.txt"), "preserve");
        var replace = await slot.PrepareAsync(Second, default);
        Assert.IsNotNull(replace.Original);
        await slot.WriteAsync(replace, default);
        Assert.AreEqual(Second, Cartridge.Read(Slot));
        Assert.AreEqual("preserve", File.ReadAllText(Path.Combine(Slot, "other.txt")));
        Assert.AreEqual(2, Directory.GetFiles(Slot).Length);
    }

    [TestMethod]
    public async Task RejectedOverwriteDoesNotConsumeAnUnofferedInsertion()
    {
        var options = MonitorOptions.Parse(["--test-folder", Slot, "--dry-run"]);
        var access = new DriveAccess(new DriveProbe(options));
        var reports = new List<DriveUpdate>();
        var monitor = new CartridgeMonitor(options, reports.Add, access);
        var slot = new SimulatedSlot(Slot, access, onCommitted: monitor.SuppressWrittenInsertion);
        Directory.CreateDirectory(Slot);
        File.WriteAllText(Manifest, First.ManifestJson());
        var plan = await slot.PrepareAsync(First, default);
        File.WriteAllText(Manifest, Second.ManifestJson());

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => slot.WriteAsync(plan, default));
        await monitor.PollAsync(default);
        await monitor.PollAsync(default);
        Assert.AreEqual(1, reports.FindAll(update => update.State == DriveState.Ready).Count);
        Assert.AreEqual(Second, reports.Find(update => update.State == DriveState.Ready)?.Ready);
    }

    [TestMethod]
    public async Task ReplacementConsumesInsertionEvenWhenReadBackFails()
    {
        var options = MonitorOptions.Parse(["--test-folder", Slot, "--dry-run"]);
        var access = new DriveAccess(new DriveProbe(options));
        var reports = new List<DriveUpdate>();
        var monitor = new CartridgeMonitor(options, reports.Add, access);
        Directory.CreateDirectory(Slot);
        File.WriteAllText(Manifest, First.ManifestJson());
        var slot = new SimulatedSlot(Slot, access, onCommitted: () =>
        {
            Assert.AreEqual(Second, Cartridge.Read(Slot));
            monitor.SuppressWrittenInsertion();
            // Simulate an external change between replacement and read-back.
            File.WriteAllText(Manifest, First.ManifestJson());
        });
        var plan = await slot.PrepareAsync(Second, default);
        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => slot.WriteAsync(plan, default));
        Assert.AreEqual(UiText.Get("ReadBackFailed"), error.Message);
        await monitor.PollAsync(default);
        Assert.IsEmpty(reports);
    }

    [TestMethod]
    public async Task TimedOutWriteSuppressesInsertionBeforeNextProbe()
    {
        var options = MonitorOptions.Parse(["--test-folder", Slot, "--dry-run"]);
        var access = new DriveAccess(new DriveProbe(options), TimeSpan.FromSeconds(1));
        var reports = new List<DriveUpdate>();
        var monitor = new CartridgeMonitor(options, reports.Add, access);
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slot = new SimulatedSlot(Slot, access, onCommitted: () =>
        {
            published.TrySetResult();
            release.Task.GetAwaiter().GetResult();
            monitor.SuppressWrittenInsertion();
        });
        var plan = await slot.PrepareAsync(First, default);
        Task poll;
        try
        {
            var write = slot.WriteAsync(plan, default);
            await published.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var error = await Assert.ThrowsExactlyAsync<TimeoutException>(() => write);
            Assert.AreEqual(UiText.Get("WriteTimeout"), error.Message);
            poll = monitor.PollAsync(default);
            Assert.IsFalse(poll.IsCompleted);
        }
        finally { release.TrySetResult(); }

        await poll;
        Assert.IsEmpty(reports);
        Assert.AreEqual(First, Cartridge.Read(Slot));
    }

    [TestMethod]
    public void FileCreatedOrChangedDuringConfirmationIsNeverReplaced()
    {
        var create = FolderCartridges.Prepare(Slot, First);
        Directory.CreateDirectory(Slot);
        File.WriteAllText(Manifest, "unexpected");
        Assert.ThrowsExactly<InvalidDataException>(() => FolderCartridges.Write(create, default));
        Assert.AreEqual("unexpected", File.ReadAllText(Manifest));
        var replace = FolderCartridges.Prepare(Slot, Second);
        File.WriteAllText(Manifest, "changed!!!");
        Assert.ThrowsExactly<InvalidDataException>(() => FolderCartridges.Write(replace, default));
        Assert.AreEqual("changed!!!", File.ReadAllText(Manifest));
        Assert.AreEqual(1, Directory.GetFiles(Slot).Length);
    }

    [TestMethod]
    public async Task MissingInvalidAndOversizedManifestsFailVerification()
    {
        var slot = SimulatedSlot.Standalone(Slot);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => slot.VerifyAsync(default));
        Directory.CreateDirectory(Slot);
        File.WriteAllText(Manifest, "{}");
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => slot.VerifyAsync(default));
        File.WriteAllText(Manifest, new string(' ', 4097));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => slot.VerifyAsync(default));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => slot.PrepareAsync(First, default));
    }

    [TestMethod]
    public async Task CancellationPreservesFilesAndDryRunRejectsSwaps()
    {
        var plan = FolderCartridges.Prepare(Slot, First);
        var token = new CancellationToken(true);
        Assert.ThrowsExactly<OperationCanceledException>(() => FolderCartridges.Write(plan, token));
        Assert.ThrowsExactly<OperationCanceledException>(() => FolderCartridges.Export(Slot, [First], null, token));
        Assert.IsFalse(Directory.Exists(Slot));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            LaunchService.ValidateAsync(First, _ => Task.FromResult(Second), default));
    }
}
