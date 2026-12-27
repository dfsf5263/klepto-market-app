using System.Diagnostics;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;

namespace KleptoMarket.App.ViewModels;

/// <summary>The app key is only ever written into the box. A saved one is never shown again.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly bool _ready;
    private StartChoices _start;

    [ObservableProperty] public partial string Key { get; set; } = "";
    [ObservableProperty] public partial bool HasSavedKey { get; private set; }
    /// <summary>Settings from before the address was built in go on using their own until a new key is saved.</summary>
    [ObservableProperty] public partial bool UsesOwnServer { get; private set; }
    [ObservableProperty] public partial string KeyResult { get; private set; } = "";
    [ObservableProperty] public partial bool Animate { get; set; }
    [ObservableProperty] public partial bool AlwaysOnTop { get; set; }
    [ObservableProperty] public partial bool ShowTicker { get; set; }
    [ObservableProperty] public partial bool ShowWowhead { get; set; }

    public AddonViewModel Addon => _main.Addon;
    public StartViewModel Start => _main.Start;

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        var s = main.Settings;
        (Animate, AlwaysOnTop, HasSavedKey) = (s.Animate, s.AlwaysOnTop, SettingsStore.Unprotect(s.ProtectedToken) is not null);
        UsesOwnServer = HasSavedKey && s.Server is not null;
        (ShowTicker, ShowWowhead) = (s.ShowTicker, s.ShowWowhead);
        _start = StartChoices.From(SignInStart.Option, s.OpenWithGame);
        _ready = true;
    }

    partial void OnAnimateChanged(bool value) { if (_ready) _main.Settings = _main.Settings with { Animate = value }; }
    partial void OnAlwaysOnTopChanged(bool value) { if (_ready) _main.Settings = _main.Settings with { AlwaysOnTop = value }; }
    partial void OnShowWowheadChanged(bool value)
    {
        if (!_ready) return;
        _main.Settings = _main.Settings with { ShowWowhead = value };
        _main.Opportunities.ChooseCard();
        _main.Items.ChooseCard();
    }
    partial void OnShowTickerChanged(bool value) { if (_ready) _main.Settings = _main.Settings with { ShowTicker = value }; }

    public bool StartWithWindows { get => _start.WithWindows; set => Choose(_start.SetWithWindows(value)); }
    public bool StartInTray { get => _start.InTray; set => Choose(_start with { InTray = value }); }
    public bool OpenWithGame { get => _start.WithGame; set => Choose(_start.SetWithGame(value)); }

    private void Choose(StartChoices start)
    {
        _start = start;
        SignInStart.Option = start.Option;
        _main.Settings = _main.Settings with { OpenWithGame = start.WithGame };
        OnPropertyChanged(nameof(StartWithWindows));
        OnPropertyChanged(nameof(StartInTray));
        OnPropertyChanged(nameof(OpenWithGame));
    }

    /// <summary>Where a key is made.</summary>
    [RelayCommand] private void OpenKeyPage() => Process.Start(new ProcessStartInfo(new Uri(_main.Site, "/settings").AbsoluteUri) { UseShellExecute = true });

    /// <summary>Tries the key first. One that isn't accepted is not saved, so the one in use goes on working.</summary>
    [RelayCommand]
    private async Task SaveKeyAsync()
    {
        var typed = Key.Trim();
        if (!typed.StartsWith(CollectorClient.KeyStart, StringComparison.Ordinal))
        {
            KeyResult = typed.Length == 0 ? "Paste your key into the box first." : $"That isn't an app key. It should start with {CollectorClient.KeyStart}.";
            return;
        }
        KeyResult = "Checking...";
        var (accepted, words) = await TryAsync(_main.Site, typed);
        KeyResult = words;
        if (!accepted) return;
        if (_main.HasKey) await _main.SaveKeyAsync(typed); // only a different key, so stay here
        else await _main.UseKeyAsync(typed);
    }

    public void KeySaved() => (Key, HasSavedKey, UsesOwnServer) = ("", true, false);

    /// <summary>For when the app can't get a key by itself.</summary>
    public void AskForKey()
    {
        KeyResult = "Make a key on the website, copy it, and paste it here.";
        _main.Screen = Screen.Settings;
    }

    /// <summary>Whether to save this key, and one plain sentence about it. While nothing can be reached the key is saved, because it may well be right.</summary>
    public static async Task<(bool Accepted, string Words)> TryAsync(Uri address, string key)
    {
        using var client = new CollectorClient(address, key);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            var version = await client.GetVersionAsync(limit.Token);
            switch (Compatibility.Check(version))
            {
                case Fit.AppTooOld: return (true, "Saved, but this version of the app is too old. Update it.");
                case Fit.CollectorTooOld: return (true, "Saved, but the server is too old for this version of the app.");
            }
            await client.GetStatusAsync(limit.Token);
            return (true, "It works. Your key is saved.");
        }
        catch (WrongTokenException) { return (false, "This key wasn't accepted, so it wasn't saved. Copy it again, or make a new one."); }
        catch (Exception e) when (e is BadAnswerException or NotACollectorException or HttpRequestException or OperationCanceledException) { return (true, "Saved. Klepto Market can't be reached right now, so the app keeps trying."); }
    }

    [RelayCommand] private void ShowBlue() => _main.PreviewWorking();
    [RelayCommand] private void ShowGold() => _main.Alert("Preview: 2 new deals, best 14g");
}
