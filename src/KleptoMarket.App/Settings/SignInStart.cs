using Microsoft.Win32;

namespace KleptoMarket.App.Settings;

/// <summary>
/// The three startup choices, which depend on each other. Windows can't start a program because another one did, so to open with the
/// game the app has to be running already.
/// </summary>
public sealed record StartChoices(bool WithWindows, bool InTray, bool WithGame)
{
    /// <summary>Nothing would be left waiting for the game, so turning this off turns that off too.</summary>
    public StartChoices SetWithWindows(bool on) => this with { WithWindows = on, WithGame = on && WithGame };

    /// <summary>Starts the app with Windows too, quietly if it didn't before.</summary>
    public StartChoices SetWithGame(bool on) => on && !WithWindows ? new(true, true, true) : this with { WithGame = on };

    /// <summary>What to add after the program's name, or null to not start at all.</summary>
    public string? Option => !WithWindows ? null : InTray ? App.Waiting : App.Background;

    public static StartChoices From(string? option, bool withGame) => new(option is not null, option == App.Waiting, withGame);
}

/// <summary>Windows' own entry for starting the app when this user signs in. A trial copy only pretends, so the real entry stays as it is.</summary>
public static class SignInStart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static string Name => SettingsStore.OwnName;
    private static string? _pretend;

    /// <summary>The option it starts with, or null when it doesn't.</summary>
    public static string? Option
    {
        get
        {
            if (SettingsStore.IsTrial) return _pretend;
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(Name) is not string command ? null : command.EndsWith(App.Waiting, StringComparison.Ordinal) ? App.Waiting : App.Background;
        }
        set
        {
            if (SettingsStore.IsTrial)
            {
                _pretend = value;
                return;
            }
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (value is not null) key.SetValue(Name, $"\"{Environment.ProcessPath}\" {value}");
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }

    /// <summary>For uninstalling. Leaves the entry alone if it starts another copy of the app.</summary>
    public static void Remove()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key, writable: true);
        if (key?.GetValue(Name) is string command && command.StartsWith($"\"{Environment.ProcessPath}\"", StringComparison.OrdinalIgnoreCase)) key.DeleteValue(Name);
    }
}
