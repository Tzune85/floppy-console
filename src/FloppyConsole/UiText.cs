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
    public static string Settings => Get(nameof(Settings));
    public static string StartupGroup => Get(nameof(StartupGroup));
    public static string Reader => Get(nameof(Reader));
    public static string Language => Get(nameof(Language));
    public static string Splash => Get(nameof(Splash));
    public static string StartWithWindows => Get(nameof(StartWithWindows));
    public static string LoginHint => Get(nameof(LoginHint));
    public static string GameLaunchGroup => Get(nameof(GameLaunchGroup));
    public static string AutoLaunch => Get(nameof(AutoLaunch));
    public static string AutoLaunchHint => Get(nameof(AutoLaunchHint));
    public static string FeedbackGroup => Get(nameof(FeedbackGroup));
    public static string Sounds => Get(nameof(Sounds));
    public static string LaunchAnimation => Get(nameof(LaunchAnimation));
    public static string Save => Get(nameof(Save));
    public static string Cancel => Get(nameof(Cancel));
    public static string Manager => Get(nameof(Manager));
    public static string ManagerShortcut => Get(nameof(ManagerShortcut));
    public static string GameCatalog => Get(nameof(GameCatalog));
    public static string Platform => Get(nameof(Platform));
    public static string PlatformFilter => Get(nameof(PlatformFilter));
    public static string CartridgePreview => Get(nameof(CartridgePreview));
    public static string GameTitle => Get(nameof(GameTitle));
    public static string SearchGames => Get(nameof(SearchGames));
    public static string ManualEntry => Get(nameof(ManualEntry));
    public static string Refresh => Get(nameof(Refresh));
    public static string CopyManifest => Get(nameof(CopyManifest));
    public static string Close => Get(nameof(Close));
    public static string Export => Get(nameof(Export));
    public static string ExportFolder => Get(nameof(ExportFolder));
    public static string ExportHint => Get(nameof(ExportHint));
    public static string ExportOne => Get(nameof(ExportOne));
    public static string ExportAll => Get(nameof(ExportAll));
    public static string Browse => Get(nameof(Browse));
    public static string SimFolder => Get(nameof(SimFolder));
    public static string ReadSlot => Get(nameof(ReadSlot));
    public static string WriteSlot => Get(nameof(WriteSlot));
    public static string VerifySlot => Get(nameof(VerifySlot));
    public static string WriteTitle => Get(nameof(WriteTitle));
}
