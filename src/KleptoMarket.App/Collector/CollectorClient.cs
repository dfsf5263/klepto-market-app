using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KleptoMarket.App.Game;
using KleptoMarket.App.Settings;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace KleptoMarket.App.Collector;

public sealed class WrongTokenException() : Exception("The key wasn't accepted.");
public sealed class NotACollectorException() : Exception("Something answered at that address, but it is not a Collector.");

public class BadAnswerException(string detail) : Exception(detail);
/// <summary>It understood, but won't do it. The message says why.</summary>
public sealed class RefusedException(string why) : BadAnswerException(why);

/// <summary>Reads one Collector. It never sends anything but the key and the user's own trades and favorites.</summary>
public sealed class CollectorClient : IDisposable
{
    /// <summary>The website, which passes everything on to the Collector. KLEPTOMARKET_ADDRESS can point elsewhere, for trying things out.</summary>
    public static Uri Home { get; } = ParseAddress(Environment.GetEnvironmentVariable("KLEPTOMARKET_ADDRESS")) ?? new Uri("https://ah.crowland.us");
    public const string KeyStart = "km_";

    private readonly HttpClient _http;
    private readonly string _token;
    private readonly GameNames? _names;
    /// <summary>The last prices of each house, and what the Collector calls that version of them.</summary>
    private readonly ConcurrentDictionary<int, (EntityTagHeaderValue Tag, IReadOnlyList<ItemPrice> Prices)> _prices = new();

