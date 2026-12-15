namespace FloppyConsole;

internal static class AppVersion
{
    // Assembly version is available in both framework-dependent and single-file builds.
    public static string Number => typeof(AppVersion).Assembly.GetName().Version!.ToString(3);
    public static string Display => "v" + Number;
}
