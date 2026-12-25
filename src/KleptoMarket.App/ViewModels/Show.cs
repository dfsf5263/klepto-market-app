using System.Globalization;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

/// <summary>Turns the Collector's values into words.</summary>
public static class Show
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

    public static string Type(DealType type) => type switch
    {
        DealType.Flip => "Flip", DealType.BlackwaterToAlliance => "Blackwater to Alliance", DealType.Vendor => "Vendor", _ => "Weekly",
    };

    public static string Speed(TimeToSell? time) => time switch
    {
        null => "At once", TimeToSell.WithinADay => "Within a day", TimeToSell.OneToThreeDays => "1-3 days", TimeToSell.ThreeToSevenDays => "3-7 days",
        TimeToSell.OverAWeek => "Over a week", _ => "Not known",
    };

    public static string Number(double n) => n.ToString(n < 10 ? "0.#" : "N0", CultureInfo.InvariantCulture);
}
