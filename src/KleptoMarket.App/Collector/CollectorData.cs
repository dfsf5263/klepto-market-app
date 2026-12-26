using System.Text.Json;
using System.Text.Json.Serialization;

namespace KleptoMarket.App.Collector;

// The parts of the Collector's API this app uses. The samples folder has an example of each.

public static class CollectorJson
{
    public static readonly JsonSerializerOptions Options = Configure(new JsonSerializerOptions(JsonSerializerDefaults.Web));

    public static JsonSerializerOptions Configure(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}

public enum CollectorHealth { Ok, DatabaseAway, NotCollecting }

public sealed record VersionInfo(string CollectorVersion, int DataVersion, CollectorHealth Status);

/// <summary>Arrives on connecting and whenever something changes. It always holds everything.</summary>
public sealed record LiveUpdate(string CollectorVersion, int DataVersion, bool Working, IReadOnlyDictionary<int, DateTimeOffset> Snapshots, DateTimeOffset? ResultsAt);

public sealed record StatusInfo(string CollectorVersion, int DataVersion, bool Working, DateTimeOffset? LastDownloadLoop, IReadOnlyDictionary<int, HouseCheck> Checks,
    IReadOnlyList<HouseFiles> OnDisk, long RawFileBytes, StoredData? Stored, string? DatabaseError, string? SalesError, string? OpportunityError, string TimeZone);
public sealed record HouseCheck(DateTimeOffset? LastSuccess, string? LastError);
public sealed record HouseFiles(int Id, string Name, int Snapshots, DateTimeOffset? Newest);

/// <summary>What is in the database. Missing altogether while the database is away.</summary>
public sealed record StoredData(IReadOnlyList<StoredSnapshot> Latest, IReadOnlyList<Gap> Gaps, IReadOnlyList<SalesProgress> Sales, HistorySize History);
public sealed record StoredSnapshot(int HouseId, DateTimeOffset TakenAt, DateTimeOffset ProcessedAt, int Auctions, int Items);
public sealed record Gap(int HouseId, DateTimeOffset LastBefore, DateTimeOffset FirstAfter);
public sealed record SalesProgress(int HouseId, DateTimeOffset CountedTo, double HoursSeen);
public sealed record HistorySize(long DaysOfData, DateTimeOffset? Oldest, DateTimeOffset? Newest, long DatabaseBytes);

public enum DealType { Flip, BlackwaterToAlliance, Vendor, Weekly }
public enum Confidence { Low, Medium, High }
public enum TimeToSell { Unknown, WithinADay, OneToThreeDays, ThreeToSevenDays, OverAWeek }

/// <summary>Deals, best first. <c>Total</c> can be more than the number sent.</summary>
public sealed record Opportunities(long Total, IReadOnlyList<FoundDeal> Deals);
/// <summary><c>Name</c> includes the version of gear with random stats. <c>VersionName</c> is that part alone, such as "of the Bear".</summary>
public sealed record FoundDeal(int BuyAtHouse, string? Name, string? Quality, DateTimeOffset FirstSeen, Deal Deal, string? VersionName = null)
{
    public DealKey Key => new(BuyAtHouse, Deal.Type, Deal.Item);
}
public sealed record DealKey(int House, DealType Type, ItemKey Item);
public sealed record ItemKey(int ItemId, string Variant);

/// <summary>Money is copper. Prices are per unit; cost and profit are for all the units.</summary>
public sealed record Deal(DealType Type, ItemKey Item, int Units, long LowestPrice, long HighestPrice, long Cost, long SellPrice, long Profit,
    decimal ReturnPercent, long MostToPay, Confidence Confidence, string Reason, IReadOnlyList<string> Warnings, SellingOutlook? Selling);
public sealed record SellingOutlook(SalesEstimate Sales, TimeToSell TimeToSell, long? DepositIfUnsold, long? LikelyDeposits, SalesEstimate? AllVersions = null);
public sealed record SalesEstimate(double Low, double High, double Expected, int Days, Confidence Confidence = Confidence.Low);

/// <summary>One item, or one version of it, in one house. Prices are copper per unit. <c>Quality</c> is its rarity, such as "Uncommon", or null when not known. <c>MarketValueBefore</c> is from the data before this. <c>AllVersionsPerDay</c> is the sales of every version together.</summary>
public sealed record ItemPrice(int ItemId, string Variant, string? Name, string? Quality, long Lowest, long MarketValue, long Median, long Units, int Auctions,
    long? MarketValueBefore, long? MarketValueDayAgo, SalesEstimate? SalesPerDay, SellThrough? SellThrough, SalesEstimate? AllVersionsPerDay = null, string? VersionName = null);
public sealed record SellThrough(double LowPercent, double HighPercent);
public sealed record HistoryPoint(DateTimeOffset TakenAt, long Lowest, long MarketValue, long Median, long Units, int Auctions);

/// <summary>Newest day first. <c>TimeZone</c> says in words where the days start and end.</summary>
public sealed record ItemSales(IReadOnlyList<SaleDay> Days, string? TimeZone = null);

/// <summary><c>Possible</c> comes on top of <c>Sold</c>. A day that isn't <c>Counted</c> had too few hours for the average.</summary>
public sealed record SaleDay(DateOnly Day, double HoursSeen, bool Counted, long Sold, long Possible);
public sealed record ItemDepth(DateTimeOffset SnapshotAt, IReadOnlyList<DepthLevel> Levels);
public sealed record DepthLevel(long UnitPrice, long Units, long UnitsSoFar, long CostSoFar);

public enum TradeType { Buy, Post, Sale, Expired, Cancelled, Vendor, Buyback }

/// <summary>A trade as the addon recorded it. Money is copper for all the units together.</summary>
public sealed record SentTrade(int Number, TradeType Type, DateTimeOffset At, string Who, int Units, int? House, int? Item, string Variant, string? Name, long Total, long Cut, long Deposit, int? Hours, long? Auction, bool Unsure);
public sealed record SentTrades(string Ledger, IReadOnlyList<SentTrade> Trades);
/// <summary>Everything up to <c>Received</c> has arrived.</summary>
public sealed record TradesReceived(string Ledger, int Received, IReadOnlyList<int> Refused);

/// <summary>The user's own trades, newest first. <c>Total</c> can be more than the number sent.</summary>
public sealed record TradeBook(ProfitPeriods Profit, int Total, IReadOnlyList<TradeInfo> Trades);
public sealed record ProfitPeriods(Earned Today, Earned Week, Earned Month, Earned All);
/// <summary><c>Profit</c> covers only units with a known cost. <c>UnknownIncome</c> is what the others brought.</summary>
public sealed record Earned(long Profit, long UnknownIncome);
public sealed record TradeInfo(TradeType Type, DateTimeOffset At, string Who, int? House, int? ItemId, string Variant, string? Name, string? Quality, int Units, long Total, long Cut, long Deposit, int? Hours, bool Unsure,
    long? Cost, long? Profit, long UnknownIncome);

/// <summary>The rules for deals as the account keeps them. Money is copper.</summary>
public sealed record DealRules(Confidence Confidence, long MinProfit, decimal MinReturn, IReadOnlyList<DealType> Types, bool AnyForFavorites);
public sealed record TargetPrices(long? AtOrBelow, long? AtOrAbove);
public sealed record SentFavorite(int House, int ItemId, string Variant, long? AtOrBelow = null, long? AtOrAbove = null);
public sealed record SentFavorites(IReadOnlyList<SentFavorite> Favorites, DealRules? Rules = null);
public sealed record KeptFavorite(int House, int ItemId, string Variant, string? Name, string? Quality, long? AtOrBelow, long? AtOrAbove);
/// <summary>The account's favorites, in the order they were added. <c>Revision</c> goes up with every change. <c>Rules</c> is null until they are first set.</summary>
public sealed record FavoriteList(int Revision, DealRules? Rules, IReadOnlyList<KeptFavorite> Favorites);
/// <summary>The favorites were changed, here or somewhere else.</summary>
public sealed record FavoritesChanged(int Person, int Revision);
