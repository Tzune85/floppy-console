using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace FloppyConsole;

internal sealed record WritePlan(string Root, Cartridge Game, byte[]? Original, uint? VolumeSerial = null)
{
    public string Destination => Path.Combine(Root, "cartridge.json");
}

internal sealed record ExportResult(int Created, int Existing, int Failed);

// Export and simulation always require local fixed folders. Only the configured
// physical slot supplies a removable-volume check.
internal static class CartridgeFiles
{
    private static FileAttributes? Attributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static InvalidDataException UnsafeFolder() => new(UiText.Get("UnsafeFolder"));

    private static string CheckFolder(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) || path[1] != ':')
            throw UnsafeFolder();
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (root.Length <= 3 || new DriveInfo(root[..3]).DriveType != DriveType.Fixed)
            throw UnsafeFolder();
        var current = root[..3];
        foreach (var part in root[3..].Split(Path.DirectorySeparatorChar))
        {
            if (part.EndsWith(' ') || part.EndsWith('.') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw UnsafeFolder();
            current = Path.Combine(current, part);
            if (Attributes(current) is { } attributes &&
                (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw UnsafeFolder();
        }
        return root;
    }

    private static bool HasManifest(string root)
    {
        if (Attributes(Path.Combine(root, "cartridge.json")) is not { } attributes) return false;
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException(UiText.Get("UnsafeManifest"));
        return true;
    }

    internal static Cartridge Read(string path, Func<string, uint>? checkVolume = null)
    {
        var root = checkVolume is null ? CheckFolder(path) : path;
        checkVolume?.Invoke(root);
        return ReadManifest(root);
    }

    private static Cartridge ReadManifest(string root)
    {
        if (!HasManifest(root)) throw new InvalidDataException(UiText.Get("MissingManifest"));
        return Cartridge.Read(root);
    }

    internal static WritePlan Prepare(string path, Cartridge game, Func<string, uint>? checkVolume = null)
    {
        var root = checkVolume is null ? CheckFolder(path) : path;
        var serial = checkVolume?.Invoke(root);
        return new(root, game, HasManifest(root) ? Cartridge.ReadBytes(Path.Combine(root, "cartridge.json")) : null, serial);
    }

    private static void CheckDestination(WritePlan plan, Func<string, uint>? checkVolume)
    {
        if (checkVolume is null) CheckFolder(plan.Root);
        if (checkVolume?.Invoke(plan.Root) != plan.VolumeSerial ||
            HasManifest(plan.Root) != (plan.Original is not null) ||
            (plan.Original is not null && !Cartridge.ReadBytes(plan.Destination).AsSpan().SequenceEqual(plan.Original)))
            throw new InvalidDataException(UiText.Get("ChangedCartridge"));
    }

    // Recheck the exact bytes that were present when the overwrite was offered.
    // A new file is always published by a non-overwriting rename.
    internal static void Write(WritePlan plan, CancellationToken token, Action? onCommitted = null,
        Func<string, uint>? checkVolume = null)
    {
        token.ThrowIfCancellationRequested();
        var root = plan.Root;
        var game = plan.Game;
        game.Validate();
        if (plan.VolumeSerial.HasValue != (checkVolume is not null))
            throw new InvalidDataException(UiText.Get("ChangedCartridge"));
        if (checkVolume is null)
        {
            Directory.CreateDirectory(CheckFolder(root));
            CheckFolder(root);
        }
        else CheckDestination(plan, checkVolume);
        token.ThrowIfCancellationRequested();
        var temporary = Path.Combine(root, $".cartridge-{Guid.NewGuid():N}.tmp");
        bool staged = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                staged = true;
                stream.Write(Encoding.UTF8.GetBytes(game.ManifestJson()));
                if (checkVolume is not null) stream.Flush(flushToDisk: true);
            }
            CheckDestination(plan, checkVolume);
            token.ThrowIfCancellationRequested();
            if (plan.Original is null) File.Move(temporary, plan.Destination);
            else if (checkVolume is not null) File.Move(temporary, plan.Destination, overwrite: true);
            else File.Replace(temporary, plan.Destination, null);
            staged = false;
            // The file is now visible, even if read-back fails or the caller stopped waiting.
            onCommitted?.Invoke();
            if (checkVolume?.Invoke(root) != plan.VolumeSerial || ReadManifest(root) != game)
                throw new InvalidDataException(UiText.Get("ReadBackFailed"));
        }
        finally
        {
            if (staged)
            {
                try
                {
                    if (checkVolume?.Invoke(root) == plan.VolumeSerial) File.Delete(temporary);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // A removed disk can leave a temporary file. Preserve the original failure.
                }
            }
        }
    }

    // Match Export-SteamCartridges.ps1 so existing exports are recognized.
    internal static string ExportName(Cartridge game)
    {
        var name = Regex.Replace(game.Title ?? "", @"[<>:""/\\|?*\x00-\x1f]", "_").Trim(' ', '.');
        name = Regex.Replace(name, @"\p{Cf}", "").Trim(' ', '.');
        if (name.Length > 60) name = name[..(char.IsHighSurrogate(name[59]) ? 59 : 60)].TrimEnd(' ', '.');
        var prefix = game.IsGog ? "GOG " : "";
        return $"{(name.Length == 0 ? "Game" : name)} [{prefix}{game.AppId}]";
    }

    internal static ExportResult Export(string path, IEnumerable<Cartridge> games, string? slot, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var root = CheckFolder(path);
        var simulated = slot is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(slot));
        if (simulated is not null && (root.Equals(simulated, StringComparison.OrdinalIgnoreCase) ||
            root.StartsWith(simulated + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(UiText.Get("SeparateFolders"));
        int created = 0, existing = 0, failed = 0;
        foreach (var game in games)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var folder = CheckFolder(Path.Combine(root, ExportName(game)));
                if (folder.Equals(simulated, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(UiText.Get("SeparateFolders"));
                if (HasManifest(folder)) { existing++; continue; }
                Write(new WritePlan(folder, game, null), token);
                created++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                or System.Text.Json.JsonException) { failed++; }
        }
        return new(created, existing, failed);
    }
}
