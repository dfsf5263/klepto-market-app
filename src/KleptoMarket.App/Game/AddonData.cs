using System.Globalization;
using System.Text;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;

namespace KleptoMarket.App.Game;

public sealed record AddonHouse(int Id, string Name, DateTimeOffset TakenAt, IReadOnlyList<ItemPrice> Items);

/// <summary>The file the addon loads. The addon's repo has a sample of it to test with.</summary>
public static class AddonData
{
    /// <summary>The addon reads only this. Raise it in both places when older addons could no longer read the file.</summary>
    public const int Format = 1;

    public static string Write(IReadOnlyList<AddonHouse> houses, IReadOnlyList<FoundDeal> deals, IReadOnlyList<Favorite> favorites, IReadOnlyDictionary<string, int> received, DateTimeOffset now)
    {
        var text = new StringBuilder("-- Written by the KleptoMarket app after every update. Money is copper per unit; cost and profit are for all the units.\nKleptoMarketData = {\n");
        text.Append(CultureInfo.InvariantCulture, $"format = {Format},\nwrittenAt = {now.ToUnixTimeSeconds()},\n");
        // The older of the two, so the age shown is never too good.
        text.Append(CultureInfo.InvariantCulture, $"takenAt = {houses.Min(h => h.TakenAt).ToUnixTimeSeconds()},\nhouses = {{\n");
        foreach (var h in houses) text.Append(CultureInfo.InvariantCulture, $"{{ id = {h.Id}, name = {LuaText.Quote(h.Name)}, takenAt = {h.TakenAt.ToUnixTimeSeconds()} }},\n");

        text.Append("},\n-- Best first.\ndeals = {\n");
        foreach (var found in deals)
        {
            var d = found.Deal;
            text.Append(CultureInfo.InvariantCulture, $"{{ type = \"{d.Type}\", house = {found.BuyAtHouse}, item = {d.Item.ItemId}, variant = {LuaText.Quote(d.Item.Variant)}");
            if (found.Name is not null) text.Append(CultureInfo.InvariantCulture, $", name = {LuaText.Quote(found.Name)}");
            if (found.Quality is not null) text.Append(CultureInfo.InvariantCulture, $", quality = {LuaText.Quote(found.Quality)}");
            text.Append(CultureInfo.InvariantCulture, $", units = {d.Units}, lowest = {d.LowestPrice}, highest = {d.HighestPrice}, mostToPay = {d.MostToPay}, cost = {d.Cost}, sell = {d.SellPrice}, profit = {d.Profit}, returnPercent = {d.ReturnPercent}, confidence = \"{d.Confidence}\" }},\n");
        }

        text.Append("},\nfavorites = {\n");
        foreach (var f in favorites)
        {
            text.Append(CultureInfo.InvariantCulture, $"{{ house = {f.House}, item = {f.ItemId}, variant = {LuaText.Quote(f.Variant)}, name = {LuaText.Quote(f.Name)}");
            if (f.Quality is not null) text.Append(CultureInfo.InvariantCulture, $", quality = {LuaText.Quote(f.Quality)}");
            if (f.AtOrBelow is { } below) text.Append(CultureInfo.InvariantCulture, $", atOrBelow = {below}");
            if (f.AtOrAbove is { } above) text.Append(CultureInfo.InvariantCulture, $", atOrAbove = {above}");
            text.Append(" },\n");
        }

        text.Append("},\n-- The last trade that arrived from each of the addon's lists, so it can forget those.\nreceived = {\n");
        foreach (var (ledger, number) in received) text.Append(CultureInfo.InvariantCulture, $"[{LuaText.Quote(ledger)}] = {number},\n");

        // One long text per house loads at once, where tens of thousands of tables would slow the game's loading screen.
        text.Append("},\n-- By house: \";item:variant:cheapest:market:units\" for everything listed, ending with \";\".\nprices = {\n");
        foreach (var h in houses)
        {
            text.Append(CultureInfo.InvariantCulture, $"[{h.Id}] = \"");
            foreach (var i in h.Items.Where(i => i.Variant.All(char.IsAsciiLetterOrDigit))) text.Append(CultureInfo.InvariantCulture, $";{i.ItemId}:{i.Variant}:{i.Lowest}:{i.MarketValue}:{i.Units}");
            text.Append(";\",\n");
        }
        return text.Append("},\n}\n").ToString();
    }
}
