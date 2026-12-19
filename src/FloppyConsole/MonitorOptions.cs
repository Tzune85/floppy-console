using System;
using System.IO;
using System.Globalization;

namespace FloppyConsole;

internal sealed record MonitorOptions(string Root, bool IsSimulation, bool Live, string Language = "it", bool StartInTray = false)
{
    public static MonitorOptions Parse(string[] args, LauncherSettings? defaults = null)
    {
        defaults ??= new();
        string root = defaults.Drive + @":\";
        bool simulation = false, sourceSpecified = false;
        bool startInTray = false;
        bool? live = null;
        string? language = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--tray" when !startInTray:
                    startInTray = true;
                    break;
                case "--test-folder" when i + 1 < args.Length && !sourceSpecified:
                    root = Path.GetFullPath(args[++i]);
                    simulation = true;
                    sourceSpecified = true;
                    break;
                case "--drive" when i + 1 < args.Length && !sourceSpecified:
                    var value = args[++i].TrimEnd('\\', ':');
                    if (value.Length != 1 || !char.IsAsciiLetter(value[0]))
                        throw new ArgumentException(UiText.Get("DriveLetter", CultureInfo.GetCultureInfo(language ?? defaults.Language)));
                    root = char.ToUpperInvariant(value[0]) + @":\";
                    sourceSpecified = true;
                    break;
                case "--language" when language is null && i + 1 < args.Length:
                    var candidate = args[++i].ToLowerInvariant();
                    if (candidate is not ("it" or "en"))
                        throw new ArgumentException(UiText.Get("Arguments", CultureInfo.GetCultureInfo(defaults.Language)));
                    language = candidate;
                    break;
                case "--live" when live != false:
                    live = true;
                    break;
                case "--dry-run" when live != true:
                    live = false;
                    break;
                default:
                    throw new ArgumentException(UiText.Get("Arguments", CultureInfo.GetCultureInfo(language ?? defaults.Language)));
            }
        }
        // Physical use is live by default; a test folder stays dry unless explicitly enabled.
        return new(root, simulation, live ?? !simulation, language ?? defaults.Language, startInTray);
    }
}
