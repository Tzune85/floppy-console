using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FloppyConsole;

internal partial class ManagerWindow : Window
{
    private readonly Func<CancellationToken, SteamLibrary> _discover;
    private readonly CancellationTokenSource _lifetime = new();
    private Cartridge[] _games = [];
    private bool _updating;
    private bool _manual;
    private string? _emptyReason;

    internal ManagerWindow(Func<CancellationToken, SteamLibrary> discover)
    {
        InitializeComponent();
        _discover = discover;
        VersionText.Text = AppVersion.Display;
        PreviewTitle.Text = UiText.Get("SelectGame");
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
    }

    private void Filter()
    {
        var query = Search.Text.Trim();
        var matches = _games.Where(game => game.DisplayTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            game.AppId.ToString(CultureInfo.InvariantCulture).Contains(query)).ToArray();
        var previousId = (Games.SelectedItem as Cartridge)?.AppId;
        Games.ItemsSource = matches;
        ResultCount.Text = $"{matches.Length} / {_games.Length}";
        EmptyText.Text = matches.Length > 0 ? "" : _emptyReason ?? UiText.Get("NoMatches");
        if (_manual) return;
        Games.SelectedItem = matches.FirstOrDefault(game => game.AppId == previousId) ?? matches.FirstOrDefault();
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
        TitleInput.Text = game?.DisplayTitle ?? "";
        IdInput.Text = game?.AppId.ToString(CultureInfo.InvariantCulture) ?? "";
        _updating = false;
        Preview(game);
    }

    private void Input_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updating) return;
        _manual = true;
        Games.SelectedIndex = -1;
        Preview(Cartridge.FromSteam(TitleInput.Text, IdInput.Text));
    }

    private void Preview(Cartridge? game)
    {
        PreviewTitle.Text = game?.DisplayTitle ?? (_manual ? UiText.ManualEntry : UiText.Get("SelectGame"));
        PreviewId.Text = game?.AppIdLabel ?? "";
        PreviewId.ToolTip = game?.LaunchUri;
        Manifest.Text = game?.ManifestJson() ?? "";
        CopyButton.IsEnabled = game is not null;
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

    private async void Manager_KeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.F4 or Key.F5 or Key.F8)) return;
        e.Handled = true;
        if (e.IsRepeat) return;
        if (e.Key == Key.F4) ManualEntry();
        else if (e.Key == Key.F5) await RefreshAsync();
        else CopyManifest();
    }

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
