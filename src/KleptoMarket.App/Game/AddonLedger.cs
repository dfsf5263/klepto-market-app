using System.IO;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.Game;

/// <summary>
/// The trades waiting in one of the addon's lists, in order. <c>UnreadableFrom</c> is the number of the first one this app doesn't
/// understand, which the addon must keep for a newer app.
/// </summary>
public sealed record AddonLedger(string Id, IReadOnlyList<SentTrade> Trades, int? UnreadableFrom)
{
    /// <summary>Null when the addon has no list yet. Throws when the text is cut short, because the game may be saving it.</summary>
    public static AddonLedger? Read(string saved)
    {
        if (LuaText.Read(saved).GetValueOrDefault("KleptoMarketDB") is not Dictionary<string, object?> db || db.GetValueOrDefault("ledger") is not Dictionary<string, object?> ledger
            || ledger.GetValueOrDefault("id") is not string { Length: > 0 } id || ledger.GetValueOrDefault("trades") is not Dictionary<string, object?> list) return null;
        var (trades, unreadable) = (new List<SentTrade>(), (int?)null);
        foreach (var entry in list.Values)
        {
            if (entry is not Dictionary<string, object?> t || Whole(t, "n") is not { } number) continue;
            if (ReadTrade(t, (int)number) is { } trade) trades.Add(trade);
            else if (unreadable is null || number < unreadable) unreadable = (int)number;
        }
        return new AddonLedger(id, [.. trades.OrderBy(t => t.Number)], unreadable);
    }

    private static SentTrade? ReadTrade(Dictionary<string, object?> t, int number) =>
        Enum.TryParse<TradeType>(t.GetValueOrDefault("type") as string, ignoreCase: true, out var type) && Whole(t, "at") is > 0 and < 100_000_000_000 and { } at && Whole(t, "units") is { } units && t.GetValueOrDefault("who") is string who
            ? new SentTrade(number, type, DateTimeOffset.FromUnixTimeSeconds(at), who, (int)units, (int?)Whole(t, "house"), (int?)Whole(t, "item"), t.GetValueOrDefault("variant") as string ?? "", t.GetValueOrDefault("name") as string,
                Whole(t, "total") ?? 0, Whole(t, "cut") ?? 0, Whole(t, "deposit") ?? 0, (int?)Whole(t, "hours"), Whole(t, "auction"), t.GetValueOrDefault("unsure") is true)
            : null;

    private static long? Whole(Dictionary<string, object?> t, string name) => t.GetValueOrDefault(name) is double n && Math.Abs(n) < 1e15 ? (long)n : null;
}
