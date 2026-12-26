using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace KleptoMarket.App.Collector;

public sealed class WrongTokenException() : Exception("The Collector refused the token.");
public sealed class NotACollectorException() : Exception("Something answered at that address, but it is not a Collector.");

public sealed class BadAnswerException(string detail) : Exception(detail);

/// <summary>Reads one Collector. It never sends anything but the token.</summary>
public sealed class CollectorClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _token;

    public CollectorClient(Uri address, string token)
    {
        _token = token;
        _http = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(15) };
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

    /// <summary>Needs no token, so it tells a wrong address from a wrong token.</summary>
    public async Task<VersionInfo> GetVersionAsync(CancellationToken ct)
    {
        using var response = await _http.GetAsync("/version", ct);
        if (!response.IsSuccessStatusCode) throw new NotACollectorException();
        try
        {
            return await response.Content.ReadFromJsonAsync<VersionInfo>(CollectorJson.Options, ct) is { CollectorVersion: not null } version ? version : throw new NotACollectorException();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException) { throw new NotACollectorException(); }
    }

    public Task<StatusInfo> GetStatusAsync(CancellationToken ct) => GetAsync<StatusInfo>("/api/status", ct);

    /// <summary>Every deal of at least this profit (in copper) and return, however uncertain.</summary>
    public Task<Opportunities> GetOpportunitiesAsync(long minProfit, decimal minReturn, CancellationToken ct) =>
        GetAsync<Opportunities>(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/api/opportunities?minConfidence=Low&limit=1000&minProfit={minProfit}&minReturn={minReturn}"), ct);

    /// <summary>The newest price of everything listed in a house.</summary>
    public Task<IReadOnlyList<ItemPrice>> GetItemsAsync(int house, CancellationToken ct) => GetAsync<IReadOnlyList<ItemPrice>>($"/api/houses/{house}/items", ct);

    /// <summary>One point for each hour the item was listed, oldest first.</summary>
    public Task<IReadOnlyList<HistoryPoint>> GetHistoryAsync(int house, ItemKey item, CancellationToken ct) => GetAsync<IReadOnlyList<HistoryPoint>>(ItemPath(house, item, "history"), ct);
    public Task<ItemSales> GetSalesAsync(int house, ItemKey item, CancellationToken ct) => GetAsync<ItemSales>(ItemPath(house, item, "sales"), ct);
    public Task<ItemDepth> GetDepthAsync(int house, ItemKey item, CancellationToken ct) => GetAsync<ItemDepth>(ItemPath(house, item, "depth"), ct);
    private static string ItemPath(int house, ItemKey item, string part) => $"/api/houses/{house}/items/{item.ItemId}/{part}?variant={Uri.EscapeDataString(item.Variant)}";

    /// <summary>Opens the live connection. <paramref name="closed"/> is called if it drops.</summary>
    public async Task<IAsyncDisposable> ListenAsync(Action<LiveUpdate> update, Action closed, CancellationToken ct)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_http.BaseAddress!, "/api/live"), o => o.AccessTokenProvider = () => Task.FromResult<string?>(_token))
            .AddJsonProtocol(o => CollectorJson.Configure(o.PayloadSerializerOptions)).Build();
        hub.On("update", update);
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

    private async Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new WrongTokenException();
        if (!response.IsSuccessStatusCode) throw new BadAnswerException($"It answered with error {(int)response.StatusCode}.");
        try { return await response.Content.ReadFromJsonAsync<T>(CollectorJson.Options, ct) ?? throw new BadAnswerException("Its answer was empty."); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { throw new BadAnswerException("Its answer couldn't be read."); }
    }

    public void Dispose() => _http.Dispose();
}
