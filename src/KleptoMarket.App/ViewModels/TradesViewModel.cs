using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Game;

namespace KleptoMarket.App.ViewModels;

public enum TradeFilter { All, Bought, Sold, Listed }

/// <summary>What was earned over some days. <c>Extra</c> is income from items with no known cost, which isn't profit.</summary>
public sealed record ProfitCard(string Label, string Amount, string Tone, string Extra)
{
    public static ProfitCard For(string label, Earned e) => new(label, Show.Money(e.Profit), ToneOf(e.Profit), e.UnknownIncome == 0 ? "" : $"{(e.UnknownIncome > 0 ? "+ " : "")}{Show.Money(e.UnknownIncome)} from items you didn't buy");
    public static string ToneOf(long profit) => profit switch { > 0 => "Up", < 0 => "Down", _ => "" };
}

/// <summary>One trade. Its item can be opened unless only a sale's name is known.</summary>
public sealed class TradeLine(MainViewModel main, TradeInfo t, DateTimeOffset now, TimeZoneInfo zone)
    : MarketItem(main, t.House ?? main.Prices.Houses.FirstOrDefault()?.Id ?? 0, new ItemKey(t.ItemId ?? 0, t.Variant), t.ItemId is null ? t.Name ?? "Unknown item" : t.Name, t.Quality)
{
    public TradeInfo Trade => t;
    public bool CanOpen => t.ItemId is not null && HouseId != 0;
    public string When => Headline.Clock(t.At, now, zone);
    public string What => Words(t.Type);
    public string Who => t.Who;
    public string Price => t.Total == 0 ? "" : Show.Money(t.Total);
    public string Cost => t.Type is TradeType.Buy or TradeType.Buyback || t.Cost is not { } cost ? "" : Show.Money(cost);
    public string Result => t.Profit is { } profit ? Show.Money(profit) : t.UnknownIncome != 0 ? Show.Money(t.UnknownIncome) : "";
    /// <summary>Green or red for profit. Money from items with no known cost stays plain.</summary>
    public string Tone => t.Profit is { } profit ? ProfitCard.ToneOf(profit) : "Unknown";
    public string Note => t.Profit is null && t.UnknownIncome != 0 ? "cost unknown" : "";

    public string Help => string.Join("\n", new[]
    {
        t.Type == TradeType.Post ? $"Asked {Show.Money(t.Total)} for {(t.Units == 1 ? "it" : "all of them")}{(t.Hours is { } h ? $", for {h} hours" : "")}." : null,
        t.Type == TradeType.Post && t.Deposit > 0 ? $"Deposit {Show.Money(t.Deposit)}." : null,
        t.Cut > 0 ? $"The auction house took {Show.Money(t.Cut)}." : null,
        t.Type == TradeType.Sale && t.Deposit > 0 ? $"Deposit {Show.Money(t.Deposit)} came back." : null,
        t.Type is TradeType.Expired or TradeType.Cancelled ? "The deposit is lost." : null,
        t.Profit is not null && t.UnknownIncome != 0 ? $"You bought only some of these. The rest brought {Show.Money(t.UnknownIncome)}, which isn't in the profit." : null,
        t.Unsure ? "The game's mail didn't say which version sold, so this is the likeliest one." : null,
        t.House is not null ? Main.Prices.HouseName(HouseId) : null,
    }.Where(l => l is not null));

    public bool Fits(TradeFilter filter) => filter switch
    {
        TradeFilter.Bought => t.Type is TradeType.Buy or TradeType.Buyback,
        TradeFilter.Sold => t.Type is TradeType.Sale or TradeType.Vendor,
        TradeFilter.Listed => t.Type is TradeType.Post or TradeType.Expired or TradeType.Cancelled,
        _ => true,
    };

    public static string Words(TradeType type) => type switch
    {
        TradeType.Buy => "Bought", TradeType.Post => "Listed", TradeType.Sale => "Sold", TradeType.Vendor => "Sold to vendor", TradeType.Buyback => "Bought back", _ => type.ToString(),
    };
}

public sealed class UnsoldLine(MainViewModel main, Holding h) : MarketItem(main, main.Prices.Houses.FirstOrDefault()?.Id ?? 0, new ItemKey(h.ItemId, h.Variant), h.Name, h.Quality)
{
    public string Units => $"{h.Units:N0} left";
    public string Cost => Show.Money(h.Cost);
}

/// <summary>
/// Passes the addon's trades to the Collector and shows what it worked out from them. The addon keeps each trade until
/// <see cref="Received"/> says it arrived, so sending one again does no harm.
/// </summary>
public sealed partial class TradesViewModel(MainViewModel main, TimeProvider time) : ObservableObject
{
    private const int MostAtOnce = 1000;
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(5), RetryAfter = TimeSpan.FromSeconds(20);
    private readonly Dictionary<string, DateTime> _sent = []; // when each saved file that has been dealt with was written
    private IReadOnlyList<TradeLine> _all = [];
    private DateTimeOffset _lookAt, _retryAt;
    private DateTimeOffset? _loadedFor;
    private bool _busy;
    private int _cleared;

