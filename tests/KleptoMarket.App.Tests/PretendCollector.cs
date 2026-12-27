using System.Net;
using KleptoMarket.App.Collector;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KleptoMarket.App.Tests;

/// <summary>Answers like a Collector, using the sample files.</summary>
public sealed class PretendCollector : IAsyncDisposable
{
    public const string Token = "made-up-token";
    private readonly WebApplication _app;

    private sealed class LiveHub : Hub;

    public string Version { get; set; } = Compatibility.BuiltFor.ToString();
    public int DataVersion { get; set; } = Compatibility.DataVersion;
    public string Status { get; set; } = Samples.Text("status");
    public int StatusReads;
    public Opportunities Deals { get; set; } = new(0, []);
    public IReadOnlyList<ItemPrice> Items { get; set; } = [];
    /// <summary>Names this version of the prices, as a Collector does. None by default.</summary>
    public string? ItemsTag { get; set; }
    public int ItemsSent { get; private set; }
    public IReadOnlyList<HistoryPoint> History { get; set; } = [];
    public string? DealsQuery { get; private set; }
    public bool DealsFail { get; set; }
    public List<SentTrades> TradesSent { get; } = [];
    public bool TradesFail { get; set; }
    public string? TradesQuery { get; private set; }
    public FavoriteList Favorites { get; set; } = new(0, null, []);
    public int FavoriteReads;
    /// <summary>What was asked for, in order.</summary>
    public List<string> FavoriteChanges { get; } = [];
    public string? FavoritesRefused { get; set; }
    public bool FavoritesFail { get; set; }
    /// <summary>What the website says about a request to connect. Null for a website without that.</summary>
    public Func<string, ConnectAnswer>? Connect { get; set; }
    public bool ConnectFails { get; set; }
    public int ConnectAsked;
    public Uri Address => new(_app.Urls.Single());

