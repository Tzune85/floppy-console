using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using Microsoft.Win32;

namespace FloppyConsole;

internal sealed record GameLibrary(Cartridge[] Games, int Skipped)
{
    internal static GameLibrary Discover(CancellationToken token)
    {
        var steam = SteamLibrary.Discover(token);
        var gog = new GogLibrary().Discover(token);
        return new(steam.Games.Concat(gog.Games)
            .OrderBy(game => game.DisplayTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(game => game.Platform).ThenBy(game => game.AppId).ToArray(), steam.Skipped + gog.Skipped);
    }
}

// Only the machine-wide installer registration supplies launch data. Never
// interpret a manifest title, executable path, command line or URL as a target.
internal sealed record GogInstallation(uint Id, string? Name, string Root, string Exe,
    string? WorkingDir = null, string? LaunchParam = null)
{
    internal ProcessStartInfo StartInfo()
    {
        static InvalidDataException Invalid() => new(UiText.Get("GogUnavailable"));

        static string LocalPath(string path)
        {
            if (!Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) || path[1] != ':')
                throw Invalid();
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (full.Length <= 3 || full.AsSpan(3).Contains(':')) throw Invalid();
            return full;
        }

        static void CheckPath(string path, bool file)
        {
            var current = path[..3];
            foreach (var part in path[3..].Split(Path.DirectorySeparatorChar))
            {
                if (part.EndsWith(' ') || part.EndsWith('.') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw Invalid();
                current = Path.Combine(current, part);
                var attributes = File.GetAttributes(current) & (FileAttributes.Directory | FileAttributes.ReparsePoint);
                if (attributes != (file && current == path ? 0 : FileAttributes.Directory)) throw Invalid();
            }
        }

        var root = LocalPath(Root);
        var exe = LocalPath(Exe);
        var work = string.IsNullOrWhiteSpace(WorkingDir) ? root : LocalPath(WorkingDir);
        if (!exe.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetExtension(exe).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            !(work.Equals(root, StringComparison.OrdinalIgnoreCase) ||
              work.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) ||
            new DriveInfo(root[..3]).DriveType != DriveType.Fixed)
            throw Invalid();
        CheckPath(exe, file: true);
        CheckPath(work, file: false);
        return new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = work, Arguments = LaunchParam ?? "" };
    }
}

internal sealed class GogLibrary(Func<uint?, IEnumerable<GogInstallation>>? registrations = null)
{
    private readonly Func<uint?, IEnumerable<GogInstallation>> _read = registrations ?? Installed;

    private static bool Unavailable(Exception ex) => ex is IOException or InvalidDataException or
        UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException;

    private static IEnumerable<GogInstallation> Installed(uint? requested)
    {
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var games = machine.OpenSubKey(@"SOFTWARE\GOG.com\Games");
            if (games is null) continue;
            string[] keys = requested is uint id ? [id.ToString(CultureInfo.InvariantCulture)] : games.GetSubKeyNames();
            foreach (var key in keys)
            {
                if (!uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var gameId) ||
                    gameId == 0 || key != gameId.ToString(CultureInfo.InvariantCulture)) continue;
                using var game = games.OpenSubKey(key);
                string? Value(string name) => game?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                // DLC registrations typically have no executable.
                if (Value("gameID") != key || Value("exe") is not { Length: > 0 } exe ||
                    Value("path") is not { Length: > 0 } root) continue;
                yield return new(gameId, Value("gameName"), root, exe, Value("workingDir"), Value("launchParam"));
            }
        }
    }

    internal GameLibrary Discover(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var games = new Dictionary<uint, Cartridge>();
        int skipped = 0;
        try
        {
            foreach (var install in _read(null))
            {
                token.ThrowIfCancellationRequested();
                if (games.ContainsKey(install.Id)) continue;
                try
                {
                    var game = new Cartridge(1, install.Name, "gog", install.Id);
                    game.Validate();
                    install.StartInfo();
                    games.Add(game.AppId, game);
                }
                catch (Exception ex) when (Unavailable(ex)) { skipped++; }
            }
        }
        catch (Exception ex) when (Unavailable(ex)) { skipped++; }
        return new([.. games.Values], skipped);
    }

    // Reopen only this ID on each attempt, including F9 and dry runs.
    internal ProcessStartInfo Resolve(uint id)
    {
        try
        {
            foreach (var install in _read(id))
            {
                if (install.Id != id || id == 0) continue;
                try { return install.StartInfo(); }
                catch (Exception ex) when (Unavailable(ex)) { }
            }
        }
        catch (Exception ex) when (Unavailable(ex)) { }
        throw new InvalidDataException(UiText.Get("GogUnavailable"));
    }
}
