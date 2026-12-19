using System;
using System.IO;
using System.Security;
using System.Threading.Tasks;
using System.Windows;

namespace FloppyConsole;

internal partial class SettingsWindow : Window
{
    private readonly SettingsStore _store;
    private readonly Action<LauncherSettings> _apply;
    private bool? _loginEnabled;

    internal SettingsWindow(LauncherSettings settings, SettingsStore store, Action<LauncherSettings> apply)
    {
        InitializeComponent();
        _store = store;
        _apply = apply;
        MaxHeight = SystemParameters.WorkArea.Height;
        VersionText.Text = AppVersion.Display;
        for (char drive = 'A'; drive <= 'Z'; drive++)
            DriveChoice.Items.Add(drive + ":");
        DriveChoice.SelectedIndex = settings.Drive - 'A';
        LanguageChoice.Items.Add(UiText.Get("ItalianLanguage"));
        LanguageChoice.Items.Add(UiText.Get("EnglishLanguage"));
        LanguageChoice.SelectedIndex = settings.Language == "it" ? 0 : 1;
        SplashChoice.IsChecked = settings.Splash;
        SoundsChoice.IsChecked = settings.Sounds;
        AnimationChoice.IsChecked = settings.LaunchAnimation;
        AutoLaunchChoice.IsChecked = settings.AutoLaunch;
        Loaded += ReadStartup;
    }

    private static bool IsStorageError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException;

    private async void ReadStartup(object sender, RoutedEventArgs e)
    {
        DriveChoice.Focus();
        try
        {
            _loginEnabled = await Task.Run(() => _store.Startup.Enabled);
            LoginChoice.IsChecked = _loginEnabled;
            LoginChoice.IsEnabled = true;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            LoginHint.Text = UiText.Get("StartupUnavailable");
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!IsEnabled) return;
        var settings = new LauncherSettings
        {
            Drive = (char)('A' + DriveChoice.SelectedIndex),
            Language = LanguageChoice.SelectedIndex == 0 ? "it" : "en",
            Splash = SplashChoice.IsChecked == true,
            Sounds = SoundsChoice.IsChecked == true,
            AutoLaunch = AutoLaunchChoice.IsChecked == true,
            LaunchAnimation = AnimationChoice.IsChecked == true
        };
        bool login = LoginChoice.IsChecked == true;
        bool changeLogin = _loginEnabled.HasValue && _loginEnabled != login;
        IsEnabled = false;
        try
        {
            await Task.Run(() => _store.Save(settings));
            _apply(settings);
            if (changeLogin)
            {
                try
                {
                    await Task.Run(() => _store.Startup.Enabled = login);
                }
                catch (Exception ex) when (IsStorageError(ex))
                {
                    ShowError("StartupFailed");
                    return;
                }
            }
            Close();
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            ShowError("SettingsSaveFailed");
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private void ShowError(string key)
    {
        ErrorText.Text = UiText.Get(key);
        ErrorText.Visibility = Visibility.Visible;
        ErrorText.BringIntoView();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
