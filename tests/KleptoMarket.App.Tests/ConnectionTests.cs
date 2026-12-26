using KleptoMarket.App.Collector;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Tests;

public sealed class ConnectionTests
{
    private static CollectorConnection Quick() => new(TimeProvider.System) { RetryAfter = [TimeSpan.FromMilliseconds(50)] };

    private static async Task<Link> UntilAsync(CollectorConnection connection, Func<Link, bool> wanted)
    {
        for (var i = 0; i < 750; i++)
        {
            if (wanted(connection.Current)) return connection.Current;
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        throw new TimeoutException($"Still {connection.Current.State}");
    }

    [Fact]
    public async Task Connects_and_reads_the_status_again_after_each_update()
    {
        await using var server = await PretendCollector.StartAsync();
        await using var connection = Quick();
        await connection.UseAsync(server.Address, PretendCollector.Token);
        var link = await UntilAsync(connection, l => l.State == LinkState.Connected);
        Assert.Equal(1, server.StatusReads);
        Assert.NotNull(link.Status);

        var update = Samples.Read<LiveUpdate>("live") with { Working = true };
        await server.SendAsync(update);
        link = await UntilAsync(connection, l => l.Live is not null && server.StatusReads == 2);
        Assert.True(link.Live!.Working);
        Assert.Equal(update.Snapshots, link.Live.Snapshots);
    }

    [Fact]
    public async Task Hears_about_favorites_without_reading_the_status_again()
    {
        await using var server = await PretendCollector.StartAsync();
        await using var connection = Quick();
        await connection.UseAsync(server.Address, PretendCollector.Token);
        await UntilAsync(connection, l => l.State == LinkState.Connected);
        await server.TellAsync(new FavoriteList(7, null, []));
        await UntilAsync(connection, l => l.FavoritesRevision == 7);
        Assert.Equal(1, server.StatusReads);
    }

    [Fact]
    public async Task Comes_back_by_itself_and_keeps_the_last_data_meanwhile()
    {
        var server = await PretendCollector.StartAsync();
        var address = server.Address;
        await using var connection = Quick();
        await connection.UseAsync(address, PretendCollector.Token);
        await UntilAsync(connection, l => l.State == LinkState.Connected);
        await server.SendAsync(Samples.Read<LiveUpdate>("live"));
        await UntilAsync(connection, l => l.Live is not null);

        await server.DisposeAsync();
        var away = await UntilAsync(connection, l => l.State == LinkState.Unreachable);
        Assert.NotNull(away.Live);
        Assert.NotNull(away.Status);

        await using var again = await PretendCollector.StartAsync(address.Port);
        await UntilAsync(connection, l => l.State == LinkState.Connected);
    }

    [Fact]
    public async Task Says_when_the_token_is_refused()
    {
        await using var server = await PretendCollector.StartAsync();
        await using var connection = Quick();
        await connection.UseAsync(server.Address, "wrong");
        await UntilAsync(connection, l => l.State == LinkState.WrongToken);
    }

    [Theory]
    [InlineData(1, LinkState.AppTooOld)]
    [InlineData(-1, LinkState.CollectorTooOld)]
    public async Task Reads_nothing_when_the_data_version_differs(int by, LinkState expected)
    {
        await using var server = await PretendCollector.StartAsync();
        server.DataVersion += by;
        await using var connection = Quick();
        await connection.UseAsync(server.Address, PretendCollector.Token);
        await UntilAsync(connection, l => l.State == expected);
        Assert.Equal(0, server.StatusReads);
    }

    [Fact]
    public async Task Works_with_a_newer_collector_that_sends_the_same_data()
    {
        await using var server = await PretendCollector.StartAsync();
        server.Version = "99.0.0";
        await using var connection = Quick();
        await connection.UseAsync(server.Address, PretendCollector.Token);
        await UntilAsync(connection, l => l.State == LinkState.Connected);
    }

    [Fact]
    public async Task A_garbled_answer_is_not_mistaken_for_no_answer()
    {
        await using var server = await PretendCollector.StartAsync();
        server.Status = "{ broken";
        await using var connection = Quick();
        await connection.UseAsync(server.Address, PretendCollector.Token);
        await UntilAsync(connection, l => l.State == LinkState.BadAnswer);
        Assert.True((await SettingsViewModel.TryAsync(server.Address, PretendCollector.Token)).Accepted);
    }

    [Fact]
    public async Task Without_an_address_or_token_it_is_not_set_up()
    {
        await using var connection = Quick();
        await connection.UseAsync(null, "x");
        Assert.Equal(LinkState.NotSetUp, connection.Current.State);
        await connection.UseAsync(new Uri("http://localhost:1"), null);
        Assert.Equal(LinkState.NotSetUp, connection.Current.State);
    }

    [Fact]
    public async Task Saving_a_key_explains_each_problem()
    {
        await using var server = await PretendCollector.StartAsync();
        var address = server.Address;
        Assert.Equal((true, "It works. Your key is saved."), await SettingsViewModel.TryAsync(address, PretendCollector.Token));
        var (accepted, words) = await SettingsViewModel.TryAsync(address, "wrong");
        Assert.False(accepted);
        Assert.Contains("wasn't accepted", words);
        server.DataVersion++;
        Assert.Contains("Update it", (await SettingsViewModel.TryAsync(address, PretendCollector.Token)).Words);
        await server.DisposeAsync();
        Assert.Contains("keeps trying", (await SettingsViewModel.TryAsync(address, "x")).Words);
    }
}
