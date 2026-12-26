using KleptoMarket.App.Settings;

namespace KleptoMarket.App.Tests;

public sealed class LeftoversTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("klepto-app-test").FullName;

    private string Write(params string[] path)
    {
        var file = Path.Combine([_root, .. path]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");
        return file;
    }

    private string Game(params string[] path) => Write(["World of Warcraft", "_forever_", .. path]);

    [Fact]
    public void Uninstalling_takes_its_own_things_and_nothing_else()
    {
        Game("Wow.exe");
        string[] gone = [Game("Interface", "AddOns", "KleptoMarket", "KleptoMarket.toc"), Game("Interface", "AddOns", "KleptoMarket", "Art", "logo.tga"), Game("Interface", "AddOns", "KleptoMarket_Data", "KleptoMarket_Data.toc"), Write("settings", "browser", "Default", "Cookies")];
        string[] stay = [Game("Interface", "AddOns", "KleptoDisenchant", "KleptoDisenchant.toc"), Game("WTF", "Account", "A", "SavedVariables", "KleptoMarket.lua"), Write("other", "file.txt")];
        var settings = Path.Combine(_root, "settings");
        new SettingsStore(settings).Save(new AppSettings { GameFolder = Path.Combine(_root, "World of Warcraft", "_forever_") });

        Leftovers.Remove(settings);
        Assert.All(gone, f => Assert.False(File.Exists(f), f));
        Assert.False(Directory.Exists(settings));
        Assert.False(Directory.Exists(Path.Combine(_root, "World of Warcraft", "_forever_", "Interface", "AddOns", "KleptoMarket_Data")));
        Assert.All(stay, f => Assert.True(File.Exists(f), f));
        Leftovers.Remove(settings); // nothing left is fine
    }

    [Fact]
    public void Waits_for_a_file_that_is_still_in_use()
    {
        var file = Write("settings", "browser", "lock");
        var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        _ = Task.Run(async () => { await Task.Delay(600, TestContext.Current.CancellationToken); held.Dispose(); }, TestContext.Current.CancellationToken);
        Leftovers.Remove(Path.Combine(_root, "settings"));
        Assert.False(File.Exists(file));
    }

    public void Dispose() => Directory.Delete(_root, true);
}
