using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KleptoMarket.App.Shell;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App;

public partial class MainWindow : Window
{
    private static readonly Duration Fade = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan SweepTime = TimeSpan.FromSeconds(1.8);
    private const int GoldSweeps = 5;
    private readonly MainViewModel _main;

    public MainWindow(MainViewModel main)
    {
        _main = main;
        InitializeComponent();
        DataContext = main;
        if (Placement.Restore(this, main.Settings.WindowPlacement))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowState = WindowState.Maximized;
        }
        else if (main.Settings.WindowPlacement is not null) WindowStartupLocation = WindowStartupLocation.Manual;
        // Without a normal frame, Windows lets a maximized window run a little past the screen's edges.
        StateChanged += (_, _) => Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : default;
        Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : default;
        main.PropertyChanged += MainChanged;
        Closing += (_, e) =>
        {
            e.Cancel = true;
            HideToTray();
        };
        ShowScreen();
        ShowGlow();
        Topmost = main.Settings.AlwaysOnTop;
    }

    /// <summary>Shows the window without taking the keyboard from the game or anything else.</summary>
    public void ShowQuietly()
    {
        if (IsVisible && WindowState != WindowState.Minimized) return;
        var inUse = GetForegroundWindow();
        if (IsVisible) ShowWindow(new WindowInteropHelper(this).Handle, ShowWithoutActivating);
        else
        {
            // A maximized window can't be shown without activating it, so it is maximized afterwards.
            var maximized = WindowState == WindowState.Maximized;
            WindowState = WindowState.Normal;
            ShowActivated = false;
            Show();
            if (maximized) WindowState = WindowState.Maximized;
        }
        if (inUse != IntPtr.Zero && GetForegroundWindow() != inUse) SetForegroundWindow(inUse);
    }

    private const int ShowWithoutActivating = 4;
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);

    public void BringForward()
    {
        ShowActivated = true;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public void SavePlacement() => _main.Settings = _main.Settings with { WindowPlacement = Placement.Read(this) };

    private void HideToTray()
    {
        SavePlacement();
        Hide();
    }

    private void MainChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.Screen) or nameof(MainViewModel.HasKey): ShowScreen(); break;
            case nameof(MainViewModel.Glow) or nameof(MainViewModel.Animate) or nameof(MainViewModel.AlertText): ShowGlow(); break;
            case nameof(MainViewModel.Settings): Topmost = _main.Settings.AlwaysOnTop; break;
        }
    }

    private void ShowScreen()
    {
        StartScreen.Visibility = _main.Screen == Screen.Start ? Visibility.Visible : Visibility.Collapsed;
        NoKey.Visibility = _main.NeedsKey ? Visibility.Visible : Visibility.Collapsed;
        OpportunitiesScreen.Visibility = _main.Screen == Screen.Opportunities && !_main.NeedsKey ? Visibility.Visible : Visibility.Collapsed;
        ItemsScreen.Visibility = _main.Screen == Screen.Items && !_main.NeedsKey ? Visibility.Visible : Visibility.Collapsed;
        FavoritesScreen.Visibility = _main.Screen == Screen.Favorites && !_main.NeedsKey ? Visibility.Visible : Visibility.Collapsed;
        TradesScreen.Visibility = _main.Screen == Screen.Trades && !_main.NeedsKey ? Visibility.Visible : Visibility.Collapsed;
        MonitorScreen.Visibility = _main.Screen == Screen.Monitor && !_main.NeedsKey ? Visibility.Visible : Visibility.Collapsed;
        SettingsScreen.Visibility = _main.Screen == Screen.Settings ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (tab, screen) in new[] { (OpportunitiesTab, Screen.Opportunities), (ItemsTab, Screen.Items), (FavoritesTab, Screen.Favorites), (TradesTab, Screen.Trades), (MonitorTab, Screen.Monitor), (SettingsTab, Screen.Settings) })
            tab.Background = _main.Screen == screen ? (Brush)FindResource("Raised") : Brushes.Transparent;
    }

    private (Glow Glow, string? Alert, bool Animate)? _shown;

    /// <summary>Colors the header. A band of light crosses it: blue for as long as the Collector is working, gold a few times for each new alert.</summary>
    private void ShowGlow()
    {
        var wanted = (_main.Glow, _main.AlertText, _main.Animate);
        if (wanted == _shown) return;
        _shown = wanted;
        var (glow, _, animate) = wanted;

        TitleLine.Visibility = glow == Glow.Gold ? Visibility.Collapsed : Visibility.Visible;
        AlertLine.Visibility = glow == Glow.Gold ? Visibility.Visible : Visibility.Collapsed;
        Edge.Background = glow == Glow.None ? Brushes.Transparent : (Brush)FindResource(glow.ToString());
        FadeTo(GreyWash, glow == Glow.Grey ? 0.28 : 0, animate);
        FadeTo(BlueWash, glow == Glow.Blue ? 0.16 : 0, animate);
        FadeTo(GoldWash, glow == Glow.Gold ? 0.24 : 0, animate);

        if (animate && glow is (Glow.Blue or Glow.Gold))
        {
            var color = (Color)FindResource(glow + "Color");
            SweepStart.Color = SweepEnd.Color = Color.FromArgb(0, color.R, color.G, color.B);
            SweepMiddle.Color = Color.FromArgb(0xB0, color.R, color.G, color.B);
            Sweep.Opacity = 1;
            Sweep.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(-420, Math.Max(ActualWidth, 600), SweepTime)
            {
                RepeatBehavior = glow == Glow.Blue ? RepeatBehavior.Forever : new RepeatBehavior(GoldSweeps),
                FillBehavior = FillBehavior.Stop, // goes back to its place outside the header
            });
        }
        else
        {
            Sweep.BeginAnimation(Canvas.LeftProperty, null);
            Sweep.Opacity = 0;
        }
    }

    private static void FadeTo(UIElement element, double opacity, bool animate) =>
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, animate ? Fade : new Duration(TimeSpan.Zero)));

    private void HeaderClicked(object sender, MouseButtonEventArgs e) => _main.DismissAlertCommand.Execute(null);
    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseToTray(object sender, RoutedEventArgs e) => HideToTray();
}
