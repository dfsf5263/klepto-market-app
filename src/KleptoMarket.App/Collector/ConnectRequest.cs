using System.Buffers.Binary;
using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KleptoMarket.App.Collector;

public enum ConnectState { Pending, Waiting, Refused, Cancelled, Used, Ready }
public sealed record ConnectAnswer(ConnectState State, string? Key = null);
/// <summary>The website is there, but doesn't know how to do this.</summary>
public sealed class NotOfferedException() : Exception("The website can't connect the app this way.");

/// <summary>
/// Asks the website for an app key. The website's page only gets the code, which is the secret's fingerprint. Whoever is signed in allows it
/// there, and the key then goes to the app that knows the secret.
/// </summary>
public sealed class ConnectRequest(string secret)
{
    public static ConnectRequest New() => new(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32)));

    public string Secret { get; } = secret;
    public string Code { get; } = Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    /// <summary>The page shows the same four digits, so people can tell that it is about this app.</summary>
    public string Number
    {
        get
        {
            var number = BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(Code))) % 10000;
            return string.Create(CultureInfo.InvariantCulture, $"{number / 100:00} {number % 100:00}");
        }
    }

    public Uri Page(Uri site) => new(site, "/connect?app=" + Code);

    public async Task<ConnectAnswer> AskAsync(Uri site)
    {
        using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }) { BaseAddress = site, Timeout = TimeSpan.FromSeconds(15) };
        using var answer = await http.PostAsJsonAsync("/connect/key", new { secret = Secret });
        // A website without this sends strangers to its sign-in page.
        if (answer.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.Redirect) throw new NotOfferedException();
        answer.EnsureSuccessStatusCode();
        try { return await answer.Content.ReadFromJsonAsync<ConnectAnswer>(CollectorJson.Options) ?? throw new BadAnswerException("Its answer was empty."); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { throw new BadAnswerException("Its answer couldn't be read."); }
    }
}
