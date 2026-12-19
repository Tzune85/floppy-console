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
            LoadLibrary = _ => new GameLibrary([new(1, "Portal", "steam", 400), new(1, "Portal 2", "steam", 620)], 0),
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
                dialog.LoginChoice.IsChecked != false || dialog.AutoLaunchChoice.IsChecked != false ||
                dialog.SplashChoice.IsChecked != true ||
                dialog.AnimationChoice.IsChecked != true || dialog.SoundsChoice.IsChecked != true)
                throw new Exception("Incorrect language or settings defaults.");
            dialog.LoginChoice.IsChecked = true;
            dialog.AutoLaunchChoice.IsChecked = true;
            dialog.SoundsChoice.IsChecked = false;
            dialog.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (dialog.IsVisible || File.Exists(preferences) || startup.Writes != 0)
                throw new Exception("Cancel changed preferences.");

            dialog = await OpenSettings();
            dialog.DriveChoice.SelectedIndex = 1;
            dialog.LanguageChoice.SelectedIndex = 1;
            dialog.AutoLaunchChoice.IsChecked = true;
            dialog.SoundsChoice.IsChecked = dialog.SplashChoice.IsChecked = dialog.AnimationChoice.IsChecked = false;
            dialog.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !dialog.IsVisible, "save settings");
            var (saved, failed) = await Task.Run(store.Load);
            if (failed || saved.Drive != 'B' || saved.Language != "en" || saved.Sounds || saved.Splash ||
                saved.LaunchAnimation || !saved.AutoLaunch || startup.Writes != 0 || !launch.IsEnabled || Requests() != 1)
                throw new Exception("Preferences were lost or saving changed the pending offer.");

            dialog = await OpenSettings();
            if (dialog.DriveChoice.SelectedIndex != 1 || dialog.LanguageChoice.SelectedIndex != 1 ||
                dialog.AutoLaunchChoice.IsChecked != true ||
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

        static void Press(Window source, Key key)
        {
            var shortcut = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(source),
                Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            source.RaiseEvent(shortcut);
            if (!shortcut.Handled) throw new Exception($"Unhandled shortcut {key}.");
        }

        async Task CheckManager()
        {
            Press(window, Key.F3);
            var manager = app.Windows.OfType<ManagerWindow>().Single();
            await WaitFor(() => manager.Games.Items.Count == 2, "load simulated Steam library");
            window.ManagerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (app.Windows.OfType<ManagerWindow>().Single() != manager || manager.VersionText.Text != version.Text)
                throw new Exception("Cartridge Manager was duplicated or displayed the wrong version.");
            manager.Search.Text = "tal 2";
            if (manager.Games.Items.Count != 1 || manager.TitleInput.Text != "Portal 2" ||
                !Equals(manager.PreviewId.ToolTip, "steam://rungameid/620") || !manager.CopyButton.IsEnabled)
                throw new Exception("Title search did not update the preview.");
            manager.Search.Text = "400";
            if (manager.IdInput.Text != "400") throw new Exception("AppID search failed.");
            manager.Search.Text = "missing";
            if (manager.CopyButton.IsEnabled || manager.Manifest.Text != "" || manager.PreviewId.ToolTip != null)
                throw new Exception("Stale cartridge preview after empty search.");
            Press(manager, Key.F4);
            manager.TitleInput.Text = "Manual";
            manager.IdInput.Text = "4294967296";
            if (manager.CopyButton.IsEnabled || manager.Feedback.Text != UiText.Get("InvalidGameId"))
                throw new Exception("Invalid AppID accepted.");
            manager.IdInput.Text = "42";
            Press(manager, Key.F5);
            await WaitFor(() => manager.RefreshButton.IsEnabled, "refresh library");
            if (!manager.CopyButton.IsEnabled || manager.Manifest.Text != Cartridge.FromSteam("Manual", "42")!.ManifestJson())
                throw new Exception("Refresh lost manual input.");
            manager.Close();
            if (!launch.IsEnabled || Requests() != 0) throw new Exception("Manager changed the pending offer.");
            CheckTarget("Steam AppID: 1091500", "steam://rungameid/1091500");
            Console.WriteLine("Passed: F3, Steam search, manual preview, validation, refresh and pending offer.");
        }

        async Task CheckReaderManager()
        {
            // Exercise the physical UI and writer with an injected volume in
            // a temporary folder. No installed hardware or Steam access.
            var root = temp.CreateSubdirectory("test-volume").FullName;
            var drive = new DriveAccess(new DriveProbe(options with { Root = root }));
            var reader = new CartridgeSlot(root, drive, checkVolume: _ => 41);
            var manager = new ManagerWindow(window.LoadLibrary, reader)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000,
                ShowInTaskbar = false, ShowActivated = false
            };
            manager.Show();
            try
            {
                await WaitFor(() => manager.Games.Items.Count == 2, "physical manager library");
                if (manager.SlotLabel.Text != UiText.Get("PhysicalReader") ||
                    manager.SlotPath.Text != root || !manager.PickButton.IsVisible)
                    throw new Exception("Manager did not default to the configured reader.");
                Press(manager, Key.F7);
                await WaitFor(() => manager.ConfirmWrite.IsVisible, "physical confirmation");
                var file = Path.Combine(root, "cartridge.json");
                if (manager.WritePath.Text != file || !manager.WriteWarning.Text.Contains(UiText.Get("PhysicalWarning")) ||
                    File.Exists(file)) throw new Exception("Physical write missing destination or explicit warning.");
                Press(manager, Key.Escape);
                if (File.Exists(file)) throw new Exception("Cancel changed the disk.");
                Press(manager, Key.F7);
                await WaitFor(() => manager.ConfirmWrite.IsVisible, "confirmed physical path");
                manager.ConfirmWrite.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitFor(() => manager.RefreshButton.IsEnabled, "volume read-back");
                if (Cartridge.Read(root).AppId != 400 || !manager.Outcome.Text.Contains(UiText.Get("Reinsert")))
                    throw new Exception("Wrong cartridge or reinsertion hint.");
                Press(manager, Key.F6);
                await WaitFor(() => manager.RefreshButton.IsEnabled, "volume read");
                if (manager.IdInput.Text != "400") throw new Exception("Volume read failed.");
                Press(manager, Key.F9);
                await WaitFor(() => manager.RefreshButton.IsEnabled, "volume verification");
                if (!manager.Outcome.Text.Contains("steam://rungameid/400") || Requests() != 0)
                    throw new Exception("Volume verification must be a dry run.");
                Console.WriteLine("Passed: configured reader UI, confirmation, cancel and read-back on a simulated volume.");
            }
            finally { manager.Close(); }
        }

        async Task CheckFolderManager()
        {
            Press(window, Key.F3);
            var manager = app.Windows.OfType<ManagerWindow>().Single();
            await WaitFor(() => manager.WriteButton.IsEnabled, "manager ready to write");
            static void Push(Button button)
            {
                if (!button.IsEnabled || !button.IsVisible) throw new Exception($"Disabled action {button.Name}");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            Task Idle() => WaitFor(() => manager.RefreshButton.IsEnabled, "manager operation");
            var output = Path.Combine(temp.FullName, "exports");
            Push(manager.ExportButton);
            manager.ExportPath.Text = output;
            Push(manager.ExportOneButton);
            await Idle();
            if (Cartridge.Read(Path.Combine(output, "Portal [400]")).AppId != 400)
                throw new Exception("Wrong single export.");
            manager.Search.Text = "400";
            Push(manager.ExportButton);
            Push(manager.ExportAllButton);
            await Idle();
            if (Cartridge.Read(Path.Combine(output, "Portal 2 [620]")).AppId != 620 ||
                !manager.Outcome.Text.StartsWith(string.Format(UiText.Get("ExportSummary"), 1, 1, 0)))
                throw new Exception("Bulk export skipped filtered games or overwrote an export.");
            Press(manager, Key.F7);
            await WaitFor(() => manager.ConfirmWrite.IsVisible, "create confirmation");
            if (manager.WritePath.Text != Path.Combine(slot, "cartridge.json"))
                throw new Exception("Missing destination in confirmation.");
            Press(manager, Key.Escape);
            if (Directory.Exists(slot)) throw new Exception("Cancel created a cartridge.");

            // Hold polling so a valid insertion between preview and confirmation
            // cannot be offered until after the conflicting write has failed.
            Press(manager, Key.F2);
            await WaitFor(() => status.Text == UiText.Get("Paused"), "pause before conflicting write");
            Press(manager, Key.F7);
            await WaitFor(() => manager.ConfirmWrite.IsVisible, "prepare conflicting write");
            Directory.Move(disk, slot);
            Push(manager.ConfirmWrite);
            await Idle();
            if (manager.Outcome.Text != UiText.Get("ChangedCartridge") || Cartridge.Read(slot).AppId != 1091500)
                throw new Exception("A conflicting write should leave the inserted cartridge intact.");
            Press(manager, Key.F2);
            if (status.Text == UiText.Get("Reinsert"))
                throw new Exception("Failed write consumed an insertion that had never been offered.");
            await WaitFor(() => launch.IsEnabled && status.Text == "Cyberpunk 2077", "offer after failed write");
            CheckTarget("Steam AppID: 1091500", "steam://rungameid/1091500");
            if (Requests() != 0) throw new Exception("Failed write launched a game.");
            Directory.Move(slot, disk);
            await WaitFor(() => status.Text == UiText.Get("Insert"), "ejection after failed write");
            Console.WriteLine("Passed: a failed write preserves an unoffered insertion.");

            Press(manager, Key.F7);
            await WaitFor(() => manager.ConfirmWrite.IsVisible, "repeat confirmation");
            Push(manager.ConfirmWrite);
            await Idle();
            if (!manager.Outcome.Text.StartsWith(string.Format(UiText.Get("WriteOk"), "Steam AppID: 400")))
                throw new Exception("Missing read-back confirmation. " + manager.Outcome.Text);
            await Task.Delay(1300);
            if (launch.IsEnabled || status.Text != UiText.Get("Reinsert"))
                throw new Exception("Writing the slot triggered a launch offer.");
            Press(manager, Key.F4);
            Press(manager, Key.F6);
            await Idle();
            if (manager.IdInput.Text != "400" || manager.TitleInput.Text != "Portal")
                throw new Exception("F6 failed to read the simulated slot.");
            Press(manager, Key.F9);
            await Idle();
            if (!manager.Outcome.Text.Contains("steam://rungameid/400") || Requests() != 0)
                throw new Exception("Incorrect F9 dry run.");
            var removed = Path.Combine(temp.FullName, "removed");
            Directory.Move(slot, removed);
            await WaitFor(() => status.Text == UiText.Get("Insert"), "written slot ejection");
            Directory.Move(removed, slot);
            await WaitFor(() => launch.IsEnabled && status.Text == "Portal", "written slot reinsertion");
            CheckTarget("Steam AppID: 400", "steam://rungameid/400");
            manager.Search.Text = "";
            manager.Games.SelectedIndex = 1;
            Press(manager, Key.F7);
            await WaitFor(() => manager.ConfirmWrite.IsVisible, "overwrite confirmation");
            if (manager.WriteWarning.Text != UiText.Get("OverwritePrompt")) throw new Exception("Missing warning.");
            Push(manager.CancelOperation);
            if (!launch.IsEnabled || Cartridge.Read(slot).AppId != 400)
                throw new Exception("Cancel lost the original cartridge or offer.");
            Press(manager, Key.F7);
            await WaitFor(() => manager.ConfirmWrite.IsVisible, "second overwrite confirmation");
            Push(manager.ConfirmWrite);
            await Idle();
            if (launch.IsEnabled || Cartridge.Read(slot).AppId != 620 || Requests() != 0)
                throw new Exception("Overwrite left a stale launch offer or failed.");
            CheckTarget(null);
            File.WriteAllText(Path.Combine(slot, "cartridge.json"), "{}");
            Press(manager, Key.F9);
            await Idle();
            if (manager.CopyButton.IsEnabled || manager.PreviewId.ToolTip != null ||
                manager.Outcome.Text != UiText.Get("InvalidManifest"))
                throw new Exception("Invalid slot left a stale preview.");
            Press(manager, Key.F2);
            await WaitFor(() => status.Text == UiText.Get("Paused"), "pause before manager write");
            manager.Games.SelectedIndex = 0;
            Press(manager, Key.F7);
            await WaitFor(() => manager.ConfirmWrite.IsVisible, "paused writer");
            Push(manager.ConfirmWrite);
            await Idle();
            if (status.Text != UiText.Get("Paused") || Cartridge.Read(slot).AppId != 400)
                throw new Exception("Writing resumed a paused monitor or failed to repair the slot.");
            Press(manager, Key.F2);
            await WaitFor(() => status.Text == UiText.Get("Reinsert"), "resume without new launch");
            manager.Close();
            Directory.Move(slot, removed);
            await WaitFor(() => status.Text == UiText.Get("Insert"), "manager cleanup");
            Console.WriteLine("Passed: export, cancel, write, read-back, dry-run, reinsertion, overwrite and invalid manifest.");
        }

        async Task CheckStartup(bool tray, bool splash)
        {
            var launcher = new MainWindow(options with { StartInTray = tray },
                settings: new LauncherSettings { Splash = splash }, store: store)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000,
                ShowInTaskbar = false, ShowActivated = false
            };
            try
            {
                launcher.PresentStartup();
                if (splash)
                    await WaitFor(() => !app.Windows.OfType<StartupSplash>().Any(), "sign-in splash dismissal");
                if (launcher.IsVisible == tray || app.Windows.OfType<StartupSplash>().Any())
                    throw new Exception($"Incorrect startup visibility for tray={tray}, splash={splash}.");
            }
            finally
            {
                launcher.PrepareExit();
                launcher.Close();
            }
        }

        async Task CheckGog()
        {
            var root = Path.Combine(temp.FullName, "gog-slot");
            var folder = temp.CreateSubdirectory("gog-install").FullName;
            var exe = Path.Combine(folder, "local.exe");
            File.WriteAllBytes(exe, []);
            var gog = new GogLibrary(_ => [new(400, "Example", folder, exe)]);
            var game = new Cartridge(1, "Example", "gog", 400);
            var launcher = new MainWindow(options with { Root = root }, store: store, gog: gog,
                settings: new LauncherSettings { Splash = false, Sounds = false, AutoLaunch = true })
            {
                LoadLibrary = _ => new GameLibrary([new(1, "Portal", "steam", 400), game], 0),
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000,
                ShowInTaskbar = false, ShowActivated = false
            };
            int RequestsForGog() => launcher.LogList.Items.Cast<MainWindow.LogEntry>().Count(item =>
                item.Message == UiText.Get("Simulation") + "GOG ID: 400");
            try
            {
                launcher.PresentStartup();
                await WaitFor(() => launcher.StatusText.Text == UiText.Get("Insert"), "empty GOG slot");
                Press(launcher, Key.F3);
                var manager = app.Windows.OfType<ManagerWindow>().Single();
                Task Idle() => WaitFor(() => manager.RefreshButton.IsEnabled, "GOG manager operation");
                await WaitFor(() => manager.Games.Items.Count == 2, "mixed library");
                manager.PlatformFilter.SelectedIndex = 2;
                if (manager.Games.Items.Count != 1 || manager.PreviewId.Text != game.AppIdLabel ||
                    manager.Manifest.Text != game.ManifestJson()) throw new Exception("Incorrect GOG filter or preview.");
                manager.PlatformFilter.SelectedIndex = 0;
                manager.Search.Text = "400";
                if (manager.Games.Items.Count != 2 || manager.PlatformInput.SelectedIndex != 1)
                    throw new Exception("Matching Steam ID replaced the GOG selection.");
                Press(manager, Key.F4);
                manager.PlatformInput.SelectedIndex = 1;
                manager.TitleInput.Text = "Example";
                manager.IdInput.Text = "400";
                if (manager.Manifest.Text != game.ManifestJson()) throw new Exception("Incorrect manual GOG entry.");
                Press(manager, Key.F7);
                await WaitFor(() => manager.ConfirmWrite.IsVisible, "GOG confirmation");
                if (!manager.WriteGame.Text.Contains(game.AppIdLabel)) throw new Exception("Wrong platform on write.");
                manager.ConfirmWrite.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle();
                if (Cartridge.Read(root) != game) throw new Exception("Incorrect GOG cartridge written.");
                manager.PlatformInput.SelectedIndex = 0;
                Press(manager, Key.F6);
                await Idle();
                if (manager.PlatformInput.SelectedIndex != 1 || manager.Manifest.Text != game.ManifestJson())
                    throw new Exception("GOG read lost the platform.");
                Press(manager, Key.F9);
                await Idle();
                if (!manager.Outcome.Text.Contains(game.AppIdLabel) || RequestsForGog() != 0)
                    throw new Exception("GOG verification should only resolve the game.");
                manager.Close();
                var removed = Path.Combine(temp.FullName, "gog-removed");
                Directory.Move(root, removed);
                await WaitFor(() => launcher.StatusText.Text == UiText.Get("Insert"), "GOG ejection");
                Directory.Move(removed, root);
                await WaitFor(() => RequestsForGog() == 1 && !launcher.IsVisible, "GOG auto launch");
                launcher.ShowWindow();
                if (!launcher.LaunchButton.IsEnabled || launcher.LaunchTargetText.Text != game.AppIdLabel)
                    throw new Exception("Missing GOG replay.");
                launcher.LaunchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitFor(() => RequestsForGog() == 2 && !launcher.IsVisible, "GOG replay");
                Console.WriteLine("Passed: mixed library, GOG selection, manual entry, write, read, verify, auto launch and replay.");
            }
            finally
            {
                launcher.PrepareExit();
                launcher.Close();
            }
        }

        async Task CheckAutoLaunch()
        {
            var root = temp.CreateSubdirectory("auto-slot").FullName;
            var removed = Path.Combine(temp.FullName, "auto-removed");
            var manifest = Path.Combine(root, "cartridge.json");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "sample.json"), manifest);
            var launcher = new MainWindow(options with { Root = root, StartInTray = true },
                settings: new LauncherSettings { Splash = false, Sounds = false, AutoLaunch = true }, store: store)
            {
                LoadLibrary = window.LoadLibrary,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000,
                ShowInTaskbar = false, ShowActivated = false
            };
            int Launches() => launcher.LogList.Items.Cast<MainWindow.LogEntry>().Count(item =>
                item.Message == UiText.Get("Simulation") + "steam://rungameid/1091500");
            async Task Eject()
            {
                Directory.Move(root, removed);
                await WaitFor(() => launcher.StatusText.Text == UiText.Get("Insert"), "auto slot ejection");
            }
            try
            {
                launcher.PresentStartup();
                await WaitFor(() => launcher.IsVisible && launcher.LaunchButton.IsEnabled, "manual prompt at sign-in");
                if (Launches() != 0) throw new Exception("Already inserted disk launched at startup.");
                await Eject();
                Press(launcher, Key.F2);
                await WaitFor(() => launcher.StatusText.Text == UiText.Get("Paused"), "pause empty auto slot");
                Directory.Move(removed, root);
                Press(launcher, Key.F2);
                await WaitFor(() => launcher.LaunchButton.IsEnabled, "manual prompt for disk inserted while paused");
                if (Launches() != 0) throw new Exception("Resuming launched an already inserted disk.");
                await Eject();
                Press(launcher, Key.F3);
                var manager = app.Windows.OfType<ManagerWindow>().Single();
                Directory.Move(removed, root);
                await WaitFor(() => launcher.LaunchButton.IsEnabled, "manual prompt with manager open");
                manager.Close();
                await Eject();
                if (Launches() != 0) throw new Exception("Manager insertion launched a game.");

                launcher.Close();
                Directory.Move(removed, root);
                await WaitFor(() => launcher.BootProgress.IsVisible, "automatic animation from tray");
                if (launcher.LaunchButton.IsEnabled) throw new Exception("Manual launch enabled during auto launch.");
                await WaitFor(() => Launches() == 1 && !launcher.IsVisible, "one automatic request and tray return");
                await Task.Delay(1200);
                launcher.ShowWindow();
                if (!launcher.LaunchButton.IsEnabled || Launches() != 1)
                    throw new Exception("Automatic launch repeated or replay unavailable.");

                await Eject();
                Directory.Move(removed, root);
                await WaitFor(() => launcher.BootProgress.IsVisible, "automatic animation before pause");
                Press(launcher, Key.F2);
                await WaitFor(() => launcher.StatusText.Text == UiText.Get("Paused") && !launcher.BootProgress.IsVisible,
                    "cancel automatic launch");
                Press(launcher, Key.F2);
                await WaitFor(() => launcher.StatusText.Text == UiText.Get("Reinsert"), "no automatic retry after pause");
                await Eject();
                if (Launches() != 1) throw new Exception("Paused automatic launch issued a request.");
                Directory.Move(removed, root);
                await WaitFor(() => launcher.BootProgress.IsVisible, "automatic animation before swap");
                File.WriteAllText(manifest, "{}");
                await WaitFor(() => launcher.StatusText.Text == UiText.Get("LaunchFailed"), "reject stale auto launch");
                if (Launches() != 1 || launcher.LaunchButton.IsEnabled)
                    throw new Exception("Stale automatic request or replay.");
                Console.WriteLine("Passed: manual sign-in, resume and manager offers, automatic insertion, replay, cancellation and stale rejection.");
            }
            finally
            {
                launcher.PrepareExit();
                launcher.Close();
            }
        }

        async Task Exercise()
        {
            if (!Equals(launch.Content, english ? "Launch" : "Avvia") ||
                !Equals(((Button)window.FindName("ToggleButton")).Content, english ? "Pause" : "Pausa") ||
                !Equals(((Button)window.FindName("ExitButton")).Content, english ? "Exit" : "Esci"))
                throw new Exception("Incorrect language in desktop controls.");
            if (version.Text != "v" + typeof(MainWindow).Assembly.GetName().Version!.ToString(3))
                throw new Exception("Displayed version does not match the application assembly.");
            await CheckStartup(tray: true, splash: true);
            await CheckStartup(tray: true, splash: false);
            await CheckStartup(tray: false, splash: false);
            await CheckAutoLaunch();
            await CheckGog();
            window.PresentStartup();
            var splash = app.Windows.OfType<StartupSplash>().Single();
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
            if (!window.IsVisible || launch.IsEnabled) throw new Exception("Expected visible idle launcher.");
            await CheckReaderManager();
            await CheckFolderManager();
            window.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.IsVisible) throw new Exception("X did not hide the idle launcher.");
            Console.WriteLine("Passed: manual and tray startup with and without splash, X hides the launcher.");
            CheckTarget(null);
            window.PresentStartup();
            var interrupted = app.Windows.OfType<StartupSplash>().Single();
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
            await CheckManager();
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
            window.ShowWindow();
            if (launch.IsEnabled) throw new Exception("Removed cartridge was available for replay.");
            CheckTarget(null);
            window.Close();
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
            Click();
            await WaitFor(() => !window.IsVisible && Requests() == 2, "launch before replay");
            CheckTarget(null);
            window.ShowWindow();
            CheckTarget("Steam AppID: 400", "steam://rungameid/400");
            if (!launch.IsEnabled || Requests() != 2) throw new Exception("Reopening must require a new confirmation.");
            Click();
            Click();
            await WaitFor(() => !window.IsVisible && Requests() == 3, "manual replay from tray");
            CheckTarget(null);
            window.ShowWindow();
            CheckTarget("Steam AppID: 400", "steam://rungameid/400");
            File.WriteAllText(Path.Combine(slot, "cartridge.json"), "{}");
            Click();
            if (progress.IsVisible) throw new Exception("Launch animation was disabled in settings.");
            await WaitFor(() => status.Text == UiText.Get("LaunchFailed"), "changed manifest");
            if (!window.IsVisible || launch.IsEnabled || Requests() != 3) throw new Exception("Stale replay launched.");
            CheckTarget(null);
            window.Close();
            window.ShowWindow();
            if (launch.IsEnabled) throw new Exception("A stale replay was rearmed.");
            Console.WriteLine("Passed: manual replay from tray, duplicate click suppression and stale replay rejection.");
            Directory.Move(slot, second);
            await WaitFor(() => status.Text == UiText.Get("Insert"), "ejection after saving preferences");
            Directory.Move(disk, slot);
            await WaitFor(() => Requests() == 4 && !window.IsVisible, "automatic launch without animation after F1 save");
            window.ShowWindow();
            CheckTarget("Steam AppID: 1091500", "steam://rungameid/1091500");
            Press(window, Key.F10);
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
                if (failure is not null) app.Shutdown();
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
