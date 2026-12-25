using Microsoft.Win32;

namespace KleptoMarket.App.Settings;

/// <summary>
/// Starts the app when this user signs in: with its window open, or waiting in the tray for the game.
/// Windows can't start a program because another one did, so waiting is the only way to open with the game.
/// </summary>
public static class SignInStart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "KleptoMarket";

    /// <summary>What to add after the program's name, or null to not start at all.</summary>
    public static string? Option(bool openAtSignIn, bool openWithGame) => openAtSignIn ? App.Background : openWithGame ? App.Waiting : null;

    public static bool OpensWindow
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(Name) is string command && command.EndsWith(App.Background, StringComparison.Ordinal);
        }
    }

    /// <summary>For uninstalling. Leaves the entry alone if it starts another copy of the app.</summary>
    public static void Remove()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key, writable: true);
        if (key?.GetValue(Name) is string command && command.StartsWith($"\"{Environment.ProcessPath}\"", StringComparison.OrdinalIgnoreCase)) key.DeleteValue(Name);
    }

    public static void Set(bool openAtSignIn, bool openWithGame)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (Option(openAtSignIn, openWithGame) is { } option) key.SetValue(Name, $"\"{Environment.ProcessPath}\" {option}");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
