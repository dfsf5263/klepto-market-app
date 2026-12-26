using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Game;
using KleptoMarket.App.Settings;

namespace KleptoMarket.App.ViewModels;

/// <summary>
/// Installs the addon when asked and can keep it updated. Whoever installed it, this gives it the newest deals and prices, and reads what it saved.
/// Nothing is written to the game's folder until the addon is installed there.
/// </summary>
public sealed partial class AddonViewModel : ObservableObject
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(5), RetryAfter = TimeSpan.FromSeconds(20), Usually = TimeSpan.FromDays(1), Sooner = TimeSpan.FromHours(1);
    private readonly MainViewModel _main;
    private readonly IAddonReleases? _releases;
    private readonly TimeProvider _time;
    private AddonFolder? _folder;
    private object? _written;
    private IReadOnlyList<Favorite> _writtenFavorites = [];
    private object? _writtenReceived;
    private readonly Func<string?>? _running;
    private bool _writing;
    private DateTimeOffset _lookAt, _writeAt, _checkAt;

    /// <summary>The Forever folder in use, or the last one that was, when it is gone.</summary>
    [ObservableProperty] public partial string Folder { get; private set; } = "";
    [ObservableProperty] public partial bool IsFound { get; private set; }
    /// <summary>What is wrong with the folder, or with the one just chosen. Empty when nothing is.</summary>
    [ObservableProperty] public partial string FolderProblem { get; private set; } = "";
    [ObservableProperty] public partial bool IsInstalled { get; private set; }
    [ObservableProperty] public partial string Status { get; private set; } = "";
    [ObservableProperty] public partial string Sent { get; private set; } = "";
    [ObservableProperty] public partial string Heard { get; private set; } = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(InstallCommand))] public partial bool CanInstall { get; private set; }

    /// <summary>The Forever folder, or null when it isn't known.</summary>
    public string? Game => _folder?.Game;

    public IReadOnlyList<System.IO.FileInfo> SavedFiles() => _folder?.SavedFiles() ?? [];

    public bool KeepUpdated
    {
        get => _main.Settings.UpdateAddon;
        set
        {
            _main.Settings = _main.Settings with { UpdateAddon = value };
            OnPropertyChanged();
        }
    }

    public string InstallText => IsInstalled ? "Look for an addon update" : "Install the addon";
    partial void OnIsInstalledChanged(bool value) => OnPropertyChanged(nameof(InstallText));

    /// <summary><paramref name="find"/> looks for the game when no saved folder has it, and <paramref name="running"/> keeps looking for one that is started.</summary>
    public AddonViewModel(MainViewModel main, IAddonReleases? releases, Func<string?>? find, Func<string?>? running, TimeProvider time)
    {
        (_main, _releases, _running, _time) = (main, releases, running, time);
        var saved = main.Settings.GameFolder;
        UseFolder(AddonFolder.At(saved) ?? AddonFolder.At(find?.Invoke()), saved);
    }

    /// <summary>Uses the folder someone picked, if WoW Forever is in or around it. Otherwise says why not and keeps the one before.</summary>
    public void Choose(string folder)
    {
        var (kind, game) = GameFinder.Check(folder);
        if (game is not null)
        {
            Remember(game);
            return;
        }
        FolderProblem = (kind == FolderKind.OtherWow ? "That is WoW, but not Forever. Choose the folder that has _forever_ in it." : "WoW Forever isn't in the folder you chose.")
            + (IsFound ? " Still using the one above." : "");
    }

    private void Remember(string game)
    {
        UseFolder(new AddonFolder(game), null);
        _main.Settings = _main.Settings with { GameFolder = game };
    }

    /// <summary>Remembers where something was written, so uninstalling the app can take it away again.</summary>
    private void KnowFolder(AddonFolder folder)
    {
        if (_main.Settings.GameFolder != folder.Game) _main.Settings = _main.Settings with { GameFolder = folder.Game };
    }

    private void UseFolder(AddonFolder? found, string? gone)
    {
        _folder = found;
        (Folder, IsFound) = (found?.Game ?? gone ?? "", found is not null);
        FolderProblem = IsFound ? "" : "WoW Forever wasn't found. Browse to its folder, or start the game and the app will find it.";
        (_written, _writeAt, _lookAt) = (null, default, default);
        Look(_time.GetUtcNow());
        CanInstall = _folder is not null && _releases is not null;
        Status = _folder is null ? "" : IsInstalled ? $"Version {_folder.InstalledVersion()} is installed." : "Not installed yet.";
    }

    private void Look(DateTimeOffset now)
    {
        _lookAt = now + LookEvery;
        if (_folder is null && _running?.Invoke() is { } started)
        {
            Remember(started);
            return;
        }
        IsInstalled = _folder?.InstalledVersion() is not null;
        if (_folder?.HasData != true) _written = null; // removed, so write it again
        if (!IsInstalled) (Sent, Heard) = ("", "");
        else Heard = _folder!.ReadNote() is not { } note ? "Nothing from the game yet. It saves when you reload or log out."
            : $"Last heard from the game at {Clock(note.SavedAt, now)}" + (note.PricesFrom is { } from ? $", when it had prices from {Clock(from, now)}." : ", when it had no prices.");
    }

    private string Clock(DateTimeOffset at, DateTimeOffset now) => Headline.Clock(at, now, _time.LocalTimeZone);

    /// <summary>Every house's prices are needed while the addon is installed.</summary>
    public IEnumerable<int> HousesNeeded => IsInstalled ? _main.Prices.Houses.Select(h => h.Id) : [];

    /// <summary>Safe to call as often as you like.</summary>
    public async Task UpdateAsync(Link link, DateTimeOffset now)
    {
        if (now >= _lookAt) Look(now);
        if (!IsInstalled) return;
        await WriteAsync(link, now);
        if (KeepUpdated && CanInstall && now >= _checkAt) await InstallAsync();
    }

    /// <summary>Writes the file once every part of it belongs to the same results, and again when a favorite changes or trades arrive.</summary>
    private async Task WriteAsync(Link link, DateTimeOffset now)
    {
        if (_writing || now < _writeAt || link.Live is not { Working: false, ResultsAt: { } resultsAt } live || _main.Opportunities.Loaded is not { } loaded || loaded.ResultsAt != resultsAt) return;
        IReadOnlyList<Favorite> favorites = [.. _main.Settings.Favorites];
        var received = _main.Trades.Received;
        if (loaded.Equals(_written) && favorites.SequenceEqual(_writtenFavorites) && received == _writtenReceived) return;
        var houses = _main.Prices.Houses.Where(h => live.Snapshots.ContainsKey(h.Id)).ToList();
        if (houses.Count == 0 || houses.Any(h => _main.Prices.ResultsAt(h.Id) != resultsAt)) return;
        var folder = _folder!;
        var deals = _main.Opportunities.AllDeals;
        AddonHouse[] parts = [.. houses.Select(h => new AddonHouse(h.Id, h.Name, live.Snapshots[h.Id], _main.Prices.Items(h.Id)))];
        _writing = true;
        try
        {
            await Task.Run(() => folder.WriteData(AddonData.Write(parts, deals, favorites, received, now)));
            KnowFolder(folder);
            (_written, _writtenFavorites, _writtenReceived) = (loaded, favorites, received);
            Sent = $"The newest prices, from {Clock(parts.Min(p => p.TakenAt), now)}, are ready for the game.";
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            _writeAt = now + RetryAfter;
            Sent = $"The prices couldn't be written for the game. Trying again. {e.Message}";
        }
        finally { _writing = false; }
    }

    /// <summary>Installs the newest release, unless it is there already.</summary>
    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task InstallAsync()
    {
        var folder = _folder!;
        CanInstall = false;
        var now = _time.GetUtcNow();
        Status = "Looking for the newest version...";
        try
        {
            var (had, newest) = (folder.InstalledVersion(), await _releases!.NewestVersionAsync());
            if (Version.TryParse(newest, out var there) && (!Version.TryParse(had, out var here) || there > here))
            {
                var zip = await _releases.DownloadAsync();
                await Task.Run(() => folder.Install(zip));
                KnowFolder(folder);
                if (had is null) KeepUpdated = true;
                Status = had is null ? $"Installed version {newest}. If WoW is open, close it and start it again." : $"Updated to version {newest}. The game uses it after the next reload.";
            }
            else Status = $"Version {had} is installed and up to date.";
            _checkAt = now + Usually;
        }
        catch (Exception e)
        {
            _checkAt = now + Sooner;
            Status = e is UnauthorizedAccessException ? "Windows didn't allow writing to the game's folder." : e is System.IO.InvalidDataException ? e.Message
                : e is System.IO.IOException ? $"The addon couldn't be copied. {e.Message}" : "The addon's newest version couldn't be downloaded.";
        }
        finally { CanInstall = _folder is not null; }
        Look(now);
        _main.Refresh();
    }
}