    private PretendCollector(int port)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, port));
        builder.Services.ConfigureHttpJsonOptions(o => CollectorJson.Configure(o.SerializerOptions));
        builder.Services.AddSignalR().AddJsonProtocol(o => CollectorJson.Configure(o.PayloadSerializerOptions));
        _app = builder.Build();
        _app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api") && context.Request.Headers.Authorization != $"Bearer {Token}" && context.Request.Query["access_token"] != Token)
                context.Response.StatusCode = 401;
            else await next();
        });
        _app.MapPost("/connect/key", async (HttpRequest request) =>
        {
            Interlocked.Increment(ref ConnectAsked);
            var secret = (await request.ReadFromJsonAsync<Dictionary<string, string>>())!["secret"];
            return Connect is null ? Results.Redirect("/version") : ConnectFails ? Results.StatusCode(503) : Results.Json(Connect(secret), CollectorJson.Options);
        });
        _app.MapGet("/version", () => Results.Json(new VersionInfo(Version, DataVersion, CollectorHealth.Ok), CollectorJson.Options));
        _app.MapGet("/api/status", () =>
        {
            Interlocked.Increment(ref StatusReads);
            return Results.Text(Status, "application/json");
        });
        _app.MapGet("/api/opportunities", (HttpRequest request) =>
        {
            DealsQuery = request.QueryString.Value;
            return DealsFail ? Results.StatusCode(500) : Results.Json(Deals, CollectorJson.Options);
        });
        _app.MapGet("/api/houses/{house:int}/items", (HttpContext context) =>
        {
            if (ItemsTag is not null && context.Request.Headers.IfNoneMatch == ItemsTag) return Results.StatusCode(304);
            ItemsSent++;
            if (ItemsTag is null) return Results.Json(Items, CollectorJson.Options);
            context.Response.Headers.ETag = ItemsTag;
            if (!context.Request.Headers.AcceptEncoding.ToString().Contains("gzip")) return Results.StatusCode(500); // the app must ask for the small one
            context.Response.Headers.ContentEncoding = "gzip";
            var small = new MemoryStream();
            using (var gzip = new System.IO.Compression.GZipStream(small, System.IO.Compression.CompressionLevel.Fastest)) System.Text.Json.JsonSerializer.Serialize(gzip, Items, CollectorJson.Options);
            return Results.Bytes(small.ToArray(), "application/json");
        });
        _app.MapGet("/api/houses/{house:int}/items/{item:int}/history", () => Results.Json(History, CollectorJson.Options));
        _app.MapGet("/api/houses/{house:int}/items/{item:int}/sales", () => Results.Text(Samples.Text("item-sales"), "application/json"));
        _app.MapGet("/api/houses/{house:int}/items/{item:int}/depth", () => Results.Text(Samples.Text("item-depth"), "application/json"));
        _app.MapPost("/api/trades", async (HttpRequest request) =>
        {
            var sent = (await request.ReadFromJsonAsync<SentTrades>(CollectorJson.Options))!;
            if (TradesFail) return Results.StatusCode(503);
            TradesSent.Add(sent);
            return Results.Json(new TradesReceived(sent.Ledger, sent.Trades.Max(t => t.Number), []), CollectorJson.Options);
        });
        _app.MapGet("/api/trades", (HttpRequest request) =>
        {
            TradesQuery = request.QueryString.Value;
            return TradesFail ? Results.StatusCode(503) : Results.Text(Samples.Text("trades"), "application/json");
        });
        _app.MapGet("/api/favorites", () =>
        {
            Interlocked.Increment(ref FavoriteReads);
            return FavoritesFail ? Results.StatusCode(503) : Results.Json(Favorites, CollectorJson.Options);
        });
        _app.MapPost("/api/favorites", (SentFavorites sent) => ChangeAsync($"add {sent.Favorites.Count}{(sent.Rules is null ? "" : " and rules")}", Favorites with
        {
            Rules = Favorites.Rules ?? sent.Rules,
            Favorites = [.. Favorites.Favorites, .. sent.Favorites.Where(f => !Favorites.Favorites.Any(k => (k.House, k.ItemId, k.Variant) == (f.House, f.ItemId, f.Variant))).Select(f => new KeptFavorite(f.House, f.ItemId, f.Variant, "Sample Flask", "Common", f.AtOrBelow, f.AtOrAbove))],
        }));
        _app.MapPut("/api/favorites/rules", (DealRules rules) => ChangeAsync($"rules {rules.Confidence} {rules.MinProfit}", Favorites with { Rules = rules }));
        _app.MapPut("/api/favorites/{house:int}/{item:int}", (int house, int item, string variant, TargetPrices targets) => ChangeAsync($"set {item} {targets.AtOrBelow}-{targets.AtOrAbove}", Favorites with
        {
            Favorites = [.. Favorites.Favorites.Where(f => (f.House, f.ItemId, f.Variant) != (house, item, variant)), new KeptFavorite(house, item, variant, "Sample Flask", "Common", targets.AtOrBelow, targets.AtOrAbove)],
        }));
        _app.MapDelete("/api/favorites/{house:int}/{item:int}", (int house, int item, string variant) => ChangeAsync($"remove {item}", Favorites with { Favorites = [.. Favorites.Favorites.Where(f => (f.House, f.ItemId, f.Variant) != (house, item, variant))] }));
        _app.MapHub<LiveHub>("/api/live");
    }

    public static async Task<PretendCollector> StartAsync(int port = 0)
    {
        var collector = new PretendCollector(port);
        await collector._app.StartAsync();
        return collector;
    }

    private async Task<IResult> ChangeAsync(string what, FavoriteList after)
    {
        if (FavoritesFail) return Results.StatusCode(503);
        if (FavoritesRefused is { } why) return Results.Json(why, statusCode: 409);
        FavoriteChanges.Add(what);
        await TellAsync(after with { Revision = Favorites.Revision + 1 });
        return Results.Json(Favorites, CollectorJson.Options);
    }

    /// <summary>The list as it is after a change somewhere, which every app is told about.</summary>
    public Task TellAsync(FavoriteList after)
    {
        Favorites = after;
        return _app.Services.GetRequiredService<IHubContext<LiveHub>>().Clients.All.SendAsync("favorites", new FavoritesChanged(1, after.Revision));
    }

    public Task SendAsync(LiveUpdate update) => _app.Services.GetRequiredService<IHubContext<LiveHub>>().Clients.All.SendAsync("update", update);

    public async ValueTask DisposeAsync()
    {
        using var now = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await _app.StopAsync(now.Token);
        await _app.DisposeAsync();
    }
}

public static class Samples
{
    public static string Text(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", name + ".json"));
    public static T Read<T>(string name) => System.Text.Json.JsonSerializer.Deserialize<T>(Text(name), CollectorJson.Options)!;
}
