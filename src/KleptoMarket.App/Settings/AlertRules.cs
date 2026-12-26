using KleptoMarket.App.Collector;

namespace KleptoMarket.App.Settings;

/// <summary>An item to keep an eye on in one house. The prices to be told about are copper per unit.</summary>
public sealed record Favorite(int House, int ItemId, string Variant, string Name, string? Quality = null, long? AtOrBelow = null, long? AtOrAbove = null);

/// <summary>Which new deals turn the top of the window gold.</summary>
public sealed record AlertRules
{
    public Confidence Confidence { get; init; } = Confidence.Medium;
    public decimal MinProfitGold { get; init; }
    public decimal MinReturn { get; init; }
    public bool Flips { get; init; } = true;
    public bool BlackwaterToAlliance { get; init; } = true;
    public bool Vendor { get; init; } = true;
    public bool Weekly { get; init; } = true;

    /// <summary>A favorite's deals count whatever the other rules say.</summary>
    public bool AnyForFavorites { get; init; } = true;

    public bool Wants(Deal deal, bool isFavorite) => (isFavorite && AnyForFavorites) ||
        (deal.Confidence >= Confidence && deal.Profit >= MinProfitGold * ViewModels.Show.Gold && deal.ReturnPercent >= MinReturn && deal.Type switch
        {
            DealType.Flip => Flips, DealType.BlackwaterToAlliance => BlackwaterToAlliance, DealType.Vendor => Vendor, _ => Weekly,
        });
}