    /// <summary><paramref name="names"/> fills in what the Collector has no name for.</summary>
    public CollectorClient(Uri address, string token, GameNames? names = null)
    {
        (_token, _names) = (token, names);
        _http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All }) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(15) };
    }

    /// <summary>Accepts what people type: "server:8080" as well as "http://server:8080/".</summary>
    public static Uri? ParseAddress(string? text)
    {
        text = text?.Trim() ?? "";
        if (text.Length == 0) return null;
        if (!text.Contains("://")) text = "http://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Length > 0
            ? new Uri(uri.GetLeftPart(UriPartial.Authority)) : null;
    }

    /// <summary>Needs no key, so it tells a connection problem from a wrong key.</summary>
    public async Task<VersionInfo> GetVersionAsync(CancellationToken ct)
    {
        using var response = await _http.GetAsync("/version", ct);
        if ((int)response.StatusCode >= 500) throw new HttpRequestException("It isn't ready."); // such as while it restarts
        if (!response.IsSuccessStatusCode) throw new NotACollectorException();
        try
        {
            return await response.Content.ReadFromJsonAsync<VersionInfo>(CollectorJson.Options, ct) is { CollectorVersion: not null } version ? version : throw new NotACollectorException();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException) { throw new NotACollectorException(); }
    }

    public Task<StatusInfo> GetStatusAsync(CancellationToken ct) => GetAsync<StatusInfo>("/api/status", ct);

    /// <summary>Every deal of at least this profit (in copper) and return, however uncertain.</summary>
    public async Task<Opportunities> GetOpportunitiesAsync(long minProfit, decimal minReturn, CancellationToken ct)
    {
        var found = await GetAsync<Opportunities>(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/api/opportunities?minConfidence=Low&limit=1000&minProfit={minProfit}&minReturn={minReturn}"), ct);
        return await NameAsync(items => found with { Deals = [.. found.Deals.Select(d => GameNames.Name(d, items))] }, ct) ?? found;
    }

    /// <summary>The newest price of everything listed in a house. Downloads nothing if they haven't changed since the last time.</summary>
    public async Task<IReadOnlyList<ItemPrice>> GetItemsAsync(int house, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/houses/{house}/items");
        var known = _prices.TryGetValue(house, out var last);
        if (known) request.Headers.IfNoneMatch.Add(last.Tag);
        using var response = await SendAsync(request, ct);
        var prices = last.Prices;
        if (!known || response.StatusCode != HttpStatusCode.NotModified)
        {
            prices = await ReadAsync<IReadOnlyList<ItemPrice>>(response, ct);
            if (response.Headers.ETag is { } tag) _prices[house] = (tag, prices);
            else _prices.TryRemove(house, out _);
        }
        return await NameAsync<IReadOnlyList<ItemPrice>>(items => [.. prices.Select(p => GameNames.Name(p, items))], ct) ?? prices;
    }

    /// <summary>The game's file is large, so it is read away from the window's thread.</summary>
    private Task<T?> NameAsync<T>(Func<IReadOnlyDictionary<int, GameItem>, T> name, CancellationToken ct) where T : class =>
        _names is null ? Task.FromResult<T?>(null) : Task.Run(() => (T?)name(_names.Items()), ct);

    /// <summary>One point for each hour the item was listed, oldest first.</summary>
    public Task<IReadOnlyList<HistoryPoint>> GetHistoryAsync(int house, ItemKey item, CancellationToken ct) => GetAsync<IReadOnlyList<HistoryPoint>>(ItemPath(house, item, "history"), ct);
    public Task<ItemSales> GetSalesAsync(int house, ItemKey item, CancellationToken ct) => GetAsync<ItemSales>(ItemPath(house, item, "sales"), ct);
    public Task<ItemDepth> GetDepthAsync(int house, ItemKey item, CancellationToken ct) => GetAsync<ItemDepth>(ItemPath(house, item, "depth"), ct);

    /// <summary>What the Collector calls this PC's time zone, such as "Europe/London". Null when Windows has no such name for it.</summary>
    public static string? ZoneName(TimeZoneInfo zone) => zone.HasIanaId ? zone.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var id) ? id : null;

    /// <summary>Your own trades, or only those of one item. "Today" is a day where this PC is.</summary>
    public async Task<TradeBook> GetTradesAsync(ItemKey? item, CancellationToken ct)
    {
        TimeZoneInfo.ClearCachedData(); // it can change while the app is open
        var zone = ZoneName(TimeZoneInfo.Local);
        var book = await GetAsync<TradeBook>("/api/trades?limit=1000" + (item is null ? "" : $"&item={item.ItemId}&variant={Uri.EscapeDataString(item.Variant)}")
            + (zone is null ? "" : "&timeZone=" + Uri.EscapeDataString(zone)), ct);
        if (book.Trades.All(t => t.Name is not null)) return book;
        return await NameAsync(items => book with { Trades = [.. book.Trades.Select(t => GameNames.Name(t, items))] }, ct) ?? book;
    }

    /// <summary>Sending a trade twice does no harm.</summary>
    public Task<TradesReceived> SendTradesAsync(SentTrades trades, CancellationToken ct) => AskAsync<TradesReceived>(HttpMethod.Post, "/api/trades", Body(trades), ct);

    public Task<FavoriteList> GetFavoritesAsync(CancellationToken ct) => GetAsync<FavoriteList>("/api/favorites", ct);
    /// <summary>Adds what isn't there yet. Favorites and rules the account already has stay as they are.</summary>
    public Task<FavoriteList> AddFavoritesAsync(SentFavorites favorites, CancellationToken ct) => AskAsync<FavoriteList>(HttpMethod.Post, "/api/favorites", Body(favorites), ct);
    public Task<FavoriteList> SetRulesAsync(DealRules rules, CancellationToken ct) => AskAsync<FavoriteList>(HttpMethod.Put, "/api/favorites/rules", Body(rules), ct);
    public Task<FavoriteList> ChangeFavoriteAsync(FavoriteChange change, CancellationToken ct)
    {
        var path = $"/api/favorites/{change.House}/{change.ItemId}?variant={Uri.EscapeDataString(change.Variant)}";
        return change.Kind switch
        {
            ChangeKind.Add => AddFavoritesAsync(new SentFavorites([new(change.House, change.ItemId, change.Variant)]), ct),
            ChangeKind.Remove => AskAsync<FavoriteList>(HttpMethod.Delete, path, null, ct),
            _ => AskAsync<FavoriteList>(HttpMethod.Put, path, Body(new TargetPrices(change.AtOrBelow, change.AtOrAbove)), ct),
        };
    }

    private static JsonContent Body<T>(T value) => JsonContent.Create(value, options: CollectorJson.Options);
    private static string ItemPath(int house, ItemKey item, string part) => $"/api/houses/{house}/items/{item.ItemId}/{part}?variant={Uri.EscapeDataString(item.Variant)}";

    /// <summary>Opens the live connection. <paramref name="closed"/> is called if it drops.</summary>
    public async Task<IAsyncDisposable> ListenAsync(Action<LiveUpdate> update, Action<FavoritesChanged> favorites, Action closed, CancellationToken ct)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_http.BaseAddress!, "/api/live"), o => o.AccessTokenProvider = () => Task.FromResult<string?>(_token))
            .AddJsonProtocol(o => CollectorJson.Configure(o.PayloadSerializerOptions)).Build();
        hub.On("update", update);
        hub.On("favorites", favorites);
        hub.Closed += _ => { closed(); return Task.CompletedTask; };
        try
        {
            await hub.StartAsync(ct);
            return hub;
        }
        catch
        {
            await hub.DisposeAsync();
            throw;
        }
    }

    private Task<T> GetAsync<T>(string path, CancellationToken ct) => AskAsync<T>(HttpMethod.Get, path, null, ct);

    private async Task<T> AskAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        using var response = await SendAsync(request, ct);
        return await ReadAsync<T>(response, ct);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        return await _http.SendAsync(request, ct);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new WrongTokenException();
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict && response.Content.Headers.ContentType?.MediaType == "application/json" && await response.Content.ReadAsStringAsync(ct) is ['"', ..] why)
            throw new RefusedException(JsonSerializer.Deserialize<string>(why)!);
        if (!response.IsSuccessStatusCode) throw new BadAnswerException($"It answered with error {(int)response.StatusCode}.");
        try { return await response.Content.ReadFromJsonAsync<T>(CollectorJson.Options, ct) ?? throw new BadAnswerException("Its answer was empty."); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { throw new BadAnswerException("Its answer couldn't be read."); }
    }

    public void Dispose() => _http.Dispose();
}
