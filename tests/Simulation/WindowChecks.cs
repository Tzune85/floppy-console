using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using FloppyConsole;

internal static class WindowChecks
{
    public static void Run(bool english = false)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { CheckWindow(english); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new InvalidOperationException("Window check failed.", failure);
    }

    private sealed class FaultingProbe(IDriveProbe inner) : IDriveProbe
    {
        public volatile bool FailReadiness;
        public bool IsReady() => FailReadiness ? throw new IOException("Simulated reader failure") : inner.IsReady();
        public Cartridge ReadCartridge() => inner.ReadCartridge();
        public string? ReadDescription() => inner.ReadDescription();
    }

    private sealed class FakeStartup : IStartupRegistration
    {
        private bool _enabled;
        public int Writes { get; private set; }
        public bool Enabled
        {
            get => _enabled;
            set { Writes++; _enabled = value; }
        }
    }

    private static void CheckWindow(bool english)
    {
        var temp = Directory.CreateTempSubdirectory("floppy-window-");
        var slot = Path.Combine(temp.FullName, "drive");
        var disk = temp.CreateSubdirectory("sample").FullName;
        var blank = temp.CreateSubdirectory("blank").FullName;
        var second = temp.CreateSubdirectory("second").FullName;
        File.WriteAllText(Path.Combine(second, "cartridge.json"),
            """{"version":1,"title":"\u202ePortal\u202c\n","platform":"steam","appId":400}""", new UTF8Encoding(true));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "sample.json"), Path.Combine(disk, "cartridge.json"));
        UiText.Select(english ? "en" : "it");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var options = MonitorOptions.Parse(["--test-folder", slot, "--dry-run", "--language", english ? "en" : "it"]);
        var probe = new FaultingProbe(new DriveProbe(options));
        var startup = new FakeStartup();
        var preferences = Path.Combine(temp.FullName, "settings.json");
        var store = new SettingsStore(preferences, startup);
        var window = new MainWindow(options, new DriveAccess(probe), store: store)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000,
            ShowInTaskbar = false, ShowActivated = false
        };
        var version = (TextBlock)window.FindName("VersionText");
        var launch = (Button)window.FindName("LaunchButton");
        var status = (TextBlock)window.FindName("StatusText");
        var progress = (TextBlock)window.FindName("BootProgress");
        var target = (TextBlock)window.FindName("LaunchTargetText");
        var mode = (Border)window.FindName("ModeBox");
        var modeText = (TextBlock)window.FindName("ModeText");
        var log = (ListBox)window.FindName("LogList");
        int Requests() => log.Items.Cast<MainWindow.LogEntry>().Count(item => item.Message.Contains(UiText.Get("Simulation") + "steam://rungameid/"));
        var visibilityTrace = new List<string>();
        var clock = Stopwatch.StartNew();
        window.IsVisibleChanged += (_, _) => visibilityTrace.Add(
            $"{clock.ElapsedMilliseconds} ms: IsVisible={window.IsVisible}, State={window.WindowState}, Status={status.Text}, Requests={Requests()}");
        string Snapshot() => $"Visible={window.IsVisible}, WindowState={window.WindowState}, " +
            $"Requests={Requests()}, Status={status.Text}, LaunchEnabled={launch.IsEnabled}, Progress={progress.Visibility}";
        void CheckTarget(string? label, string? uri = null)
        {
            if (label is null)
            {
                if (target.Visibility != Visibility.Collapsed || target.Text != "" || target.ToolTip is not null)
                    throw new Exception("Stale launch target remains visible. " + Snapshot());
            }
            else if (!target.IsVisible || target.Text != label || !Equals(target.ToolTip, uri))
                throw new Exception($"Incorrect launch target: {target.Text}, {target.ToolTip}. " + Snapshot());
        }
        void Click() => launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        async Task<SettingsWindow> OpenSettings()
        {
            window.SettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dialog = app.Windows.OfType<SettingsWindow>().Single();
            await WaitFor(() => dialog.LoginChoice.IsEnabled, "read startup setting");
            return dialog;
        }

        async Task CheckSettings()
        {
            var shortcut = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window),
                Environment.TickCount, Key.F1) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            window.RaiseEvent(shortcut);
            if (!shortcut.Handled || app.Windows.OfType<SettingsWindow>().Count() != 1)
                throw new Exception("F1 did not open settings.");
            var dialog = await OpenSettings(); // Reuse the same window.
            if (dialog.Title != (english ? "Settings" : "Impostazioni") || dialog.VersionText.Text != version.Text ||
                dialog.LanguageChoice.SelectedIndex != 0 || dialog.DriveChoice.SelectedIndex != 0 ||
                dialog.LoginChoice.IsChecked != false || dialog.SplashChoice.IsChecked != true ||
                dialog.AnimationChoice.IsChecked != true || dialog.SoundsChoice.IsChecked != true)
                throw new Exception("Incorrect language or settings defaults.");
            dialog.LoginChoice.IsChecked = true;
            dialog.SoundsChoice.IsChecked = false;
            dialog.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (dialog.IsVisible || File.Exists(preferences) || startup.Writes != 0)
                throw new Exception("Cancel changed preferences.");

            dialog = await OpenSettings();
            dialog.DriveChoice.SelectedIndex = 1;
            dialog.LanguageChoice.SelectedIndex = 1;
            dialog.SoundsChoice.IsChecked = dialog.SplashChoice.IsChecked = dialog.AnimationChoice.IsChecked = false;
            dialog.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !dialog.IsVisible, "save settings");
            var (saved, failed) = await Task.Run(store.Load);
            if (failed || saved.Drive != 'B' || saved.Language != "en" || saved.Sounds || saved.Splash ||
                saved.LaunchAnimation || startup.Writes != 0 || !launch.IsEnabled || Requests() != 1)
                throw new Exception("Preferences were lost or saving changed the pending offer.");

            dialog = await OpenSettings();
            if (dialog.DriveChoice.SelectedIndex != 1 || dialog.LanguageChoice.SelectedIndex != 1 ||
                dialog.SoundsChoice.IsChecked != false || dialog.Title != (english ? "Settings" : "Impostazioni"))
                throw new Exception("Settings were not retained or changed the running language.");
            dialog.LoginChoice.IsChecked = true;
            dialog.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !dialog.IsVisible, "opt into simulated Windows startup");
            if (!startup.Enabled || startup.Writes != 1) throw new Exception("Unexpected Windows startup changes.");
            dialog = await OpenSettings();
            if (dialog.LoginChoice.IsChecked != true) throw new Exception("Startup state was not read back.");
            dialog.LoginChoice.IsChecked = false;
            dialog.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !dialog.IsVisible, "disable simulated Windows startup");
            if (startup.Enabled || startup.Writes != 2) throw new Exception("Could not disable Windows startup.");
            Console.WriteLine("Passed: localized settings, cancel, save, reopen, explicit startup opt-in and pending offer.");
        }

        StartupSplash ShowSplash()
        {
            var splash = new StartupSplash(window)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000
            };
            splash.Show();
            return splash;
        }

        async Task Exercise()
        {
            if (!Equals(launch.Content, english ? "Launch" : "Avvia") ||
                !Equals(((Button)window.FindName("ToggleButton")).Content, english ? "Pause" : "Pausa") ||
                !Equals(((Button)window.FindName("ExitButton")).Content, english ? "Exit" : "Esci"))
                throw new Exception("Incorrect language in desktop controls.");
            if (version.Text != "v" + typeof(MainWindow).Assembly.GetName().Version!.ToString(3))
                throw new Exception("Displayed version does not match the application assembly.");
            var splash = ShowSplash();
            var duration = Stopwatch.StartNew();
            if (!splash.IsVisible || splash.ShowActivated || splash.IsActive || splash.ShowInTaskbar ||
                app.MainWindow != window || splash.VersionText.Text != version.Text ||
                splash.InitializingText.Text != (english ? "INITIALIZING..." : "INIZIALIZZAZIONE..."))
                throw new Exception("Incorrect startup splash, language, version or activation.");
            int Filled() => splash.Blocks.Children.Cast<UIElement>().Count(block => block.Opacity == 1);
            int initial = Filled();
            await WaitFor(() => Filled() > initial, "splash animation");
            await WaitFor(() => !splash.IsVisible, "splash auto-close");
            if (duration.ElapsedMilliseconds < 1700 || Filled() != splash.Blocks.Children.Count || Requests() != 0)
                throw new Exception("Splash closed prematurely or triggered a launch.");
            Console.WriteLine($"Passed: localized startup splash, animated blocks and auto-close ({duration.ElapsedMilliseconds} ms).");
            await WaitFor(() => status.Text == UiText.Get("Insert"), "empty slot");
            if (window.IsVisible || launch.IsEnabled) throw new Exception("Expected idle tray.");
            CheckTarget(null);
            var interrupted = ShowSplash();
            Directory.Move(blank, slot);
            await WaitFor(() => status.Text == "DISK READ ERROR" && window.IsVisible, "blank disk error from tray");
            if (interrupted.IsVisible) throw new Exception("Splash remained visible over the disk error.");
            if (launch.IsEnabled || status.Foreground != window.FindResource("DiskErrorRed"))
                throw new Exception("Expected a red, non-launchable disk error.");
            CheckTarget(null);
            await CheckChrome(window);
            await Task.Delay(2200);
            if (window.IsVisible) throw new Exception("Repeated error prompt for the same disk.");
            Directory.Move(slot, blank);
            await WaitFor(() => status.Text == UiText.Get("Insert"), "blank disk ejection");
            if (status.Foreground == window.FindResource("DiskErrorRed"))
                throw new Exception("Read error color persisted after ejection.");
            Directory.Move(disk, slot);
            await WaitFor(() => launch.IsEnabled && window.IsVisible, "cartridge prompt");
            if (status.Text != "Cyberpunk 2077" || Requests() != 0) throw new Exception("Unexpected initial prompt.");
            CheckTarget("Steam AppID: 1091500", "steam://rungameid/1091500");
            if (!mode.IsVisible || modeText.Text != "DRY RUN")
                throw new Exception("Dry-run mode must be clearly indicated.");
            probe.FailReadiness = true;
            int ReaderErrors() => log.Items.Cast<MainWindow.LogEntry>().Count(item => item.Message == "Simulated reader failure");
            await WaitFor(() => ReaderErrors() == 1, "reader failure with pending offer");
            await Task.Delay(2200);
            if (!launch.IsEnabled || status.Text != "Cyberpunk 2077" || ReaderErrors() != 1)
                throw new Exception("Reader error destroyed the pending offer or repeated.");
            CheckTarget("Steam AppID: 1091500", "steam://rungameid/1091500");
            probe.FailReadiness = false;
            Click();
            Click();
            if (launch.IsEnabled || !progress.IsVisible) throw new Exception("Expected loading animation.");
            CheckTarget("Steam AppID: 1091500", "steam://rungameid/1091500");
            string firstFrame = progress.Text;
            await WaitFor(() => progress.IsVisible && progress.Text != firstFrame, "animated blocks");
            await WaitFor(() => !window.IsVisible, "return to tray");
            await Task.Delay(1500);
            if (Requests() != 1)
                throw new Exception($"Expected exactly one confirmed request. {Snapshot()}");
            if (window.IsVisible)
                throw new Exception($"Window became visible again after the confirmed request. {Snapshot()}");
            CheckTarget(null);
            if (log.Items.Cast<MainWindow.LogEntry>().Any(item => item.Message.StartsWith(UiText.Get("AudioUnavailable"), StringComparison.Ordinal)))
                throw new Exception("Chime playback failed.");
            Directory.Move(slot, disk);
            await WaitFor(() => status.Text == UiText.Get("Insert"), "ejection");
            Directory.Move(disk, slot);
            await WaitFor(() => launch.IsEnabled && window.IsVisible, "second insertion");
            Directory.Move(slot, disk);
            await WaitFor(() => !launch.IsEnabled && status.Text == UiText.Get("Insert"), "unconfirmed ejection");
            CheckTarget(null);
            Click();
            if (Requests() != 1 || progress.IsVisible) throw new Exception("Ejected cartridge was actionable.");
            Directory.Move(second, slot);
            await WaitFor(() => launch.IsEnabled && status.Text == "Portal", "new game after unconfirmed ejection");
            if (Requests() != 1) throw new Exception("New cartridge launched without confirmation.");
            CheckTarget("Steam AppID: 400", "steam://rungameid/400");
            await CheckSettings();
            CheckTarget("Steam AppID: 400", "steam://rungameid/400");
            File.WriteAllText(Path.Combine(slot, "cartridge.json"), "{}");
            Click();
            if (progress.IsVisible) throw new Exception("Launch animation was disabled in settings.");
            await WaitFor(() => status.Text == UiText.Get("LaunchFailed"), "changed manifest");
            if (!window.IsVisible || launch.IsEnabled || Requests() != 1) throw new Exception("Stale prompt launched.");
            CheckTarget(null);
        }

        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            try { await Exercise(); }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Window check diagnostics: " + Snapshot());
                Console.Error.WriteLine("Visibility changes:");
                foreach (var entry in visibilityTrace) Console.Error.WriteLine(entry);
                Console.Error.WriteLine("Event log:");
                foreach (var entry in log.Items.Cast<MainWindow.LogEntry>())
                    Console.Error.WriteLine($"{entry.Time} {entry.Message}");
                failure = ex;
            }
            finally
            {
                // The same idempotent cleanup is used by Windows session ending.
                window.PrepareExit();
                window.PrepareExit();
                ((Button)window.FindName("ExitButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        };
        try { app.Run(); }
        finally { temp.Delete(recursive: true); }
        if (failure is not null) throw new InvalidOperationException("Cartridge workflow failed.", failure);
        Console.WriteLine("Passed: tray, insertion prompt, confirmation, animation, single launch, tray return, safe title, BOM, AppID preview and stale cartridge rejection.");
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint hwnd, uint message, nint wParam, nint lParam);

    private static async Task CheckChrome(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var panel = (FrameworkElement)window.Content;
        var maximize = (Button)window.FindName("MaximizeButton");
        var minimize = (Button)window.FindName("MinimizeButton");
        var close = (Button)window.FindName("CloseButton");

        static nint ScreenPoint(Point point) => ((int)point.X & 0xFFFF) | ((int)point.Y << 16);
        void CheckHit(Point point, int expected)
        {
            nint hit = SendMessage(hwnd, 0x0084 /* WM_NCHITTEST */, 0, ScreenPoint(point));
            if (hit != expected) throw new Exception($"Chrome hit test at {point}: expected {expected}, got {hit}.");
        }

        window.UpdateLayout();
        var caption = panel.PointToScreen(new Point(120, 17));
        CheckHit(caption, 2); // HTCAPTION enables dragging and the system menu.
        CheckHit(panel.PointToScreen(new Point(1, panel.ActualHeight / 2)), 10); // HTLEFT
        CheckHit(panel.PointToScreen(new Point(panel.ActualWidth - 2, panel.ActualHeight - 2)), 17); // HTBOTTOMRIGHT
        foreach (var button in new[] { minimize, maximize, close })
            CheckHit(button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2)), 1); // HTCLIENT

        maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => window.WindowState == WindowState.Maximized && (string)maximize.ToolTip == UiText.Get("Restore"), "maximize");
        maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => window.WindowState == WindowState.Normal, "restore");
        SendMessage(hwnd, 0x00A3 /* WM_NCLBUTTONDBLCLK */, 2, ScreenPoint(caption));
        await WaitFor(() => window.WindowState == WindowState.Maximized, "caption double-click");
        maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => window.WindowState == WindowState.Normal, "caption restore");
        minimize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => window.WindowState == WindowState.Minimized, "minimize");
        SystemCommands.RestoreWindow(window);
        await WaitFor(() => window.WindowState == WindowState.Normal, "taskbar restore");
        close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !window.IsVisible, "close to tray");
        Console.WriteLine("Passed: native caption and resize hit tests, caption buttons, double-click maximize, close to tray.");
    }

    private static async Task WaitFor(Func<bool> condition, string step)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed.TotalSeconds > 8) throw new TimeoutException(step);
            await Task.Delay(25);
        }
    }
}
