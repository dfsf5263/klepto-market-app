using KleptoMarket.App.Collector;

namespace KleptoMarket.App.Settings;

/// <summary>An item to keep an eye on in one house. The prices to be told about are copper per unit.</summary>
public sealed record Favorite(int House, int ItemId, string Variant, string Name, string? Quality = null, long? AtOrBelow = null, long? AtOrAbove = null);

public enum ChangeKind { Add, SetPrices, Remove }

/// <summary>Something done to a favorite that the account must hear about. The prices only count for <c>SetPrices</c>.</summary>
public sealed record FavoriteChange(ChangeKind Kind, int House, int ItemId, string Variant, long? AtOrBelow = null, long? AtOrAbove = null)
{
    public bool IsAbout(int house, int itemId, string variant) => (House, ItemId, Variant) == (house, itemId, variant);
}

/// <summary>Which new deals turn the top of the window gold.</summary>
public sealed record AlertRules
{
    public Confidence Confidence { get; init; } = Confidence.Medium;
    public decimal MinProfitGold { get; init; } = 5;
    public decimal MinReturn { get; init; } = 20;
    public bool Flips { get; init; } = true;
    public bool BlackwaterToAlliance { get; init; } = true;
    public bool Vendor { get; init; } = true;
    public bool Weekly { get; init; } = true;

    /// <summary>A favorite's deals count whatever the other rules say.</summary>
    public bool AnyForFavorites { get; init; } = true;

    public static AlertRules From(DealRules r) => new()
    {
        Confidence = r.Confidence, MinProfitGold = (decimal)r.MinProfit / ViewModels.Show.Gold, MinReturn = r.MinReturn, AnyForFavorites = r.AnyForFavorites,
        Flips = r.Types.Contains(DealType.Flip), BlackwaterToAlliance = r.Types.Contains(DealType.BlackwaterToAlliance), Vendor = r.Types.Contains(DealType.Vendor), Weekly = r.Types.Contains(DealType.Weekly),
    };

    public DealRules ToDealRules()
    {
        var types = new[] { (Flips, DealType.Flip), (BlackwaterToAlliance, DealType.BlackwaterToAlliance), (Vendor, DealType.Vendor), (Weekly, DealType.Weekly) };
        return new(Confidence, (long)(MinProfitGold * ViewModels.Show.Gold), MinReturn, [.. types.Where(t => t.Item1).Select(t => t.Item2)], AnyForFavorites);
    }

    public bool Wants(Deal deal, bool isFavorite) => (isFavorite && AnyForFavorites) ||
        (deal.Confidence >= Confidence && deal.Profit >= MinProfitGold * ViewModels.Show.Gold && deal.ReturnPercent >= MinReturn && deal.Type switch
        {
            DealType.Flip => Flips, DealType.BlackwaterToAlliance => BlackwaterToAlliance, DealType.Vendor => Vendor, _ => Weekly,
        });
}
