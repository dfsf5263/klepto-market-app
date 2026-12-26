using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace KleptoMarket.App.Tests;

public class HeaderTests
{
    private const double Around = 8 + 4 + 2, Spare = 2; // left of the name, between it and the arrow, right of the arrow

    [Fact]
    public void Every_column_has_room_for_its_name_and_the_sorting_arrow()
    {
        var narrow = new List<string>();
        var seen = 0;
        foreach (var file in Directory.EnumerateFiles(Views(), "*.xaml"))
            foreach (var column in XDocument.Load(file).Descendants().Where(e => e.Name.LocalName.StartsWith("DataGrid", StringComparison.Ordinal) && e.Name.LocalName.EndsWith("Column", StringComparison.Ordinal)))
            {
                if (column.Attribute("Header")?.Value is not { } name || !double.TryParse(column.Attribute("Width")?.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var width)) continue;
                seen++;
                var needed = Math.Ceiling(WidthOf(name, 13) + WidthOf("\u25BC", 10) + Around + Spare);
                if (width < needed) narrow.Add($"{Path.GetFileName(file)}: {name} is {width}, needs {needed}");
            }
        Assert.True(seen > 10);
        Assert.Empty(narrow);
    }

    private static double WidthOf(string text, double size) =>
        new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, Brushes.Black, null, TextFormattingMode.Display, 1).WidthIncludingTrailingWhitespace;

    private static string Views([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "KleptoMarket.App", "Views");
}
