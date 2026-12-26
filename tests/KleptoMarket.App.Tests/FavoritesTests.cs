using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;
using KleptoMarket.App.ViewModels;
using KleptoMarket.App.Views;

namespace KleptoMarket.App.Tests;

public sealed class FavoritesTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2030, 1, 2, 17, 16, 0, TimeSpan.Zero);
    private static readonly ItemPrice Flask = Samples.Read<IReadOnlyList<ItemPrice>>("items")[0];
    private static readonly ItemKey FlaskKey = new(Flask.ItemId, Flask.Variant);
    private readonly string _folder = Directory.CreateTempSubdirectory("klepto-app-test").FullName;
    private readonly MainViewModel _main;
    private PretendCollector? _server;
    private CollectorClient? _client;
    private int _hour;

    public FavoritesTests() => _main = Open();
    private MainViewModel Open() => new(new SettingsStore(_folder), new CollectorConnection(TimeProvider.System), TimeProvider.System, work => work());

    private int House => Samples.Read<StatusInfo>("status").OnDisk[0].Id;
    private Link Now => new(LinkState.Connected, Start.AddHours(_hour), null, new LiveUpdate("0.6.0", 1, false, new Dictionary<int, DateTimeOffset>(), Start.AddHours(_hour)), Samples.Read<StatusInfo>("status"));

    /// <summary>An hour later, these are the prices.</summary>
    private async Task PricesAsync(params ItemPrice[] items)
    {
        _hour++;
        _server ??= await PretendCollector.StartAsync();
        _client ??= new CollectorClient(_server.Address, PretendCollector.Token);
        _server.Items = items;
        await _main.Prices.UpdateAsync(Now, _client, Start.AddHours(_hour), [House]);
    }

    private async Task<ItemPicker> PickerAsync(params ItemPrice[] items)
    {
        await PricesAsync(items);
        _main.Items.Picker.ShowHouses();
        return _main.Items.Picker;
    }

    [Fact]
    public async Task Items_are_listed_by_name_and_can_be_found()
    {
        var picker = await PickerAsync(Samples.Read<ItemPrice[]>("items").Append(Flask with { ItemId = 5, Name = "Another Thing", Quality = "Rare" }).Append(Flask with { ItemId = 6, Variant = "12345", Name = null }).ToArray());
        Assert.Equal(["Another Thing", "Sample Flask", "Sample Helm of the Bear", "Item 6 (version 12345)"], picker.Lines.Select(l => l.Name)); // no name goes last
        Assert.Equal(("Rare", "Common", "Uncommon"), (picker.Lines[0].Quality, picker.Lines[1].Quality, picker.Lines[2].Quality));
        Assert.Equal("https://www.wowhead.com/forever/item=900002?bonus=12722", picker.Lines[2].WowheadPage);
        Assert.Contains("forever/item=900002?bonus=12722\"", ItemCard.Page(picker.Lines[2].Key));
        picker.Search = "FLASK";
        Assert.Equal("Sample Flask", Assert.Single(picker.Lines).Name);
        picker.Search = "nothing like it";
        Assert.Equal("Nothing listed with that name.", picker.Summary);
    }

    [Theory]
    [InlineData("1,234g 5s 7c", "1,234|g| 5|s| 7|c")]
    [InlineData("None listed", "None listed")]
    [InlineData("", "")]
    public void Coins_are_told_apart(string money, string parts) => Assert.Equal(parts, string.Join('|', Coins.Split(money)));

    [Fact]
    public async Task The_ticker_card_says_what_the_price_is_doing()
    {
        var picker = await PickerAsync(Flask);
        _main.Favorites.ToggleCommand.Execute(picker.Lines[0]);
        var line = Assert.Single(_main.Favorites.Lines);
        Assert.Equal((true, "91s", "92s", "90s", "90s", "400"), (line.IsListed, line.Market, line.Before, line.DayAgo, line.Cheapest, line.Listed));
        Assert.True(line.IsDown);
        Assert.False(line.HasTarget);
        line.AtOrAbove = "2g";
        Assert.Equal((true, "2g", ""), (line.HasTarget, line.AtOrAbove, line.AtOrBelow));
        await PricesAsync();
        Assert.Equal((false, "None listed right now", ""), (line.IsListed, line.NotListed, line.Listed));
    }

    [Fact]
    public async Task A_favorite_takes_a_better_name_and_keeps_it()
    {
        var picker = await PickerAsync(Flask with { Name = null });
        _main.Favorites.ToggleCommand.Execute(picker.Lines[0]);
        Assert.Equal("Item 900001", Assert.Single(_main.Settings.Favorites).Name);
        await PricesAsync(Flask);
        Assert.Equal("Sample Flask", Assert.Single(_main.Settings.Favorites).Name);
        await PricesAsync(); // none listed
        Assert.Equal("Sample Flask", Assert.Single(_main.Favorites.Lines).Name);
    }

    [Fact]
    public async Task Sales_of_every_version_are_shown_apart()
    {
        var picker = await PickerAsync(Samples.Read<ItemPrice[]>("items"));
        picker.Selected = picker.Lines[1];
        Assert.Contains(new Fact("Sales a day", "Not known yet"), _main.Items.Detail!.Facts);
        Assert.Contains(new Fact("All versions", "About 4 (0 to 12)"), _main.Items.Detail.Facts);
    }

    [Fact]
    public async Task A_star_adds_an_item_everywhere_and_is_remembered()
    {
        var picker = await PickerAsync(Flask);
        _main.Favorites.ToggleCommand.Execute(picker.Lines[0]);
        Assert.True(picker.Lines[0].IsFavorite);
        var line = Assert.Single(_main.Favorites.Lines);
        Assert.Equal(("Sample Flask", "91s", "90s", false, true, ""), (line.Name, line.Market, line.Cheapest, line.IsUp, line.IsDown, line.Elsewhere));

        await PricesAsync(Flask with { MarketValueBefore = 9000 });
        Assert.Equal((true, false), (line.IsUp, line.IsDown));
        await PricesAsync(Flask with { MarketValueBefore = null });
        Assert.Equal((false, false), (line.IsUp, line.IsDown));

        line.AtOrBelow = "50s";
        await using (var again = Open())
            Assert.Equal(new Favorite(House, Flask.ItemId, "", "Sample Flask", "Common", 5000), Assert.Single(again.Favorites.Lines).Favorite);

        _main.Favorites.ToggleCommand.Execute(line);
        Assert.False(picker.Lines[0].IsFavorite);
        Assert.True(_main.Favorites.IsEmpty);
    }

    [Fact]
    public async Task Reaching_a_price_turns_the_banner_gold_once()
    {
        var picker = await PickerAsync(Flask);
        _main.Favorites.ToggleCommand.Execute(picker.Lines[0]);
        var line = _main.Favorites.Lines[0];
        line.AtOrBelow = "80s";
        await PricesAsync(Flask with { Lowest = 8001 });
        Assert.Null(_main.AlertText);

        await PricesAsync(Flask with { Lowest = 8000 });
        Assert.Equal((Glow.Gold, "Sample Flask reached your price: 80s"), (_main.Glow, _main.AlertText));
        _main.DismissAlertCommand.Execute(null);
        Assert.Equal((Screen.Favorites, null), (_main.Screen, _main.AlertText));

        await PricesAsync(Flask with { Lowest = 7900 });
        Assert.Null(_main.AlertText); // already told
        Assert.True(line.IsReached);

        await PricesAsync(Flask);
        await PricesAsync(Flask with { Lowest = 7900 });
        Assert.NotNull(_main.AlertText); // it went away and came back
        await PricesAsync(); // none listed, so there is nothing left to act on
        Assert.Null(_main.AlertText);
        Assert.Equal("None listed", line.Market);
    }

    [Fact]
    public async Task Each_screen_keeps_its_own_part_of_the_banner()
    {
        var picker = await PickerAsync(Flask);
        _main.Favorites.ToggleCommand.Execute(picker.Lines[0]);
        _main.Favorites.Lines[0].AtOrBelow = "90s";
        await PricesAsync(Flask);
        _main.Alert("1 new deal");
        Assert.Equal("1 new deal. Sample Flask reached your price: 90s", _main.AlertText);

        _main.GoCommand.Execute(Screen.Monitor);
        Assert.Equal(("1 new deal", "Sample Flask reached your price: 90s"), (_main.DealAlert, _main.PriceAlert));
        _main.OpenAlertCommand.Execute(Screen.Favorites);
        Assert.Equal((Screen.Favorites, "1 new deal", null, Glow.Gold), (_main.Screen, _main.DealAlert, _main.PriceAlert, _main.Glow));
        _main.GoCommand.Execute(Screen.Opportunities);
        Assert.Null(_main.AlertText);
    }

    [Fact]
    public async Task Losing_the_prices_does_not_repeat_an_alert()
    {
        var picker = await PickerAsync(Flask);
        _main.Favorites.ToggleCommand.Execute(picker.Lines[0]);
        _main.Favorites.Lines[0].AtOrAbove = "85s";
        Assert.Null(_main.AlertText); // it waits for new data
        Assert.StartsWith("Already there", _main.Favorites.Lines[0].Status);
        await PricesAsync(Flask);
        Assert.NotNull(_main.PriceAlert);
        Assert.Equal("Reached your price", _main.Favorites.Lines[0].Status);
        _main.DismissAlertCommand.Execute(null);
        _main.Prices.Clear();
        await PricesAsync(Flask);
        Assert.Null(_main.AlertText);
    }

    [Fact]
    public async Task A_price_that_is_not_money_puts_the_old_one_back()
    {
        var picker = await PickerAsync(Flask);
        _main.Favorites.ToggleCommand.Execute(picker.Lines[0]);
        var line = _main.Favorites.Lines[0];
        line.AtOrBelow = "1g20s";
        Assert.Equal("1g 20s", line.AtOrBelow);
        line.AtOrBelow = "cheap";
        Assert.Equal("1g 20s", line.AtOrBelow);
        line.AtOrBelow = " ";
        Assert.Equal("", line.AtOrBelow);
    }

    [Fact]
    public async Task An_items_details_are_loaded_and_kept_while_searching()
    {
        var picker = await PickerAsync(Samples.Read<ItemPrice[]>("items"));
        var points = Samples.Read<IReadOnlyList<HistoryPoint>>("item-history");
        _server!.History = [points[0] with { TakenAt = points[1].TakenAt.AddDays(-8) }, .. points];
        picker.Selected = picker.Lines[0];
        var detail = _main.Items.Detail!;
        await _main.Items.UpdateAsync(Now, _client, Start.AddHours(_hour));
        Assert.Equal("", detail.Message);
        Assert.Contains(new Fact("Market price", "91s"), detail.Facts);
        Assert.Equal("About 104 (40 to 180)", detail.Facts.Single(f => f.Label == "Sales a day").Value);
        Assert.Equal(2, detail.History.Count); // a week
        detail.LookCommand.Execute(ViewModels.Range.All);
        Assert.Equal(3, detail.History.Count);
        Assert.Equal([new DateOnly(2030, 1, 14), new DateOnly(2030, 1, 15)], detail.Days.Select(d => d.Day));
        Assert.Equal(["90s 50c", "40", "55", "49g 70s"], detail.DepthTable!.Shown[1]);
        Assert.Contains("too few to count", detail.DaysTable!.Shown[0][3]);

        picker.Search = "nothing like it";
        Assert.Same(detail, _main.Items.Detail);
        _main.OpenItemCommand.Execute(picker.Lines.FirstOrDefault() ?? (MarketItem)detail);
        Assert.Equal((Screen.Items, "Sample Flask", true), (_main.Screen, picker.Search, picker.Selected!.Is(House, FlaskKey)));
    }

    [Fact]
    public void Rules_choose_which_deals_count()
    {
        var deal = Samples.Read<Opportunities>("opportunities").Deals[0].Deal with { Type = DealType.Flip, Confidence = Confidence.Medium, Profit = 50_000, ReturnPercent = 20 };
        Assert.True(new AlertRules().Wants(deal, false));
        Assert.True(new AlertRules { MinProfitGold = 5, MinReturn = 20 }.Wants(deal, false));
        Assert.False(new AlertRules { MinProfitGold = 5.01m }.Wants(deal, false));
        Assert.False(new AlertRules { MinReturn = 21 }.Wants(deal, false));
        Assert.False(new AlertRules { Confidence = Confidence.High }.Wants(deal, false));
        Assert.False(new AlertRules { Flips = false }.Wants(deal, false));
        Assert.True(new AlertRules { Flips = false }.Wants(deal, true));
        Assert.False(new AlertRules { Flips = false, AnyForFavorites = false }.Wants(deal, true));
    }

    [Fact]
    public void The_old_uncertain_deals_option_becomes_a_rule()
    {
        File.WriteAllText(Path.Combine(_folder, "settings.json"), """{"AlertOnEarly":true}""");
        var store = new SettingsStore(_folder);
        Assert.Equal(Confidence.Low, store.Load().Alerts.Confidence);
        store.Save(store.Load() with { Alerts = new AlertRules { Confidence = Confidence.High } });
        Assert.Equal(Confidence.High, store.Load().Alerts.Confidence); // it doesn't come back
    }

    [Theory]
    [InlineData("5", 50_000)]
    [InlineData("1.5", 15_000)]
    [InlineData("4s 80c", 480)]
    [InlineData("1G 20s", 12_000)]
    [InlineData("1,234g 5c", 12_340_005)]
    [InlineData("", null)]
    [InlineData("-1", null)]
    [InlineData("5 apples", null)]
    [InlineData("80c 4s", null)]
    public void Money_can_be_typed(string text, int? copper) => Assert.Equal(copper, Show.ParseMoney(text));

    [Fact]
    public void Chart_levels_are_round_and_cover_everything()
    {
        Assert.Equal([480, 490, 500, 510, 520], Axis.Ticks(483, 512));
        Assert.Equal([0, 2000, 4000, 6000, 8000, 10000], Axis.Ticks(0, 8719, 6));
        Assert.Equal([0, 1], Axis.Ticks(0, 1));
        var flat = Axis.Ticks(500, 500);
        Assert.True(flat[0] < 500 && flat[^1] > 500 && flat.Count is > 1 and <= 5);
        Assert.InRange(Axis.Ticks(0, 9_000_000_000_000).Count, 2, 5);
        Assert.Equal([new(2030, 1, 2, 18, 0, 0), new(2030, 1, 3, 0, 0, 0)], Axis.Times(new(2030, 1, 2, 17, 16, 0), new(2030, 1, 3, 1, 0, 0), 2));
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        await _main.DisposeAsync();
        if (_server is not null) await _server.DisposeAsync();
        Directory.Delete(_folder, true);
    }
}
