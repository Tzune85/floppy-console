using System;
using System.ComponentModel;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Forms = System.Windows.Forms;

namespace FloppyConsole;

public partial class MainWindow : Window
{
    private readonly MonitorOptions _options;
    private readonly SettingsStore _store;
    private LauncherSettings _settings;
    private SettingsWindow? _settingsWindow;
    private ManagerWindow? _manager;
    internal Func<CancellationToken, GameLibrary> LoadLibrary { get; init; } = GameLibrary.Discover;
    private readonly Forms.NotifyIcon _tray;
    private readonly System.Drawing.Icon _trayIcon;
    private readonly CartridgeMonitor _monitor;
    private readonly CartridgeSlot _monitoredSlot;
    private readonly LaunchService _launchService;
    private readonly GogLibrary? _gog;
    private readonly SoundPlayer _chime;
    private readonly SoundPlayer _diskErrorSound;
    private Cartridge? _pending;
    private Cartridge? _replay;
    private bool _autoLaunchAtRead;
    private CancellationTokenSource? _launch;
    private CancellationTokenSource? _cts;
    private Task? _worker;
    private bool _exiting;

    internal MainWindow(MonitorOptions options, DriveAccess? access = null, ILauncher? launcher = null,
        LauncherSettings? settings = null, SettingsStore? store = null, bool settingsLoadFailed = false, GogLibrary? gog = null)
    {
        InitializeComponent();
        VersionText.Text = AppVersion.Display;
        _options = options;
        _settings = settings ?? new();
        _store = store ?? SettingsStore.Local();
        access ??= new DriveAccess(new DriveProbe(options));
        _monitor = new CartridgeMonitor(options, _ => { }, access);
        _monitoredSlot = new CartridgeSlot(options.Root, access, WithMonitorStoppedAsync, _monitor.SuppressWrittenInsertion,
            options.IsSimulation ? null : DriveMedia.RemovableSerial);
        _gog = gog;
        _launchService = new LaunchService(access, launcher ?? new GameLauncher(), options, gog);
        _chime = new SoundPlayer(typeof(MainWindow).Assembly.GetManifestResourceStream("FloppyConsole.Launch.wav")!);
        _diskErrorSound = new SoundPlayer(typeof(MainWindow).Assembly.GetManifestResourceStream("FloppyConsole.DiskError.wav")!);
        SourceLabel.Text = options.IsSimulation ? UiText.Get("Folder") : "DRIVE " + options.Root.TrimEnd('\\');
        if (options.IsSimulation)
        {
            SourceText.Text = options.Root;
            SourceText.ToolTip = options.Root;
        }
        ModeBox.Visibility = options.Live ? Visibility.Collapsed : Visibility.Visible;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(UiText.Get("Open"), null, (_, _) => Dispatcher.Invoke(ShowWindow));
        menu.Items.Add(UiText.Settings, null, (_, _) => Dispatcher.Invoke(OpenSettings));
        menu.Items.Add(UiText.Manager, null, (_, _) => Dispatcher.Invoke(OpenManager));
        menu.Items.Add(UiText.Get("Exit"), null, (_, _) => Dispatcher.Invoke(ExitApp));
        var iconUri = new Uri("/FloppyConsole;component/Assets/floppy-console.ico", UriKind.Relative);
        using var iconStream = Application.GetResourceStream(iconUri).Stream;
        _trayIcon = new System.Drawing.Icon(iconStream, Forms.SystemInformation.SmallIconSize);
        _tray = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Floppy Console",
            ContextMenuStrip = menu,
            Visible = true
        };
        _tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowWindow);
        _tray.BalloonTipClicked += (_, _) => Dispatcher.Invoke(ShowWindow);
        if (settingsLoadFailed) Log(UiText.Get("SettingsLoadFailed"));
        StartMonitor();
    }

    internal void PresentStartup()
    {
        if (!_settings.Splash)
        {
            if (!_options.StartInTray) Show();
            return;
        }

        var splash = new StartupSplash(this);
        splash.Closed += (_, _) =>
        {
            // A cartridge prompt may already have dismissed the splash.
            if (!_exiting && !_options.StartInTray && !IsVisible) Show();
        };
        splash.Show();
    }

    private void StartMonitor()
    {
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        ToggleButton.Content = UiText.Get("Pause");
        SetDriveStatus(_monitor.Handled ? "REINSERT" : "WAITING");
        Report(_monitor.Handled ? UiText.Get("Reinsert") : UiText.Get("MonitorActive"), UiText.Get("MonitorStarted"));
        _worker = Task.Run(() => _monitor.RunAsync(token, update => Receive(update, token)), token);
    }

    private void Receive(DriveUpdate update, CancellationToken sourceToken)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (_exiting || sourceToken.IsCancellationRequested || _cts is not { IsCancellationRequested: false } || _cts.Token != sourceToken) return;
            if (update.State == DriveState.ReaderError)
            {
                // A failed probe is not an ejection and must not consume a valid offer.
                if (_pending is not null || _replay is not null || _launch is not null)
                    Log(update.Message ?? update.Status);
                else
                {
                    SetDriveStatus("DRIVE ERROR");
                    Report(update.Status, update.Message);
                }
                return;
            }
            _launch?.Cancel();
            _replay = null;
            // Opening a disk in the manager or changing preferences mid-read
            // must never turn a manual offer into an automatic launch.
            if (update.State == DriveState.Reading)
                _autoLaunchAtRead = _settings.AutoLaunch && _manager is null;
            _pending = update.Ready;
            bool automatic = update.NewInsertion && _autoLaunchAtRead && _settings.AutoLaunch &&
                _manager is null && _pending is not null && _launch is null;
            SetLaunchTarget(_pending);
            LaunchButton.IsEnabled = !automatic && _pending is not null && _launch is null;
            SetDriveStatus(update.State switch
            {
                DriveState.DiskError => "DISK ERROR",
                DriveState.Ejected => "WAITING",
                _ => update.State.ToString().ToUpperInvariant()
            }, update.MediaDescription);
            Report(update.Status, automatic ? UiText.Get("AutoLaunchLog") : update.Message, update.IsDiskReadError);
            if (automatic)
                _ = LaunchAsync(automatic: true);
            else if (update.IsDiskReadError)
            {
                ShowPrompt();
                PlaySound(_diskErrorSound);
            }
            else if (_pending is not null && !ShowPrompt())
                _tray.ShowBalloonTip(3000, "Floppy Console", _pending.DisplayTitle + " — " + _pending.AppIdLabel, Forms.ToolTipIcon.Info);
        });
    }

    private void SetLaunchTarget(Cartridge? cartridge)
    {
        LaunchTargetText.Text = cartridge?.AppIdLabel ?? "";
        LaunchTargetText.ToolTip = cartridge?.LaunchTarget;
        LaunchTargetText.Visibility = cartridge is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetDriveStatus(string status, string? media = null)
    {
        if (_options.IsSimulation) return;
        SourceText.Text = media is null ? $"│  {status}" : $"│  {media}  │  {status}";
        SourceText.ToolTip = SourceLabel.Text + "  " + SourceText.Text;
    }

    private void Report(string status, string? message, bool diskReadError = false)
    {
        StatusText.Text = status;
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, diskReadError ? "DiskErrorRed" : "Amber");
        if (message is not null) Log(message);
    }

    internal sealed record LogEntry(string Time, string Message);

    private void Log(string message)
    {
        LogList.Items.Add(new LogEntry(DateTime.Now.ToString("HH:mm:ss"), message));
        if (LogList.Items.Count > 200) LogList.Items.RemoveAt(0);
        LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
    }

    private void PlaySound(SoundPlayer sound)
    {
        if (!_settings.Sounds) return;
        try { sound.Play(); }
        catch (Exception ex) { Log(UiText.Get("AudioUnavailable") + ex.Message); }
    }

    private async void Launch_Click(object sender, RoutedEventArgs e) => await LaunchAsync(automatic: false);

    private async Task LaunchAsync(bool automatic)
    {
        if (_pending is not { } cartridge || _launch is not null || _exiting) return;
        _pending = null;
        LaunchButton.IsEnabled = false;
        using var launch = new CancellationTokenSource();
        _launch = launch;
        var token = launch.Token;
        try
        {
            if (_settings.LaunchAnimation)
            {
                if (automatic && !IsVisible) ShowWithoutActivation();
                BootProgress.Visibility = Visibility.Visible;
                const int blocks = 10;
                for (int step = 0; step < blocks; step++)
                {
                    BootProgress.Text = UiText.Get("Boot") + new string('█', step + 1) + new string('░', blocks - step - 1);
                    await Task.Delay(90, token);
                }
            }
            // A swap between polls must not launch from a stale prompt.
            await _launchService.RequestAsync(cartridge, token);
            // Dispatch succeeded, even if an ejection or pause canceled the token afterward.
            if (_exiting) return;
            var message = (_options.Live ? UiText.Get("LaunchRequest") : UiText.Get("Simulation")) + cartridge.LaunchTarget;
            if (!token.IsCancellationRequested && _pending is null)
            {
                Report(cartridge.DisplayTitle, message);
                // Only an explicit return from the tray can offer another attempt.
                // Keep the original record for the next launch-time comparison.
                _replay = cartridge;
            }
            else
                Log(message);
            PlaySound(_chime);
            if (_pending is null && _cts is { IsCancellationRequested: false }) Hide();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!_exiting)
            {
                var message = ex.Message + UiText.Get("RetryLaunch");
                if (token.IsCancellationRequested || _pending is not null) Log(message);
                else
                {
                    Report(UiText.Get("LaunchFailed"), message);
                    if (automatic && !IsVisible) ShowWithoutActivation();
                }
            }
        }
        finally
        {
            _launch = null;
            if (!_exiting)
            {
                BootProgress.Visibility = Visibility.Collapsed;
                SetLaunchTarget(_pending);
                LaunchButton.IsEnabled = _pending is not null;
            }
        }
    }

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers != ModifierKeys.None || key is not (Key.F1 or Key.F2 or Key.F3 or Key.F10)) return;
        e.Handled = true;
        if (e.IsRepeat) return;
        if (key == Key.F10) ExitApp();
        else if (key == Key.F1) OpenSettings();
        else if (key == Key.F3) OpenManager();
        else if (ToggleButton.IsEnabled) await ToggleMonitorAsync();
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void Manager_Click(object sender, RoutedEventArgs e) => OpenManager();

    private void OpenManager()
    {
        if (_exiting) return;
        if (_manager is not null)
        {
            if (_manager.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(_manager);
            _manager.Activate();
            return;
        }
        _autoLaunchAtRead = false;
        _manager = new ManagerWindow(LoadLibrary, _monitoredSlot, _gog);
        _manager.PreviewKeyDown += Window_PreviewKeyDown;
        _manager.Closed += (_, _) => _manager = null;
        _manager.Show();
    }

    private void OpenSettings()
    {
        if (_exiting) return;
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, _store, saved =>
        {
            _settings = saved;
            if (!saved.AutoLaunch) _autoLaunchAtRead = false;
            Log(UiText.Get("SettingsSaved"));
        });
        _settingsWindow.PreviewKeyDown += Window_PreviewKeyDown;
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    private async void Toggle_Click(object sender, RoutedEventArgs e) => await ToggleMonitorAsync();

    private async Task WithMonitorStoppedAsync(Func<Task> write)
    {
        if (_exiting || _launch is not null || !ToggleButton.IsEnabled)
            throw new InvalidOperationException(UiText.Get("ReaderBusy"));
        bool resume = _cts is not null;
        if (resume) await ToggleMonitorAsync();
        if (_exiting) throw new OperationCanceledException();
        ToggleButton.IsEnabled = false;
        try { await write(); }
        finally
        {
            if (!_exiting)
            {
                ToggleButton.IsEnabled = true;
                if (resume) StartMonitor();
            }
        }
    }

    private async Task ToggleMonitorAsync()
    {
        if (_cts is null) { StartMonitor(); return; }
        ToggleButton.IsEnabled = false;
        _replay = null;
        _pending = null;
        SetLaunchTarget(null);
        LaunchButton.IsEnabled = false;
        _launch?.Cancel();
        var cts = _cts;
        cts.Cancel();
        try { if (_worker is not null) await _worker; }
        catch (OperationCanceledException) { }
        finally
        {
            cts.Dispose();
            _cts = null;
            _worker = null;
            if (!_exiting)
            {
                ToggleButton.Content = UiText.Get("Resume");
                ToggleButton.IsEnabled = true;
                SetDriveStatus("PAUSED");
                Report(UiText.Get("Paused"), UiText.Get("MonitorStopped"));
            }
        }
    }

    private bool ShowPrompt()
    {
        if (_settingsWindow?.IsActive != true && _manager?.IsActive != true) return ShowWindow();

        // Enter in a secondary window must not become a launch confirmation.
        ShowWithoutActivation();
        return false;
    }

    private void ShowWithoutActivation()
    {
        bool activate = ShowActivated;
        try
        {
            ShowActivated = false;
            Show();
        }
        finally { ShowActivated = activate; }
    }

    internal bool ShowWindow()
    {
        if (_replay is { } cartridge && _cts is { IsCancellationRequested: false } && _launch is null)
        {
            _replay = null;
            _pending = cartridge;
            SetLaunchTarget(cartridge);
            LaunchButton.IsEnabled = true;
        }
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        return Activate();
    }
    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void MaximizeRestore_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Exit_Click(object sender, RoutedEventArgs e) => ExitApp();
    private void ExitApp()
    {
        PrepareExit();
        Application.Current.Shutdown();
    }

    // Also called for Windows logoff/shutdown. Do not wait for native I/O.
    internal void PrepareExit()
    {
        if (_exiting) return;
        _exiting = true;
        _cts?.Cancel();
        _launch?.Cancel();
        _chime.Dispose();
        _diskErrorSound.Dispose();
        _tray.Visible = false;
        _tray.ContextMenuStrip?.Dispose();
        _tray.Dispose();
        _trayIcon.Dispose();
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting) { e.Cancel = true; Hide(); }
        base.OnClosing(e);
    }
}
