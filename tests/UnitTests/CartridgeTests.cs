using System;
using System.IO;
using System.Text;
using System.Text.Json;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class CartridgeTests
{
    private string _root = null!;
    private const string Valid = """{"version":1,"title":"Portal","platform":"steam","appId":400}""";

    [TestInitialize]
    public void Setup() => _root = Directory.CreateTempSubdirectory("floppy-unit-").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    private void Write(string json) =>
        File.WriteAllText(Path.Combine(_root, "cartridge.json"), json, new UTF8Encoding(false));

    [TestMethod]
    public void ValidCartridgeProducesFixedSteamUri()
    {
        Write(Valid);
        var cartridge = Cartridge.Read(_root);
        Assert.AreEqual("Portal", cartridge.Title);
        Assert.AreEqual(400u, cartridge.AppId);
        Assert.AreEqual("steam://rungameid/400", cartridge.LaunchTarget);
    }

    [TestMethod]
    public void UnicodeTitleAndCaseInsensitivePlatformAreAccepted()
    {
        Write("""{"version":1,"title":"Guild Wars 2®","platform":"STEAM","appId":1284210}""");
        Assert.AreEqual("Guild Wars 2®", Cartridge.Read(_root).Title);
    }

    [TestMethod]
    [DataRow("""{"version":2,"title":"Portal","platform":"steam","appId":400}""")]
    [DataRow("""{"version":1,"title":" ","platform":"steam","appId":400}""")]
    [DataRow("""{"version":1,"title":"Portal","platform":"other","appId":400}""")]
    [DataRow("""{"version":1,"title":"Portal","platform":"gog","appId":0}""")]
    [DataRow("""{"version":1,"title":"Portal","platform":"steam","appId":0}""")]
    [DataRow("""{"version":1,"title":"Portal","platform":"steam"}""")]
    [DataRow("null")]
    public void InvalidManifestIsRejected(string json)
    {
        Write(json);
        Assert.ThrowsExactly<InvalidDataException>(() => Cartridge.Read(_root));
    }

    [TestMethod]
    public void MalformedJsonIsRejected()
    {
        Write("{");
        Assert.ThrowsExactly<JsonException>(() => Cartridge.Read(_root));
    }

    [TestMethod]
    public void MissingManifestIsRejected() =>
        Assert.ThrowsExactly<FileNotFoundException>(() => Cartridge.Read(_root));

    [TestMethod]
    public void OversizedManifestIsRejected()
    {
        Write(Valid.PadRight(4097));
        Assert.ThrowsExactly<InvalidDataException>(() => Cartridge.Read(_root));
    }

    [TestMethod]
    public void MaximumSizeManifestIsAccepted()
    {
        Write(Valid.PadRight(4096));
        Assert.AreEqual(400u, Cartridge.Read(_root).AppId);
    }

    [TestMethod]
    public void Utf8BomManifestIsAccepted()
    {
        File.WriteAllText(Path.Combine(_root, "cartridge.json"), Valid, new UTF8Encoding(true));
        var cartridge = Cartridge.Read(_root);
        Assert.AreEqual("Portal", cartridge.Title);
        Assert.AreEqual(400u, cartridge.AppId);
    }

    [TestMethod]
    [DataRow(4096, true)]
    [DataRow(4097, false)]
    public void BomCountsTowardMaximumManifestSize(int size, bool accepted)
    {
        File.WriteAllText(Path.Combine(_root, "cartridge.json"), Valid.PadRight(size - 3), new UTF8Encoding(true));
        Assert.AreEqual((long)size, new FileInfo(Path.Combine(_root, "cartridge.json")).Length);
        if (accepted)
            Assert.AreEqual(400u, Cartridge.Read(_root).AppId);
        else
            Assert.ThrowsExactly<InvalidDataException>(() => Cartridge.Read(_root));
    }

    [TestMethod]
    public void MalformedBomManifestIsRejected()
    {
        File.WriteAllBytes(Path.Combine(_root, "cartridge.json"), [0xEF, 0xBB, 0xBF]);
        Assert.ThrowsExactly<JsonException>(() => Cartridge.Read(_root));
    }

    [TestMethod]
    [DataRow("Portal\r\n\t2", "Portal 2")]
    [DataRow("A\u0000B\u007FC\u2028D\u2029E", "A B C D E")]
    [DataRow("\u202EPortal\u202C\u2066\u2069", "Portal")]
    [DataRow("  Guild Wars 2®  ", "Guild Wars 2®")]
    [DataRow("Ōkami 狼 🎮", "Ōkami 狼 🎮")]
    [DataRow("العربية", "العربية")]
    [DataRow("\u202E\u200B", "Titolo non disponibile")]
    public void DisplayTitleIsSafeWithoutChangingOriginalManifest(string rawTitle, string expected)
    {
        Write(JsonSerializer.Serialize(new { version = 1, title = rawTitle, platform = "steam", appId = 400 }));
        var cartridge = Cartridge.Read(_root);
        Assert.AreEqual(rawTitle, cartridge.Title);
        Assert.AreEqual(expected, cartridge.DisplayTitle);
        Assert.AreEqual("Steam AppID: 400", cartridge.AppIdLabel);
        Assert.AreEqual("steam://rungameid/400", cartridge.LaunchTarget);
    }

    [TestMethod]
    public void LongTitleIsRejected()
    {
        Write(JsonSerializer.Serialize(new { version = 1, title = new string('x', 101), platform = "steam", appId = 400 }));
        Assert.ThrowsExactly<InvalidDataException>(() => Cartridge.Read(_root));
    }
}
