using KleptoMarket.App.Collector;
using KleptoMarket.App.Game;
using KleptoMarket.App.Settings;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Tests;

public sealed class TradesTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2030, 1, 15, 23, 0, 0, TimeSpan.Zero);
    private readonly string _root = Directory.CreateTempSubdirectory("klepto-app-test").FullName;
    private readonly string _game;
    private readonly MainViewModel _main;
    private PretendCollector _server = null!;
    private CollectorClient _client = null!;

    public TradesTests()
    {
        _game = Path.Combine(_root, "_forever_");
        Directory.CreateDirectory(_game);
        File.WriteAllText(Path.Combine(_game, "Wow.exe"), "");
        _main = new(new SettingsStore(Path.Combine(_root, "settings")), new CollectorConnection(TimeProvider.System), TimeProvider.System, work => work(), null, null, () => _game);
    }

    private const string Post = "{ [\"type\"] = \"post\", [\"n\"] = 2, [\"at\"] = 1893600300, [\"who\"] = \"Ann Example\", [\"item\"] = 900002, [\"variant\"] = \"12722\", [\"units\"] = 1, [\"total\"] = 2500, [\"deposit\"] = 74, [\"hours\"] = 8, [\"auction\"] = 5001, [\"house\"] = 111 },\n";
    private const string Loot = "{ [\"type\"] = \"sale\", [\"n\"] = 3, [\"at\"] = 1893600400, [\"who\"] = \"Ann Example\", [\"units\"] = 1, [\"total\"] = 70, [\"cut\"] = 3, [\"name\"] = \"Sample Loot\", [\"unsure\"] = true },\n";
    private static string Saved(string trades, string id = "list-1") => $"KleptoMarketDB = {{\n[\"savedAt\"] = 1893600500,\n[\"ledger\"] = {{\n[\"id\"] = \"{id}\",\n[\"next\"] = 9,\n[\"trades\"] = {{\n{trades}}},\n}},\n}}\n";

    private void Save(string text, string account = "ONE", int minute = 0)
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(_game, "WTF", "Account", account, "SavedVariables")).FullName, "KleptoMarket.lua");
        File.WriteAllText(file, text);
        File.SetLastWriteTimeUtc(file, Start.UtcDateTime.AddMinutes(minute));
    }

    private async Task UpdateAsync(int minute, Version? collector = null)
    {
        _server ??= await PretendCollector.StartAsync();
        _client ??= new CollectorClient(_server.Address, PretendCollector.Token);
        var at = Start.AddMinutes(minute);
        await _main.Trades.UpdateAsync(new Link(LinkState.Connected, Start, new VersionInfo((collector ?? Compatibility.BuiltFor).ToString(), 1, CollectorHealth.Ok), new LiveUpdate("0.8.0", 1, false, new Dictionary<int, DateTimeOffset>(), Start),
            Samples.Read<StatusInfo>("status")), _client, at);
    }

    [Fact]
    public void The_addons_list_is_read_whole()
    {
        var ledger = AddonLedger.Read(Saved(Loot + Post))!;
        Assert.Equal(("list-1", null), (ledger.Id, ledger.UnreadableFrom));
        Assert.Equal(new SentTrade(2, TradeType.Post, DateTimeOffset.FromUnixTimeSeconds(1893600300), "Ann Example", 1, 111, 900002, "12722", null, 2500, 0, 74, 8, 5001, false), ledger.Trades[0]); // in order
        Assert.Equal(new SentTrade(3, TradeType.Sale, DateTimeOffset.FromUnixTimeSeconds(1893600400), "Ann Example", 1, null, null, "", "Sample Loot", 70, 3, 0, null, null, true), ledger.Trades[1]);
        Assert.Equal(2, AddonLedger.Read(Saved(Post.Replace("post", "something new") + Loot))!.UnreadableFrom);
        Assert.Null(AddonLedger.Read("KleptoMarketDB = {\n[\"savedAt\"] = 1,\n}\n")); // an addon from before the trades
        Assert.Throws<FormatException>(() => AddonLedger.Read(Saved(Post)[..200]));
    }

    [Fact]
    public async Task Trades_are_sent_once_and_the_addon_is_told()
    {
        Save(Saved(Post + Loot));
        Save(Saved(Post, "list-2"), "TWO"); // another account on this PC
        await UpdateAsync(0);
        Assert.Equal(["list-1:2,3", "list-2:2"], _server.TradesSent.Select(s => $"{s.Ledger}:{string.Join(",", s.Trades.Select(t => t.Number))}").Order());
        Assert.Equal((3, 2), (_main.Trades.Received["list-1"], _main.Trades.Received["list-2"]));
        await UpdateAsync(1);
        Assert.Equal(2, _server.TradesSent.Count);

        Save(Saved(Loot.Replace("= 3, [\"at\"]", "= 4, [\"at\"]")), minute: 5);
        await UpdateAsync(6);
        Assert.Equal((3, 4), (_server.TradesSent.Count, _main.Trades.Received["list-1"]));
        Assert.Contains("received = {\n[\"list-1\"] = 4,\n},", AddonData.Write([new(111, "Alliance", Start, [])], [], [], new Dictionary<string, int> { ["list-1"] = 4 }, Start));

        _main.Trades.Clear(); // another key: it has to be asked again
        Assert.Empty(_main.Trades.Received);
        await UpdateAsync(7);
        Assert.Equal(5, _server.TradesSent.Count);
    }

    [Fact]
    public async Task The_addon_keeps_what_this_app_does_not_understand()
    {
        Save(Saved(Post + Loot.Replace("sale", "something new") + Loot.Replace("= 3, [\"at\"]", "= 4, [\"at\"]")));
        await UpdateAsync(0);
        Assert.Equal([2, 4], Assert.Single(_server.TradesSent).Trades.Select(t => t.Number));
        Assert.Equal(2, _main.Trades.Received["list-1"]);
    }

    [Fact]
    public async Task Nothing_is_forgotten_when_sending_fails()
    {
        Save(Saved(Post));
        _server = await PretendCollector.StartAsync();
        _server.TradesFail = true;
        await UpdateAsync(0);
        Assert.Empty(_main.Trades.Received);
        Assert.Contains("stay safe in the addon", _main.Trades.Problem);
        await UpdateAsync(1, new Version(0, 7, 0));
        Assert.Contains("newer Collector", _main.Trades.Problem);
        _server.TradesFail = false;
        await UpdateAsync(2);
        Assert.Equal(("", 2), (_main.Trades.Problem, _main.Trades.Received["list-1"]));
    }

    [Fact]
    public async Task Profit_and_trades_are_shown_as_the_collector_gives_them()
    {
        await UpdateAsync(0);
        var trades = _main.Trades;
        Assert.Equal([new("Profit today", "1g 81s 28c", "Up", "+ 47s 50c from items you didn't buy"), new("Last 7 days", "1g 81s 28c", "Up", "+ 47s 50c from items you didn't buy"),
            new("Last 30 days", "1g 81s 28c", "Up", "+ 47s 50c from items you didn't buy"), new ProfitCard("Spent on unsold items", "2g 40s", "", "")], trades.Cards);
        Assert.Equal(["Expired", "Sold", "Sold", "Listed", "Bought"], trades.Lines.Select(l => l.What));
        var (expired, loot, sold) = (trades.Lines[0], trades.Lines[1], trades.Lines[2]);
        Assert.Equal(("-72c", "Down", "The deposit is lost."), (expired.Result, expired.Tone, expired.Help.Split('\n')[0]));
        Assert.Equal(("47s 50c", "Unknown", "cost unknown", false), (loot.Result, loot.Tone, loot.Note, loot.CanOpen));
        Assert.Equal(("1g 82s", "1g 60s", "3g 60s", "Sample Trader", true), (sold.Result, sold.Cost, sold.Price, sold.Who, sold.CanOpen));
        Assert.Contains("The auction house took 18s.", sold.Help);
        Assert.Equal(("6 left", "2g 40s"), (Assert.Single(trades.Unsold).Units, trades.Unsold[0].Cost));

        trades.OnlyCommand.Execute(TradeFilter.Sold);
        Assert.Equal((2, "2 trades"), (trades.Lines.Count, trades.Summary));
        trades.Search = "loot";
        Assert.Equal("Sample Loot", Assert.Single(trades.Lines).Name);
        trades.Search = "nothing like it";
        Assert.Equal("No trades like that.", trades.Empty);
    }

    [Fact]
    public async Task An_items_page_has_its_own_trades()
    {
        await UpdateAsync(0);
        _main.OpenItemCommand.Execute(_main.Trades.Lines[2]);
        Assert.Equal(Screen.Items, _main.Screen);
        var link = new Link(LinkState.Connected, Start, null, new LiveUpdate("0.8.0", 1, false, new Dictionary<int, DateTimeOffset>(), Start), Samples.Read<StatusInfo>("status"));
        await _main.Items.UpdateAsync(link, _client, Start);
        Assert.Equal("?limit=1000&item=900001&variant=", _server.TradesQuery);
        Assert.Equal("Profit 1g 81s 28c.  47s 50c more from ones you didn't buy.  6 not sold yet, which cost you 2g 40s.", _main.Items.Detail!.TradesSummary);
        Assert.Equal("47s 50c, cost unknown", _main.Items.Detail.TradesTable!.Shown[1][4]);
        Assert.Equal("", _main.Items.Detail.Message);
    }

    [Theory]
    [InlineData("trades-sent", typeof(SentTrades))]
    [InlineData("trades-received", typeof(TradesReceived))]
    [InlineData("trades", typeof(TradeBook))]
    public void Trades_have_the_agreed_shape(string name, Type type)
    {
        var sample = System.Text.Json.Nodes.JsonNode.Parse(Samples.Text(name));
        var written = System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonSerializer.Deserialize(Samples.Text(name), type, CollectorJson.Options), type, CollectorJson.Options);
        Assert.Equal(sample!.AsObject().Select(p => p.Key), System.Text.Json.Nodes.JsonNode.Parse(written)!.AsObject().Select(p => p.Key));
        if (name != "trades") Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(sample, System.Text.Json.Nodes.JsonNode.Parse(written)), written);
    }

    public async ValueTask DisposeAsync()
    {
        await _main.DisposeAsync();
        _client?.Dispose();
        if (_server is not null) await _server.DisposeAsync();
        Directory.Delete(_root, true);
    }
}
