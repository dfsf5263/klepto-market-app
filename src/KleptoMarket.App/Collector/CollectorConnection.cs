using System.Threading.Channels;
using KleptoMarket.App.Game;

namespace KleptoMarket.App.Collector;

public enum LinkState { NotSetUp, Connecting, Connected, Unreachable, WrongToken, NotACollector, BadAnswer, AppTooOld, CollectorTooOld }

/// <summary>
/// Everything known about the connection right now. After a drop, <c>Live</c> and <c>Status</c> keep the last known values
/// so the app can say how old its data is.
/// </summary>
public sealed record Link(LinkState State, DateTimeOffset Since, VersionInfo? Version = null, LiveUpdate? Live = null, StatusInfo? Status = null)
{
    /// <summary>The newest revision of the account's favorites it told about since connecting, or 0.</summary>
    public int FavoritesRevision { get; init; }
}

/// <summary>
/// Stays connected to the Collector: checks the version, listens for live updates, and keeps retrying when anything fails.
/// <see cref="Changed"/> is raised on a background thread.
/// </summary>
public sealed class CollectorConnection(TimeProvider time) : IAsyncDisposable
{
    /// <summary>How long to wait after each failure in a row. The last one repeats.</summary>
    public IReadOnlyList<TimeSpan> RetryAfter { get; init; } = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];
    public TimeSpan StatusEvery { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Fills in what the Collector has no name for. Set it before connecting.</summary>
    public GameNames? Names { get; set; }

    private CancellationTokenSource? _stop;
    private Task _running = Task.CompletedTask;

    public Link Current { get; private set; } = new(LinkState.NotSetUp, time.GetUtcNow());
    /// <summary>For reading more from the Collector in use. Null when there is none.</summary>
    public CollectorClient? Client { get; private set; }
    public event Action<Link>? Changed;

    /// <summary>Connects to this Collector instead of any before it. No address or key means not set up.</summary>
    public async Task UseAsync(Uri? address, string? token)
    {
        await StopAsync();
        if (address is null || string.IsNullOrEmpty(token))
        {
            Set(new Link(LinkState.NotSetUp, time.GetUtcNow()));
            return;
        }
        Set(new Link(LinkState.Connecting, time.GetUtcNow()));
        _stop = new CancellationTokenSource();
        var ct = _stop.Token;
        _running = Task.Run(() => RunAsync(address, token, ct), CancellationToken.None);
    }

    private async Task RunAsync(Uri address, string token, CancellationToken ct)
    {
        using var client = new CollectorClient(address, token, Names);
        Client = client;
        var failures = 0;
        while (!ct.IsCancellationRequested)
        {
            LinkState problem;
            try
            {
                var version = await client.GetVersionAsync(ct);
                Set(Current with { Version = version });
                var fit = Compatibility.Check(version);
                if (fit is Fit.AppTooOld or Fit.CollectorTooOld) problem = fit == Fit.AppTooOld ? LinkState.AppTooOld : LinkState.CollectorTooOld;
                else
                {
                    await FollowAsync(client, () => failures = 0, ct);
                    problem = LinkState.Unreachable;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (WrongTokenException) { problem = LinkState.WrongToken; }
            catch (NotACollectorException) { problem = LinkState.NotACollector; }
            catch (BadAnswerException) { problem = LinkState.BadAnswer; }
            catch (Exception) { problem = LinkState.Unreachable; } // whatever went wrong, the answer is to try again

            Become(problem);
            try { await Task.Delay(RetryAfter[Math.Min(failures++, RetryAfter.Count - 1)], time, ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Returns when the live connection drops.</summary>
    private async Task FollowAsync(CollectorClient client, Action connected, CancellationToken ct)
    {
        var updates = Channel.CreateUnbounded<object>();
        var status = await client.GetStatusAsync(ct); // before listening, because it gives the clearest answer about the key
        await using var live = await client.ListenAsync(u => updates.Writer.TryWrite(u), f => updates.Writer.TryWrite(f), () => updates.Writer.TryComplete(), ct);
        connected();
        Set(Current with { State = LinkState.Connected, Since = Current.State == LinkState.Connected ? Current.Since : time.GetUtcNow(), Status = status, FavoritesRevision = 0 });

        while (true)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var next = updates.Reader.WaitToReadAsync(wait.Token).AsTask();
            var due = Task.Delay(StatusEvery, time, wait.Token);
            var first = await Task.WhenAny(next, due);
            if (first == next && !await next) return;
            var changed = false;
            while (updates.Reader.TryRead(out var news))
            {
                if (news is FavoritesChanged favorites) Set(Current with { FavoritesRevision = favorites.Revision });
                if (news is not LiveUpdate update) continue;
                Set(Current with { Live = update });
                changed = true;
            }
            await wait.CancelAsync();
            ct.ThrowIfCancellationRequested();
            if (changed || first == due) Set(Current with { Status = await client.GetStatusAsync(ct) });
        }
    }

    private void Become(LinkState state) => Set(Current.State == state ? Current : Current with { State = state, Since = time.GetUtcNow() });

    private void Set(Link link)
    {
        if (link == Current) return;
        Current = link;
        Changed?.Invoke(link);
    }

    private async Task StopAsync()
    {
        if (_stop is null) return;
        await _stop.CancelAsync();
        await _running;
        _stop.Dispose();
        _stop = null;
        Client = null;
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
