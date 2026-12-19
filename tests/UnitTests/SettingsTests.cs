using System;
using System.IO;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class SettingsTests
{
    private sealed class NoStartupAccess : IStartupRegistration
    {
        public bool Enabled
        {
            get => throw new AssertFailedException("Unexpected startup read.");
            set => throw new AssertFailedException("Unexpected startup change.");
        }
    }

    private string _root = null!;
    private string FileName => Path.Combine(_root, "settings.json");
    private SettingsStore Store => new(FileName, new NoStartupAccess());

    [TestInitialize]
    public void Setup() => _root = Directory.CreateTempSubdirectory("floppy-settings-").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    [TestMethod]
    public void FirstRunPreservesLauncherDefaultsWithoutCreatingAFile()
    {
        var (settings, failed) = Store.Load();
        Assert.IsFalse(failed);
        Assert.AreEqual('A', settings.Drive);
        Assert.AreEqual("it", settings.Language);
        Assert.IsTrue(settings.Sounds && settings.LaunchAnimation && settings.Splash);
        Assert.IsFalse(settings.AutoLaunch);
        Assert.IsFalse(File.Exists(FileName));
    }

    [TestMethod]
    public void ExistingPreferencesKeepManualLaunch()
    {
        File.WriteAllText(FileName, """{"Drive":"B","Sounds":false}""");
        Assert.AreEqual((new LauncherSettings { Drive = 'B', Sounds = false }, false), Store.Load());
    }

    [TestMethod]
    public void SettingsRoundTripAndReplaceThePreviousFile()
    {
        var settings = new LauncherSettings
        {
            Drive = 'Z', Language = "en", Sounds = false, LaunchAnimation = false, Splash = false, AutoLaunch = true
        };
        Store.Save(settings);
        Assert.AreEqual((settings, false), Store.Load());
        Store.Save(settings with { Drive = 'B', AutoLaunch = false });
        Assert.AreEqual((settings with { Drive = 'B', AutoLaunch = false }, false), Store.Load());
        Assert.AreEqual(1, Directory.GetFiles(_root).Length);
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow("null")]
    [DataRow("""{"Drive":"1"}""")]
    [DataRow("""{"Drive":"C:\\Games"}""")]
    [DataRow("""{"Language":"fr"}""")]
    [DataRow("""{"Language":null}""")]
    [DataRow("""{"Sounds":"off"}""")]
    [DataRow("""{"AutoLaunch":"true"}""")]
    public void InvalidSettingsFallBackWithoutOverwritingTheFile(string json)
    {
        File.WriteAllText(FileName, json);
        Assert.AreEqual((new LauncherSettings(), true), Store.Load());
        Assert.AreEqual(json, File.ReadAllText(FileName));
    }

    [TestMethod]
    public void SettingsCannotOverrideLaunchSafetyOrRegisterStartup()
    {
        File.WriteAllText(FileName, """{"Drive":"B","Language":"en","Live":true,"StartWithWindows":true,"Root":"other"}""");
        var (settings, failed) = Store.Load();
        Assert.IsFalse(failed);
        Assert.AreEqual(new LauncherSettings { Drive = 'B', Language = "en" }, settings);
        Assert.AreEqual(new MonitorOptions(@"B:\", false, true, "en"), MonitorOptions.Parse([], settings));
        var simulation = MonitorOptions.Parse(["--test-folder", "demo"], settings);
        Assert.AreEqual(new MonitorOptions(Path.GetFullPath("demo"), true, false, "en"), simulation);
        var physical = MonitorOptions.Parse(["--drive", "c:", "--language", "it", "--dry-run"], settings);
        Assert.AreEqual(new MonitorOptions(@"C:\", false, false, "it"), physical);
        Assert.AreEqual((settings, false), Store.Load());
    }

    [TestMethod]
    public void InvalidSavePreservesPreviousSettings()
    {
        var valid = new LauncherSettings { Drive = 'B' };
        Store.Save(valid);
        Assert.ThrowsExactly<ArgumentException>(() => Store.Save(valid with { Drive = '!' }));
        Assert.AreEqual((valid, false), Store.Load());
    }
}
