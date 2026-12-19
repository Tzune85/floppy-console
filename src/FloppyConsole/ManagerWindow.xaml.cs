using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace FloppyConsole;

internal partial class ManagerWindow : Window
{
    private readonly Func<CancellationToken, GameLibrary> _discover;
    private readonly GogLibrary? _gog;
    private readonly CancellationTokenSource _lifetime = new();
    private Cartridge[] _games = [];
    private bool _updating;
    private bool _manual;
    private string? _emptyReason;
    private readonly CartridgeSlot _monitoredSlot;
    private CartridgeSlot _slot;
    private Cartridge? _current;
    private WritePlan? _plan;
    private bool _busy;

    internal ManagerWindow(Func<CancellationToken, GameLibrary> discover, CartridgeSlot monitoredSlot, GogLibrary? gog = null)
    {
        InitializeComponent();
        _discover = discover;
        _gog = gog;
        _slot = _monitoredSlot = monitoredSlot;
        PlatformFilter.ItemsSource = new[] { UiText.Get("AllPlatforms"), "STEAM", "GOG" };
        PlatformInput.ItemsSource = new[] { "STEAM", "GOG" };
        PlatformFilter.SelectedIndex = PlatformInput.SelectedIndex = 0;
        PlatformFilter.SelectionChanged += (_, _) => Filter();
        PlatformInput.SelectionChanged += (_, _) => EditGame();
        PickButton.Visibility = monitoredSlot.IsPhysical ? Visibility.Visible : Visibility.Collapsed;
        ExportPath.Text = Path.Combine(AppContext.BaseDirectory, "cartridges");
        Preview(null);
        VersionText.Text = AppVersion.Display;
        Loaded += async (_, _) =>
        {
            Search.Focus();
            await RefreshAsync();
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
        base.OnClosed(e);
    }

    private async Task RefreshAsync()
    {
        if (!RefreshButton.IsEnabled) return;
        var token = _lifetime.Token;
        RefreshButton.IsEnabled = false;
        UpdateActions();
        ScanWarning.Visibility = Visibility.Collapsed;
        ResultCount.Text = UiText.Get("Scanning");
        try
        {
            var library = await Task.Run(() => _discover(token), token);
            if (token.IsCancellationRequested) return;
            _games = library.Games;
            _emptyReason = _games.Length == 0 ? UiText.Get("EmptyLibrary") : null;
            if (library.Skipped > 0)
            {
                ScanWarning.Text = UiText.Get("SkippedFiles");
                ScanWarning.Visibility = Visibility.Visible;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception)
        {
            if (token.IsCancellationRequested) return;
            _games = [];
            _emptyReason = UiText.Get("ScanFailed");
        }
        RefreshButton.IsEnabled = true;
        Filter();
        UpdateActions();
    }

    private void Filter()
    {
        var query = Search.Text.Trim();
        var matches = _games.Where(game =>
            (PlatformFilter.SelectedIndex == 0 || game.PlatformLabel == PlatformFilter.SelectedItem as string) &&
            (game.DisplayTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             game.AppId.ToString(CultureInfo.InvariantCulture).Contains(query))).ToArray();
        var previous = Games.SelectedItem as Cartridge;
        Games.ItemsSource = matches;
        ResultCount.Text = $"{matches.Length} / {_games.Length}";
        EmptyText.Text = matches.Length > 0 ? "" : _emptyReason ?? UiText.Get("NoMatches");
        if (_manual) return;
        Games.SelectedItem = matches.FirstOrDefault(game => game.AppId == previous?.AppId && game.Platform == previous.Platform)
            ?? matches.FirstOrDefault();
        if (Games.SelectedItem is null) SetFields(null);
        else Games.ScrollIntoView(Games.SelectedItem);
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (RefreshButton.IsEnabled) Filter();
    }

    private void Game_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (Games.SelectedItem is not Cartridge game) return;
        _manual = false;
        SetFields(game);
    }

    private void SetFields(Cartridge? game)
    {
        _updating = true;
        PlatformInput.SelectedIndex = game is null ? Math.Max(0, PlatformFilter.SelectedIndex - 1) : game.IsGog ? 1 : 0;
        TitleInput.Text = game?.DisplayTitle ?? "";
        IdInput.Text = game?.AppId.ToString(CultureInfo.InvariantCulture) ?? "";
        _updating = false;
        Preview(game);
    }

    private void Input_Changed(object sender, TextChangedEventArgs e) => EditGame();

    private void EditGame()
    {
        if (_updating) return;
        _manual = true;
        Games.SelectedIndex = -1;
        Preview(Cartridge.FromInput(TitleInput.Text, IdInput.Text, PlatformInput.SelectedIndex == 1));
    }

    private void Preview(Cartridge? game)
    {
        _current = game;
        Outcome.Text = "";
        IdLabel.Text = PlatformInput.SelectedIndex == 1 ? "GOG ID" : "Steam AppID";
        PreviewPlatform.Text = $"{PlatformInput.SelectedItem}  /  V1";
        PreviewTitle.Text = game?.DisplayTitle ?? (_manual ? UiText.ManualEntry : UiText.Get("SelectGame"));
        PreviewId.Text = game?.AppIdLabel ?? "";
        PreviewId.ToolTip = game?.LaunchTarget;
        Manifest.Text = game?.ManifestJson() ?? "";
        UpdateActions();
        Feedback.Text = game is not null || !_manual ? "" : UiText.Get(
            TitleInput.Text.Length == 0 && IdInput.Text.Length == 0 ? "ManualPrompt" :
            !Cartridge.ValidTitle(TitleInput.Text) ? "InvalidGameTitle" : "InvalidGameId");
    }

    private void ManualEntry()
    {
        _manual = true;
        Games.SelectedIndex = -1;
        SetFields(null);
        TitleInput.Focus();
    }

    private void CopyManifest()
    {
        if (!CopyButton.IsEnabled) return;
        try
        {
            Clipboard.SetText(Manifest.Text);
            Feedback.Text = UiText.Get("ManifestCopied");
        }
        catch (ExternalException) { Feedback.Text = UiText.Get("ClipboardFailed"); }
    }

    private void UpdateActions()
    {
        bool ready = !_busy && RefreshButton.IsEnabled;
        SlotLabel.Text = _slot.IsPhysical ? UiText.Get("PhysicalReader") : UiText.SimFolder;
        SlotPath.Text = _slot.Root;
        PickButton.Content = _slot.IsPhysical ? UiText.Get("SwitchToFolder") : UiText.Get("SwitchToReader");
        Editor.IsEnabled = ManualButton.IsEnabled = PickButton.IsEnabled = !_busy;
        ReadButton.IsEnabled = VerifyButton.IsEnabled = ready;
        WriteButton.IsEnabled = ReadButton.IsEnabled && _current is not null;
        CopyButton.IsEnabled = !_busy && _current is not null;
        ExportButton.IsEnabled = ready && (_current is not null || _games.Length > 0);
    }

    private void Report(string message, bool error = false)
    {
        Outcome.Text = message;
        Outcome.SetResourceReference(TextBlock.ForegroundProperty, error ? "ManagerError" : "ManagerAqua");
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (_busy) return;
        var token = _lifetime.Token;
        _busy = true;
        RefreshButton.IsEnabled = false;
        UpdateActions();
        Report(UiText.Get("IoBusy"));
        try { await action(token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
                Report(ex switch
                {
                    JsonException => UiText.Get("BadJson"),
                    InvalidDataException or TimeoutException or InvalidOperationException => ex.Message,
                    UnauthorizedAccessException when _slot.IsPhysical => UiText.Get("AccessDenied"),
                    IOException io when _slot.IsPhysical && (io.HResult & 0xFFFF) == 19 => UiText.Get("WriteProtected"),
                    IOException io when _slot.IsPhysical && (io.HResult & 0xFFFF) is 39 or 112 => UiText.Get("DiskFull"),
                    IOException when _slot.IsPhysical => UiText.Get("MediaError"),
                    _ => UiText.Get("OperationFailed")
                }, error: true);
        }
        finally
        {
            _busy = false;
            RefreshButton.IsEnabled = true;
            UpdateActions();
        }
    }

    private void ShowOverlay(WritePlan? plan)
    {
        _plan = plan;
        PromptTitle.Text = plan is null ? UiText.ExportFolder : UiText.WriteTitle;
        ExportPanel.Visibility = ExportOneButton.Visibility = ExportAllButton.Visibility =
            plan is null ? Visibility.Visible : Visibility.Collapsed;
        WritePanel.Visibility = ConfirmWrite.Visibility = plan is null ? Visibility.Collapsed : Visibility.Visible;
        if (plan is null)
        {
            ExportOneButton.IsEnabled = _current is not null;
            ExportAllButton.IsEnabled = _games.Length > 0;
            ExportAllButton.Content = $"{UiText.ExportAll} ({_games.Length})";
        }
        else
        {
            WriteGame.Text = $"{plan.Game.DisplayTitle}   •   {plan.Game.AppIdLabel}";
            WritePath.Text = plan.Destination;
            WriteWarning.Text = UiText.Get(plan.Original is null ? "CreatePrompt" : "OverwritePrompt");
            if (_slot.IsPhysical) WriteWarning.Text += " " + UiText.Get("PhysicalWarning");
            ConfirmWrite.Content = plan.Original is null ? UiText.WriteSlot : UiText.Get("Overwrite");
        }
        Outcome.Text = "";
        Workspace.IsEnabled = false;
        Overlay.Visibility = Visibility.Visible;
        CancelOperation.Focus();
    }

    private void HideOverlay()
    {
        _plan = null;
        Overlay.Visibility = Visibility.Collapsed;
        Workspace.IsEnabled = true;
        UpdateActions();
        Search.Focus();
    }

    private void Pick_Click(object sender, RoutedEventArgs e)
    {
        if (_slot.IsPhysical)
        {
            var picker = new OpenFolderDialog { Title = UiText.SimFolder };
            if (picker.ShowDialog(this) != true) return;
            if (picker.FolderName.Equals(_monitoredSlot.Root, StringComparison.OrdinalIgnoreCase)) return;
            _slot = CartridgeSlot.Standalone(picker.FolderName);
        }
        else _slot = _monitoredSlot;
        Outcome.Text = "";
        UpdateActions();
    }

    private void BrowseExport_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = UiText.ExportFolder };
        if (picker.ShowDialog(this) == true) ExportPath.Text = picker.FolderName;
    }

