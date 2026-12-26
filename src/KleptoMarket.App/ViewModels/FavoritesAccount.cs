using CommunityToolkit.Mvvm.ComponentModel;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;

namespace KleptoMarket.App.ViewModels;

/// <summary>
/// Keeps the favorites and rules the same as the account's, which the website shows too. A change counts here at once and is sent as
/// soon as there is a connection. Until then it waits, also when the app is closed.
/// </summary>
public sealed partial class FavoritesViewModel
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(20), RetryOlderAfter = TimeSpan.FromMinutes(10);
    private DateTimeOffset _retryAt;
    private DateTimeOffset? _loadedFor;
    private int _revision, _connections;
    private bool _busy, _failed;

    /// <summary>What to know about changes that aren't in the account yet, or that it refused. Usually empty.</summary>
    [ObservableProperty] public partial string Note { get; private set; } = "";
    private string _refused = "";

    /// <summary>The rules were changed somewhere else.</summary>
    public event Action? RulesChanged;

    /// <summary>Only the last change to an item counts.</summary>
    public void Changing(FavoriteChange change)
    {
        var before = _main.Settings.Waiting.FirstOrDefault(c => c.IsAbout(change.House, change.ItemId, change.Variant));
        // Taken out and starred again: its old prices must not come back.
        if (change.Kind == ChangeKind.Add && before is { Kind: ChangeKind.Remove }) change = change with { Kind = ChangeKind.SetPrices };
        _main.Settings = _main.Settings with { Waiting = [.. _main.Settings.Waiting.Where(c => c != before), change] };
        _refused = "";
        Keep();
    }

    public void ChangeRules(AlertRules rules)
    {
        _main.Settings = _main.Settings with { Alerts = rules, RulesWaiting = true };
        _refused = "";
        _main.Refresh();
    }

    /// <summary>Safe to call as often as you like.</summary>
    public async Task UpdateAsync(Link link, CollectorClient? client, DateTimeOffset now)
    {
        var connected = client is not null && link.State == LinkState.Connected;
        if (!_busy) SayWhatWaits(connected);
        if (_busy || !connected || now < _retryAt) return;
        var saved = _main.Settings;
        if (saved is { FavoritesShared: true, Waiting.Count: 0, RulesWaiting: false } && _loadedFor == link.Since && link.FavoritesRevision <= _revision) return;
        _busy = true;
        var connection = _connections;
        try
        {
            var newest = await SendAsync(client!, connection) ?? await client!.GetFavoritesAsync(CancellationToken.None);
            if (connection != _connections) return;
            Take(newest);
            (_loadedFor, _failed) = (link.Since, false);
        }
        catch (Exception)
        {
            if (connection != _connections) return;
            _failed = true;
            _retryAt = now + (link.Version is { } v && Compatibility.Check(v) == Fit.CollectorOlder ? RetryOlderAfter : RetryAfter);
        }
        finally
        {
            _busy = false;
            SayWhatWaits(connected);
        }
    }

    /// <summary>Sends what waits, oldest first. The answer is the list after the last change, or null when it has to be asked for.</summary>
    private async Task<FavoriteList?> SendAsync(CollectorClient client, int connection)
    {
        FavoriteList? newest = null;
        if (!_main.Settings.FavoritesShared)
        {
            var here = _main.Settings;
            if (here.Favorites.Count > 0 || here.Alerts != new AlertRules())
                try { newest = await client.AddFavoritesAsync(new SentFavorites([.. here.Favorites.Select(f => new SentFavorite(f.House, f.ItemId, f.Variant, f.AtOrBelow, f.AtOrAbove))], here.Alerts.ToDealRules()), CancellationToken.None); }
                catch (RefusedException e)
                {
                    _refused = e.Message; // everything stays here, so it can be put right
                    throw;
                }
            if (connection != _connections) return null;
            // Anything changed meanwhile still waits.
            _main.Settings = _main.Settings with { FavoritesShared = true, Waiting = [.. _main.Settings.Waiting.Except(here.Waiting)], RulesWaiting = _main.Settings.Alerts != here.Alerts };
        }
        while (_main.Settings.Waiting is [var change, ..])
        {
            try { newest = await client.ChangeFavoriteAsync(change, CancellationToken.None); }
            catch (RefusedException e) { (newest, _refused) = (null, e.Message); }
            if (connection != _connections) return null;
            _main.Settings = _main.Settings with { Waiting = [.. _main.Settings.Waiting.Where(c => c != change)] };
        }
        while (_main.Settings.RulesWaiting)
        {
            var rules = _main.Settings.Alerts;
            try { newest = await client.SetRulesAsync(rules.ToDealRules(), CancellationToken.None); }
            catch (RefusedException e) { (newest, _refused) = (null, e.Message); }
            if (connection != _connections) return null;
            if (_main.Settings.Alerts == rules) _main.Settings = _main.Settings with { RulesWaiting = false };
        }
        return newest;
    }

    /// <summary>Shows the account's list, with whatever still waits here on top of it.</summary>
    private void Take(FavoriteList list)
    {
        _revision = list.Revision;
        var waiting = _main.Settings.Waiting;
        List<KeptFavorite> wanted = [];
        foreach (var f in list.Favorites)
            if (waiting.FirstOrDefault(c => c.IsAbout(f.House, f.ItemId, f.Variant)) is not { } change || change.Kind == ChangeKind.Add) wanted.Add(f);
            else if (change.Kind == ChangeKind.SetPrices) wanted.Add(f with { AtOrBelow = change.AtOrBelow, AtOrAbove = change.AtOrAbove });
        wanted.AddRange(waiting.Where(c => c.Kind != ChangeKind.Remove && !wanted.Any(f => c.IsAbout(f.House, f.ItemId, f.Variant))).Select(c => new KeptFavorite(c.House, c.ItemId, c.Variant, null, null, c.AtOrBelow, c.AtOrAbove)));

        var before = _keys;
        for (var i = Lines.Count - 1; i >= 0; i--)
            if (!wanted.Any(f => Lines[i].Is(f.House, new ItemKey(f.ItemId, f.Variant)))) Lines.RemoveAt(i);
        for (var i = 0; i < wanted.Count; i++)
        {
            var (f, key) = (wanted[i], new ItemKey(wanted[i].ItemId, wanted[i].Variant));
            if (Lines.FirstOrDefault(l => l.Is(f.House, key)) is { } line)
            {
                line.Take(f.AtOrBelow, f.AtOrAbove);
                if (Lines.IndexOf(line) is var at && at != i) Lines.Move(at, i);
                continue;
            }
            line = new FavoriteLine(_main, new Favorite(f.House, f.ItemId, f.Variant, f.Name ?? $"Item {f.ItemId}", f.Quality, f.AtOrBelow, f.AtOrAbove));
            line.ShowPrice();
            Lines.Insert(i, line);
        }
        Listed();
        Keep();
        if (!before.SetEquals(_keys)) Changed?.Invoke();

        if (list.Rules is not { } rules || _main.Settings.RulesWaiting || AlertRules.From(rules) is var alerts && alerts == _main.Settings.Alerts) return;
        _main.Settings = _main.Settings with { Alerts = AlertRules.From(rules) };
        RulesChanged?.Invoke();
    }

    private void SayWhatWaits(bool connected)
    {
        var count = _main.Settings.Waiting.Count + (_main.Settings.RulesWaiting ? 1 : 0);
        Note = _refused.Length > 0 ? _refused : count == 0 || connected && !_failed ? ""
            : $"{(count == 1 ? "1 change is" : $"{count} changes are")} kept on this PC for now, and saved to your account once the app is connected again.";
    }

    /// <summary>Another connection, perhaps with another key.</summary>
    public void Reconnected()
    {
        _connections++;
        (_revision, _loadedFor, _retryAt, _failed, _refused) = (0, null, default, false, "");
    }
}
