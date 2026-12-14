using System;
using System.IO;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class MonitorOptionsTests
{
    [TestMethod]
    public void DefaultIsPhysicalDryRun()
    {
        var options = MonitorOptions.Parse([]);
        Assert.AreEqual(@"A:\", options.Root);
        Assert.IsFalse(options.IsSimulation);
        Assert.IsFalse(options.Live);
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
    public void ConflictingSourcesAreRejected() =>
        Assert.ThrowsException<ArgumentException>(() =>
            MonitorOptions.Parse(["--drive", "A:", "--test-folder", "test-drive"]));

    [DataTestMethod]
    [DataRow("--drive")]
    [DataRow("--test-folder")]
    [DataRow("--unknown")]
    public void MissingOrUnknownArgumentsAreRejected(string arg) =>
        Assert.ThrowsException<ArgumentException>(() => MonitorOptions.Parse([arg]));

    [DataTestMethod]
    [DataRow("12")]
    [DataRow("AB")]
    [DataRow("C:\\Games")]
    public void InvalidDriveIsRejected(string drive) =>
        Assert.ThrowsException<ArgumentException>(() => MonitorOptions.Parse(["--drive", drive]));
}
