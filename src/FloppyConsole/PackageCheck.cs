using System;
using System.Drawing;
using System.Media;
using System.Windows;

namespace FloppyConsole;

// Used by the packaging script to verify the extracted, self-contained EXE.
// No physical drive access, UI, sound playback or Steam requests.
internal static class PackageCheck
{
    public static int Run(string expectedVersion)
    {
        if (!string.Equals(AppVersion.Number, expectedVersion, StringComparison.Ordinal))
            return 3;

        try
        {
            // The English satellite must survive single-file packaging.
            if (UiText.Get("Launch", System.Globalization.CultureInfo.GetCultureInfo("it")) != "Avvia" ||
                UiText.Get("Launch", System.Globalization.CultureInfo.GetCultureInfo("en")) != "Launch")
                return 4;
            using var iconStream = Application.GetResourceStream(
                new Uri("/FloppyConsole;component/Assets/floppy-console.ico", UriKind.Relative))?.Stream;
            if (iconStream is null) return 4;
            using var icon = new Icon(iconStream);

            var assembly = typeof(PackageCheck).Assembly;
            foreach (var resource in new[] { "FloppyConsole.Launch.wav", "FloppyConsole.DiskError.wav" })
            {
                using var stream = assembly.GetManifestResourceStream(resource);
                if (stream is null) return 4;
                using var player = new SoundPlayer(stream);
                player.Load();
            }

            return 0;
        }
        catch (Exception)
        {
            return 4;
        }
    }
}
