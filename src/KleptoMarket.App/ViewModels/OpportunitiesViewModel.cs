using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

/// <summary>
/// One line in the list. The ones a gold banner is about are gold until it is clicked. Other new ones have a gold edge until the
/// next results, and changed ones flash blue.
/// </summary>
public sealed partial class DealLine(int rank, FoundDeal found, string house) : ObservableObject
{
    public FoundDeal Found => found;
    public Deal Deal => found.Deal;
    public int Rank => rank;
    public string Name => found.Name ?? $"Item {found.Deal.Item.ItemId}";
    public string Type => Show.Type(Deal.Type);
    public string ShortType => Deal.Type == DealType.BlackwaterToAlliance ? "Blackwater" : Type;
    public string House => house;
    public string WowheadPage => string.Create(CultureInfo.InvariantCulture, $"https://www.wowhead.com/forever/item={found.Deal.Item.ItemId}");
    public string Cost => Show.Money(Deal.Cost);
    public string Profit => Show.Money(Deal.Profit);
    public string Return => Deal.ReturnPercent.ToString("N0", CultureInfo.InvariantCulture) + "%";
    public string Speed => Show.Speed(Deal.Selling?.TimeToSell);
    /// <summary>For sorting: fastest first and unknown last.</summary>
    public int SpeedOrder => Deal.Selling?.TimeToSell switch { null => 0, TimeToSell.Unknown => 9, { } t => (int)t };
    public IReadOnlyList<Fact> Facts { get; } = FactsOf(found, house);

    public bool IsNew { get; init; }
    [ObservableProperty] public partial bool IsAlert { get; set; }
    [ObservableProperty] public partial bool IsChanged { get; set; }

    /// <summary>Opens the item's page in your own browser.</summary>
    [RelayCommand]
    private void OpenWowhead() => Process.Start(new ProcessStartInfo(WowheadPage) { UseShellExecute = true });

    private static IReadOnlyList<Fact> FactsOf(FoundDeal found, string house)
    {
        var d = found.Deal;
        List<Fact> facts =
        [
            new("Buy at", house),
            new("Buy", $"{d.Units:N0} at {Show.Money(d.LowestPrice)}" + (d.HighestPrice > d.LowestPrice ? $" to {Show.Money(d.HighestPrice)}" : "")),
            new("Most to pay", $"{Show.Money(d.MostToPay)} each"),
            new("Sell for", $"{Show.Money(d.SellPrice)} each"),
            new("Profit", $"{Show.Money(d.Profit)} ({d.ReturnPercent.ToString("N0", CultureInfo.InvariantCulture)}%)"),
        ];
        if (d.Selling is { } s)
        {
            facts.Add(new("Sells in", Show.Speed(s.TimeToSell)));
            if (s.Sales.Days > 0) facts.Add(new("Sales a day", $"About {Show.Number(s.Sales.Expected)} ({Show.Number(s.Sales.Low)} to {Show.Number(s.Sales.High)})"));
            if (s.LikelyDeposits is { } likely) facts.Add(new("Likely deposits", $"{Show.Money(likely)}, not taken off the profit"));
            else if (s.DepositIfUnsold is { } unsold) facts.Add(new("Deposit if unsold", $"{Show.Money(unsold)}, not taken off the profit"));
        }
        facts.Add(new("Item number", d.Item.ItemId + (d.Item.Variant.Length > 0 ? $", version {d.Item.Variant}" : "")));
        return facts;
    }
}