    private Task ExportAsync(Cartridge[] games)
    {
        var path = ExportPath.Text;
        var slot = _slot.IsPhysical ? null : _slot.Root;
        HideOverlay();
        return RunAsync(async token =>
        {
            var result = await Task.Run(() => CartridgeFiles.Export(path, games, slot, token), token);
            token.ThrowIfCancellationRequested();
            Report(string.Format(UiText.Get("ExportSummary"), result.Created, result.Existing, result.Failed)
                + "   •   " + path, result.Failed > 0);
        });
    }

    private Task ReadAsync(bool verify) => RunAsync(async token =>
    {
        var slot = _slot;
        _manual = false;
        Games.SelectedIndex = -1;
        SetFields(null);
        Report(UiText.Get("IoBusy"));
        var game = verify ? await slot.VerifyAsync(token, _gog) : await slot.ReadAsync(token);
        token.ThrowIfCancellationRequested();
        _manual = true;
        SetFields(game);
        Report(verify ? string.Format(UiText.Get("Verified"), game.LaunchTarget, game.DisplayTitle)
            : string.Format(UiText.Get("ReadOk"), game.DisplayTitle, game.AppIdLabel));
    });

    private Task PrepareWriteAsync() => RunAsync(async token =>
    {
        var plan = await _slot.PrepareAsync(_current!, token);
        token.ThrowIfCancellationRequested();
        ShowOverlay(plan);
    });

