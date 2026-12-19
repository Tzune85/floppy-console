using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class SteamLibraryTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("steam-library-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(recursive: true);

    private string Library(string name)
    {
        var path = Path.Combine(_root.FullName, name, "steamapps");
        Directory.CreateDirectory(Path.Combine(path, "common", "Game"));
        return path;
    }

    private static void Install(string apps, int id, string name, int flags = 4, string folder = "Game") =>
        File.WriteAllText(Path.Combine(apps, $"appmanifest_{id}.acf"), $$"""
            "AppState"
            {
                "nested" { "name" "ignore" }
                "appid" "{{id}}"
                "name" "{{name}}"
                "StateFlags" "{{flags}}"
                "installdir" "{{folder}}"
            }
            """, new UTF8Encoding(true));

    [TestMethod]
    public void ReadsScopedAndLegacyLibrariesAndDeduplicatesById()
    {
        var main = Library("Steam");
        var extra = Library("Other Library");
        var legacy = Library("Legacy");
        var ignored = Library("Ignore");
        static string Escape(string apps) => Path.GetDirectoryName(apps)!.Replace(@"\", @"\\");
        File.WriteAllText(Path.Combine(main, "libraryfolders.vdf"), $$"""
            "LibraryFolders" {
                // Only numeric fields directly under LibraryFolders name a library.
                "0" { "path" "{{Escape(main)}}" }
                "1" { "apps" { "path" "{{Escape(ignored)}}" } "path" "{{Escape(extra)}}" }
                "2" "{{Escape(legacy)}}"
                "other" "{{Escape(ignored)}}"
            }
            """);
        Install(main, 400, "Portal");
        Install(extra, 400, "Portal");
        Install(extra, 7, "A \\\"città\\\" \\\\ 東京", flags: 6);
        Install(legacy, 8, "Beta");
        Install(ignored, 9, "Not a library");

        var result = SteamLibrary.Discover(default, [Path.GetDirectoryName(main)!, main]);
        Assert.AreEqual(0, result.Skipped);
        CollectionAssert.AreEqual(new Cartridge[] {
            new(1, "A \"città\" \\ 東京", "steam", 7),
            new(1, "Beta", "steam", 8),
            new(1, "Portal", "steam", 400)
        }, result.Games);
    }

    [TestMethod]
    public void IgnoresInvalidAndUninstalledEntriesAndRecoversFromCorruptFiles()
    {
        var main = Library("Steam");
        Install(main, 1, "Missing", folder: "Missing");
        Install(main, 2, "Uninstalled", flags: 1);
        Install(main, 3, "Traversal", folder: "..");
        Install(main, 4, " ");
        Install(main, 5, "Invalid filename");
        File.Move(Path.Combine(main, "appmanifest_5.acf"), Path.Combine(main, "appmanifest_6.acf"));
        File.WriteAllText(Path.Combine(main, "libraryfolders.vdf"), "libraryfolders {");
        File.WriteAllText(Path.Combine(main, "appmanifest_7.acf"), "AppState { name \"open");
        File.WriteAllText(Path.Combine(main, "appmanifest_8.acf"), new string(' ', 1024 * 1024 + 1));
        Install(main, 9, "Valid");
        var result = SteamLibrary.Discover(default, [main]);
        Assert.AreEqual(3, result.Skipped);
        Assert.AreEqual(1, result.Games.Length);
        Assert.AreEqual(9u, result.Games[0].AppId);
    }

    [TestMethod]
    public void HandlesMissingLibrariesAndCancellation()
    {
        Assert.IsEmpty(SteamLibrary.Discover(default, [_root.FullName, "relative"]).Games);
        Assert.ThrowsExactly<OperationCanceledException>(() =>
            SteamLibrary.Discover(new CancellationToken(true), []));
    }

    [TestMethod]
    public void PreviewRoundTripsThroughLauncherWithoutDerivedProperties()
    {
        var game = Cartridge.FromSteam("Città \"東京\"".PadRight(100, 'a'), "4294967295")!;
        var json = game.ManifestJson();
        using var document = JsonDocument.Parse(json);
        Assert.AreEqual(4, document.RootElement.GetPropertyCount());
        File.WriteAllText(Path.Combine(_root.FullName, "cartridge.json"), json);
        Assert.AreEqual(game, Cartridge.Read(_root.FullName));
        Assert.IsNull(Cartridge.FromSteam(new string('a', 101), "1"));
    }

    [TestMethod]
    public void PlainTextPreviewKeepsOrdinaryCharactersAndEscapesHiddenFormatting()
    {
        StringAssert.Contains(Cartridge.FromSteam("L'isola è qui", "1")!.ManifestJson(), "L'isola è qui");
        StringAssert.Contains(Cartridge.FromSteam("Game\u202e", "1")!.ManifestJson(), @"\u202E");
    }

    [TestMethod]
    [DataRow("  ", "1")]
    [DataRow("Game", "0")]
    [DataRow("Game", "-1")]
    [DataRow("Game", "+1")]
    [DataRow("Game", "4294967296")]
    [DataRow("Game", "steam://rungameid/1")]
    public void RejectsInvalidManualEntry(string title, string id) =>
        Assert.IsNull(Cartridge.FromSteam(title, id));
}
