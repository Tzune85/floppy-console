using System;
using System.IO;
using System.Text.Json;

namespace FloppyConsole;

// Only user preferences belong here. Launch mode and simulation paths are process-only.
internal sealed record LauncherSettings
{
    public char Drive { get; init; } = 'A';
    public string Language { get; init; } = "it";
    public bool Sounds { get; init; } = true;
    public bool LaunchAnimation { get; init; } = true;
    public bool AutoLaunch { get; init; }
    public bool Splash { get; init; } = true;

    internal bool IsValid => Drive is >= 'A' and <= 'Z' && Language is "it" or "en";
}

internal sealed class SettingsStore(string path, IStartupRegistration startup)
{
    internal IStartupRegistration Startup { get; } = startup;

    internal static SettingsStore Local() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FloppyConsole", "settings.json"), new WindowsStartup());

    internal (LauncherSettings Settings, bool Failed) Load()
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length <= 16384 && JsonSerializer.Deserialize<LauncherSettings>(file) is { IsValid: true } settings)
                return (settings, false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return (new(), false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Keep the original file until the user explicitly saves new preferences.
        }
        return (new(), true);
    }

    internal void Save(LauncherSettings settings)
    {
        if (!settings.IsValid) throw new ArgumentException(nameof(settings));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(file, settings);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
