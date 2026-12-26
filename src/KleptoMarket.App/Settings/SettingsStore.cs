using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KleptoMarket.App.Settings;

/// <summary><c>ProtectedToken</c> can only be read by this Windows account on this PC.</summary>
public sealed record AppSettings
{
    public string? Server { get; init; }
    public string? ProtectedToken { get; init; }
    public bool Animate { get; init; } = true;
    public bool AlwaysOnTop { get; init; }
    public bool OpenWithGame { get; init; }
    public bool ShowEarly { get; init; } = true;
    public bool ShowTypeHelp { get; init; } = true;
    /// <summary>Version 0.1 had only this instead of rules. Loading turns it into one.</summary>
    public bool AlertOnEarly { get; init; }
    public AlertRules Alerts { get; init; } = new();
    public IReadOnlyList<Favorite> Favorites { get; init; } = [];
    public bool ShowTicker { get; init; } = true;
    public bool ShowWowhead { get; init; } = true;
    public decimal MinProfitGold { get; init; } = 5;
    public decimal MinReturn { get; init; } = 20;
    public string? GameFolder { get; init; }
    /// <summary>Off for an addon that CurseForge looks after.</summary>
    public bool UpdateAddon { get; init; }
    public string? WindowPlacement { get; init; }
}

/// <summary>Keeps the settings in one small file under the user's own AppData folder.</summary>
public sealed class SettingsStore(string folder)
{
    private readonly string _file = Path.Combine(folder, "settings.json");

    /// <summary>KLEPTOMARKET_SETTINGS can point elsewhere, for trying things out without touching the real settings.</summary>
    public static bool IsTrial => Environment.GetEnvironmentVariable("KLEPTOMARKET_SETTINGS") is { Length: > 0 };
    public static string DefaultFolder => Environment.GetEnvironmentVariable("KLEPTOMARKET_SETTINGS") is { Length: > 0 } other ? other
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KleptoMarket");

    /// <summary>A missing or damaged file gives the defaults, so the app always opens.</summary>
    public AppSettings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file)) ?? new AppSettings();
            return settings.AlertOnEarly ? settings with { AlertOnEarly = false, Alerts = settings.Alerts with { Confidence = Collector.Confidence.Low } } : settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new AppSettings(); }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(folder);
        var temp = _file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings));
        File.Move(temp, _file, overwrite: true);
    }

    public static string Protect(string token) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));

    /// <summary>Null when there is no token, or it was saved by another account or PC.</summary>
    public static string? Unprotect(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(text), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return null; }
    }
}
