using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;

namespace KleptoMarket.App.ViewModels;

/// <summary>The token is only ever written into the box. A saved one is never shown again.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly bool _ready;
    private StartChoices _start;

    [ObservableProperty] public partial string Server { get; set; }
    [ObservableProperty] public partial string Token { get; set; } = "";
    [ObservableProperty] public partial bool HasSavedToken { get; private set; }
    [ObservableProperty] public partial string TestResult { get; private set; } = "";
    [ObservableProperty] public partial bool Animate { get; set; }
    [ObservableProperty] public partial bool AlwaysOnTop { get; set; }
    [ObservableProperty] public partial bool ShowTicker { get; set; }
    [ObservableProperty] public partial bool ShowWowhead { get; set; }

    public AddonViewModel Addon => _main.Addon;

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        var s = main.Settings;
        (Server, Animate, AlwaysOnTop, HasSavedToken) = (s.Server ?? "", s.Animate, s.AlwaysOnTop, SettingsStore.Unprotect(s.ProtectedToken) is not null);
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

    private string? TokenToUse => Token.Trim() is { Length: > 0 } typed ? typed : SettingsStore.Unprotect(_main.Settings.ProtectedToken);

    [RelayCommand]
    private async Task TestAsync()
    {
        TestResult = "Checking...";
        TestResult = await TryAsync(Server, TokenToUse);
    }

    /// <summary>One plain sentence on whether this address and token work.</summary>
    public static async Task<string> TryAsync(string server, string? token)
    {
        if (CollectorClient.ParseAddress(server) is not { } address) return "That isn't an address. It should look like server:8080.";
        using var client = new CollectorClient(address, token ?? "");
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            var version = await client.GetVersionAsync(limit.Token);
            if (string.IsNullOrEmpty(token)) return $"Found Collector {version.CollectorVersion}. Now add the token.";
            switch (Compatibility.Check(version))
            {
                case Fit.AppTooOld: return $"Found Collector {version.CollectorVersion}, but this app is too old for it. Update the app.";
                case Fit.CollectorTooOld: return $"Found Collector {version.CollectorVersion}, but it is too old for this app. Update the server.";
            }
            await client.GetStatusAsync(limit.Token);
            return $"It works. Collector {version.CollectorVersion}.";
        }
        catch (WrongTokenException) { return "Found the Collector, but it refused the token."; }
        catch (NotACollectorException) { return "Something answered at that address, but it isn't a Collector."; }
        catch (BadAnswerException e) { return $"Found the Collector, but something is wrong with it. {e.Message}"; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return "Nothing answered at that address."; }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (CollectorClient.ParseAddress(Server) is not { } address)
        {
            TestResult = "That isn't an address. It should look like server:8080.";
            return;
        }
        var typed = Token.Trim();
        _main.Settings = _main.Settings with
        {
            Server = address.GetLeftPart(UriPartial.Authority),
            ProtectedToken = typed.Length > 0 ? SettingsStore.Protect(typed) : _main.Settings.ProtectedToken,
        };
        (Server, Token) = (_main.Settings.Server!, "");
        HasSavedToken = _main.Settings.ProtectedToken is not null;
        TestResult = HasSavedToken ? "Saved. Connecting." : "Saved. Now add the token.";
        await _main.ConnectAsync();
    }

    [RelayCommand] private void ShowBlue() => _main.PreviewWorking();
    [RelayCommand] private void ShowGold() => _main.Alert("Preview: 2 new deals, best 14g");
}
