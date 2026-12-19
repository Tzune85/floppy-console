using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class GogLibraryTests
{
    private sealed class Capture : ILauncher
    {
        public ProcessStartInfo? Target;
        public void Launch(ProcessStartInfo target) => Target = target;
    }

    private static readonly Cartridge Game = new(1, "Portal", "gog", 400);
    private DirectoryInfo _temp = null!;
    private GogInstallation _install = null!;
    private string Slot => Path.Combine(_temp.FullName, "slot");

    [TestInitialize]
    public void Setup()
    {
        _temp = Directory.CreateTempSubdirectory("gog-library-");
        var root = _temp.CreateSubdirectory("Installed Game");
        var exe = Path.Combine(root.CreateSubdirectory("bin").FullName, "game.exe");
        File.WriteAllBytes(exe, []);
        _install = new(400, "Portal", root.FullName, exe, root.FullName, "--local");
    }

    [TestCleanup]
    public void Cleanup() => _temp.Delete(recursive: true);

    [TestMethod]
    public void DiscoverSkipsInvalidInstallationsAndDeduplicates()
    {
        var library = new GogLibrary(_ => [_install, _install, _install with { Id = 401, Exe = "relative.exe" },
            _install with { Id = 402, Name = " " }]);
        var result = library.Discover(default);
        Assert.AreEqual(2, result.Skipped);
        CollectionAssert.AreEqual(new[] { Game }, result.Games);
        Assert.ThrowsExactly<OperationCanceledException>(() => library.Discover(new CancellationToken(true)));
    }

    [TestMethod]
    public void RejectsExternalPathsScriptsAndMissingOrMismatchedIds()
    {
        var other = Path.Combine(_temp.CreateSubdirectory("Installed Game 2").FullName, "other.exe");
        File.WriteAllBytes(other, []);
        var script = Path.Combine(_install.Root, "script.bat");
        File.WriteAllBytes(script, []);
        foreach (var invalid in new[]
        {
            _install with { Exe = other }, _install with { WorkingDir = _temp.FullName },
            _install with { Exe = script }, _install with { Exe = "game.exe" },
            _install with { Exe = @"\\host\share\game.exe" },
            _install with { Exe = _install.Exe + ":stream.exe" },
            _install with { Id = 401 }, _install with { Root = @"C:\" }
        })
            Assert.ThrowsExactly<InvalidDataException>(() => new GogLibrary(_ => [invalid]).Resolve(400));
        Assert.ThrowsExactly<InvalidDataException>(() => new GogLibrary(_ => []).Resolve(400));
    }

    [TestMethod]
    public void SameTitleAndIdExportSeparatelyWithoutLocalPaths()
    {
        var steam = Game with { Platform = "steam" };
        Assert.AreEqual(new ExportResult(2, 0, 0), CartridgeFiles.Export(Slot, [Game, steam], null, default));
        Assert.AreEqual(steam, Cartridge.Read(Path.Combine(Slot, "Portal [400]")));
        Assert.AreEqual(Game, Cartridge.Read(Path.Combine(Slot, "Portal [GOG 400]")));
        Assert.AreEqual("GOG ID: 400", Game.AppIdLabel);
        Assert.AreEqual(Game, Cartridge.FromInput("Portal", "400", true));
        Assert.AreEqual(steam.ManifestJson().Replace("steam", "gog"), Game.ManifestJson());
    }

    [TestMethod]
    public async Task RevalidatesGameAndUsesOnlyLocalInstallationEvenWithExtraManifestFields()
    {
        Directory.CreateDirectory(Slot);
        File.WriteAllText(Path.Combine(Slot, "cartridge.json"),
            """{"version":1,"title":"Other","platform":"GoG","appId":400,"exe":"ignored.exe","arguments":"--ignored","url":"https://invalid"}""");
        var disk = Cartridge.Read(Slot);
        var library = new GogLibrary(id => id == 400 ? [_install] : []);
        var capture = new Capture();
        var options = MonitorOptions.Parse(["--test-folder", Slot, "--dry-run"]);
        var access = new DriveAccess(new DriveProbe(options));
        var slot = new CartridgeSlot(Slot, access);
        Assert.AreEqual(disk, await slot.VerifyAsync(default, library));
        var simulation = new LaunchService(access, capture, options, library);
        await simulation.RequestAsync(disk, default);
        Assert.IsNull(capture.Target);

        var live = new LaunchService(access, capture, MonitorOptions.Parse([]), library);
        await live.RequestAsync(disk, default);
        Assert.IsNotNull(capture.Target);
        Assert.AreEqual(_install.Exe, capture.Target.FileName);
        Assert.AreEqual(_install.WorkingDir, capture.Target.WorkingDirectory);
        Assert.AreEqual("--local", capture.Target.Arguments);
        Assert.IsFalse(capture.Target.UseShellExecute);
        capture.Target = null;
        File.Delete(_install.Exe);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => live.RequestAsync(disk, default));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => simulation.RequestAsync(disk, default));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => slot.VerifyAsync(default, library));
        Assert.IsNull(capture.Target);
    }

    [TestMethod]
    public async Task PlatformSwapOrCancellationDuringResolutionCannotDispatch()
    {
        CartridgeFiles.Write(new WritePlan(Slot, Game, null), default);
        var capture = new Capture();
        var access = new DriveAccess(new DriveProbe(MonitorOptions.Parse(["--test-folder", Slot, "--dry-run"])));
        using var stop = new CancellationTokenSource();
        var library = new GogLibrary(_ => { stop.Cancel(); return [_install]; });
        var live = new LaunchService(access, capture, MonitorOptions.Parse([]), library);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            live.RequestAsync(Game with { Platform = "steam" }, default));
        await Assert.ThrowsAsync<OperationCanceledException>(() => live.RequestAsync(Game, stop.Token));
        Assert.IsNull(capture.Target);
    }
}
