using Velopack;
using Velopack.Sources;

namespace KleptoMarket.App.Shell;

public interface IAppUpdates
{
    /// <summary>False for a copy that was built here instead of installed. Such a copy can't update itself.</summary>
    bool Installed { get; }

    /// <summary>Downloads the newest release if it is newer than this one, and returns its version.</summary>
    Task<string?> DownloadNewerAsync();

    /// <summary>Installs the download once this app has closed, then opens it again.</summary>
    void InstallAfterExit();
}

/// <summary>Updates come from this app's own releases on GitHub.</summary>
public sealed class AppUpdates : IAppUpdates
{
    private const string Releases = "https://github.com/dfsf5263/klepto-market-app";
    private readonly UpdateManager _manager = new(Source());
    private VelopackAsset? _downloaded;

    private static IUpdateSource Source()
    {
#if DEBUG
        // Lets an update be tried from a folder before anything is published.
        if (Environment.GetEnvironmentVariable("KLEPTOMARKET_UPDATES") is { Length: > 0 } folder) return new SimpleFileSource(new System.IO.DirectoryInfo(folder));
#endif
        return new GithubSource(Releases, null, false);
    }

    public bool Installed => _manager.IsInstalled;

    public async Task<string?> DownloadNewerAsync()
    {
        if (await _manager.CheckForUpdatesAsync() is not { } update) return null;
        await _manager.DownloadUpdatesAsync(update);
        _downloaded = update.TargetFullRelease;
        return _downloaded.Version.ToString();
    }

    public void InstallAfterExit()
    {
        if (_downloaded is not null) _manager.WaitExitThenApplyUpdates(_downloaded, silent: false, restart: true);
    }
}
