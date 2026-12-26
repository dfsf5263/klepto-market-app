using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Tests;

public sealed class OpportunitiesTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2030, 1, 2, 17, 16, 0, TimeSpan.Zero);
    private static readonly IReadOnlyList<FoundDeal> Sample = Samples.Read<Opportunities>("opportunities").Deals;
    private readonly string _folder = Directory.CreateTempSubdirectory("klepto-app-test").FullName;
    private readonly MainViewModel _main;
    private PretendCollector? _server;
    private int _hour;

    public OpportunitiesTests()
    {
        _main = new MainViewModel(new SettingsStore(_folder), new CollectorConnection(TimeProvider.System), TimeProvider.System, work => work());
        _main.Settings = _main.Settings with { Alerts = new AlertRules { MinProfitGold = 0, MinReturn = 0 } }; // the made-up deals are small
    }
    private OpportunitiesViewModel Screen => _main.Opportunities;

    /// <summary>The Collector works out these deals an hour later, and the app hears about it.</summary>
    private async Task ResultsAsync(params FoundDeal[] deals)
    {
        _hour++;
        await SendAsync(deals);
    }

    private async Task SendAsync(params FoundDeal[] deals)
    {
        _server ??= await PretendCollector.StartAsync();
        _server.Deals = new Opportunities(deals.Length, deals);
        using var client = new CollectorClient(_server.Address, PretendCollector.Token);
        var at = Start.AddHours(_hour);
        await Screen.UpdateAsync(new Link(LinkState.Connected, at, null, new LiveUpdate("0.4.0", 1, false, new Dictionary<int, DateTimeOffset>(), at), Samples.Read<StatusInfo>("status")), client, at);
    }

    [Fact]
    public void Every_type_is_explained()
    {
        foreach (var type in Enum.GetValues<DealType>()) Assert.Equal(Show.Type(type), DealTypeHelp.For(type).Name);
    }

    [Fact]
    public async Task Shows_deals_in_the_order_given()
    {
        await ResultsAsync([.. Sample]);
        Assert.Equal(["Sample Flask", "Sample Helm of the Bear", "Sample Ore"], Screen.Lines.Select(l => l.Name));
        Assert.Equal("Alliance", Screen.Lines[0].House);
        Assert.Equal(("5g 10s", "3g 45s", "68%", "Within a day"), (Screen.Lines[0].Cost, Screen.Lines[0].Profit, Screen.Lines[0].Return, Screen.Lines[0].Speed));
        Assert.Equal(("Not known", "At once"), (Screen.Lines[1].Speed, Screen.Lines[2].Speed));
        Assert.Equal("3 deals", Screen.Summary);
        Assert.Same(Screen.Lines[0], Screen.Selected);
        Assert.Contains(new Fact("Buy", "10 at 50s to 52s"), Screen.Lines[0].Facts);
    }

    [Fact]
    public async Task Filters_hide_deals_and_keep_the_selection()
    {
        await ResultsAsync([.. Sample]);
        Screen.Selected = Screen.Lines[2];
        Screen.HideEarly = true;
        Assert.Equal(["Sample Flask", "Sample Ore"], Screen.Lines.Select(l => l.Name));
        Assert.Equal(("2 deals, 1 uncertain hidden", "Sample Ore"), (Screen.Summary, Screen.Selected.Name));
        Screen.Search = "flask";
        Assert.Equal("Sample Flask", Assert.Single(Screen.Lines).Name);
        Screen.Search = "";
        Screen.OnlyCommand.Execute(DealType.BlackwaterToAlliance);
        Assert.Equal(("Only early and uncertain deals match right now.", true), (Screen.Empty, Screen.CanShowAll));
        Screen.HideEarly = false;
        Assert.Single(Screen.Lines);
        Screen.OnlyCommand.Execute(null);
        Assert.Equal(3, Screen.Lines.Count);
    }

    [Fact]
    public async Task The_item_box_follows_the_selection_and_can_be_turned_off()
    {
        await ResultsAsync([.. Sample]);
        Assert.Equal(new ItemKey(900001, ""), Screen.CardItem);
        var changes = 0;
        Screen.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Screen.CardItem)) changes++; };
        await ResultsAsync([.. Sample]);
        Assert.Equal(0, changes); // the same item is not loaded again
        Screen.Selected = Screen.Lines[2];
        Assert.Equal(new ItemKey(900003, ""), Screen.CardItem);
        _main.SettingsScreen.ShowWowhead = false;
        Assert.Null(Screen.CardItem);
    }

    [Fact]
    public async Task Limits_are_sent_in_copper_and_saved()
    {
        Screen.MinProfit = "2.5";
        Screen.MinReturn = "10";
        Screen.MinReturn = "nonsense";
        await ResultsAsync();
        Assert.Contains("minProfit=25000&minReturn=10", _server!.DealsQuery);
        Assert.Equal((2.5m, 10m), (new SettingsStore(_folder).Load().MinProfitGold, new SettingsStore(_folder).Load().MinReturn));
        Assert.Equal(("No deal makes at least 2.5g profit and a 10% return right now.", true), (Screen.Empty, Screen.CanShowAll));

        Screen.HideEarly = true;
        Screen.ShowAllCommand.Execute(null);
        await ResultsAsync();
        Assert.Contains("minProfit=0&minReturn=0", _server.DealsQuery);
        Assert.Equal(("0", "0", false), (Screen.MinProfit, Screen.MinReturn, Screen.HideEarly));
        Assert.Equal(("No deals right now. New ones are looked for every hour.", false), (Screen.Empty, Screen.CanShowAll));
    }

    [Fact]
    public async Task Starts_with_every_deal_but_only_good_ones_turn_the_banner_gold()
    {
        Assert.Equal((0m, 0m, false), (new AppSettings().MinProfitGold, new AppSettings().MinReturn, Screen.HideEarly));
        _main.Settings = _main.Settings with { Alerts = new AlertRules() };
        await ResultsAsync(Sample[2]);
        await ResultsAsync(Sample[0], Sample[2]);
        Assert.Equal((2, null), (Screen.Lines.Count, _main.AlertText)); // 3g profit is less than the usual 5g
    }

    [Fact]
    public async Task Only_a_new_and_sure_deal_turns_the_banner_gold()
    {
        await ResultsAsync(Sample[2]);
        Assert.Null(_main.AlertText); // the first list is not news

        await ResultsAsync(Sample[1], Sample[2]);
        Assert.Null(_main.AlertText); // uncertain
        Assert.Equal((true, false), (Screen.Lines[0].IsNew, Screen.Lines[0].IsAlert)); // only a gold edge

        await ResultsAsync([.. Sample]);
        Assert.Equal("1 new deal, best 3g", _main.AlertText);
        Assert.Equal([(true, true), (false, false), (false, false)], Screen.Lines.Select(l => (l.IsNew, l.IsAlert)));

        await ResultsAsync([.. Sample]);
        Assert.Equal((Glow.Gold, true), (_main.Glow, Screen.Lines[0].IsAlert)); // stays until clicked, even after more results

        _main.Screen = ViewModels.Screen.Monitor;
        _main.DismissAlertCommand.Execute(null);
        Assert.Equal(ViewModels.Screen.Opportunities, _main.Screen);
        Assert.True(Screen.Lines[0].IsAlert); // still marked, so you can see which one it was

        await ResultsAsync([.. Sample]);
        Assert.All(Screen.Lines, l => Assert.False(l.IsAlert));
        Assert.Null(_main.AlertText); // nothing new this time
    }

    [Fact]
    public async Task Uncertain_deals_turn_it_gold_when_asked_to()
    {
        _main.Settings = _main.Settings with { Alerts = new AlertRules { Confidence = Confidence.Low, MinProfitGold = 0, MinReturn = 0 } };
        await ResultsAsync(Sample[2]);
        await ResultsAsync(Sample[1], Sample[2]);
        Assert.Equal("1 new deal, best 3g", _main.AlertText);
    }

    [Fact]
    public async Task A_deal_that_becomes_sure_is_news()
    {
        var unsure = Sample[0] with { Deal = Sample[0].Deal with { Confidence = Confidence.Low } };
        await ResultsAsync(unsure);
        await ResultsAsync(unsure);
        Assert.Null(_main.AlertText);
        await ResultsAsync(Sample[0]);
        Assert.Equal(("1 new deal, best 3g", true, false), (_main.AlertText, Screen.Lines[0].IsAlert, Screen.Lines[0].IsNew));
    }

    [Fact]
    public async Task Names_carry_their_rarity_and_types_are_short()
    {
        await ResultsAsync([.. Sample]);
        Assert.Equal(["Common", "Uncommon", "Uncommon"], Screen.Lines.Select(l => l.Quality));
        Assert.Equal(("B2A", "Blackwater to Alliance (B2A)"), (Screen.Lines[1].ShortType, Screen.Lines[1].Type));
    }

    [Fact]
    public async Task Changing_a_limit_is_not_news()
    {
        await ResultsAsync(Sample[2]);
        Screen.MinProfit = "1";
        await SendAsync([.. Sample]);
        Assert.Equal(3, Screen.Lines.Count);
        Assert.Null(_main.AlertText);
        Assert.DoesNotContain(Screen.Lines, l => l.IsNew);
    }

    [Fact]
    public async Task Changed_deals_flash_and_a_failed_read_keeps_the_list()
    {
        await ResultsAsync([.. Sample]);
        var dearer = Sample[0] with { Deal = Sample[0].Deal with { Profit = 40000 } };
        await ResultsAsync(dearer, Sample[1], Sample[2]);
        Assert.Equal([true, false, false], Screen.Lines.Select(l => l.IsChanged));

        _server!.DealsFail = true;
        await ResultsAsync();
        Assert.Equal(3, Screen.Lines.Count);
    }

    [Fact]
    public async Task Nothing_is_shown_from_a_collector_it_cannot_read()
    {
        await ResultsAsync([.. Sample]);
        await Screen.UpdateAsync(new Link(LinkState.AppTooOld, Start), null, Start);
        Assert.Empty(Screen.Lines);
    }

    [Theory]
    [InlineData(0, "0c")]
    [InlineData(5, "5c")]
    [InlineData(10_000, "1g")]
    [InlineData(999_900, "99g 99s")]
    [InlineData(12_345_678, "1,234g 56s 78c")]
    [InlineData(-10_001, "-1g 1c")]
    public void Money_reads_like_the_game(long copper, string expected) => Assert.Equal(expected, Show.Money(copper));

    public async ValueTask DisposeAsync()
    {
        await _main.DisposeAsync();
        if (_server is not null) await _server.DisposeAsync();
        Directory.Delete(_folder, true);
    }
}
