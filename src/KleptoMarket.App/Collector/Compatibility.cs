namespace KleptoMarket.App.Collector;

public enum Fit { Good, CollectorNewer, CollectorOlder, AppTooOld, CollectorTooOld }

/// <summary>Which Collector this app was made for, and whether another one will do.</summary>
public static class Compatibility
{
    /// <summary>The Collector release this app is built and tested against.</summary>
    public static readonly Version BuiltFor = new(0, 13, 0);

    /// <summary>The shape of data this app can read. With any other, it could misread prices.</summary>
    public const int DataVersion = 1;

    public static Fit Check(VersionInfo collector)
    {
        if (collector.DataVersion > DataVersion) return Fit.AppTooOld;
        if (collector.DataVersion < DataVersion) return Fit.CollectorTooOld;
        if (!Version.TryParse(collector.CollectorVersion, out var version) || version == BuiltFor) return Fit.Good;
        return version > BuiltFor ? Fit.CollectorNewer : Fit.CollectorOlder;
    }
}
