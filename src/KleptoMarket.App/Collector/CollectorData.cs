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
