using Microsoft.Win32;

namespace KleptoMarket.App.Settings;

/// <summary>Opens the app when this user signs in, without taking the keyboard from anything else.</summary>
public static class SignInStart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "KleptoMarket";

    public static bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(Name) is not null;
        }
    }

    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (on) key.SetValue(Name, $"\"{Environment.ProcessPath}\" {App.Background}");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
