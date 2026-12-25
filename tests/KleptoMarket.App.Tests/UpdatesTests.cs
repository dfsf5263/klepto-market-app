using KleptoMarket.App.Collector;
using KleptoMarket.App.Shell;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Tests;

public sealed class UpdatesTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2030, 1, 2, 17, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class PretendUpdates : IAppUpdates
    {
        public bool Installed { get; init; } = true;
        public string? Newer { get; set; }
        public bool Offline { get; set; }
        public int Checks { get; private set; }
        public bool Installing { get; private set; }
        public Task<string?> DownloadNewerAsync()
        {
            Checks++;
            return Offline ? throw new HttpRequestException("offline") : Task.FromResult(Newer);
        }
        public void InstallAfterExit() => Installing = true;
    }

    private static readonly VersionInfo Same = new(Compatibility.BuiltFor.ToString(), Compatibility.DataVersion, CollectorHealth.Ok);
    private readonly Clock _clock = new();
    private readonly PretendUpdates _source = new();

    [Fact]
    public async Task Looks_at_startup_and_then_daily()
    {
        var updates = new UpdatesViewModel(_source, _clock);
        await updates.UpdateAsync(null);
        await updates.UpdateAsync(Same);
        Assert.Equal((1, "Up to date. Checked at 5:00 PM."), (_source.Checks, updates.Status));
        _clock.Now += TimeSpan.FromHours(23);
        await updates.UpdateAsync(Same);
        Assert.Equal(1, _source.Checks);
        _clock.Now += TimeSpan.FromHours(1);
        await updates.UpdateAsync(Same);
        Assert.Equal(2, _source.Checks);
    }

    [Fact]
    public async Task A_newer_collector_makes_it_look_at_once_but_only_once()
    {
        var updates = new UpdatesViewModel(_source, _clock);
        await updates.UpdateAsync(Same);
        await updates.UpdateAsync(Same with { CollectorVersion = "99.0.0" });
        await updates.UpdateAsync(Same with { CollectorVersion = "99.0.0" });
        Assert.Equal((2, "There is no update for Collector 99.0.0 yet. This version still works."), (_source.Checks, updates.Status));
        await updates.UpdateAsync(new VersionInfo("99.1.0", Compatibility.DataVersion + 1, CollectorHealth.Ok));
        Assert.Contains("needed to show deals again", updates.Status);
        _clock.Now += TimeSpan.FromHours(1); // it matters more now, so it looks hourly
        await updates.UpdateAsync(new VersionInfo("99.1.0", Compatibility.DataVersion + 1, CollectorHealth.Ok));
        Assert.Equal(4, _source.Checks);
    }

    [Fact]
    public async Task A_ready_update_waits_for_the_button()
    {
        _source.Newer = "9.9.9";
        var updates = new UpdatesViewModel(_source, _clock);
        var closing = false;
        updates.CloseRequested += () => closing = true;
        updates.RestartCommand.Execute(null);
        Assert.False(closing); // nothing to install yet
        await updates.UpdateAsync(Same);
        Assert.Equal(("9.9.9", false), (updates.Ready, _source.Installing));
        updates.RestartCommand.Execute(null);
        Assert.True(closing && _source.Installing);
    }

    [Fact]
    public async Task Being_offline_is_tried_again_within_the_hour()
    {
        _source.Offline = true;
        var updates = new UpdatesViewModel(_source, _clock);
        await updates.UpdateAsync(null);
        Assert.StartsWith("Couldn't look", updates.Status);
        _source.Offline = false;
        _clock.Now += TimeSpan.FromHours(1);
        await updates.UpdateAsync(null);
        Assert.StartsWith("Up to date", updates.Status);
    }

    [Fact]
    public async Task A_test_copy_never_looks()
    {
        var source = new PretendUpdates { Installed = false };
        var updates = new UpdatesViewModel(source, _clock);
        await updates.UpdateAsync(Same with { CollectorVersion = "99.0.0" });
        Assert.Equal((0, false), (source.Checks, updates.CheckCommand.CanExecute(null)));
    }
}
