using System;
using System.Windows;

namespace FloppyConsole;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var options = MonitorOptions.Parse(e.Args);
            MainWindow = new MainWindow(options);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Floppy Console", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
