using System.Globalization;
using System.Text.RegularExpressions;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

/// <summary>Turns the Collector's values into words.</summary>
public static partial class Show
{
    public const long Gold = 10_000;

    /// <summary>"99g 99s 98c", leaving out the parts that are zero.</summary>
    public static string Money(long copper)
    {
        if (copper == 0) return "0c";
        var left = Math.Abs(copper);
        var parts = new[] { (left / Gold, "g"), (left / 100 % 100, "s"), (left % 100, "c") }.Where(p => p.Item1 > 0).Select(p => p.Item1.ToString("N0", CultureInfo.InvariantCulture) + p.Item2);
        return (copper < 0 ? "-" : "") + string.Join(" ", parts);
    }

    /// <summary>Only the largest part, for a quick look: "14g".</summary>
    public static string ShortMoney(long copper) => Money(copper).Split(' ')[0];

    /// <summary>Reads "4s 80c", "1g20s" or a plain number of gold such as "1.5". Null when it isn't money.</summary>
    public static long? ParseMoney(string text)
    {
        text = text.Trim().Replace(",", "").ToLowerInvariant();
        if (Amount(text) is { } gold) return (long)(gold * Gold);
        if (text.Length == 0 || !Coins().Match(text).Success) return null;
        var m = Coins().Match(text);
        long Part(int i) => m.Groups[i].Success ? long.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
        return Part(1) * Gold + Part(2) * 100 + Part(3);
    }

    [GeneratedRegex(@"^(?:([0-9]{1,7})\s*g)?\s*(?:([0-9]{1,7})\s*s)?\s*(?:([0-9]{1,7})\s*c)?$")] private static partial Regex Coins();

    /// <summary>A number of zero or more, or null.</summary>
    public static decimal? Amount(string text) => decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) && n <= 1_000_000 ? n : null;
    public static string Plain(decimal n) => n.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Type(DealType type) => type switch
    {
        DealType.Flip => "Flip", DealType.BlackwaterToAlliance => "Blackwater to Alliance (B2A)", DealType.Vendor => "Vendor", _ => "Weekly",
    };

    public static string Speed(TimeToSell? time) => time switch
    {
        null => "At once", TimeToSell.WithinADay => "Within a day", TimeToSell.OneToThreeDays => "1-3 days", TimeToSell.ThreeToSevenDays => "3-7 days",
        TimeToSell.OverAWeek => "Over a week", _ => "Not known",
    };

    public static string PerDay(SalesEstimate s) => $"About {Number(s.Expected)} ({Number(s.Low)} to {Number(s.High)})";
    public static string Number(double n) => n.ToString(n < 10 ? "0.#" : "N0", CultureInfo.InvariantCulture);
}
