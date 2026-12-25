using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Shell;

namespace KleptoMarket.App.ViewModels;

/// <summary>
/// Looks for a new version of this app at startup, once a day, and at once when the Collector turns out to be newer than the one
/// this app is made for. It downloads quietly and never restarts by itself.
/// </summary>
public sealed partial class UpdatesViewModel : ObservableObject
{
    private static readonly TimeSpan Usually = TimeSpan.FromDays(1), Sooner = TimeSpan.FromHours(1);
    private readonly IAppUpdates? _updates;
    private readonly TimeProvider _time;
    private DateTimeOffset _next;
    private VersionInfo? _newer, _askedFor;

    /// <summary>Closes the app properly, so the update can be installed.</summary>
    public event Action? CloseRequested;

    [ObservableProperty] public partial string Status { get; private set; } = "";
    /// <summary>The version waiting to be installed, if any.</summary>
    [ObservableProperty] public partial string? Ready { get; private set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(CheckCommand))] public partial bool CanCheck { get; private set; }

    public UpdatesViewModel(IAppUpdates? updates, TimeProvider time)
    {
        (_updates, _time) = (updates, time);
        CanCheck = updates?.Installed == true;
        if (!CanCheck) Status = "This is a test copy, so it doesn't update itself.";
    }

    /// <summary>Safe to call as often as you like.</summary>
    public async Task UpdateAsync(VersionInfo? collector)
    {
        _newer = collector is not null && Compatibility.Check(collector) is Fit.CollectorNewer or Fit.AppTooOld ? collector : null;
        var collectorChanged = _newer is not null && _newer.CollectorVersion != _askedFor?.CollectorVersion;
        if (CanCheck && Ready is null && (_time.GetUtcNow() >= _next || collectorChanged)) await CheckAsync();
    }

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task CheckAsync()
    {
        CanCheck = false;
        _askedFor = _newer;
        Status = "Looking for an update...";
        var now = _time.GetUtcNow();
        try
        {
            Ready = await _updates!.DownloadNewerAsync() ?? Ready;
            var tooOld = _newer is not null && Compatibility.Check(_newer) == Fit.AppTooOld;
            _next = now + (tooOld ? Sooner : Usually);
            Status = Ready is not null ? $"Version {Ready} is ready. Restart the app to install it."
                : tooOld ? $"There is no update for Collector {_newer!.CollectorVersion} yet. It is needed to show deals again."
                : _newer is not null ? $"There is no update for Collector {_newer.CollectorVersion} yet. This version still works."
                : $"Up to date. Checked at {Headline.Clock(now, now, _time.LocalTimeZone)}.";
        }
        catch (Exception) // offline, or GitHub is busy: nothing the user has to act on
        {
            _next = now + Sooner;
            Status = "Couldn't look for an update. It will try again within the hour.";
        }
        finally { CanCheck = true; }
    }

    [RelayCommand]
    private void Restart()
    {
        if (Ready is null) return;
        _updates!.InstallAfterExit();
        CloseRequested?.Invoke();
    }
}