    /// <summary>By list, the last trade the Collector has. Goes into the addon's data file.</summary>
    public IReadOnlyDictionary<string, int> Received { get; private set; } = new Dictionary<string, int>();
    /// <summary>Goes up whenever there may be something new to show.</summary>
    public int Edition { get; private set; }

    [ObservableProperty] public partial IReadOnlyList<ProfitCard> Cards { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<TradeLine> Lines { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<UnsoldLine> Unsold { get; private set; } = [];
    [ObservableProperty] public partial TradeFilter Filter { get; private set; }
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; private set; } = "";
    [ObservableProperty] public partial string Empty { get; private set; } = "Loading...";
    [ObservableProperty] public partial string Problem { get; private set; } = "";
    private int _total;

    partial void OnSearchChanged(string value) => ShowLines();

    [RelayCommand]
    private void Only(TradeFilter filter)
    {
        Filter = filter;
        ShowLines();
    }

    /// <summary>Safe to call as often as you like.</summary>
    public async Task UpdateAsync(Link link, CollectorClient? client, DateTimeOffset now)
    {
        if (_busy || client is null || link.State != LinkState.Connected || now < _retryAt) return;
        _busy = true;
        var cleared = _cleared;
        try
        {
            var arrived = now >= _lookAt && await SendAsync(client, cleared);
            if (cleared != _cleared) return;
            _lookAt = now + LookEvery;
            var results = link.Live?.ResultsAt ?? DateTimeOffset.MinValue; // hourly, which also keeps "today" right
            if (!arrived && _loadedFor == results) return;
            var book = await client.GetTradesAsync(null, CancellationToken.None);
            if (cleared != _cleared) return;
            _loadedFor = results;
            Show(book, now);
            Problem = "";
        }
        catch (Exception e)
        {
            if (cleared != _cleared) return;
            (_retryAt, _loadedFor) = (now + RetryAfter, null);
            Problem = link.Version is { } v && Compatibility.Check(v) == Fit.CollectorOlder ? "Trades need a newer Collector. Your trades stay safe in the addon until then."
                : e is NotSentException ? "Your newest trades couldn't be sent. They stay safe in the addon, and the app is trying again." : "Your trades couldn't be loaded. Trying again.";
            if (_all.Count == 0) Empty = "";
        }
        finally { _busy = false; }
    }

    private sealed class NotSentException(Exception why) : Exception(why.Message, why);

    /// <summary>Sends what every account on this PC has waiting. True when something arrived.</summary>
    private async Task<bool> SendAsync(CollectorClient client, int cleared)
    {
        var arrived = false;
        foreach (var file in main.Addon.SavedFiles())
        {
            var written = file.LastWriteTimeUtc;
            if (_sent.GetValueOrDefault(file.FullName) == written) continue;
            AddonLedger? ledger;
            try { ledger = await Task.Run(() => AddonLedger.Read(File.ReadAllText(file.FullName))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { continue; } // the game may be saving it right now
            foreach (var part in ledger?.Trades.Chunk(MostAtOnce) ?? [])
            {
                TradesReceived answer;
                try { answer = await client.SendTradesAsync(new SentTrades(ledger!.Id, part), CancellationToken.None); }
                catch (Exception e) { throw new NotSentException(e); }
                if (cleared != _cleared) return false;
                var upTo = Math.Min(answer.Received, ledger.UnreadableFrom - 1 ?? int.MaxValue);
                if (upTo > Received.GetValueOrDefault(ledger.Id)) Received = new Dictionary<string, int>(Received) { [ledger.Id] = upTo };
                arrived = true;
            }
            _sent[file.FullName] = written;
        }
        return arrived;
    }

    private void Show(TradeBook book, DateTimeOffset now)
    {
        Cards = [ProfitCard.For("Profit today", book.Profit.Today), ProfitCard.For("Last 7 days", book.Profit.Week), ProfitCard.For("Last 30 days", book.Profit.Month),
            new("Spent on unsold items", ViewModels.Show.Money(book.UnsoldCost), "", "")];
        _all = [.. book.Trades.Select(t => new TradeLine(main, t, now, time.LocalTimeZone))];
        _total = book.Total;
        Unsold = [.. book.Holdings.Select(h => new UnsoldLine(main, h))];
        Edition++;
        ShowLines();
    }

    private void ShowLines()
    {
        Lines = [.. _all.Where(l => l.Fits(Filter) && l.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase))];
        Summary = _all.Count == 0 ? "" : _total > _all.Count ? $"The newest {_all.Count:N0} of {_total:N0} trades" : $"{Lines.Count:N0} trade{(Lines.Count == 1 ? "" : "s")}";
        Empty = Lines.Count > 0 ? "" : _all.Count > 0 ? "No trades like that."
            : "No trades yet. The addon records what you buy, list and sell at the auction house. New trades show up here after you reload or log out in the game.";
    }

    /// <summary>Another Collector, or another key, may not have these trades.</summary>
    public void Clear()
    {
        _cleared++;
        _sent.Clear();
        (_all, _total, _loadedFor, _lookAt, _retryAt) = ([], 0, null, default, default);
        (Received, Cards, Lines, Unsold) = (new Dictionary<string, int>(), [], [], []);
        (Summary, Empty, Problem) = ("", "Loading...", "");
    }
}
