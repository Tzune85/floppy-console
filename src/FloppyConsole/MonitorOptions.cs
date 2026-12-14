using System;
using System.IO;

namespace FloppyConsole;

internal sealed record MonitorOptions(string Root, bool IsSimulation, bool Live)
{
    public static MonitorOptions Parse(string[] args)
    {
        string root = @"A:\";
        bool simulation = false, sourceSpecified = false;
        bool? live = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--test-folder" when i + 1 < args.Length && !sourceSpecified:
                    root = Path.GetFullPath(args[++i]);
                    simulation = true;
                    sourceSpecified = true;
                    break;
                case "--drive" when i + 1 < args.Length && !sourceSpecified:
                    var value = args[++i].TrimEnd('\\', ':');
                    if (value.Length != 1 || !char.IsAsciiLetter(value[0]))
                        throw new ArgumentException("Specificare una lettera di unità, per esempio A:.");
                    root = char.ToUpperInvariant(value[0]) + @":\";
                    sourceSpecified = true;
                    break;
                case "--live" when live != false:
                    live = true;
                    break;
                case "--dry-run" when live != true:
                    live = false;
                    break;
                default:
                    throw new ArgumentException("Argomenti: [--drive A: | --test-folder percorso] [--live | --dry-run]");
            }
        }
        // Physical use is live by default; a test folder stays dry unless explicitly enabled.
        return new(root, simulation, live ?? !simulation);
    }
}
