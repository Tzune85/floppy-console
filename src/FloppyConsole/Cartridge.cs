using System;
using System.Globalization;
using System.IO;
using System.Text;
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
        // Accept an optional UTF-8 BOM, while counting it toward the on-disk limit.
        int offset = count >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        var result = JsonSerializer.Deserialize<Cartridge>(bytes.AsSpan(offset, count - offset));
        if (result is null || result.Version != 1 || string.IsNullOrWhiteSpace(result.Title) ||
            result.Title.Length > 100 || !string.Equals(result.Platform, "steam", StringComparison.OrdinalIgnoreCase) ||
            result.AppId == 0)
            throw new InvalidDataException("Manifest non valido: richiesti version 1, title, platform steam e appId positivo.");
        return result;
    }

    // Do not change the original manifest title: record equality must still
    // detect a swap or edit even when two titles have the same display form.
    [JsonIgnore]
    public string DisplayTitle
    {
        get
        {
            var text = new StringBuilder();
            bool separator = false;
            foreach (var rune in (Title ?? "").EnumerateRunes())
            {
                var category = Rune.GetUnicodeCategory(rune);
                // Strip bidi overrides/isolates and other invisible formatting.
                if (category == UnicodeCategory.Format) continue;
                if (Rune.IsWhiteSpace(rune) || category == UnicodeCategory.Control)
                {
                    separator = text.Length > 0;
                    continue;
                }

                if (separator) text.Append(' ');
                separator = false;
                text.Append(rune.ToString());
            }
            return text.Length == 0 ? "Titolo non disponibile" : text.ToString();
        }
    }

    [JsonIgnore]
    public string AppIdLabel => "Steam AppID: " + AppId.ToString(CultureInfo.InvariantCulture);

    [JsonIgnore]
    public string LaunchUri => "steam://rungameid/" + AppId.ToString(CultureInfo.InvariantCulture);
}
