using System.Diagnostics;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;

namespace KleptoMarket.App.ViewModels;

/// <summary><c>Allow</c> is in the browser, and <c>Waiting</c> is for an administrator.</summary>
public enum StartStep { Welcome, Allow, Waiting, Addon }

/// <summary>Gets someone from a new install to a connected app with the addon, one step at a time.</summary>
public sealed partial class StartViewModel : ObservableObject
{
    /// <summary>How long to wait for an answer in the browser, and how often to ask about it.</summary>
    public static readonly TimeSpan ToAllow = TimeSpan.FromMinutes(15), AskEvery = TimeSpan.FromSeconds(2), AskEveryWhileWaiting = TimeSpan.FromSeconds(15);
    private readonly MainViewModel _main;
    private readonly TimeProvider _time;
    private readonly Uri _site;
    private readonly Action<Uri> _open;
    private ConnectRequest? _request;
    private DateTimeOffset _askAt, _until;
    private bool _asking;

    [ObservableProperty] public partial StartStep Step { get; private set; }
    [ObservableProperty] public partial string Number { get; private set; } = "";
    /// <summary>What went wrong, or empty.</summary>
    [ObservableProperty] public partial string Problem { get; private set; } = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ConnectCommand))] public partial bool Starting { get; private set; }

    public AddonViewModel Addon => _main.Addon;

    public StartViewModel(MainViewModel main, TimeProvider time, Action<Uri>? open)
    {
        (_main, _time, _site) = (main, time, main.Site);
        _open = open ?? (page => Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true }));
        if (SettingsStore.Unprotect(main.Settings.ProtectedRequest) is { } secret) (_request, Number, Step) = (new ConnectRequest(secret), new ConnectRequest(secret).Number, StartStep.Waiting);
    }

    public bool InProgress => _request is not null;

    /// <summary>Opens the website, or comes back to a request that is still open.</summary>
    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        _main.Screen = Screen.Start;
        if (InProgress) return;
        (Step, Problem, Starting) = (StartStep.Welcome, "", true);
        var request = ConnectRequest.New();
        try { await request.AskAsync(_site); } // before the browser opens, so problems are explained here
        catch (NotOfferedException)
        {
            _main.SettingsScreen.AskForKey();
            return;
        }
        catch (Exception e) when (CanWait(e))
        {
            Problem = "Klepto Market can't be reached right now. Check your internet connection and try again.";
            return;
        }
        finally { Starting = false; }
        var now = _time.GetUtcNow();
        (_request, Number, _askAt, _until, Step) = (request, request.Number, now + AskEvery, now + ToAllow, StartStep.Allow);
        OpenPage();
        _main.Refresh();
    }
    private bool CanConnect => !Starting;

    [RelayCommand]
    private void OpenPage()
    {
        if (_request is null) return;
        try { _open(_request.Page(_site)); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Problem = "Your browser couldn't be opened."; }
    }

    [RelayCommand] private void Cancel() => Stop("");
    [RelayCommand] private void HaveKey() => _main.Screen = Screen.Settings;

    /// <summary>Done, or the addon can wait.</summary>
    [RelayCommand]
    private void Finish()
    {
        Step = StartStep.Welcome;
        _main.Screen = Screen.Opportunities;
    }

    /// <summary>Safe to call as often as you like.</summary>
    public async Task UpdateAsync(DateTimeOffset now)
    {
        if (_request is not { } request || _asking || now < _askAt) return;
        if (Step == StartStep.Allow && now >= _until)
        {
            Stop("Nobody clicked Allow within 15 minutes. Connect again when you're ready.");
            return;
        }
        _asking = true;
        try
        {
            var answer = await request.AskAsync(_site);
            // A key is always kept, even after Cancel, because making it has already stopped the one before.
            if (answer is { State: ConnectState.Ready, Key: { } key })
            {
                await _main.UseKeyAsync(key);
                return;
            }
            if (_request != request) return;
            Problem = "";
            switch (answer.State)
            {
                case ConnectState.Waiting when Step != StartStep.Waiting:
                    _main.Settings = _main.Settings with { ProtectedRequest = SettingsStore.Protect(request.Secret) }; // it can take days, so it outlasts a restart
                    Step = StartStep.Waiting;
                    _main.Refresh();
                    break;
                case ConnectState.Pending when Step == StartStep.Waiting: Stop("The website no longer has your request. Connect again."); break;
                case ConnectState.Refused: Stop("This account can't use Klepto Market. If you think that's a mistake, ask an administrator in the guild."); break;
                case ConnectState.Cancelled: Stop("You clicked Cancel on the website, so nothing was connected."); break;
                case ConnectState.Used: Stop("The connection dropped before your key arrived. Connect again."); break;
            }
        }
        catch (Exception e) when (CanWait(e) || e is NotOfferedException) { if (_request == request) Problem = "Klepto Market can't be reached right now. Still trying."; }
        finally
        {
            _asking = false;
            _askAt = _time.GetUtcNow() + (Step == StartStep.Waiting ? AskEveryWhileWaiting : AskEvery);
        }
    }

    private static bool CanWait(Exception e) => e is HttpRequestException or OperationCanceledException or BadAnswerException;

    private void Stop(string why)
    {
        Forget();
        (Step, Problem) = (StartStep.Welcome, why);
        _main.Refresh();
    }

    private void Forget()
    {
        (_request, Number) = (null, "");
        if (_main.Settings.ProtectedRequest is not null) _main.Settings = _main.Settings with { ProtectedRequest = null };
    }

    /// <summary>There is a key, however it got here. The addon is next, unless it is there already.</summary>
    public void Connected()
    {
        Forget();
        Problem = "";
        if (Addon.IsInstalled) Finish();
        else (Step, _main.Screen) = (StartStep.Addon, Screen.Start);
    }
}
