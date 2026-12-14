using System;
using System.Windows;
using System.Threading;

namespace FloppyConsole;

public partial class App : Application
{
    private Mutex? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var options = MonitorOptions.Parse(e.Args);
            var mutex = new Mutex(true, @"Local\FloppyConsole", out bool firstInstance);
            if (!firstInstance)
            {
                mutex.Dispose();
                MessageBox.Show("Floppy Console è già in esecuzione. Chiudi l'istanza dalla tray prima di avviarne un'altra.",
                    "Floppy Console", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
            _instance = mutex;
            MainWindow = new MainWindow(options);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Floppy Console", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_instance is not null)
        {
            _instance.ReleaseMutex();
            _instance.Dispose();
            _instance = null;
        }
        base.OnExit(e);
    }
}
