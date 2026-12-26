using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

public enum Range { Day, Week, Month, All }

/// <summary>Everything about one item: its price now, its history, its daily sales and what is listed at each price.</summary>
public sealed partial class ItemDetail(MainViewModel main, int house, ItemKey key, string? name, string? quality) : MarketItem(main, house, key, name, quality)
{
    private static readonly IFormatProvider Words = CultureInfo.InvariantCulture;
    private const int MostDays = 30;
    private IReadOnlyList<HistoryPoint> _history = [];

    public string Place => Main.Prices.HouseName(HouseId);
    public DateTimeOffset? LoadedFor { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<Fact> Facts { get; private set; } = [];
    [ObservableProperty] public partial Range Range { get; private set; } = Range.Week;
    /// <summary>Oldest first, as far back as the chosen range.</summary>
    [ObservableProperty] public partial IReadOnlyList<HistoryPoint> History { get; private set; } = [];
    /// <summary>Oldest first.</summary>
    [ObservableProperty] public partial IReadOnlyList<SaleDay> Days { get; private set; } = [];
    [ObservableProperty] public partial NumberTable? HistoryTable { get; private set; }
    [ObservableProperty] public partial NumberTable? DaysTable { get; private set; }
    [ObservableProperty] public partial NumberTable? DepthTable { get; private set; }
    /// <summary>Your own trades of it. Null when there are none.</summary>
    [ObservableProperty] public partial NumberTable? TradesTable { get; private set; }
    [ObservableProperty] public partial string TradesSummary { get; private set; } = "";
    public int TradesFrom { get; private set; } = -1;
    [ObservableProperty] public partial string Message { get; set; } = "Loading...";

    public void ShowPrice()
    {
        if (!Main.Prices.Has(HouseId))
        {
            Facts = [];
            return;
        }
        if (Main.Prices.Find(HouseId, Key) is not { } p)
        {
            Facts = [new("Listed", "None right now")];
            return;
        }
        List<Fact> facts =
        [
            new("Market price", Show.Money(p.MarketValue)),
            new("A day ago", p.MarketValueDayAgo is { } before ? Show.Money(before) : "Not known"),
            new("Cheapest", Show.Money(p.Lowest)),
            new("Middle price", Show.Money(p.Median)),
            new("Listed", $"{Show.Number(p.Units)} in {p.Auctions:N0} auction{(p.Auctions == 1 ? "" : "s")}"),
        ];
        if (p.SalesPerDay is { Days: > 0 } s)
        {
            facts.Add(new("Sales a day", Show.PerDay(s)));
            facts.Add(new("Confidence", s.Confidence.ToString()));
        }
        else facts.Add(new("Sales a day", "Not known yet"));
        if (p.AllVersionsPerDay is { Days: > 0 } all) facts.Add(new("All versions", Show.PerDay(all)));
        if (p.SellThrough is { } t) facts.Add(new("Sold each day", $"{Show.Number(t.LowPercent)}% to {Show.Number(t.HighPercent)}% of what is listed"));
        Facts = facts;
    }

    public async Task LoadAsync(CollectorClient client, DateTimeOffset resultsAt)
    {
        var history = client.GetHistoryAsync(HouseId, Key, CancellationToken.None);
        var sales = client.GetSalesAsync(HouseId, Key, CancellationToken.None);
        var depth = client.GetDepthAsync(HouseId, Key, CancellationToken.None);
        await Task.WhenAll(history, sales, depth);
        _history = await history;
        var days = (await sales).Days;
        Days = [.. days.Take(MostDays).Reverse()];
        DaysTable = new NumberTable(["Day", "Clearly sold", "May have sold too", "Hours seen"], [.. days.Select(d => (IReadOnlyList<string>)
            [d.Day.ToString("d MMM yyyy", Words), Show.Number(d.Sold), Show.Number(d.Possible), Show.Number(d.HoursSeen) + (d.Counted ? "" : ", too few to count")])]);
        DepthTable = new NumberTable(["Each", "Listed at this price", "Up to here", "Cost to buy them all"], [.. (await depth).Levels.Select(l => (IReadOnlyList<string>)
            [Show.Money(l.UnitPrice), Show.Number(l.Units), Show.Number(l.UnitsSoFar), Show.Money(l.CostSoFar)])]);
        LoadedFor = resultsAt;
        Message = "";
        ShowHistory();
    }

    public async Task LoadTradesAsync(CollectorClient client, int edition)
    {
        var book = await client.GetTradesAsync(Key, CancellationToken.None);
        TradesFrom = edition;
        var earned = book.Profit.All;
        TradesSummary = string.Join("  ", new[]
        {
            $"Profit {Show.Money(earned.Profit)}.",
            earned.UnknownIncome != 0 ? $"{Show.Money(earned.UnknownIncome)} more from ones you didn't buy." : null,
            book.Holdings.Count > 0 ? $"{book.Holdings[0].Units:N0} not sold yet, which cost you {Show.Money(book.UnsoldCost)}." : null,
        }.Where(s => s is not null));
        TradesTable = book.Trades.Count == 0 ? null : new NumberTable(["When", "What", "Units", "Total", "Profit"], [.. book.Trades.Select(t => (IReadOnlyList<string>)
            [t.At.ToLocalTime().ToString("d MMM, h:mm tt", Words), TradeLine.Words(t.Type), $"{t.Units:N0}", t.Total == 0 ? "" : Show.Money(t.Total), t.Profit is { } p ? Show.Money(p) : t.UnknownIncome != 0 ? $"{Show.Money(t.UnknownIncome)}, cost unknown" : ""])]);
    }

    [RelayCommand]
    private void Look(Range range)
    {
        Range = range;
        ShowHistory();
    }

    private void ShowHistory()
    {
        var back = Range switch { Range.Day => 1, Range.Week => 7, Range.Month => 30, _ => 0 };
        History = back == 0 || _history.Count == 0 ? _history : [.. _history.Where(p => p.TakenAt >= _history[^1].TakenAt.AddDays(-back))];
        HistoryTable = new NumberTable(["Time", "Market price", "Cheapest", "Listed"], [.. History.Reverse().Select(p => (IReadOnlyList<string>)
            [p.TakenAt.ToLocalTime().ToString("d MMM, h:mm tt", Words), Show.Money(p.MarketValue), Show.Money(p.Lowest), Show.Number(p.Units)])]);
    }
}

/// <summary>A list of every item in a house, with the details of the chosen one.</summary>
public sealed partial class ItemsViewModel : ObservableObject
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(20), Settle = TimeSpan.FromMilliseconds(200);
    private readonly MainViewModel _main;
    private bool _loading;
    private DateTimeOffset _retryAt;

