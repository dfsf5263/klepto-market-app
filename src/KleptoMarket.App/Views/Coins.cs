using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace KleptoMarket.App.Views;

/// <summary>Writes money such as "7g 19s 43c" with each coin's letter in its own color.</summary>
public static class Coins
{
    private static readonly Dictionary<char, Brush> Colors = new() { ['g'] = Paint(0xF2, 0xC1, 0x4E), ['s'] = Paint(0xB9, 0xBF, 0xCA), ['c'] = Paint(0xD0, 0x8A, 0x56) };

    public static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached("Of", typeof(string), typeof(Coins), new PropertyMetadata("", (at, e) =>
    {
        var lines = ((TextBlock)at).Inlines;
        lines.Clear();
        foreach (var part in Split((string?)e.NewValue ?? "")) lines.Add(part is [var coin] && Colors.TryGetValue(coin, out var color) ? new Run(part) { Foreground = color } : new Run(part));
    }));
    public static string GetOf(DependencyObject at) => (string)at.GetValue(OfProperty);
    public static void SetOf(DependencyObject at, string value) => at.SetValue(OfProperty, value);

    /// <summary>The amounts and the letters apart. Words stay whole.</summary>
    public static IEnumerable<string> Split(string money)
    {
        var from = 0;
        for (var i = 1; i < money.Length; i++)
            if (Colors.ContainsKey(money[i]) && char.IsDigit(money[i - 1]))
            {
                yield return money[from..i];
                yield return money[i..(i + 1)];
                from = i + 1;
            }
        if (from < money.Length) yield return money[from..];
    }

    private static SolidColorBrush Paint(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
