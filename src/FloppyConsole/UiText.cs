using System;
using System.Globalization;
using System.Resources;

namespace FloppyConsole;

// Selected once before creating any windows or monitor workers.
// Explicit culture keeps resources consistent on background threads.
public static class UiText
{
    private static readonly ResourceManager Resources = new("FloppyConsole.UiStrings", typeof(UiText).Assembly);
    private static CultureInfo _culture = CultureInfo.GetCultureInfo("it");

    internal static void Select(string language) => _culture = CultureInfo.GetCultureInfo(language);
    internal static string Get(string key) => Get(key, _culture);
    internal static string Get(string key, CultureInfo culture) =>
        Resources.GetString(key, culture) ?? throw new InvalidOperationException("Missing UI resource: " + key);

    public static string Minimize => Get(nameof(Minimize));
    public static string HideToTray => Get(nameof(HideToTray));
    public static string Maximize => Get(nameof(Maximize));
    public static string Restore => Get(nameof(Restore));
    public static string CartridgeLabel => Get(nameof(CartridgeLabel));
    public static string InitialReady => Get(nameof(InitialReady));
    public static string Initializing => Get(nameof(Initializing));
    public static string BootAutomation => Get(nameof(BootAutomation));
    public static string LogAutomation => Get(nameof(LogAutomation));
    public static string LogLabel => Get(nameof(LogLabel));
    public static string Exit => Get(nameof(Exit));
    public static string Enter => Get(nameof(Enter));
    public static string Launch => Get(nameof(Launch));
    public static string Pause => Get(nameof(Pause));
}
