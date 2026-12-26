using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;
using KleptoMarket.App.Shell;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Tests;

public sealed class ScreenTests
{
    private static readonly DateTimeOffset Taken = new(2030, 1, 2, 17, 16, 0, TimeSpan.Zero);
    private static LiveUpdate Live(bool working = false) => new("0.4.0", 1, working, new Dictionary<int, DateTimeOffset> { [1] = Taken, [2] = Taken.AddMinutes(1) }, Taken);
    private static Link Connected(LiveUpdate? live) => new(LinkState.Connected, Taken, new VersionInfo("0.4.0", 1, CollectorHealth.Ok), live, Samples.Read<StatusInfo>("status") with { DatabaseError = null, SalesError = null, OpportunityError = null });
    private static Headline At(Link link, int minutes) => Headline.For(link, Taken.AddMinutes(minutes), TimeZoneInfo.Utc);

    [Fact]
    public void Headline_tells_the_age_and_when_more_is_due()
    {
        Assert.Equal(new Headline(Mood.Quiet, false, "Prices from 5:16 PM", "Next data in about 38 min"), At(Connected(Live()), 22));
        Assert.Equal("Next data any minute now", At(Connected(Live()), 70).Detail);
        Assert.Equal(Mood.Quiet, At(Connected(Live()), 80).Mood);
        Assert.Equal((Mood.Problem, "New data is late"), (At(Connected(Live()), 81).Mood, At(Connected(Live()), 81).Title));
        Assert.Contains("2 Jan, 5:16 PM", At(Connected(Live()), 24 * 60).Detail);
        Assert.Equal("Waiting for the first data.", At(Connected(null), 0).Detail);
    }

    [Fact]
    public void Headline_shows_work_and_problems()
    {
        Assert.True(At(Connected(Live(working: true)), 60).Working);
        var link = Connected(Live());
        Assert.Equal("The database is away", At(link with { Status = link.Status! with { DatabaseError = "x" } }, 5).Title);
        Assert.Equal("The Collector hit a problem", At(link with { Status = link.Status! with { SalesError = "x" } }, 5).Title);
        var lost = At(link with { State = LinkState.Unreachable, Since = Taken.AddMinutes(4) }, 5);
        Assert.Equal((Mood.Problem, "Since 5:20 PM. Still trying. Showing data from 5:16 PM."), (lost.Mood, lost.Detail));
    }

    [Theory]
    [InlineData("0.13.0", 1, Fit.Good)]
    [InlineData("0.13.1", 1, Fit.CollectorNewer)]
    [InlineData("0.14.0", 1, Fit.CollectorNewer)]
    [InlineData("0.9.0", 1, Fit.CollectorOlder)]
    [InlineData("0.13.0", 2, Fit.AppTooOld)]
    [InlineData("0.3.0", 0, Fit.CollectorTooOld)]
    public void Versions_are_compared(string version, int data, Fit expected) => Assert.Equal(expected, Compatibility.Check(new VersionInfo(version, data, CollectorHealth.Ok)));

    [Fact]
    public void Samples_can_be_read_and_shown()
    {
        Assert.Equal(CollectorHealth.Ok, Samples.Read<VersionInfo>("version").Status);
        var status = Samples.Read<StatusInfo>("status");
        var monitor = new MonitorViewModel();
        monitor.Show(new Link(LinkState.Connected, Taken, Samples.Read<VersionInfo>("version"), Samples.Read<LiveUpdate>("live"), status), Taken, TimeZoneInfo.Utc);
        Assert.Equal(status.OnDisk.Select(h => h.Name), monitor.Houses.Select(h => h.Name));
        Assert.NotEqual("-", monitor.Houses[0].Auctions);
        Assert.Equal("-", monitor.Houses[1].Auctions); // this house has no data yet

        // While the database is away there is still something to show.
        monitor.Show(new Link(LinkState.Connected, Taken, Status: status with { Stored = null, DatabaseError = "away" }), Taken, TimeZoneInfo.Utc);
        Assert.All(monitor.Houses, h => Assert.Equal("-", h.Auctions));
        Assert.Contains("Database: away", monitor.Problems);
    }

