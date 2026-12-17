using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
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
        var bytes = ReadBytes(Path.Combine(root, "cartridge.json"));
        // Accept an optional UTF-8 BOM, while counting it toward the on-disk limit.
        int offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        var result = JsonSerializer.Deserialize<Cartridge>(bytes.AsSpan(offset));
        if (result is null) throw new InvalidDataException(UiText.Get("InvalidManifest"));
        result.Validate();
        return result;
    }

    internal void Validate()
    {
        if (Version != 1 || !ValidTitle(Title) || AppId == 0 ||
            !string.Equals(Platform, "steam", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(UiText.Get("InvalidManifest"));
    }

    internal static byte[] ReadBytes(string path)
    {
        using var stream = File.OpenRead(path);
        const int maxSize = 4096;
        if (stream.Length > maxSize) throw new InvalidDataException(UiText.Get("ManifestTooLarge"));
        var bytes = new byte[maxSize + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        if (count > maxSize) throw new InvalidDataException(UiText.Get("ManifestTooLarge"));
        return bytes[..count];
    }

    internal static bool ValidTitle(string? title) => !string.IsNullOrWhiteSpace(title) && title.Length <= 100;

    internal static Cartridge? FromSteam(string? title, string? appId) =>
        ValidTitle(title) && uint.TryParse(appId, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) && id > 0
            ? new Cartridge(1, title, "steam", id) : null;

    // The preview and clipboard are plain JSON. Keep apostrophes and accents
    // readable, but escape hidden formatting when the display title differs.
    private static readonly JsonSerializerOptions PlainText = new()
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonSerializerOptions EscapedText = new() { WriteIndented = true };
    internal string ManifestJson() => JsonSerializer.Serialize(this, Title == DisplayTitle ? PlainText : EscapedText);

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
            return text.Length == 0 ? UiText.Get("TitleUnavailable") : text.ToString();
        }
    }

    [JsonIgnore]
    public string AppIdLabel => "Steam AppID: " + AppId.ToString(CultureInfo.InvariantCulture);

    [JsonIgnore]
    public string LaunchUri => "steam://rungameid/" + AppId.ToString(CultureInfo.InvariantCulture);
}
