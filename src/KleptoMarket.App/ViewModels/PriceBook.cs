using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

/// <summary>The newest price of every item, for the houses something on screen needs.</summary>
public sealed class PriceBook
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(20);
    private sealed record Page(DateTimeOffset ResultsAt, IReadOnlyList<ItemPrice> Items, IReadOnlyDictionary<ItemKey, ItemPrice> ByKey);
    private readonly Dictionary<int, Page> _pages = [];
    private bool _loading;
    private int _cleared;
    private DateTimeOffset _retryAt;

    /// <summary>A house has new prices, or none any more.</summary>
    public event Action<int>? Changed;

    /// <summary>In the Collector's order, the main house first.</summary>
    public IReadOnlyList<HouseFiles> Houses { get; private set; } = [];

    /// <summary>Empty until the houses are known.</summary>
    public string HouseName(int id) => Houses.FirstOrDefault(h => h.Id == id)?.Name ?? (Houses.Count == 0 ? "" : $"House {id}");
    public bool Has(int house) => _pages.ContainsKey(house);
    /// <summary>Which results a house's prices belong to.</summary>
    public DateTimeOffset? ResultsAt(int house) => _pages.GetValueOrDefault(house)?.ResultsAt;
    public IReadOnlyList<ItemPrice> Items(int house) => _pages.GetValueOrDefault(house)?.Items ?? [];
    public ItemPrice? Find(int house, ItemKey item) => _pages.GetValueOrDefault(house)?.ByKey.GetValueOrDefault(item);

    /// <summary>Loads what is missing or out of date. Safe to call as often as you like.</summary>
    public async Task UpdateAsync(Link link, CollectorClient? client, DateTimeOffset now, IReadOnlyCollection<int> needed)
    {
        if (link.State is LinkState.AppTooOld or LinkState.CollectorTooOld)
        {
            Clear();
            return;
        }
        if (link.Status is { } status) Houses = status.OnDisk;
        if (_loading || client is null || link.State != LinkState.Connected || link.Live?.ResultsAt is not { } resultsAt || now < _retryAt) return;
        _loading = true;
        try
        {
            foreach (var house in needed.Where(h => _pages.GetValueOrDefault(h)?.ResultsAt != resultsAt).ToList())
            {
                var cleared = _cleared;
                // A house has tens of thousands of items, so they are read away from the window's thread.
                var page = await Task.Run(async () =>
                {
                    var items = await client.GetItemsAsync(house, CancellationToken.None);
                    return new Page(resultsAt, items, items.ToDictionary(i => new ItemKey(i.ItemId, i.Variant)));
                });
                if (cleared != _cleared) return; // another Collector was chosen in the meantime
                _pages[house] = page;
                Changed?.Invoke(house);
            }
        }
        catch (Exception) // the banner already says what is wrong with the connection, so keep the old prices and try again
        {
            _retryAt = now + RetryAfter;
        }
        finally { _loading = false; }
    }

    public void Clear()
    {
        _cleared++;
        var had = _pages.Keys.ToList();
        _pages.Clear();
        foreach (var house in had) Changed?.Invoke(house);
    }
}
