using System;
using System.IO;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class MonitorOptionsTests
{
    [TestMethod]
    public void DefaultIsPhysicalLive()
    {
        var options = MonitorOptions.Parse([]);
        Assert.AreEqual(@"A:\", options.Root);
        Assert.IsFalse(options.IsSimulation);
        Assert.IsTrue(options.Live);
    }

    [TestMethod]
    [DataRow("it")]
    [DataRow("en")]
    public void LanguageDoesNotChangeLaunchDefaults(string language)
    {
        var physical = MonitorOptions.Parse(["--language", language]);
        Assert.AreEqual(language, physical.Language);
        Assert.IsTrue(physical.Live);
        var folder = MonitorOptions.Parse(["--test-folder", "test-drive", "--language", language]);
        Assert.AreEqual(language, folder.Language);
        Assert.IsFalse(folder.Live);
    }

    [TestMethod]
    public void InvalidOrRepeatedLanguageIsRejected()
    {
        Assert.AreEqual("it", MonitorOptions.Parse([]).Language);
        Assert.ThrowsExactly<ArgumentException>(() => MonitorOptions.Parse(["--language", "fr"]));
        Assert.ThrowsExactly<ArgumentException>(() => MonitorOptions.Parse(["--language"]));
        Assert.ThrowsExactly<ArgumentException>(() => MonitorOptions.Parse(["--language", "en", "--language", "it"]));
    }

    [TestMethod]
    public void TrayOnlyChangesInitialVisibility()
    {
        Assert.IsFalse(MonitorOptions.Parse([]).StartInTray);
        Assert.AreEqual(MonitorOptions.Parse([]) with { StartInTray = true }, MonitorOptions.Parse(["--tray"]));
        var folder = MonitorOptions.Parse(["--tray", "--language", "en", "--test-folder", "demo", "--dry-run"]);
        Assert.IsTrue(folder.StartInTray && folder.IsSimulation && !folder.Live);
        Assert.ThrowsExactly<ArgumentException>(() => MonitorOptions.Parse(["--tray", "--tray"]));
        Assert.AreEqual("\"C:\\My Apps\\FloppyConsole.exe\" --tray", WindowsStartup.Command(@"C:\My Apps\FloppyConsole.exe"));
    }

    [TestMethod]
    public void ExplicitDriveAndLiveModeAreAccepted()
    {
        var options = MonitorOptions.Parse(["--drive", "b:", "--live"]);
        Assert.AreEqual(@"B:\", options.Root);
        Assert.IsFalse(options.IsSimulation);
        Assert.IsTrue(options.Live);
    }

    [TestMethod]
    public void TestFolderIsNormalizedAndDryRunByDefault()
    {
        var options = MonitorOptions.Parse(["--test-folder", "test-drive"]);
        Assert.AreEqual(Path.GetFullPath("test-drive"), options.Root);
        Assert.IsTrue(options.IsSimulation);
        Assert.IsFalse(options.Live);
    }

    [TestMethod]
    public void TestFolderCanExplicitlyEnableLiveMode()
    {
        var options = MonitorOptions.Parse(["--test-folder", "test-drive", "--live"]);
        Assert.IsTrue(options.IsSimulation);
        Assert.IsTrue(options.Live);
    }

    [TestMethod]
    public void ExplicitDriveDefaultsToLive()
    {
        var options = MonitorOptions.Parse(["--drive", "B:"]);
        Assert.IsFalse(options.IsSimulation);
        Assert.IsTrue(options.Live);
    }

    [TestMethod]
    public void PhysicalDryRunCanBeRequested()
    {
        var options = MonitorOptions.Parse(["--dry-run", "--drive", "B:"]);
        Assert.IsFalse(options.IsSimulation);
        Assert.IsFalse(options.Live);
    }

    [TestMethod]
    public void FolderDryRunCanBeRequested()
    {
        var options = MonitorOptions.Parse(["--test-folder", "test-drive", "--dry-run"]);
        Assert.IsTrue(options.IsSimulation);
        Assert.IsFalse(options.Live);
    }

    [TestMethod]
    public void ConflictingLaunchModesAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => MonitorOptions.Parse(["--live", "--dry-run"]));
        Assert.ThrowsExactly<ArgumentException>(() => MonitorOptions.Parse(["--dry-run", "--live"]));
    }

    [TestMethod]
    public void ConflictingSourcesAreRejected() =>
        Assert.ThrowsExactly<ArgumentException>(() =>
            MonitorOptions.Parse(["--drive", "A:", "--test-folder", "test-drive"]));

    [TestMethod]
    [DataRow("--drive")]
    [DataRow("--test-folder")]
    [DataRow("--unknown")]
    public void MissingOrUnknownArgumentsAreRejected(string arg) =>
        Assert.ThrowsExactly<ArgumentException>(() => MonitorOptions.Parse([arg]));

    [TestMethod]
    [DataRow("12")]
    [DataRow("AB")]
    [DataRow("C:\\Games")]
    public void InvalidDriveIsRejected(string drive) =>
        Assert.ThrowsExactly<ArgumentException>(() => MonitorOptions.Parse(["--drive", drive]));
}