    private async void ConfirmWrite_Click(object sender, RoutedEventArgs e)
    {
        if (_plan is not { } plan) return;
        var slot = _slot;
        HideOverlay();
        await RunAsync(async token =>
        {
            await slot.WriteAsync(plan, token);
            token.ThrowIfCancellationRequested();
            var hint = slot.IsPhysical ? UiText.Get("Reinsert")
                : slot == _monitoredSlot ? UiText.Get("ReinsertFolder") : "";
            Report(string.Format(UiText.Get("WriteOk"), plan.Game.AppIdLabel) + (hint.Length == 0 ? "" : "   •   " + hint));
        });
    }

    private async void Manager_KeyDown(object sender, KeyEventArgs e)
    {
        if (Overlay.IsVisible)
        {
            if (e.Key == Key.Escape) { e.Handled = true; HideOverlay(); }
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.E)
        {
            e.Handled = true;
            if (!e.IsRepeat && ExportButton.IsEnabled) ShowOverlay(null);
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.F4 or Key.F5 or Key.F6 or Key.F7 or Key.F8 or Key.F9)) return;
        e.Handled = true;
        if (e.IsRepeat || _busy) return;
        if (e.Key == Key.F4) ManualEntry();
        else if (e.Key == Key.F5) await RefreshAsync();
        else if (e.Key == Key.F6 && ReadButton.IsEnabled) await ReadAsync(false);
        else if (e.Key == Key.F7 && WriteButton.IsEnabled) await PrepareWriteAsync();
        else if (e.Key == Key.F8) CopyManifest();
        else if (e.Key == Key.F9 && VerifyButton.IsEnabled) await ReadAsync(true);
    }

    private void Export_Click(object sender, RoutedEventArgs e) => ShowOverlay(null);
    private void Cancel_Click(object sender, RoutedEventArgs e) => HideOverlay();
    private async void ExportOne_Click(object sender, RoutedEventArgs e) => await ExportAsync([_current!]);
    private async void ExportAll_Click(object sender, RoutedEventArgs e) => await ExportAsync(_games);
    private async void Read_Click(object sender, RoutedEventArgs e) => await ReadAsync(false);
    private async void Verify_Click(object sender, RoutedEventArgs e) => await ReadAsync(true);
    private async void Write_Click(object sender, RoutedEventArgs e) => await PrepareWriteAsync();
    private void Manual_Click(object sender, RoutedEventArgs e) => ManualEntry();
    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();
    private void Copy_Click(object sender, RoutedEventArgs e) => CopyManifest();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void MaximizeRestore_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }
}
