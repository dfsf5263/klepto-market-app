using System.Diagnostics;
using System.IO;
using KleptoMarket.App.Game;

namespace KleptoMarket.App.Settings;

/// <summary>What uninstalling would otherwise leave on the PC: the settings with the key, the item box's browser data, and the addon in the game.</summary>
public static class Leftovers
{
    /// <summary>The installer allows half a minute for all of it.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);

    /// <summary>Never throws, because nothing may stop an uninstall.</summary>
    public static void Remove(string settingsFolder)
    {
        if (!Directory.Exists(settingsFolder)) return;
        if (new SettingsStore(settingsFolder).Load().GameFolder is { } game) AddonFolder.At(game)?.Remove();

        // The item box's browser closes a moment after the app does, and holds on to its files until then.
        var clock = Stopwatch.StartNew();
        while (!TryDelete(settingsFolder) && clock.Elapsed < Longest) Thread.Sleep(250);
    }

    private static bool TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
            return true;
        }
        catch (DirectoryNotFoundException) { return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