/// <summary>The live list of deals. It shows them in the Collector's order and only hides the ones filtered out.</summary>
public sealed partial class OpportunitiesViewModel : ObservableObject
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(20), FlashFor = TimeSpan.FromSeconds(4);
    private readonly MainViewModel _main;
    private readonly bool _ready;
    private (DateTimeOffset ResultsAt, decimal MinProfit, decimal MinReturn)? _loaded;
    private IReadOnlyList<DealLine> _all = [];
    private IReadOnlyDictionary<int, string> _houses = new Dictionary<int, string>();
    private long _total;
    private bool _loading, _filling;
    private DateTimeOffset _retryAt, _flashedAt;

    public ObservableCollection<DealLine> Lines { get; } = [];
    [ObservableProperty] public partial DealLine? Selected { get; set; }
    /// <summary>The item to show Wowhead's box for, or null for none.</summary>
    [ObservableProperty] public partial int? CardItem { get; private set; }
    [ObservableProperty] public partial string Summary { get; private set; } = "";
    [ObservableProperty] public partial string? Empty { get; private set; } = "Waiting for deals from the Collector.";
    [ObservableProperty] public partial DealType? OnlyType { get; private set; }
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial bool ShowEarly { get; set; }
    [ObservableProperty] public partial string MinProfit { get; set; }
    [ObservableProperty] public partial string MinReturn { get; set; }

    public OpportunitiesViewModel(MainViewModel main)
    {
        _main = main;
        ShowEarly = main.Settings.ShowEarly;
        MinProfit = main.Settings.MinProfitGold.ToString(CultureInfo.InvariantCulture);
        MinReturn = main.Settings.MinReturn.ToString(CultureInfo.InvariantCulture);
        _ready = true;
    }

    partial void OnSelectedChanged(DealLine? value) => ChooseCard();
    public void ChooseCard()
    {
        if (!_filling) CardItem = _main.Settings.ShowWowhead ? Selected?.Deal.Item.ItemId : null;
    }

    partial void OnSearchChanged(string value) => Fill();
    partial void OnShowEarlyChanged(bool value)
    {
        if (!_ready) return;
        _main.Settings = _main.Settings with { ShowEarly = value };
        Fill();
    }
    partial void OnMinProfitChanged(string value) { if (_ready && Amount(value) is { } n) _main.Settings = _main.Settings with { MinProfitGold = n }; }
    partial void OnMinReturnChanged(string value) { if (_ready && Amount(value) is { } n) _main.Settings = _main.Settings with { MinReturn = n }; }
    private static decimal? Amount(string text) => decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) && n <= 1_000_000 ? n : null;

    [RelayCommand]
    private void Only(DealType? type)
    {
        OnlyType = type;
        Fill();
    }

    /// <summary>Loads the deals when there are new results or the smallest profit or return was changed. Safe to call as often as you like.</summary>
    public async Task UpdateAsync(Link link, CollectorClient? client, DateTimeOffset now)
    {
        if (now - _flashedAt > FlashFor) foreach (var line in _all) line.IsChanged = false;
        if (link.State is LinkState.AppTooOld or LinkState.CollectorTooOld)
        {
            Clear();
            return;
        }
        if (link.Status is { } status) _houses = status.OnDisk.ToDictionary(h => h.Id, h => h.Name);
        if (_loading || client is null || link.State != LinkState.Connected || link.Live?.ResultsAt is not { } resultsAt || now < _retryAt) return;
        var wanted = (resultsAt, _main.Settings.MinProfitGold, _main.Settings.MinReturn);
        if (wanted == _loaded) return;

        _loading = true;
        try { Take(await client.GetOpportunitiesAsync((long)(wanted.MinProfitGold * Show.Gold), wanted.MinReturn, CancellationToken.None), wanted, now); }
        catch (Exception) // the banner already says what is wrong with the connection, so keep the old list and try again
        {
            _retryAt = now + RetryAfter;
        }
        finally { _loading = false; }
    }

    private void Take(Opportunities got, (DateTimeOffset ResultsAt, decimal MinProfit, decimal MinReturn) wanted, DateTimeOffset now)
    {
        // Only new results can bring a new deal. The first list, or one with other limits, has nothing fair to compare with.
        var before = _loaded is { } l && l.MinProfit == wanted.MinProfit && l.MinReturn == wanted.MinReturn ? _all.ToDictionary(x => x.Found.Key) : null;
        _all = [.. got.Deals.Select((d, i) =>
        {
            var old = before?.GetValueOrDefault(d.Key);
            var isNew = before is not null && old is null;
            return new DealLine(i + 1, d, _houses.GetValueOrDefault(d.BuyAtHouse, $"House {d.BuyAtHouse}"))
            {
                IsNew = isNew,
                IsAlert = old?.IsAlert == true || (isNew && (d.Deal.Confidence > Confidence.Low || _main.Settings.AlertOnEarly)),
                IsChanged = old is not null && (old.Deal.Profit, old.Deal.Units, old.Deal.LowestPrice) != (d.Deal.Profit, d.Deal.Units, d.Deal.LowestPrice),
            };
        })];
        (_loaded, _total, _flashedAt) = (wanted, got.Total, now);
        Fill();

        var worthIt = _all.Where(x => x.IsNew && x.IsAlert).ToList();
        if (worthIt.Count > 0)
            _main.Alert($"{worthIt.Count} new deal{(worthIt.Count == 1 ? "" : "s")}, best {Show.ShortMoney(worthIt.Max(x => x.Deal.Profit))}");
    }

    /// <summary>The banner was clicked, so its deals no longer need to stand out.</summary>
    public void Seen()
    {
        foreach (var line in _all) line.IsAlert = false;
    }

    public void Clear()
    {
        if (_loaded is null) return;
        (_all, _loaded, _total) = ([], null, 0);
        Fill();
    }

    private void Fill()
    {
        var chosen = Selected?.Found.Key;
        var ofType = _all.Where(x => (OnlyType is null || x.Deal.Type == OnlyType) && x.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var shown = ShowEarly ? ofType : ofType.Where(x => x.Deal.Confidence > Confidence.Low).ToList();
        _filling = true; // the selection is briefly empty, which shouldn't reload the item's box
        Lines.Clear();
        foreach (var line in shown) Lines.Add(line);
        Selected = shown.FirstOrDefault(x => x.Found.Key == chosen) ?? shown.FirstOrDefault();
        _filling = false;
        ChooseCard();

        var hidden = ofType.Count - shown.Count;
        Summary = _loaded is null ? "" : $"{shown.Count:N0} deal{(shown.Count == 1 ? "" : "s")}" + (_total > _all.Count ? $", from the best {_all.Count:N0} of {_total:N0}" : "") + (hidden > 0 ? $", {hidden:N0} uncertain hidden" : "");
        Empty = shown.Count > 0 ? null : _loaded is null ? "Waiting for deals from the Collector." : hidden > 0 ? "Only uncertain deals right now. Tick the box above to see them." : "No deals match right now.";
    }
}
