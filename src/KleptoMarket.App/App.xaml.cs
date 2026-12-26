using System.Windows;
using System.Windows.Threading;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Game;
using KleptoMarket.App.Settings;
using KleptoMarket.App.Shell;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App;

public partial class App : Application
{
    /// <summary>Opens the window without taking the keyboard from whatever is in use.</summary>
    public const string Background = "--background";

    /// <summary>Stays in the tray until the game starts.</summary>
    public const string Waiting = "--waiting";
    private static readonly TimeSpan LookForGame = TimeSpan.FromSeconds(5);

    private EventWaitHandle? _openRequest;
    private RegisteredWaitHandle? _waiting;
    private TrayIcon? _tray;
    private MainViewModel? _main;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One copy per settings folder. Starting it again brings the first one forward.
        var name = "KleptoMarket-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(SettingsStore.DefaultFolder.ToUpperInvariant())))[..16];
        _openRequest = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var first);
        if (!first)
        {
            _openRequest.Set();
            Shutdown();
            return;
        }

        var connection = new CollectorConnection(TimeProvider.System);
        _main = new MainViewModel(new SettingsStore(SettingsStore.DefaultFolder), connection, TimeProvider.System, work => Dispatcher.BeginInvoke(work), new AppUpdates(), new AddonReleases(),
            SettingsStore.IsTrial ? null : GameFinder.Find, SettingsStore.IsTrial ? null : GameFinder.Running); // a trial copy leaves the real game alone unless given its folder
        var window = new MainWindow(_main);
        _tray = new TrayIcon(window.BringForward, () => Quit(window));
        _main.Updates.CloseRequested += () => Quit(window);
        _main.PropertyChanged += (_, _) => UpdateTray();
        UpdateTray();

        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        clock.Tick += (_, _) => _main.Refresh();
        clock.Start();

        var game = new GameWatch();
        var look = new DispatcherTimer { Interval = LookForGame };
        look.Tick += (_, _) => { if (game.JustLaunched() && _main.Settings.OpenWithGame) window.ShowQuietly(); };
        look.Start();

        _waiting = ThreadPool.RegisterWaitForSingleObject(_openRequest, (_, _) => Dispatcher.BeginInvoke(window.BringForward), null, Timeout.Infinite, executeOnlyOnce: false);
        if (e.Args.Contains(Background)) window.ShowQuietly();
        else if (!e.Args.Contains(Waiting)) window.BringForward();
        _ = _main.ConnectAsync();
    }

    private void UpdateTray() => _tray!.Show(_main!.Glow, $"Klepto Market: {_main.AlertText ?? _main.Headline.Title}");

    private async void Quit(MainWindow window)
    {
        window.SavePlacement();
        _tray?.Dispose();
        await _main!.DisposeAsync();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _waiting?.Unregister(null);
        _openRequest?.Dispose();
        base.OnExit(e);
    }
}
