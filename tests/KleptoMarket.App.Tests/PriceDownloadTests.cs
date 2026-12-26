using KleptoMarket.App.Collector;
using Xunit;

namespace KleptoMarket.App.Tests;

public sealed class PriceDownloadTests
{
    [Fact]
    public async Task Prices_are_downloaded_small_and_only_when_they_change()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var server = await PretendCollector.StartAsync();
        using var client = new CollectorClient(server.Address, PretendCollector.Token);
        server.Items = Samples.Read<ItemPrice[]>("items");
        server.ItemsTag = "W/\"one\"";
        var first = await client.GetItemsAsync(111, ct);
        Assert.Equal(server.Items.Select(i => (i.ItemId, i.Lowest)), first.Select(i => (i.ItemId, i.Lowest)));
        Assert.Equal(first, await client.GetItemsAsync(111, ct));
        Assert.Equal(1, server.ItemsSent);

        await client.GetItemsAsync(117, ct); // the other house has not been downloaded yet
        Assert.Equal(2, server.ItemsSent);

        (server.Items, server.ItemsTag) = ([first[0] with { Lowest = 7 }], "W/\"two\"");
        Assert.Equal(7, Assert.Single(await client.GetItemsAsync(111, ct)).Lowest);
        Assert.Equal(3, server.ItemsSent);
    }

    [Fact]
    public async Task An_older_Collector_still_works()
    {
        await using var server = await PretendCollector.StartAsync();
        using var client = new CollectorClient(server.Address, PretendCollector.Token);
        server.Items = Samples.Read<ItemPrice[]>("items");
        await client.GetItemsAsync(111, TestContext.Current.CancellationToken);
        Assert.Equal(server.Items.Count, (await client.GetItemsAsync(111, TestContext.Current.CancellationToken)).Count);
        Assert.Equal(2, server.ItemsSent);
    }
}
