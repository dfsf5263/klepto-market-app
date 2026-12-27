using System.Globalization;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

/// <summary>Quiet is normal. Problem is grey: the data may be old and the text says why.</summary>
public enum Mood { Quiet, Problem }

/// <summary>What the top of the window says. <c>Working</c> adds the blue sweep.</summary>
public sealed record Headline(Mood Mood, bool Working, string Title, string Detail)
{
    /// <summary>Blizzard publishes about hourly. This is only for telling the time of the next one, not for any price.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromHours(1);
    public static readonly TimeSpan LateAfter = TimeSpan.FromMinutes(80);

    public static Headline For(Link link, DateTimeOffset now, TimeZoneInfo zone)
    {
        var newest = link.Live?.Snapshots.Values.DefaultIfEmpty().Min() is { } at && at != default ? at : (DateTimeOffset?)null;
        var since = $"Since {Clock(link.Since, now, zone)}.";
        var old = newest is { } n ? $" Showing data from {Clock(n, now, zone)}." : "";
        switch (link.State)
        {
            case LinkState.NotSetUp: return new(Mood.Problem, false, "Not connected yet", "Connect the app to your account to see deals and prices.");
            case LinkState.Connecting: return new(Mood.Quiet, false, "Connecting", "");
            case LinkState.Unreachable: return new(Mood.Problem, false, "Can't reach Klepto Market", $"{since} Still trying.{old}");
            case LinkState.WrongToken: return new(Mood.Problem, false, "Your app key wasn't accepted", "It may have been replaced, such as by connecting another PC. Connect again to use it here.");
            case LinkState.NotACollector: return new(Mood.Problem, false, "Can't reach Klepto Market", $"Something else answered, such as a Wi-Fi sign-in page. Still trying.{old}");
            case LinkState.BadAnswer: return new(Mood.Problem, false, "Klepto Market gave a bad answer", $"{since} Still trying.{old}");
            case LinkState.AppTooOld: return new(Mood.Problem, false, "Update this app", $"Collector {link.Version?.CollectorVersion} sends data this version can't read safely.");
            case LinkState.CollectorTooOld: return new(Mood.Problem, false, "Update the Collector", $"It runs {link.Version?.CollectorVersion}, and this app needs {Compatibility.BuiltFor}.");
        }

        if (link.Live?.Working == true) return new(Mood.Quiet, true, "New data arriving", "Working out prices and deals.");
        if (link.Status is { DatabaseError: not null }) return new(Mood.Problem, false, "The database is away", $"Normal during the nightly backup. New data is still being saved.{old}");
        if (link.Status is { OpportunityError: not null } or { SalesError: not null }) return new(Mood.Problem, false, "The Collector hit a problem", "It is trying again. See Monitor for details.");
        if (newest is not { } taken) return new(Mood.Quiet, false, "Connected", "Waiting for the first data.");
        if (now - taken > LateAfter) return new(Mood.Problem, false, "New data is late", $"The newest is from {Clock(taken, now, zone)}.");

        var left = (int)Math.Ceiling((taken + Every - now).TotalMinutes);
        return new(Mood.Quiet, false, $"Prices from {Clock(taken, now, zone)}", left > 0 ? $"Next data in about {left} min" : "Next data any minute now");
    }

    /// <summary>"5:16 PM", with the date when it isn't today.</summary>
    public static string Clock(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(at, zone);
        return local.ToString(local.Date == TimeZoneInfo.ConvertTime(now, zone).Date ? "h:mm tt" : "d MMM, h:mm tt", CultureInfo.InvariantCulture);
    }
}
