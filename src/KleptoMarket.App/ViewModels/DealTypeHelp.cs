using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

/// <summary>What a kind of deal is, for someone who hasn't seen it before. The addon uses the same words.</summary>
public sealed record DealTypeHelp(string Name, string What, string Remember)
{
    public static DealTypeHelp Flip { get; } = new(Show.Type(DealType.Flip),
        "Buy the cheapest ones, then sell them for more at the same auction house. Someone listed them well below the usual price.",
        "You need a buyer, and others may undercut you.");
    public static DealTypeHelp BlackwaterToAlliance { get; } = new(Show.Type(DealType.BlackwaterToAlliance),
        "Buy at the Blackwater auction house, then sell at the Alliance one, where the same item costs more.",
        "You have to get the items to the other auction house, and you need a buyer there.");
    public static DealTypeHelp Vendor { get; } = new(Show.Type(DealType.Vendor),
        "Buy auctions that cost less than a vendor pays for the item, then sell them to any vendor.",
        "This is the safest kind. The vendor's price is fixed, so you don't need a buyer.");
    public static DealTypeHelp Weekly { get; } = new(Show.Type(DealType.Weekly),
        "Buy on the day of the week when an item is usually cheapest, then sell on the day it usually costs the most.",
        "You wait days to sell, and the pattern may not repeat.");

    public static IReadOnlyList<DealTypeHelp> All { get; } = [Flip, BlackwaterToAlliance, Vendor, Weekly];

    public static DealTypeHelp For(DealType type) => type switch
    {
        DealType.Flip => Flip, DealType.BlackwaterToAlliance => BlackwaterToAlliance, DealType.Vendor => Vendor, _ => Weekly,
    };

    /// <summary>Hover text.</summary>
    public override string ToString() => $"{Name}\n{What}\n{Remember}";
}
