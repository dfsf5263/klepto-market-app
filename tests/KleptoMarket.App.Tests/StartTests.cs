using System.IO.Compression;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Game;
using KleptoMarket.App.Settings;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Tests;

/// <summary>From a new install to a connected app.</summary>
public sealed class StartTests : IAsyncDisposable
{
    private static readonly ConnectAnswer Pending = new(ConnectState.Pending), Waiting = new(ConnectState.Waiting), Ready = new(ConnectState.Ready, PretendCollector.Token);
    private readonly string _root = Directory.CreateTempSubdirectory("klepto-app-test").FullName;
    private readonly List<Uri> _opened = [];
    private PretendCollector _site = null!;
    private MainViewModel _main = null!;
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    private sealed class Releases : IAddonReleases
    {
        public Task<string> NewestVersionAsync() => Task.FromResult("0.5.1");
        public Task<byte[]> DownloadAsync()
        {
            var bytes = new MemoryStream();
            using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create))
                using (var file = new StreamWriter(zip.CreateEntry("KleptoMarket/KleptoMarket.toc").Open())) file.Write("## Version: 0.5.1\n");
            return Task.FromResult(bytes.ToArray());
        }
    }

    private async Task OpenAsync(ConnectAnswer? answer)
    {
        _site = await PretendCollector.StartAsync();
        _site.Connect = answer is null ? null : _ => answer;
        var game = Directory.CreateDirectory(Path.Combine(_root, "_forever_")).FullName;
        await File.WriteAllTextAsync(Path.Combine(game, "Wow.exe"), "", TestContext.Current.CancellationToken);
        _main = NewApp();
    }

    // Its own clock doesn't tick here, so each test decides when it asks.
    private MainViewModel NewApp() => new(new SettingsStore(Path.Combine(_root, "settings")), new CollectorConnection(TimeProvider.System), TimeProvider.System, _ => { }, null, new Releases(), () => Path.Combine(_root, "_forever_"), null, _site.Address, _opened.Add);

    private Task LaterAsync(double seconds = 20) => _main.Start.UpdateAsync(_now += TimeSpan.FromSeconds(seconds));
    private Task ConnectAsync() => _main.Start.ConnectCommand.ExecuteAsync(null);

    [Fact]
    public void Both_sides_work_out_the_same_code_and_number()
    {
        // The website's tests have the same three.
        var request = new ConnectRequest("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8");
        Assert.Equal(("6oZqdX5MOLq_qBJ8vppAnT4fk6AP8UiP9zX8-Rev_9A", "77 25"), (request.Code, request.Number));
        Assert.Equal(43, ConnectRequest.New().Secret.Length);
        Assert.NotEqual(ConnectRequest.New().Secret, ConnectRequest.New().Secret);
    }

    [Fact]
    public async Task A_new_member_connects_and_adds_the_addon()
    {
        await OpenAsync(Pending);
        Assert.Equal((Screen.Start, StartStep.Welcome, false), (_main.Screen, _main.Start.Step, _main.HasKey));
        await ConnectAsync();
        Assert.Equal(StartStep.Allow, _main.Start.Step);
        Assert.Matches("^[0-9]{2} [0-9]{2}$", _main.Start.Number);
        string? secret = null;
        _site.Connect = s => { secret = s; return Pending; };
        await LaterAsync();
        Assert.Equal("/connect?app=" + new ConnectRequest(secret!).Code, Assert.Single(_opened).PathAndQuery);
        Assert.DoesNotContain(secret!, _opened[0].AbsoluteUri);
        Assert.Equal(StartStep.Allow, _main.Start.Step);

        _site.Connect = _ => Ready;
        await LaterAsync();
        Assert.Equal((true, Screen.Start, StartStep.Addon), (_main.HasKey, _main.Screen, _main.Start.Step));
        Assert.Equal(PretendCollector.Token, SettingsStore.Unprotect(_main.Settings.ProtectedToken));
        await _main.Addon.InstallCommand.ExecuteAsync(null);
        Assert.True(_main.Addon.IsInstalled);
        Assert.Contains("close it and start it again", _main.Addon.Status);
        Assert.Equal(Screen.Start, _main.Screen); // so that can be read
        _main.Start.FinishCommand.Execute(null);
        Assert.Equal(Screen.Opportunities, _main.Screen);

        var asked = _site.ConnectAsked;
        await LaterAsync();
        Assert.Equal(asked, _site.ConnectAsked);
        await using var again = NewApp();
        Assert.Equal(Screen.Opportunities, again.Screen); // no welcome the next time
    }

    [Fact]
    public async Task Waiting_for_approval_outlasts_a_restart()
    {
        await OpenAsync(Pending);
        await ConnectAsync();
        _site.Connect = _ => Waiting;
        await LaterAsync();
        Assert.Equal((StartStep.Waiting, "Waiting for approval"), (_main.Start.Step, _main.Headline.Title));
        await LaterAsync(3600); // well past the time to click Allow
        Assert.Equal(StartStep.Waiting, _main.Start.Step);
        var number = _main.Start.Number;
        await _main.DisposeAsync();

        string? secret = null;
        _site.Connect = s => { secret = s; return Waiting; };
        _main = NewApp();
        Assert.Equal((Screen.Start, StartStep.Waiting, number), (_main.Screen, _main.Start.Step, _main.Start.Number));
        await LaterAsync();
        Assert.DoesNotContain(secret!, await File.ReadAllTextAsync(Path.Combine(_root, "settings", "settings.json"), TestContext.Current.CancellationToken));
        _site.Connect = _ => Ready;
        await LaterAsync();
        Assert.Equal((true, StartStep.Addon, null), (_main.HasKey, _main.Start.Step, _main.Settings.ProtectedRequest));
    }

    [Theory]
    [InlineData(ConnectState.Cancelled, "clicked Cancel")]
    [InlineData(ConnectState.Refused, "can't use Klepto Market")]
    [InlineData(ConnectState.Used, "Connect again")]
    public async Task Every_other_answer_is_explained(ConnectState state, string words)
    {
        await OpenAsync(Pending);
        await ConnectAsync();
        _site.Connect = _ => new(state);
        await LaterAsync();
        Assert.Equal((StartStep.Welcome, false), (_main.Start.Step, _main.Start.InProgress));
        Assert.Contains(words, _main.Start.Problem);
        _site.Connect = _ => Pending;
        await ConnectAsync();
        Assert.Equal((StartStep.Allow, ""), (_main.Start.Step, _main.Start.Problem));
        Assert.NotEqual(_opened[0], _opened[1]);
    }

    [Fact]
    public async Task A_request_ends_when_nobody_answers_or_the_website_forgets_it()
    {
        await OpenAsync(Pending);
        await ConnectAsync();
        await LaterAsync(14 * 60);
        Assert.Equal(StartStep.Allow, _main.Start.Step);
        await LaterAsync(2 * 60);
        Assert.Contains("within 15 minutes", _main.Start.Problem);

        _now = DateTimeOffset.UtcNow;
        await ConnectAsync();
        _site.Connect = _ => Waiting;
        await LaterAsync();
        _site.Connect = _ => Pending;
        await LaterAsync();
        Assert.Contains("no longer has your request", _main.Start.Problem);
        Assert.Null(_main.Settings.ProtectedRequest);
    }

    [Fact]
    public async Task An_older_website_leads_to_pasting_a_key()
    {
        await OpenAsync(null);
        await ConnectAsync();
        Assert.Empty(_opened);
        Assert.Equal((Screen.Settings, "Make a key on the website, copy it, and paste it here."), (_main.Screen, _main.SettingsScreen.KeyResult));
    }

    [Fact]
    public async Task While_the_website_is_away_it_keeps_trying()
    {
        await OpenAsync(Pending);
        _site.ConnectFails = true;
        await ConnectAsync();
        Assert.Equal((StartStep.Welcome, 0), (_main.Start.Step, _opened.Count));
        Assert.Contains("check your internet", _main.Start.Problem, StringComparison.OrdinalIgnoreCase);
        _site.ConnectFails = false;
        await ConnectAsync();
        _site.ConnectFails = true;
        await LaterAsync();
        Assert.Equal((StartStep.Allow, true), (_main.Start.Step, _main.Start.Problem.EndsWith("Still trying.", StringComparison.Ordinal)));
        _site.ConnectFails = false;
        await LaterAsync();
        Assert.Equal("", _main.Start.Problem);
    }

    [Fact]
    public async Task A_key_that_was_on_its_way_is_kept_after_cancel()
    {
        await OpenAsync(Pending);
        await ConnectAsync();
        using var arrived = new SemaphoreSlim(0);
        using var go = new SemaphoreSlim(0);
        _site.Connect = _ => { arrived.Release(); go.Wait(); return Ready; };
        var asking = LaterAsync();
        await arrived.WaitAsync(TestContext.Current.CancellationToken);
        _main.Start.CancelCommand.Execute(null);
        go.Release();
        await asking;
        Assert.True(_main.HasKey); // making it has already stopped any key from before
    }

    [Fact]
    public async Task Without_a_key_the_other_screens_say_how_to_connect()
    {
        await OpenAsync(Pending);
        Assert.Equal((false, null), (_main.NeedsKey, _main.ConnectText));
        foreach (var screen in new[] { Screen.Opportunities, Screen.Items, Screen.Favorites, Screen.Trades, Screen.Monitor })
        {
            _main.GoCommand.Execute(screen);
            Assert.Equal((true, "Connect with Discord"), (_main.NeedsKey, _main.ConnectText));
        }
        _main.Start.HaveKeyCommand.Execute(null);
        Assert.Equal((Screen.Settings, false), (_main.Screen, _main.NeedsKey));

        await ConnectAsync();
        _main.GoCommand.Execute(Screen.Trades);
        Assert.Equal("Back to connecting", _main.ConnectText);
        await ConnectAsync();
        Assert.Equal((Screen.Start, 1), (_main.Screen, _opened.Count)); // the same request
    }

    [Fact]
    public async Task A_key_that_stopped_working_can_be_replaced_with_one_click()
    {
        await OpenAsync(Pending);
        await _main.SaveKeyAsync("km_old");
        for (var i = 0; i < 200 && _main.Headline.Title != "Your app key wasn't accepted"; i++) { await Task.Delay(25, TestContext.Current.CancellationToken); _main.Refresh(); }
        _main.GoCommand.Execute(Screen.Trades);
        Assert.Equal((false, "Connect again"), (_main.NeedsKey, _main.ConnectText));
        await ConnectAsync();
        _site.Connect = _ => Ready;
        await LaterAsync();
        Assert.Equal(PretendCollector.Token, SettingsStore.Unprotect(_main.Settings.ProtectedToken));
    }

    public async ValueTask DisposeAsync()
    {
        if (_main is not null) await _main.DisposeAsync();
        if (_site is not null) await _site.DisposeAsync();
        Directory.Delete(_root, true);
    }
}
