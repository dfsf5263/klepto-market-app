using KleptoMarket.App.Collector;
using KleptoMarket.App.Game;
using KleptoMarket.App.Settings;
using KleptoMarket.App.ViewModels;
using Xunit;

namespace KleptoMarket.App.Tests;

public sealed class GameFinderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("klepto-app-test").FullName;
    private string At(params string[] parts) => Path.Combine([_root, .. parts]);

    /// <summary>A made-up WoW. No product means the game's own note is missing.</summary>
    private string Wow(string folder, string? product)
    {
        var game = Directory.CreateDirectory(At(folder.Split('/'))).FullName;
        Directory.CreateDirectory(Path.Combine(game, "Interface", "AddOns"));
        File.WriteAllText(Path.Combine(game, "Wow.exe"), "");
        if (product is not null) File.WriteAllText(Path.Combine(game, ".flavor.info"), $"Product Flavor!STRING:0\n{product}\n");
        return game;
    }

    [Fact]
    public void Any_folder_in_or_around_the_game_will_do()
    {
        var game = Wow("My Games/World of Warcraft/_forever_", "wowf");
        var retail = Wow("My Games/World of Warcraft/_retail_", "wow");
        string[] chosen = [game, game + "\\", $"\"{game}\"", At("My Games", "World of Warcraft"), At("My Games"), Path.Combine(game, "Interface", "AddOns"), retail];
        Assert.All(chosen, folder => Assert.Equal((FolderKind.Forever, game), GameFinder.Check(folder)));
    }

    [Fact]
    public void The_games_own_note_decides_and_the_name_only_without_it()
    {
        var renamed = Wow("Forever copy", "wowf");
        Assert.Equal(renamed, GameFinder.Check(renamed).Game);
        Assert.Equal(FolderKind.OtherWow, GameFinder.Check(Wow("a/_forever_", "wow_classic")).Kind);
        Assert.Equal(FolderKind.Forever, GameFinder.Check(Wow("b/_forever_", null)).Kind);
    }

    [Fact]
    public void Other_WoWs_and_other_folders_are_told_apart()
    {
        var retail = Wow("World of Warcraft/_retail_", "wow");
        Assert.All([retail, At("World of Warcraft"), _root], folder => Assert.Equal((FolderKind.OtherWow, null), GameFinder.Check(folder)));
        Assert.All(["", null, "_forever_", "C:\\nowhere at all", "C:\\"], folder => Assert.Null(GameFinder.Check(folder).Game));
        Assert.Equal(FolderKind.NotWow, GameFinder.Check("C:\\nowhere at all").Kind);
    }

    [Fact]
    public void The_first_place_that_has_it_wins()
    {
        var game = Wow("Custom/WoW/_forever_", "wowf");
        Assert.Equal(game, GameFinder.First([null, "", "C:\\nowhere at all", At("Custom", "WoW"), "C:\\"]));
        Assert.Null(GameFinder.First([null]));
    }

    private MainViewModel App(Func<string?>? find = null, Func<string?>? running = null) =>
        new(new SettingsStore(At("settings")), new CollectorConnection(TimeProvider.System), TimeProvider.System, work => work(), null, null, find, running);

    [Fact]
    public async Task A_wrong_choice_is_explained_and_changes_nothing()
    {
        var game = Wow("One/_forever_", "wowf");
        var retail = Wow("Two/_retail_", "wow");
        await using (var main = App())
        {
            Assert.Equal((false, ""), (main.Addon.IsFound, main.Addon.Folder));
            Assert.Contains("wasn't found", main.Addon.FolderProblem);
            main.Addon.Choose(retail);
            Assert.Equal("That is WoW, but not Forever. Choose the folder that has _forever_ in it.", main.Addon.FolderProblem);
            main.Addon.Choose(At("One"));
            Assert.Equal((true, game, ""), (main.Addon.IsFound, main.Addon.Folder, main.Addon.FolderProblem));
            main.Addon.Choose(retail);
            Assert.EndsWith("Still using the one above.", main.Addon.FolderProblem);
            main.Addon.Choose("C:\\nowhere at all");
            Assert.StartsWith("WoW Forever isn't in the folder you chose.", main.Addon.FolderProblem);
            Assert.Equal((true, game), (main.Addon.IsFound, main.Addon.Folder));
        }
        await using var again = App(() => throw new InvalidOperationException("The saved folder still works, so there is no need to look."));
        Assert.Equal(game, again.Addon.Folder);
    }

    [Fact]
    public async Task A_game_that_moved_is_found_again()
    {
        var old = Wow("Old/_forever_", "wowf");
        await using (var main = App()) main.Addon.Choose(old);
        Directory.Move(At("Old"), At("New"));
        await using var again = App(() => At("New", "_forever_"));
        Assert.Equal((true, At("New", "_forever_")), (again.Addon.IsFound, again.Addon.Folder));
    }

    [Fact]
    public async Task Starting_the_game_is_enough_to_find_it()
    {
        var game = Wow("Somewhere/Else/_forever_", "wowf");
        string? started = null;
        var looks = 0;
        await using var main = App(null, () => { looks++; return started; });
        var now = DateTimeOffset.UtcNow.AddMinutes(1);
        await main.Addon.UpdateAsync(new Link(LinkState.NotSetUp, now), now);
        Assert.False(main.Addon.IsFound);
        started = game;
        await main.Addon.UpdateAsync(new Link(LinkState.NotSetUp, now), now.AddSeconds(6));
        Assert.Equal((true, game, game), (main.Addon.IsFound, main.Addon.Folder, main.Settings.GameFolder));
        var before = looks;
        await main.Addon.UpdateAsync(new Link(LinkState.NotSetUp, now), now.AddSeconds(20));
        Assert.Equal(before, looks); // found, so it stops looking
    }

    [Fact]
    public void Looking_on_this_PC_never_fails() => Assert.True(GameFinder.Find() is null or { Length: > 0 });

    public void Dispose() => Directory.Delete(_root, true);
}
