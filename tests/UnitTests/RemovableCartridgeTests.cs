using System;
using System.IO;
using System.Threading.Tasks;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

// Simulate a formatted removable volume in a disposable local folder.
// Never enumerate real drives or send a launch request from these tests.
[TestClass]
public class RemovableCartridgeTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("cartridge-volume-");
    private static readonly Cartridge First = new(1, "Portal", "steam", 400);
    private static readonly Cartridge Second = new(1, "Portal 2", "steam", 620);
    private string Manifest => Path.Combine(_root.FullName, "cartridge.json");

    [TestCleanup]
    public void Cleanup() => _root.Delete(recursive: true);

    private CartridgeSlot Reader(Func<string, uint> checkVolume, Action? committed = null)
    {
        var options = MonitorOptions.Parse(["--test-folder", _root.FullName, "--dry-run"]);
        return new(_root.FullName, new DriveAccess(new DriveProbe(options)),
            onCommitted: committed, checkVolume: checkVolume);
    }

    [TestMethod]
    public void RealVolumeCheckRejectsNonRootsAndFixedDrive()
    {
        foreach (var path in new[] { _root.FullName, @"\\host\drive", @"\\?\C:\", _root.Root.FullName })
            Assert.ThrowsExactly<InvalidDataException>(() => DriveMedia.RemovableSerial(path));
    }

    [TestMethod]
    public async Task PrepareIsReadOnlyAndConfirmedWriteSupportsCreationAndReplacement()
    {
        int published = 0;
        var reader = Reader(path =>
        {
            Assert.AreEqual(_root.FullName, path);
            return 123;
        }, () => published++);
        var other = Path.Combine(_root.FullName, "notes.txt");
        File.WriteAllText(other, "keep");
        Assert.IsTrue(reader.IsPhysical);
        var plan = await reader.PrepareAsync(First, default);
        Assert.AreEqual(Manifest, plan.Destination);
        Assert.IsNull(plan.Original);
        Assert.IsFalse(File.Exists(Manifest));
        await reader.WriteAsync(plan, default);
        Assert.AreEqual(First, await reader.ReadAsync(default));
        var next = await reader.PrepareAsync(Second, default);
        CollectionAssert.AreEqual(File.ReadAllBytes(Manifest), next.Original);
        Assert.AreEqual(First, Cartridge.Read(_root.FullName));
        await reader.WriteAsync(next, default);
        Assert.AreEqual(Second, await reader.VerifyAsync(default));
        Assert.AreEqual(2, published);
        Assert.AreEqual("keep", File.ReadAllText(other));
        Assert.AreEqual(2, _root.GetFiles().Length);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task SwappingMediaDuringConfirmationPreventsWriteEvenWithIdenticalContents(bool blank)
    {
        if (!blank) File.WriteAllText(Manifest, First.ManifestJson());
        uint serial = 41;
        var reader = Reader(_ => serial, () => Assert.Fail("Unexpected commit."));
        var plan = await reader.PrepareAsync(Second, default);
        serial++;
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => reader.WriteAsync(plan, default));
        if (blank) Assert.IsEmpty(_root.GetFiles());
        else Assert.AreEqual(First, Cartridge.Read(_root.FullName));
    }

    [TestMethod]
    public async Task ChangedManifestOnSameVolumeAndWrongSlotAreRejected()
    {
        var reader = Reader(_ => 5, () => Assert.Fail("Unexpected commit."));
        var plan = await reader.PrepareAsync(Second, default);
        File.WriteAllText(Manifest, First.ManifestJson());
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => reader.WriteAsync(plan, default));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            CartridgeSlot.Standalone(_root.FullName).WriteAsync(plan, default));
        Assert.AreEqual(First, Cartridge.Read(_root.FullName));
        Assert.AreEqual(1, _root.GetFiles().Length);
    }

    [TestMethod]
    public async Task UnavailableMediaCannotBeReadOrWritten()
    {
        var reader = Reader(_ => throw new InvalidDataException("no disk"));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => reader.PrepareAsync(First, default));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => reader.VerifyAsync(default));
        Assert.IsEmpty(_root.GetFiles());
    }
}
