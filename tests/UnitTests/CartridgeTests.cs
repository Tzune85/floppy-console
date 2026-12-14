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
        Assert.AreEqual("steam://rungameid/400", cartridge.LaunchUri);
    }

    [TestMethod]
    public void UnicodeTitleAndCaseInsensitivePlatformAreAccepted()
    {
        Write("""{"version":1,"title":"Guild Wars 2®","platform":"STEAM","appId":1284210}""");
        Assert.AreEqual("Guild Wars 2®", Cartridge.Read(_root).Title);
    }

    [DataTestMethod]
    [DataRow("""{"version":2,"title":"Portal","platform":"steam","appId":400}""")]
    [DataRow("""{"version":1,"title":" ","platform":"steam","appId":400}""")]
    [DataRow("""{"version":1,"title":"Portal","platform":"gog","appId":400}""")]
    [DataRow("""{"version":1,"title":"Portal","platform":"steam","appId":0}""")]
    [DataRow("""{"version":1,"title":"Portal","platform":"steam"}""")]
    [DataRow("null")]
    public void InvalidManifestIsRejected(string json)
    {
        Write(json);
        Assert.ThrowsException<InvalidDataException>(() => Cartridge.Read(_root));
    }

    [TestMethod]
    public void MalformedJsonIsRejected()
    {
        Write("{");
        Assert.ThrowsException<JsonException>(() => Cartridge.Read(_root));
    }

    [TestMethod]
    public void MissingManifestIsRejected() =>
        Assert.ThrowsException<FileNotFoundException>(() => Cartridge.Read(_root));

    [TestMethod]
    public void OversizedManifestIsRejected()
    {
        Write(Valid.PadRight(4097));
        Assert.ThrowsException<InvalidDataException>(() => Cartridge.Read(_root));
    }

    [TestMethod]
    public void MaximumSizeManifestIsAccepted()
    {
        Write(Valid.PadRight(4096));
        Assert.AreEqual(400u, Cartridge.Read(_root).AppId);
    }

    [TestMethod]
    public void LongTitleIsRejected()
    {
        Write(JsonSerializer.Serialize(new { version = 1, title = new string('x', 101), platform = "steam", appId = 400 }));
        Assert.ThrowsException<InvalidDataException>(() => Cartridge.Read(_root));
    }
}
