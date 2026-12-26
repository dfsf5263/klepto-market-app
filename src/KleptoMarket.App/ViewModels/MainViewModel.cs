using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Game;
using KleptoMarket.App.Settings;
using KleptoMarket.App.Shell;

namespace KleptoMarket.App.ViewModels;

public enum Screen { Opportunities, Items, Favorites, Trades, Monitor, Settings }

/// <summary>Shared by the tray icon and the window's header. Gold wins, because it is the one worth acting on.</summary>
public enum Glow { None, Blue, Gold, Grey }

/// <summary>The window as a whole. It only shows what the Collector says and never works out a price, profit or confidence.</summary>
public sealed partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private static readonly TimeSpan PreviewLength = TimeSpan.FromSeconds(6);
    private readonly SettingsStore _store;
    private readonly CollectorConnection _connection;
    private readonly TimeProvider _time;
    private DateTimeOffset _previewUntil;

    [ObservableProperty] public partial Headline Headline { get; private set; } = new(Mood.Quiet, false, "Starting", "");
    [ObservableProperty] public partial Glow Glow { get; private set; }
    /// <summary>Everything the banner says, for the tray icon.</summary>
    [ObservableProperty] public partial string? AlertText { get; private set; }
    /// <summary>What waits on the Opportunities screen, or null.</summary>
    [ObservableProperty] public partial string? DealAlert { get; private set; }
    /// <summary>What waits on the Favorites screen, or null.</summary>
    [ObservableProperty] public partial string? PriceAlert { get; private set; }
    [ObservableProperty] public partial Screen Screen { get; set; }
    [ObservableProperty] public partial bool Animate { get; private set; }

    public OpportunitiesViewModel Opportunities { get; }
    public PriceBook Prices { get; } = new();
    public FavoritesViewModel Favorites { get; }
    public ItemsViewModel Items { get; }
    public FavoritesScreenViewModel FavoritesScreen { get; }
    public TradesViewModel Trades { get; }
    public MonitorViewModel Monitor { get; }
    public UpdatesViewModel Updates { get; }
    public AddonViewModel Addon { get; }
    public SettingsViewModel SettingsScreen { get; }

    public AppSettings Settings
    {
        get;
        set
        {
            field = value;
            _store.Save(value);
            Animate = value.Animate;
            OnPropertyChanged();
        }
    }

    /// <summary><paramref name="onScreen"/> runs work on the window's own thread.</summary>
    public MainViewModel(SettingsStore store, CollectorConnection connection, TimeProvider time, Action<Action> onScreen, IAppUpdates? updates = null, IAddonReleases? addon = null, Func<string?>? findGame = null, Func<string?>? runningGame = null)
    {
        (_store, _connection, _time) = (store, connection, time);
        Settings = store.Load();
        Updates = new UpdatesViewModel(updates, time);
        Monitor = new MonitorViewModel(Updates);
        Favorites = new FavoritesViewModel(this);
        Items = new ItemsViewModel(this);
        FavoritesScreen = new FavoritesScreenViewModel(this);
        Opportunities = new OpportunitiesViewModel(this);
        Trades = new TradesViewModel(this, time);
        Addon = new AddonViewModel(this, addon, findGame, runningGame, time);
        connection.Names = new GameNames(() => Addon.Game);
        SettingsScreen = new SettingsViewModel(this);
        connection.Changed += _ => onScreen(Refresh);
        if (Settings.ProtectedToken is null) Screen = Screen.Settings;
        Refresh();
    }

    public Task ConnectAsync()
    {
        DealAlert = null;
        Opportunities.Clear();
        Items.Clear();
        Prices.Clear();
        Trades.Clear();
        Favorites.Reconnected();
        return _connection.UseAsync(CollectorClient.ParseAddress(Settings.Server) ?? CollectorClient.Home, SettingsStore.Unprotect(Settings.ProtectedToken));
    }

    /// <summary>Also called every second or so to keep the times right.</summary>
    public void Refresh()
    {
        var now = _time.GetUtcNow();
        var headline = Headline.For(_connection.Current, now, _time.LocalTimeZone);
        if (now < _previewUntil) headline = new Headline(Mood.Quiet, true, "New data arriving", "This is a preview.");
        Headline = headline;
        Glow = AlertText is not null ? Glow.Gold : headline.Working ? Glow.Blue : headline.Mood == Mood.Problem ? Glow.Grey : Glow.None;
        Monitor.Show(_connection.Current, now, _time.LocalTimeZone);
        _ = Updates.UpdateAsync(_connection.Current.Version);
        _ = Opportunities.UpdateAsync(_connection.Current, _connection.Client, now);
        _ = Prices.UpdateAsync(_connection.Current, _connection.Client, now, HousesNeeded());
        Items.Picker.ShowHouses();
        FavoritesScreen.Picker.ShowHouses();
        _ = Favorites.UpdateAsync(_connection.Current, _connection.Client, now);
        _ = Trades.UpdateAsync(_connection.Current, _connection.Client, now);
        _ = Items.UpdateAsync(_connection.Current, _connection.Client, now);
        _ = Addon.UpdateAsync(_connection.Current, now);
    }

    /// <summary>A house's prices are only loaded while something shows them.</summary>
    private HashSet<int> HousesNeeded()
    {
        var needed = Favorites.Lines.Select(l => l.HouseId).Concat(Addon.HousesNeeded).ToHashSet();
        if (Screen == Screen.Items && Items.Picker.HouseId is { } a) needed.Add(a);
        if (Screen == Screen.Favorites && FavoritesScreen.Picker.HouseId is { } b) needed.Add(b);
        return needed;
    }

    partial void OnScreenChanged(Screen value)
    {
        if (SettingsScreen is not null) Refresh(); // not while starting up
    }

    [RelayCommand]
    private void OpenItem(MarketItem item)
    {
        Items.Open(item);
        Screen = Screen.Items;
    }

    /// <summary>Turns the header gold until it is clicked.</summary>
    public void Alert(string text)
    {
        DealAlert = text;
        ShowAlerts();
    }

    public void ShowAlerts()
    {
        PriceAlert = Favorites?.Alert;
        AlertText = (DealAlert, PriceAlert) switch { ({ } deals, { } prices) => $"{deals}. {prices}", var (deals, prices) => deals ?? prices };
        if (SettingsScreen is not null) Refresh();
    }

    public void PreviewWorking()
    {
        _previewUntil = _time.GetUtcNow() + PreviewLength;
        Refresh();
    }

    /// <summary>Clicking the gold banner shows what it is about. With two things to say, the other one stays.</summary>
    [RelayCommand]
    private void DismissAlert()
    {
        if (AlertText is not null) OpenAlert(DealAlert is not null ? Screen.Opportunities : Screen.Favorites);
    }

    [RelayCommand]
    private void OpenAlert(Screen screen)
    {
        if (screen == Screen.Opportunities) DealAlert = null;
        if (screen == Screen.Favorites) Favorites.Seen();
        ShowAlerts();
        Screen = screen;
    }

    /// <summary>Choosing a tab counts as opening what waits there.</summary>
    [RelayCommand] private void Go(Screen screen) => OpenAlert(screen);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
