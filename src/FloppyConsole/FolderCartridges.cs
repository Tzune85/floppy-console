using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace FloppyConsole;

internal sealed record WritePlan(string Root, Cartridge Game, byte[]? Original)
{
    public string Destination => Path.Combine(Root, "cartridge.json");
}

internal sealed record ExportResult(int Created, int Existing, int Failed);

// Manager operations are limited to ordinary subdirectories on local fixed drives.
internal static class FolderCartridges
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
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) throw UnsafeFolder();
        return true;
    }

    internal static Cartridge Read(string path)
    {
        var root = CheckFolder(path);
        if (!HasManifest(root)) throw new InvalidDataException(UiText.Get("MissingManifest"));
        return Cartridge.Read(root);
    }

    internal static WritePlan Prepare(string path, Cartridge game)
    {
        var root = CheckFolder(path);
        return new(root, game, HasManifest(root) ? Cartridge.ReadBytes(Path.Combine(root, "cartridge.json")) : null);
    }

    // Recheck the exact bytes that were present when the overwrite was offered.
    // A new file is always published by a non-overwriting rename.
    internal static void Write(WritePlan plan, CancellationToken token, Action? onCommitted = null)
    {
        token.ThrowIfCancellationRequested();
        var root = CheckFolder(plan.Root);
        var game = plan.Game;
        game.Validate();
        Directory.CreateDirectory(root);
        CheckFolder(root);
        var temporary = Path.Combine(root, $".cartridge-{Guid.NewGuid():N}.tmp");
        bool staged = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                staged = true;
                stream.Write(Encoding.UTF8.GetBytes(game.ManifestJson()));
            }
            CheckFolder(root);
            if (HasManifest(root) != (plan.Original is not null) ||
                (plan.Original is not null && !Cartridge.ReadBytes(plan.Destination).AsSpan().SequenceEqual(plan.Original)))
                throw new InvalidDataException(UiText.Get("ChangedCartridge"));
            token.ThrowIfCancellationRequested();
            if (plan.Original is null) File.Move(temporary, plan.Destination);
            else File.Replace(temporary, plan.Destination, null);
            staged = false;
            // The file is now visible, even if read-back fails or the caller stopped waiting.
            onCommitted?.Invoke();
            if (Read(root) != game) throw new InvalidDataException(UiText.Get("ReadBackFailed"));
        }
        finally
        {
            if (staged) File.Delete(temporary);
        }
    }

    // Match Export-SteamCartridges.ps1 so existing exports are recognized.
    internal static string ExportName(Cartridge game)
    {
        var name = Regex.Replace(game.Title ?? "", @"[<>:""/\\|?*\x00-\x1f]", "_").Trim(' ', '.');
        name = Regex.Replace(name, @"\p{Cf}", "").Trim(' ', '.');
        if (name.Length > 60) name = name[..(char.IsHighSurrogate(name[59]) ? 59 : 60)].TrimEnd(' ', '.');
        return $"{(name.Length == 0 ? "Game" : name)} [{game.AppId}]";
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
