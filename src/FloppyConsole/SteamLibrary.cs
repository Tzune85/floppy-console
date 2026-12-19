using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using Microsoft.Win32;

namespace FloppyConsole;

internal sealed record SteamLibrary(Cartridge[] Games, int Skipped)
{
    private static bool Unreadable(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or SecurityException or ArgumentException;

    private static IEnumerable<string> SteamRoots()
    {
        foreach (var key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam",
            @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam" })
        {
            foreach (var name in new[] { "SteamPath", "InstallPath" })
            {
                string? path;
                try { path = Registry.GetValue(key, name, null) as string; }
                catch (Exception ex) when (Unreadable(ex)) { continue; }
                if (!string.IsNullOrWhiteSpace(path)) yield return path;
            }
        }
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
            yield return Path.Combine(Environment.GetFolderPath(folder), "Steam");
    }

    // Reject UNC paths and check each ancestor before following a library path.
    private static string? LocalLibrary(string root)
    {
        if (!Path.IsPathFullyQualified(root) || root[1] != ':' || !char.IsAsciiLetter(root[0])) return null;
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (new DriveInfo(path[..3]).DriveType != DriveType.Fixed) return null;
        if (!Path.GetFileName(path).Equals("steamapps", StringComparison.OrdinalIgnoreCase))
            path = Path.Combine(path, "steamapps");
        var current = path[..3];
        foreach (var part in path[3..].Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            if (!IsDirectory(current)) return null;
        }
        return path;
    }

    private static bool IsDirectory(string path)
    {
        try
        {
            const FileAttributes mask = FileAttributes.Directory | FileAttributes.ReparsePoint;
            return (File.GetAttributes(path) & mask) == FileAttributes.Directory;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    internal static SteamLibrary Discover(CancellationToken token, IEnumerable<string>? roots = null)
    {
        token.ThrowIfCancellationRequested();
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var games = new Dictionary<uint, Cartridge>();
        int skipped = 0;
        foreach (var root in roots ?? SteamRoots())
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var library = LocalLibrary(root);
                if (library is null || !libraries.Add(library)) continue;
                var vdf = Path.Combine(library, "libraryfolders.vdf");
                if (!File.Exists(vdf) || File.GetAttributes(vdf).HasFlag(FileAttributes.ReparsePoint)) continue;
                var folders = SteamKeyValues.Read(vdf, 4 * 1024 * 1024, token).Section("libraryfolders");
                if (folders is null) { skipped++; continue; }
                foreach (var (index, entry) in folders)
                {
                    token.ThrowIfCancellationRequested();
                    if (!uint.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out _)) continue;
                    var path = entry as string ?? (entry as SteamKeyValues)?.Text("path");
                    if (path is null) continue;
                    try
                    {
                        if (LocalLibrary(path) is { } extra) libraries.Add(extra);
                    }
                    catch (Exception ex) when (Unreadable(ex)) { skipped++; }
                }
            }
            catch (Exception ex) when (Unreadable(ex)) { skipped++; }
        }

        foreach (var library in libraries.Order(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var common = Path.Combine(library, "common");
                if (!IsDirectory(common)) continue;
                foreach (var file in Directory.EnumerateFiles(library, "appmanifest_*.acf"))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if (File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) continue;
                        var state = SteamKeyValues.Read(file, 1024 * 1024, token).Section("AppState");
                        if (state is null || !uint.TryParse(state.Text("StateFlags"), out uint flags) || (flags & 4) == 0)
                            continue;
                        var game = Cartridge.FromSteam(state.Text("name"), state.Text("appid"));
                        if (game is null || !Path.GetFileName(file).Equals($"appmanifest_{game.AppId}.acf", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string? folder = state.Text("installdir");
                        if (string.IsNullOrWhiteSpace(folder) || folder.TrimEnd() is "." or ".." ||
                            folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !IsDirectory(Path.Combine(common, folder)))
                            continue;
                        games.TryAdd(game.AppId, game);
                    }
                    catch (Exception ex) when (Unreadable(ex)) { skipped++; }
                }
            }
            catch (Exception ex) when (Unreadable(ex)) { skipped++; }
        }
        return new SteamLibrary(games.Values.OrderBy(game => game.DisplayTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(game => game.AppId).ToArray(), skipped);
    }
}