    public ItemPicker Picker { get; }
    [ObservableProperty] public partial ItemDetail? Detail { get; private set; }
    [ObservableProperty] public partial ItemKey? CardItem { get; private set; }
    [ObservableProperty] public partial bool ShowTables { get; set; }

    public ItemsViewModel(MainViewModel main)
    {
        _main = main;
        Picker = new ItemPicker(main);
        // The list lets go of its selection while it refills, which shouldn't close the details.
        Picker.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ItemPicker.Selected) && Picker.Selected is { } line) Show(line); };
        main.Prices.Changed += house =>
        {
            if (Detail?.HouseId != house) return;
            Detail.ShowPrice();
            Picker.Select(Detail);
        };
        main.Favorites.Changed += () => Detail?.FavoritesChanged();
    }

    /// <summary>Goes to an item from another screen.</summary>
    public void Open(MarketItem item)
    {
        Show(item);
        Picker.ChooseHouse(item.HouseId);
        Picker.Search = item.Name;
        Picker.Select(item);
    }

    private async void Show(MarketItem item)
    {
        if (Detail?.Is(item.HouseId, item.Key) == true) return;
        var detail = new ItemDetail(_main, item.HouseId, item.Key, item.Name, item.Quality);
        detail.ShowPrice();
        Detail = detail;
        ChooseCard();
        _retryAt = default;
        await Task.Delay(Settle); // moving quickly down the list shouldn't load every item passed
        if (Detail == detail) _main.Refresh();
    }

    public void ChooseCard() => CardItem = _main.Settings.ShowWowhead ? Detail?.Key : null;

    /// <summary>Loads the chosen item's history when it has none yet or there are new results.</summary>
    public async Task UpdateAsync(Link link, CollectorClient? client, DateTimeOffset now)
    {
        if (_loading || client is null || link.State != LinkState.Connected || link.Live?.ResultsAt is not { } resultsAt || now < _retryAt) return;
        if (Detail is not { } detail) return;
        var edition = _main.Trades.Edition; // 0 until there are trades
        if (detail.LoadedFor == resultsAt && (edition == 0 || detail.TradesFrom == edition)) return;
        _loading = true;
        try
        {
            if (detail.LoadedFor != resultsAt) await detail.LoadAsync(client, resultsAt);
            if (edition > 0 && detail.TradesFrom != edition) await detail.LoadTradesAsync(client, edition);
        }
        catch (Exception)
        {
            detail.Message = "The history couldn't be loaded. Trying again.";
            _retryAt = now + RetryAfter;
        }
        finally { _loading = false; }
    }

    public void Clear()
    {
        (Detail, CardItem) = (null, null);
        Picker.Search = "";
    }
}
