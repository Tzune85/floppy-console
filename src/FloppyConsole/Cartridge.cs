using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FloppyConsole;

internal sealed record Cartridge(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("platform")] string? Platform,
    [property: JsonPropertyName("appId")] uint AppId)
{
    public static Cartridge Read(string root)
    {
        var path = Path.Combine(root, "cartridge.json");
        using var stream = File.OpenRead(path);
        const int maxSize = 4096;
        if (stream.Length > maxSize) throw new InvalidDataException("Manifest troppo grande.");
        var bytes = new byte[maxSize + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        if (count > maxSize) throw new InvalidDataException("Manifest troppo grande.");
        var result = JsonSerializer.Deserialize<Cartridge>(bytes.AsSpan(0, count));
        if (result is null || result.Version != 1 || string.IsNullOrWhiteSpace(result.Title) ||
            result.Title.Length > 100 || !string.Equals(result.Platform, "steam", StringComparison.OrdinalIgnoreCase) ||
            result.AppId == 0)
            throw new InvalidDataException("Manifest non valido: richiesti version 1, title, platform steam e appId positivo.");
        return result;
    }

    public string LaunchUri => "steam://rungameid/" + AppId.ToString(CultureInfo.InvariantCulture);

    public void Launch() => Process.Start(new ProcessStartInfo(LaunchUri) { UseShellExecute = true });
}