    [Theory]
    [InlineData("server:8080", "http://server:8080/")]
    [InlineData(" http://server:8080/api ", "http://server:8080/")]
    [InlineData("https://example.com", "https://example.com/")]
    [InlineData("", null)]
    [InlineData("ftp://server", null)]
    [InlineData("two words", null)]
    public void Addresses_are_tidied(string typed, string? expected) => Assert.Equal(expected, CollectorClient.ParseAddress(typed)?.ToString());

    [Fact]
    public async Task Settings_survive_and_never_hold_the_plain_token()
    {
        var folder = Directory.CreateTempSubdirectory("klepto-app-test").FullName;
        try
        {
            var store = new SettingsStore(folder);
            Assert.Equal(new AppSettings(), store.Load());
            store.Save(new AppSettings { Server = "http://server:8080", ProtectedToken = SettingsStore.Protect("secret-token"), Animate = false });
            Assert.Equal("secret-token", SettingsStore.Unprotect(store.Load().ProtectedToken));
            var file = Path.Combine(folder, "settings.json");
            Assert.DoesNotContain("secret-token", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));

            await File.WriteAllTextAsync(file, "{ broken", TestContext.Current.CancellationToken);
            Assert.Equal(new AppSettings(), store.Load());
            Assert.Null(SettingsStore.Unprotect("not from this PC"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Each_launch_of_the_game_is_noticed_once()
    {
        var running = false;
        var game = new GameWatch(() => running);
        Assert.False(game.JustLaunched());
        running = true;
        Assert.True(game.JustLaunched());
        Assert.False(game.JustLaunched());
        running = false;
        Assert.False(game.JustLaunched());
        running = true;
        Assert.True(game.JustLaunched());
    }

    [Fact]
    public void Startup_choices_follow_each_other()
    {
        var off = StartChoices.From(null, false);
        Assert.Null(off.Option);
        var game = off.SetWithGame(true);
        Assert.Equal((new StartChoices(true, true, true), "--waiting"), (game, game.Option)); // waits quietly for the game
        Assert.Equal((false, false, null), (game.SetWithWindows(false).WithWindows, game.SetWithWindows(false).WithGame, game.SetWithWindows(false).Option));
        Assert.Equal((true, false), (game.SetWithGame(false).WithWindows, game.SetWithGame(false).WithGame));

        var window = off.SetWithWindows(true);
        Assert.Equal((false, "--background"), (window.WithGame, window.Option));
        Assert.Equal("--background", window.SetWithGame(true).Option); // someone who wants the window at sign-in keeps it
        Assert.Equal(game, StartChoices.From("--waiting", true)); // as 0.7.0 saved it
        Assert.Equal(new StartChoices(true, false, true), StartChoices.From("--background", true));
    }

    [Fact]
    public async Task Gold_stays_until_it_is_dismissed()
    {
        var folder = Directory.CreateTempSubdirectory("klepto-app-test").FullName;
        try
        {
            await using var main = new MainViewModel(new SettingsStore(folder), new CollectorConnection(TimeProvider.System), TimeProvider.System, work => work());
            Assert.Equal((Screen.Settings, Glow.Grey), (main.Screen, main.Glow)); // nothing set up yet
            main.PreviewWorking();
            Assert.Equal(Glow.Blue, main.Glow);
            main.Alert("A deal");
            Assert.Equal((Glow.Gold, true), (main.Glow, main.Headline.Working));
            main.DismissAlertCommand.Execute(null);
            Assert.Equal((Glow.Blue, null), (main.Glow, main.AlertText));
        }
        finally { Directory.Delete(folder, true); }
    }
}
