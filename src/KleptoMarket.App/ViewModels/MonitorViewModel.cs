using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

public sealed record HouseCard(string Name, string Newest, string Auctions, string Items, string SalesCounted, string Files, string LastCheck, string? Error);
public sealed record Fact(string Label, string Value);

/// <summary>The Collector's health, as it reports it.</summary>
public sealed partial class MonitorViewModel(UpdatesViewModel? updates = null) : ObservableObject
{
    public UpdatesViewModel? Updates => updates;
    [ObservableProperty] public partial IReadOnlyList<HouseCard> Houses { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<Fact> History { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<Fact> Versions { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<string> Gaps { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<string> Problems { get; private set; } = [];
    [ObservableProperty] public partial bool HasData { get; private set; }

    public void Show(Link link, DateTimeOffset now, TimeZoneInfo zone)
    {
        Versions = VersionFacts(link);
        if (link.Status is not { } s)
        {
            HasData = false;
            return;
        }
        HasData = true;
        var latest = s.Stored?.Latest.ToDictionary(l => l.HouseId) ?? [];
        var sales = s.Stored?.Sales.ToDictionary(x => x.HouseId) ?? [];
        Houses = [.. s.OnDisk.Select(h =>
        {
            var l = latest.GetValueOrDefault(h.Id);
            var check = s.Checks.GetValueOrDefault(h.Id);
            return new HouseCard(h.Name, When(h.Newest), Number(l?.Auctions), Number(l?.Items),
                sales.TryGetValue(h.Id, out var x) ? $"{Number((long)x.HoursSeen)} hours, up to {When(x.CountedTo)}" : "Not started", Number(h.Snapshots), When(check?.LastSuccess), check?.LastError);
        })];
        var history = s.Stored?.History;
        History =
        [
            new("Days of data", Number(history?.DaysOfData)), new("Collecting since", When(history?.Oldest)),
            new("Database", Size(history?.DatabaseBytes)), new("Raw files", Size(s.RawFileBytes)), new("Time zone", s.TimeZone),
        ];
        var names = s.OnDisk.ToDictionary(h => h.Id, h => h.Name);
        Gaps = [.. (s.Stored?.Gaps ?? []).OrderByDescending(g => g.LastBefore).Select(g => $"{names.GetValueOrDefault(g.HouseId, "Unknown house")}: nothing between {When(g.LastBefore)} and {When(g.FirstAfter)}")];
        Problems = [.. new[] { ("Database", s.DatabaseError), ("Sales", s.SalesError), ("Deals", s.OpportunityError) }.Where(p => p.Item2 is not null).Select(p => $"{p.Item1}: {p.Item2}")];

        string When(DateTimeOffset? at) => at is { } t ? Headline.Clock(t, now, zone) : "-";
    }

    private static IReadOnlyList<Fact> VersionFacts(Link link)
    {
        var app = typeof(MonitorViewModel).Assembly.GetName().Version!.ToString(3);
        if (link.Version is not { } v) return [new("This app", app), new("Collector", "-")];
        return [new("This app", $"{app}, made for Collector {Compatibility.BuiltFor}"), new("Collector", v.CollectorVersion), new("Match", Compatibility.Check(v) switch
        {
            Fit.Good => "Yes",
            Fit.CollectorNewer => "The Collector is newer. This app still works.",
            Fit.CollectorOlder => "The Collector is older. It still works, but update the server.",
            Fit.AppTooOld => "No. Update this app.",
            _ => "No. Update the server.",
        })];
    }

    private static string Number(long? n) => n?.ToString("N0", CultureInfo.InvariantCulture) ?? "-";
    public static string Size(long? bytes) => bytes switch
    {
        null => "-",
        >= 1_000_000_000 => (bytes.Value / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB",
        _ => (bytes.Value / 1e6).ToString("0", CultureInfo.InvariantCulture) + " MB",
    };
}
