using System.Net.Http;

namespace KleptoMarket.App.Game;

public interface IAddonReleases
{
    Task<string> NewestVersionAsync();
    Task<byte[]> DownloadAsync();
}

/// <summary>The addon's releases on GitHub.</summary>
public sealed class AddonReleases : IAddonReleases
{
    private const string Newest = "https://github.com/dfsf5263/klepto-market-addon/releases/latest/download/";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = 10_000_000 };

    public async Task<string> NewestVersionAsync() => (await Http.GetStringAsync(Newest + "version.txt")).Trim();
    public Task<byte[]> DownloadAsync() => Http.GetByteArrayAsync(Newest + "KleptoMarket.zip");
}
