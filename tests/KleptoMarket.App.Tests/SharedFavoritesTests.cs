using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Tests;

public sealed class SharedFavoritesTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2030, 1, 2, 17, 16, 0, TimeSpan.Zero);
    private const int House = 111, Flask = 900001, Helm = 5;
    private readonly string _folder = Directory.CreateTempSubdirectory("klepto-app-test").FullName;
    private MainViewModel _main;
    private PretendCollector _server = null!;
    private CollectorClient _client = null!;
    private int _minutes;

    public SharedFavoritesTests() => _main = Open();
    private MainViewModel Open() => new(new SettingsStore(_folder), new CollectorConnection(TimeProvider.System), TimeProvider.System, work => work());

    private static Favorite Mine(int item, long? below = null) => new(House, item, "", $"Item {item}", null, below);
    private static KeptFavorite Kept(int item, long? below = null, long? above = null) => new(House, item, "", $"Kept {item}", "Rare", below, above);
    private IEnumerable<(int, long?)> Shown => _main.Favorites.Lines.Select(l => (l.Key.ItemId, l.Favorite.AtOrBelow));

    private async Task StartAsync(params Favorite[] before)
    {
        _server = await PretendCollector.StartAsync();
        _client = new CollectorClient(_server.Address, PretendCollector.Token);
        _main.Settings = _main.Settings with { Favorites = before };
        await ReopenAsync();
    }

    private async Task ReopenAsync()
    {
        await _main.DisposeAsync();
        _main = Open();
    }

    /// <summary>A minute later, on the same connection unless <paramref name="since"/> says otherwise.</summary>
    private Task UpdateAsync(LinkState state = LinkState.Connected, int since = 0) => _main.Favorites.UpdateAsync(new Link(state, Start.AddHours(since), new VersionInfo(_server.Version, 1, CollectorHealth.Ok)) { FavoritesRevision = _server.Favorites.Revision }, _client, Start.AddMinutes(++_minutes));

    private void Star(int item) => _main.Favorites.ToggleCommand.Execute(new FavoriteLine(_main, Mine(item)));

    [Fact]
    public async Task The_first_time_what_is_here_joins_the_account()
    {
        await StartAsync(Mine(Flask, 80), Mine(Helm));
        _main.Settings = _main.Settings with { Alerts = new AlertRules { MinProfitGold = 2.5m, Weekly = false } };
        _server.Favorites = new(3, null, [Kept(7), Kept(Flask, 50)]);
        await UpdateAsync();
        Assert.Equal(["add 2 and rules"], _server.FavoriteChanges);
        Assert.Equal([(7, null), (Flask, 50), (Helm, null)], Shown); // what the account had stays
        Assert.Equal((25_000L, 3), (_server.Favorites.Rules!.MinProfit, _server.Favorites.Rules.Types.Count));

        await ReopenAsync();
        await UpdateAsync(since: 1);
        Assert.Equal(["add 2 and rules"], _server.FavoriteChanges); // only once
        Assert.Equal(3, _main.Favorites.Lines.Count);
    }

    [Fact]
    public async Task A_new_install_gets_everything_back()
    {
        await StartAsync();
        _server.Favorites = new(9, new DealRules(Confidence.High, 30_000, 15, [DealType.Vendor], false), [Kept(Flask, 80, 200)]);
        var told = 0;
        _main.Favorites.RulesChanged += () => told++;
        await UpdateAsync();
        Assert.Empty(_server.FavoriteChanges);
        var line = Assert.Single(_main.Favorites.Lines);
        Assert.Equal(("Kept 900001", "Rare", "80c", "2s"), (line.Name, line.Quality, line.AtOrBelow, line.AtOrAbove));
        Assert.Equal((new AlertRules { Confidence = Confidence.High, MinProfitGold = 3, MinReturn = 15, Flips = false, BlackwaterToAlliance = false, Weekly = false, AnyForFavorites = false }, 1), (_main.Settings.Alerts, told));
    }

    [Fact]
    public async Task Changes_here_are_sent_one_by_one()
    {
        await StartAsync();
        await UpdateAsync();
        Star(Flask);
        await UpdateAsync();
        _main.Favorites.Lines[0].AtOrBelow = "80c";
        await UpdateAsync();
        _main.FavoritesScreen.Rules.High = true;
        await UpdateAsync();
        Star(Flask);
        await UpdateAsync();
        Assert.Equal(["add 1", "set 900001 80-", "rules High 50000", "remove 900001"], _server.FavoriteChanges);
        Assert.Empty(_main.Settings.Waiting);
        var reads = _server.FavoriteReads;
        await UpdateAsync();
        Assert.Equal(reads, _server.FavoriteReads); // nothing new, so nothing is asked
    }

    [Fact]
    public async Task Changes_made_elsewhere_arrive_and_keep_the_order()
    {
        await StartAsync(Mine(Flask), Mine(Helm));
        await UpdateAsync();
        var (kept, changed) = (_main.Favorites.Lines[0], 0);
        _main.Favorites.Changed += () => changed++;
        await _server.TellAsync(new(9, _server.Favorites.Rules, [Kept(7), Kept(Flask, 80)]));
        await UpdateAsync();
        Assert.Equal([(7, null), (Flask, 80)], Shown);
        Assert.Same(kept, _main.Favorites.Lines[1]);
        Assert.Equal(1, changed);
        Assert.True(_main.Favorites.Has(House, new ItemKey(7, "")));
    }

    [Fact]
    public async Task Changes_wait_while_there_is_no_connection_even_when_the_app_is_closed()
    {
        await StartAsync(Mine(Flask, 80), Mine(Helm));
        await UpdateAsync();
        _server.FavoriteChanges.Clear();

        Star(Helm);
        _main.Favorites.Lines[0].AtOrBelow = "70c";
        _main.Favorites.Lines[0].AtOrBelow = "60c";
        _main.FavoritesScreen.Rules.Low = true;
        await UpdateAsync(LinkState.Unreachable);
        Assert.StartsWith("3 changes are kept on this PC", _main.Favorites.Note);
        Assert.Equal([(Flask, 60)], Shown);
        await ReopenAsync();
        Assert.Equal([(Flask, 60)], Shown);
        Assert.Empty(_server.FavoriteChanges);

        _server.Favorites = _server.Favorites with { Revision = 9, Favorites = [.. _server.Favorites.Favorites, Kept(7)] }; // meanwhile, on the website
        await UpdateAsync(since: 1);
        Assert.Equal(["remove 5", "set 900001 60-", "rules Low 50000"], _server.FavoriteChanges);
        Assert.Equal([(7, null), (Flask, 60)], Shown.OrderBy(s => s.Item1));
        Assert.Equal("", _main.Favorites.Note);
    }

    [Fact]
    public async Task Taking_out_and_starring_again_does_not_bring_old_prices_back()
    {
        await StartAsync(Mine(Flask, 80));
        await UpdateAsync();
        Star(Flask);
        Star(Flask);
        await UpdateAsync();
        Assert.Equal([(Flask, null)], Shown);
        Assert.Null(_server.Favorites.Favorites[0].AtOrBelow);
    }

    [Fact]
    public async Task A_server_problem_is_tried_again_and_loses_nothing()
    {
        await StartAsync(Mine(Flask));
        _server.FavoritesFail = true;
        await UpdateAsync();
        Star(Helm);
        await UpdateAsync();
        Assert.StartsWith("1 change is kept", _main.Favorites.Note);
        Assert.Equal(2, _main.Favorites.Lines.Count);
        Assert.False(_main.Settings.FavoritesShared);
        _server.FavoritesFail = false;
        await UpdateAsync();
        Assert.Equal([Flask, Helm], _server.Favorites.Favorites.Select(f => f.ItemId));
        Assert.Equal("", _main.Favorites.Note);
    }

    [Fact]
    public async Task What_the_account_refuses_is_taken_back_and_explained()
    {
        await StartAsync(Mine(Flask));
        await UpdateAsync();
        _server.FavoritesRefused = "You can have at most 500 favorites.";
        Star(Helm);
        await UpdateAsync();
        Assert.Equal([(Flask, null)], Shown);
        Assert.Equal("You can have at most 500 favorites.", _main.Favorites.Note);
        Assert.Empty(_main.Settings.Waiting);
    }

    [Fact]
    public async Task Nothing_is_lost_when_the_account_refuses_the_first_time()
    {
        await StartAsync(Mine(Flask), Mine(Helm));
        _server.FavoritesRefused = "You can have at most 500 favorites.";
        await UpdateAsync();
        Assert.Equal((2, "You can have at most 500 favorites."), (_main.Favorites.Lines.Count, _main.Favorites.Note));
        _server.FavoritesRefused = null;
        Star(Helm);
        await UpdateAsync();
        Assert.Equal((Flask, ""), (Assert.Single(_server.Favorites.Favorites).ItemId, _main.Favorites.Note));
    }

    [Fact]
    public void Rules_mean_the_same_after_a_round_trip()
    {
        var rules = new AlertRules { Confidence = Confidence.High, MinProfitGold = 12.5m, MinReturn = 7.25m, Flips = false, AnyForFavorites = false };
        Assert.Equal(rules, AlertRules.From(rules.ToDealRules()));
        Assert.Equal(125_000, rules.ToDealRules().MinProfit);
        Assert.Equal(AlertRules.From(Samples.Read<DealRules>("deal-rules")), AlertRules.From(Samples.Read<FavoriteList>("favorites").Rules!));
        Assert.Equal(2, Samples.Read<SentFavorites>("favorites-sent").Favorites.Count);
        Assert.Equal(new FavoritesChanged(2, 7), Samples.Read<FavoritesChanged>("favorites-changed"));
        Assert.Equal(new TargetPrices(4500, null), Samples.Read<TargetPrices>("target-prices"));
    }

    public async ValueTask DisposeAsync()
    {
        await _main.DisposeAsync();
        _client?.Dispose();
        if (_server is not null) await _server.DisposeAsync();
        Directory.Delete(_folder, true);
    }
}
