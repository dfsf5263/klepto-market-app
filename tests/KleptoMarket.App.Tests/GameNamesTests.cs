using System.Text;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Game;

namespace KleptoMarket.App.Tests;

public sealed class GameNamesTests : IDisposable
{
    private const uint Items = 0x919BE54E;
    private readonly string _game = Directory.CreateTempSubdirectory("klepto-app-test").FullName;

    private static byte[] Item(string name, byte quality) => [0, 0, 0, 0, .. Encoding.UTF8.GetBytes(name), 0, 1, 2, 3, quality, 0];

    /// <summary>Laid out like the game's own file.</summary>
    private static byte[] Cache(params (uint Table, int Id, byte Status, byte[] Data)[] entries)
    {
        var bytes = new MemoryStream();
        using var write = new BinaryWriter(bytes);
        write.Write("XFTH"u8);
        write.Write(9);
        write.Write(new byte[36]);
        foreach (var (table, id, status, data) in entries)
        {
            write.Write("XFTH"u8);
            write.Write(new byte[12]);
            write.Write(table);
            write.Write(id);
            write.Write(data.Length);
            write.Write((int)status);
            write.Write(data);
        }
        write.Flush();
        return bytes.ToArray();
    }

    private string Save(byte[] cache, string language = "enUS")
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(_game, "Cache", "ADB", language)).FullName, "DBCache.bin");
        File.WriteAllBytes(file, cache);
        return file;
    }

    [Fact]
    public void Only_items_that_still_apply_are_read_and_the_last_one_wins()
    {
        var items = GameNames.Read(Cache((Items, 1, 1, Item("Old Waders", 2)), (7, 2, 1, Item("A Quest", 2)), (Items, 3, 2, Item("Withdrawn", 2)), (Items, 4, 1, []), (Items, 1, 1, Item("Sample Waders ", 3)), (Items, 5, 1, Item("Étoile", 200))));
        Assert.Equal(new Dictionary<int, GameItem> { [1] = new("Sample Waders", "Rare"), [5] = new("Étoile", null) }, items);
    }

    [Fact]
    public void Anything_unexpected_gives_no_names()
    {
        var good = Cache((Items, 1, 1, Item("Sample Waders", 3)));
        Assert.Empty(GameNames.Read([]));
        Assert.Empty(GameNames.Read(good[..^1])); // cut short
        Assert.Empty(GameNames.Read([.. good[..4], 10, .. good[5..]])); // a newer kind of file
        Assert.Empty(GameNames.Read(Cache((Items, 1, 1, Item("Bad\u0001Name", 3)))));
    }

    [Fact]
    public void It_is_read_again_when_the_game_rewrites_it()
    {
        string? game = null;
        var names = new GameNames(() => game);
        Assert.Empty(names.Items());
        game = _game;
        Assert.Empty(names.Items());
        var file = Save(Cache((Items, 1, 1, Item("First", 1))));
        using (var inUse = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) Assert.Equal("First", names.Items()[1].Name);
        Save(Cache((Items, 1, 1, Item("Second", 1))));
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        using (var saving = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.Equal("First", names.Items()[1].Name); // keeps what it had
        Assert.Equal("Second", names.Items()[1].Name);
    }

    [Fact]
    public async Task Missing_and_old_names_are_replaced_in_prices_and_deals()
    {
        Save(Cache((Items, 900001, 1, Item("New Flask", 3)), (Items, 900002, 1, Item("New Helm", 2))));
        await using var server = await PretendCollector.StartAsync();
        server.Items = [.. Samples.Read<ItemPrice[]>("items").Select(i => i with { Name = null, Quality = null })];
        server.Deals = Samples.Read<Opportunities>("opportunities");
        using var client = new CollectorClient(server.Address, PretendCollector.Token, new GameNames(() => _game));
        Assert.Equal([("New Flask", "Rare"), ("New Helm of the Bear", "Uncommon")], (await client.GetItemsAsync(111, TestContext.Current.CancellationToken)).Select(i => (i.Name!, i.Quality!)));
        Assert.Equal(["New Flask", "New Helm of the Bear", "Sample Ore"], (await client.GetOpportunitiesAsync(0, 0, TestContext.Current.CancellationToken)).Deals.Select(d => d.Name!));
    }

    public void Dispose() => Directory.Delete(_game, true);
}
