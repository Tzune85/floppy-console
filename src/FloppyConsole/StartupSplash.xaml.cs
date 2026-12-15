using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace FloppyConsole;

internal partial class StartupSplash : Window
{
    private const int BlockCount = 16;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2.0 / BlockCount) };
    private readonly Window _launcher;
    private int _filled = 1;

    internal StartupSplash(Window launcher)
    {
        InitializeComponent();
        VersionText.Text = AppVersion.Display;
        for (int i = 0; i < BlockCount; i++)
            Blocks.Children.Add(new Border
            {
                Background = Foreground,
                Margin = new Thickness(1, 0, 1, 0),
                Opacity = i == 0 ? 1 : 0.2
            });

        _launcher = launcher;
        _launcher.IsVisibleChanged += LauncherVisibilityChanged;
        _timer.Tick += Advance;
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (IsVisible) _timer.Start();
    }

    private void Advance(object? sender, EventArgs e)
    {
        if (_filled == BlockCount) Close();
        else Blocks.Children[_filled++].Opacity = 1;
    }

    private void LauncherVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_launcher.IsVisible) Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _launcher.IsVisibleChanged -= LauncherVisibilityChanged;
        base.OnClosed(e);
    }
}
