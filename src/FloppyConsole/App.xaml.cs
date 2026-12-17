using System;
using System.Windows;
using System.Threading;
using System.Threading.Tasks;

namespace FloppyConsole;

public partial class App : Application
{
    private Mutex? _instance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Explicit packaging diagnostics: never create a monitor, tray or launcher.
        if (e.Args.Length > 0 && e.Args[0] == "--package-check")
        {
            Shutdown(e.Args.Length == 2 ? PackageCheck.Run(e.Args[1]) : 2);
            return;
        }
        try
        {
            var store = SettingsStore.Local();
            var (settings, failed) = await Task.Run(store.Load);
            if (Dispatcher.HasShutdownStarted) return;
            var options = MonitorOptions.Parse(e.Args, settings);
            UiText.Select(options.Language);
            var mutex = new Mutex(true, @"Local\FloppyConsole", out bool firstInstance);
            if (!firstInstance)
            {
                mutex.Dispose();
                MessageBox.Show(UiText.Get("AlreadyRunning"),
                    "Floppy Console", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
            _instance = mutex;
            var launcher = new MainWindow(options, settings: settings, store: store, settingsLoadFailed: failed);
            MainWindow = launcher;
            launcher.PresentStartup();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Floppy Console", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        // Respect cancellation by any session-ending event handler.
        if (!e.Cancel && MainWindow is MainWindow window) window.PrepareExit();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (MainWindow is MainWindow window) window.PrepareExit();
        if (_instance is not null)
        {
            _instance.ReleaseMutex();
            _instance.Dispose();
            _instance = null;
        }
        base.OnExit(e);
    }
}
