using System;
using System.IO;
using Microsoft.Win32;

namespace FloppyConsole;

internal interface IStartupRegistration
{
    bool Enabled { get; set; }
}

// Registration is separate from the preferences file and only changed by an explicit edit.
internal sealed class WindowsStartup : IStartupRegistration
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "FloppyConsole";

    internal static string Command(string exe) => $"\"{exe}\" --tray";

    public bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(Name) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (value)
            {
                var exe = Environment.ProcessPath;
                if (exe is null || !Path.GetFileName(exe).Equals("FloppyConsole.exe", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException();
                key.SetValue(Name, Command(exe), RegistryValueKind.String);
            }
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
