using System.Buffers.Binary;
using System.IO;
using System.Text;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.Game;

/// <summary><c>Quality</c> is null when it can't be read.</summary>
public sealed record GameItem(string Name, string? Quality);

/// <summary>
/// The names of items added or renamed since the game came out, from the file the game keeps them in on this PC. Blizzard's website data
/// lacks them. It is only read, and anything unexpected in it means no names from here.
/// </summary>
/// <param name="game">Gives the Forever folder, or null while there is none.</param>
public sealed class GameNames(Func<string?> game)
{
    private const int Version = 9, FileHeader = 44, EntryHeader = 32, StringsBeforeName = 4, MostNameBytes = 200;
    private const uint ItemTable = 0x919BE54E;
    private const byte Current = 1;
    private static readonly string[] Qualities = ["Poor", "Common", "Uncommon", "Rare", "Epic", "Legendary", "Artifact", "Heirloom"];
    private static readonly IReadOnlyDictionary<int, GameItem> None = new Dictionary<int, GameItem>();
    private readonly Lock _reading = new();
    private (string File, DateTime Written) _from;
    private IReadOnlyDictionary<int, GameItem> _items = None;

    /// <summary>Reads the file again only when the game has rewritten it, which it does when it closes.</summary>
    public IReadOnlyDictionary<int, GameItem> Items()
    {
        lock (_reading)
        {
            try
            {
                if (game() is not { } folder || !Directory.Exists(Path.Combine(folder, "Cache", "ADB"))) return _items = None;
                // One for each language the game was used in.
                var file = Directory.GetDirectories(Path.Combine(folder, "Cache", "ADB")).Select(d => new FileInfo(Path.Combine(d, "DBCache.bin"))).Where(f => f.Exists).MaxBy(f => f.LastWriteTimeUtc);
                if (file is null || _from == (file.FullName, file.LastWriteTimeUtc)) return _items;
                using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
                _items = Read(bytes);
                _from = (file.FullName, file.LastWriteTimeUtc);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the game may be saving it, so keep what there is
            return _items;
        }
    }

    /// <summary>The game's own name wins, because Blizzard's website data still has some old ones.</summary>
    public static FoundDeal Name(FoundDeal deal, IReadOnlyDictionary<int, GameItem> items) => items.GetValueOrDefault(deal.Deal.Item.ItemId) is { } item ? deal with { Name = Full(item, deal.VersionName), Quality = item.Quality ?? deal.Quality } : deal;
    public static ItemPrice Name(ItemPrice price, IReadOnlyDictionary<int, GameItem> items) => items.GetValueOrDefault(price.ItemId) is { } item ? price with { Name = Full(item, price.VersionName), Quality = item.Quality ?? price.Quality } : price;
    /// <summary>Only for what the Collector couldn't name.</summary>
    public static TradeInfo Name(TradeInfo trade, IReadOnlyDictionary<int, GameItem> items) => trade is { Name: null, ItemId: { } id } && items.GetValueOrDefault(id) is { } item ? trade with { Name = item.Name, Quality = item.Quality ?? trade.Quality } : trade;
    public static Holding Name(Holding held, IReadOnlyDictionary<int, GameItem> items) => held.Name is null && items.GetValueOrDefault(held.ItemId) is { } item ? held with { Name = item.Name, Quality = item.Quality ?? held.Quality } : held;
    private static string Full(GameItem item, string? version) => version is null ? item.Name : $"{item.Name} {version}";

    /// <summary>
    /// A header, then entries of 8 numbers and their data: the 5th is the table, the 6th the item, the 7th the data's length and the 8th
    /// starts with whether it still applies. An item's data starts with five texts, of which the last is its name. Its rarity is the last byte but one.
    /// </summary>
    public static IReadOnlyDictionary<int, GameItem> Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < FileHeader || !file.StartsWith("XFTH"u8) || BinaryPrimitives.ReadInt32LittleEndian(file[4..]) != Version) return None;
        var items = new Dictionary<int, GameItem>();
        var at = FileHeader;
        while (at + EntryHeader <= file.Length)
        {
            var entry = file[at..];
            var length = BinaryPrimitives.ReadInt32LittleEndian(entry[24..]);
            if (!entry.StartsWith("XFTH"u8) || length < 0 || length > entry.Length - EntryHeader) return None;
            if (BinaryPrimitives.ReadUInt32LittleEndian(entry[16..]) == ItemTable && entry[28] == Current && ReadItem(entry.Slice(EntryHeader, length)) is { } item)
                items[BinaryPrimitives.ReadInt32LittleEndian(entry[20..])] = item; // later entries replace earlier ones
            at += EntryHeader + length;
        }
        return items;
    }

    private static GameItem? ReadItem(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2) return null;
        var quality = data[^2] < Qualities.Length ? Qualities[data[^2]] : null;
        for (var i = 0; i <= StringsBeforeName; i++)
        {
            var end = data.IndexOf((byte)0);
            if (end < 0) return null;
            if (i == StringsBeforeName)
            {
                var name = end is > 0 and <= MostNameBytes ? Encoding.UTF8.GetString(data[..end]).Trim() : "";
                return name.Length > 0 && !name.Any(c => char.IsControl(c) || c == '\uFFFD') ? new GameItem(name, quality) : null;
            }
            data = data[(end + 1)..];
        }
        return null;
    }
}
