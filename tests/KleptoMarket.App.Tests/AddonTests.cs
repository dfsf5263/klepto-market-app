using System.IO.Compression;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Game;
using KleptoMarket.App.Settings;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Tests;

public sealed class AddonTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2030, 1, 2, 17, 16, 0, TimeSpan.Zero);
    private readonly string _root = Directory.CreateTempSubdirectory("klepto-app-test").FullName;
    private readonly string _game;
    private readonly Releases _releases = new();
    private MainViewModel? _main;
    private PretendCollector? _server;

    public AddonTests()
    {
        _game = Path.Combine(_root, "World of Warcraft", "_forever_");
        Directory.CreateDirectory(_game);
        File.WriteAllText(Path.Combine(_game, "Wow.exe"), "");
    }

    private sealed class Releases : IAddonReleases
    {
        public string Version = "0.1.0";
        public int Downloads;
        public Task<string> NewestVersionAsync() => Task.FromResult(Version);
        public Task<byte[]> DownloadAsync() { Downloads++; return Task.FromResult(Zip(("KleptoMarket/KleptoMarket.toc", $"## Title: x\n## Version: {Version}\n"))); }
    }

    private static byte[] Zip(params (string Name, string Text)[] files)
    {
        var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create))
            foreach (var (name, text) in files)
                using (var file = new StreamWriter(zip.CreateEntry(name).Open())) file.Write(text);
        return bytes.ToArray();
    }

    private string DataFile => Path.Combine(_game, "Interface", "AddOns", "KleptoMarket_Data", "Data.lua");
    private MainViewModel Main => _main ??= new(new SettingsStore(Path.Combine(_root, "settings")), new CollectorConnection(TimeProvider.System), TimeProvider.System, work => work(), null, _releases, () => _game);

    private async Task ResultsAsync(int hour, bool working = false)
    {
        _server ??= await PretendCollector.StartAsync();
        _server.Items = Samples.Read<IReadOnlyList<ItemPrice>>("items");
        _server.Deals = Samples.Read<Opportunities>("opportunities");
        using var client = new CollectorClient(_server.Address, PretendCollector.Token);
        var (at, status) = (Start.AddHours(hour), Samples.Read<StatusInfo>("status"));
        var link = new Link(LinkState.Connected, at, null, new LiveUpdate("0.6.0", 1, working, status.OnDisk.ToDictionary(h => h.Id, _ => at.AddMinutes(-1)), at), status);
        await Main.Opportunities.UpdateAsync(link, client, at);
        await Main.Prices.UpdateAsync(link, client, at, [.. status.OnDisk.Select(h => h.Id)]);
        await Main.Addon.UpdateAsync(link, at);
    }

    [Fact]
    public async Task Nothing_is_written_until_it_is_installed()
    {
        Assert.Equal(_game, Main.Addon.Folder);
        Assert.Equal("Install the addon", Main.Addon.InstallText);
        await ResultsAsync(0);
        Assert.False(Directory.Exists(Path.Combine(_game, "Interface")));

        await Main.Addon.InstallCommand.ExecuteAsync(null);
        Assert.Contains("Installed version 0.1.0", Main.Addon.Status);
        Assert.True(Main.Addon.IsInstalled);
        await ResultsAsync(1, working: true);
        Assert.False(File.Exists(DataFile)); // still being worked out
        await ResultsAsync(1);
        Assert.Contains($"takenAt = {Start.AddMinutes(59).ToUnixTimeSeconds()},", File.ReadAllText(DataFile));
    }

    [Fact]
    public async Task A_new_favorite_reaches_the_game_without_waiting_for_new_prices()
    {
        await Main.Addon.InstallCommand.ExecuteAsync(null);
        await ResultsAsync(0);
        Assert.DoesNotContain("atOrBelow", File.ReadAllText(DataFile));
        Main.Settings = Main.Settings with { Favorites = [new Favorite(111, 900001, "", "Sample Flask", AtOrBelow: 8500)] };
        await ResultsAsync(0);
        Assert.Contains("name = \"Sample Flask\", atOrBelow = 8500 }", File.ReadAllText(DataFile));
    }

    [Fact]
    public async Task An_update_replaces_the_addon_and_keeps_the_prices()
    {
        await Main.Addon.InstallCommand.ExecuteAsync(null);
        await ResultsAsync(0);
        var prices = File.ReadAllText(DataFile);
        await Main.Addon.InstallCommand.ExecuteAsync(null);
        Assert.Equal((1, "Version 0.1.0 is installed and up to date."), (_releases.Downloads, Main.Addon.Status));
        _releases.Version = "0.10.0";
        await Main.Addon.InstallCommand.ExecuteAsync(null);
        Assert.Contains("Updated to version 0.10.0", Main.Addon.Status);
        Assert.Equal(prices, File.ReadAllText(DataFile));
    }

    [Fact]
    public async Task An_addon_from_elsewhere_gets_prices_but_is_left_alone()
    {
        var addon = Directory.CreateDirectory(Path.Combine(_game, "Interface", "AddOns", "KleptoMarket")).FullName;
        File.WriteAllText(Path.Combine(addon, "KleptoMarket.toc"), "## Version: 0.0.1\n");
        await ResultsAsync(0);
        Assert.Equal((0, false), (_releases.Downloads, Main.Addon.KeepUpdated));
        Assert.True(File.Exists(Path.ChangeExtension(Path.Combine(Path.GetDirectoryName(DataFile)!, "KleptoMarket_Data"), "toc")));

        Directory.Delete(Path.GetDirectoryName(DataFile)!, true);
        await ResultsAsync(1);
        Assert.True(File.Exists(DataFile));
        Main.Addon.KeepUpdated = true;
        await ResultsAsync(2);
        while (!Main.Addon.InstallCommand.CanExecute(null)) await Task.Delay(10, TestContext.Current.CancellationToken); // turning it on starts one by itself
        Assert.Equal(1, _releases.Downloads);
    }

    [Theory]
    [InlineData("KleptoMarket/../../evil.lua")]
    [InlineData("../evil.lua")]
    [InlineData("Auctionator/Auctionator.toc")]
    [InlineData("KleptoMarket_Data/Data.lua")]
    [InlineData("KleptoMarket/a\\..\\..\\evil.lua")]
    [InlineData("C:/evil.lua")]
    public void A_download_with_anything_else_in_it_is_refused(string name)
    {
        Assert.Throws<InvalidDataException>(() => AddonFolder.At(_game)!.Install(Zip(("KleptoMarket/KleptoMarket.toc", "x"), (name, "x"))));
        Assert.False(Directory.Exists(Path.Combine(_game, "Interface")));
    }

    [Fact]
    public void Either_folder_is_accepted()
    {
        Assert.Equal(_game, AddonFolder.At(_game + "\\")!.Game);
        Assert.Equal(_game, AddonFolder.At($"\"{Path.GetDirectoryName(_game)}\"")!.Game);
        Assert.Null(AddonFolder.At(_root));
        Assert.Null(AddonFolder.At("_forever_"));
        Assert.Null(AddonFolder.At(""));
        Main.Addon.Folder = "C:\\nowhere";
        Assert.False(Main.Addon.InstallCommand.CanExecute(null));
        Assert.Contains("Enter the folder", Main.Addon.Status);
    }

    [Fact]
    public void The_games_note_is_read()
    {
        var folder = AddonFolder.At(_game)!;
        Assert.Null(folder.ReadNote());
        var saved = Directory.CreateDirectory(Path.Combine(_game, "WTF", "Account", "SOMEONE", "SavedVariables")).FullName;
        File.WriteAllText(Path.Combine(saved, "KleptoMarket.lua"), "\nKleptoMarketDB = {\n[\"format\"] = 1,\n[\"version\"] = \"0.1.0\",\n[\"savedAt\"] = 1893604560,\n[\"pricesFrom\"] = 1893600960,\n}\n");
        Assert.Equal(new AddonNote("0.1.0", DateTimeOffset.FromUnixTimeSeconds(1893604560), DateTimeOffset.FromUnixTimeSeconds(1893600960)), folder.ReadNote());
        File.WriteAllText(Path.Combine(saved, "KleptoMarket.lua"), "KleptoMarketDB = {\n[\"savedAt\"] = 18936");
        Assert.Null(folder.ReadNote()); // cut short
    }

    [Fact]
    public void Saved_tables_are_understood()
    {
        var saved = LuaText.Read("A = {\n{ [\"name\"] = \"say \\\"hi\\\" \\\\ there\", [\"on\"] = true }, -- [1]\n{ 1, -2.5, nil }, -- [2]\n[7] = \"x\",\n}\nB = nil\nC = false\n");
        var a = Assert.IsType<Dictionary<string, object?>>(saved["A"]);
        Assert.Equal("say \"hi\" \\ there", ((Dictionary<string, object?>)a["1"]!)["name"]);
        Assert.Equal(-2.5, ((Dictionary<string, object?>)a["2"]!)["2"]);
        Assert.Equal(("x", null, false), (a["7"], saved["B"], saved["C"]));
        Assert.Throws<FormatException>(() => LuaText.Read("A = {"));
        Assert.Throws<FormatException>(() => LuaText.Read("A = " + new string('{', 5000)));
        Assert.Equal("\"a\\\"b\\\\c\\nd\"", LuaText.Quote("a\"b\\c\nd"));
    }

    /// <summary>The addon's repo keeps a copy of this file and tests against it.</summary>
    [Fact]
    public void The_file_for_the_addon_matches_its_sample()
    {
        var items = Samples.Read<IReadOnlyList<ItemPrice>>("items");
        var text = AddonData.Write([new(111, "Alliance", Start, items), new(117, "Blackwater", Start.AddSeconds(-10), [items[0]])], Samples.Read<Opportunities>("opportunities").Deals,
            [new(111, 900001, "", "Sample Flask", "Common", AtOrBelow: 8500), new(117, 900002, "12722", "Sample \"Quoted\" Helm of the Bear", AtOrAbove: 70000)], new Dictionary<string, int> { ["1893500000-123456"] = 12 }, Start.AddMinutes(2));
        var sample = Path.Combine(AppContext.BaseDirectory, "samples", "Data.lua");
        if (Environment.GetEnvironmentVariable("WRITE_SAMPLE") is { Length: > 0 } to) File.WriteAllText(to, text);
        else Assert.Equal(File.ReadAllText(sample).ReplaceLineEndings("\n"), text);
    }

    public async ValueTask DisposeAsync()
    {
        if (_main is not null) await _main.DisposeAsync();
        if (_server is not null) await _server.DisposeAsync();
        Directory.Delete(_root, true);
    }
}
