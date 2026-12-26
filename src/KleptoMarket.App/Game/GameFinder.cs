using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace KleptoMarket.App.Game;

/// <summary>What a folder turned out to be.</summary>
public enum FolderKind { Forever, OtherWow, NotWow }

/// <summary>Finds WoW Forever on this PC, and tells whether a chosen folder is it. It only reads.</summary>
public static class GameFinder
{
    private const string Forever = "_forever_", Wow = "World of Warcraft", FlavorFile = ".flavor.info", Product = "wowf";

    /// <summary>
    /// Accepts the Forever folder, the World of Warcraft folder around it, the one around that, or any folder inside them.
    /// <c>Game</c> is the Forever folder, or null.
    /// </summary>
    public static (FolderKind Kind, string? Game) Check(string? folder)
    {
        folder = folder?.Trim().Trim('"');
        if (string.IsNullOrEmpty(folder) || !Path.IsPathFullyQualified(folder)) return (FolderKind.NotWow, null);
        folder = Path.TrimEndingDirectorySeparator(folder);
        if (IsForever(Path.Combine(folder, Wow, Forever))) return (FolderKind.Forever, Path.Combine(folder, Wow, Forever));
        var otherWow = IsWow(Path.Combine(folder, Wow));
        for (var at = folder; at is not null; at = Path.GetDirectoryName(at))
        {
            if (new[] { at, Path.Combine(at, Forever) }.FirstOrDefault(IsForever) is { } game) return (FolderKind.Forever, game);
            otherWow |= IsWow(at);
        }
        return (otherWow ? FolderKind.OtherWow : FolderKind.NotWow, null);
    }

    /// <summary>Asks Windows where WoW was installed, then looks where it usually is, then at the game itself if it is running.</summary>
    public static string? Find() => First(Installed().Concat(Usual())) ?? Running();

    /// <summary>The first of these that is or holds WoW Forever.</summary>
    public static string? First(IEnumerable<string?> folders) => folders.Select(f => Check(f).Game).FirstOrDefault(g => g is not null);

    /// <summary>Where the running game is, or null when it isn't running.</summary>
    public static string? Running()
    {
        string? found = null;
        foreach (var process in Process.GetProcessesByName("Wow"))
            using (process)
                try { found ??= Check(Path.GetDirectoryName(process.MainModule?.FileName)).Game; }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { } // it closed, or Windows won't say
        return found;
    }

    /// <summary>The folders in Windows' list of installed programs, which are right wherever WoW was installed.</summary>
    private static List<string?> Installed()
    {
        List<string?> folders = [];
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            try
            {
                using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var programs = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach (var name in programs?.GetSubKeyNames() ?? [])
                {
                    using var program = programs!.OpenSubKey(name);
                    if (program?.GetValue("DisplayName") is string title && title.Contains(Wow, StringComparison.OrdinalIgnoreCase)) folders.Add(program.GetValue("InstallLocation") as string);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return folders;
    }

    private static IEnumerable<string> Usual() => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
        .SelectMany(d => new[] { "Program Files (x86)", "Program Files", "Games", "" }.Select(f => Path.Combine(d.Name, f, Wow)));

    /// <summary>The game says which WoW it is in a small file. Without that file, the folder's name has to do.</summary>
    private static bool IsForever(string folder) => File.Exists(Path.Combine(folder, "Wow.exe"))
        && (Flavor(folder)?.StartsWith(Product, StringComparison.OrdinalIgnoreCase) ?? Path.GetFileName(folder).Equals(Forever, StringComparison.OrdinalIgnoreCase));

    /// <summary>Its first line is a heading and its second the product, such as "wowf".</summary>
    private static string? Flavor(string folder)
    {
        try { return File.Exists(Path.Combine(folder, FlavorFile)) ? File.ReadLines(Path.Combine(folder, FlavorFile)).Skip(1).FirstOrDefault()?.Trim() is { Length: > 0 } product ? product : null : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsWow(string folder)
    {
        try { return Directory.Exists(folder) && (Flavor(folder) is not null || Directory.EnumerateDirectories(folder, "_*_").Any(d => Flavor(d) is not null)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
