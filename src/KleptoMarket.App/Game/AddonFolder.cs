using System.IO;
using System.IO.Compression;
using System.Text;

namespace KleptoMarket.App.Game;

/// <summary>What the addon left behind on the last reload or logout.</summary>
public sealed record AddonNote(string Version, DateTimeOffset SavedAt, DateTimeOffset? PricesFrom);

/// <summary>
/// The addon's own files in one WoW Forever folder. Nothing else in the game's folder is ever written. Besides the addon's own saved
/// file, only the game's list of item names is read, by <see cref="GameNames"/>.
/// </summary>
public sealed class AddonFolder(string game)
{
    private const string Addon = "KleptoMarket", Data = "KleptoMarket_Data", DataFile = "Data.lua";
    private const string DataToc = "## Interface: 16001\n## Title: KleptoMarket Data\n## Notes: The newest deals and prices. The KleptoMarket app rewrites this after every update.\n## Author: dfsf5263\n\nData.lua\n";
    private const long MostUnpacked = 20_000_000;
    private string AddOns => Path.Combine(game, "Interface", "AddOns");
    private string Toc => Path.Combine(AddOns, Addon, Addon + ".toc");

    public string Game => game;

    /// <summary>The addon's place in the WoW Forever that is at or around this folder. Null when there is none.</summary>
    public static AddonFolder? At(string? folder) => GameFinder.Check(folder).Game is { } game ? new AddonFolder(game) : null;

    /// <summary>The version in the game's folder, or null when the addon isn't there.</summary>
    public string? InstalledVersion()
    {
        try { return File.Exists(Toc) ? File.ReadLines(Toc).FirstOrDefault(l => l.StartsWith("## Version:", StringComparison.Ordinal))?[11..].Trim() ?? "" : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Unpacks a release. Anything in it that isn't the addon's is refused.</summary>
    public void Install(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        var files = archive.Entries.Where(e => !e.FullName.EndsWith('/')).ToList();
        if (files.Any(e => e.FullName.Split('/') is not [Addon, .. { Length: > 0 } rest] || rest.Any(p => p is "" or "." or ".." || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) || files.All(e => e.FullName != $"{Addon}/{Addon}.toc") || files.Sum(e => e.Length) > MostUnpacked)
            throw new InvalidDataException("The download isn't the addon.");
        // The addon's own list of files goes last, so a copy that stops halfway doesn't count as installed.
        foreach (var file in files.OrderBy(e => e.FullName == $"{Addon}/{Addon}.toc"))
        {
            var to = Path.Combine([AddOns, .. file.FullName.Split('/')]);
            using var from = file.Open();
            using var bytes = new MemoryStream();
            from.CopyTo(bytes);
            Replace(to, bytes.ToArray());
        }
    }

    public bool HasData => File.Exists(Path.Combine(AddOns, Data, DataFile));

    /// <summary>The prices are a separate small addon, so updating the addon never touches them.</summary>
    public void WriteData(string text)
    {
        Replace(Path.Combine(AddOns, Data, DataFile), new UTF8Encoding(false).GetBytes(text));
        Replace(Path.Combine(AddOns, Data, Data + ".toc"), Encoding.ASCII.GetBytes(DataToc));
    }

    /// <summary>
    /// For uninstalling. Takes out these two folders and nothing else in the game. What the addon saved stays, because it can hold trades
    /// that haven't been sent yet.
    /// </summary>
    public void Remove()
    {
        foreach (var name in new[] { Addon, Data })
        {
            var folder = new DirectoryInfo(Path.Combine(AddOns, name));
            try
            {
                if (!File.Exists(Path.Combine(folder.FullName, name + ".toc"))) continue;
                folder.Delete(recursive: folder.LinkTarget is null); // of a link, only the link goes
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the rest can still go
        }
    }

    /// <summary>The game never sees half a file.</summary>
    private static void Replace(string file, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file + ".new", bytes);
        File.Move(file + ".new", file, overwrite: true);
    }

    /// <summary>What the addon saved, one file for each account on this PC.</summary>
    public IReadOnlyList<FileInfo> SavedFiles()
    {
        try
        {
            var accounts = Path.Combine(game, "WTF", "Account");
            return !Directory.Exists(accounts) ? [] : [.. Directory.GetDirectories(accounts).Select(a => new FileInfo(Path.Combine(a, "SavedVariables", Addon + ".lua"))).Where(f => f.Exists)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The newest note from any account on this PC, or null when there is none that can be read.</summary>
    public AddonNote? ReadNote()
    {
        try
        {
            var newest = SavedFiles().MaxBy(f => f.LastWriteTimeUtc);
            if (newest is null || LuaText.Read(File.ReadAllText(newest.FullName)).GetValueOrDefault("KleptoMarketDB") is not Dictionary<string, object?> saved) return null;
            return saved.GetValueOrDefault("savedAt") is double at ? new AddonNote(saved.GetValueOrDefault("version") as string ?? "", DateTimeOffset.FromUnixTimeSeconds((long)at),
                saved.GetValueOrDefault("pricesFrom") is double from ? DateTimeOffset.FromUnixTimeSeconds((long)from) : null) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentOutOfRangeException) { return null; } // the game may be saving it right now
    }
}
