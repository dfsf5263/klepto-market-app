using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KleptoMarket.App.Collector;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Views;

/// <summary>Round numbers for the axes.</summary>
public static class Axis
{
    /// <summary>Steps of 1, 2 or 5 times a power of ten that cover both ends, so copper always reads cleanly.</summary>
    public static IReadOnlyList<long> Ticks(long low, long high, int most = 5)
    {
        if (high <= low) (low, high) = (Math.Max(0, low - Math.Max(1, low / 10)), high + Math.Max(1, high / 10));
        long step = 1;
        for (var i = 0; Count(step) > most; i++) step = i % 3 == 1 ? step / 2 * 5 : step * 2;
        var first = low / step * step;
        return [.. Enumerable.Range(0, Count(step)).Select(i => first + i * step)];
        int Count(long s) => (int)Math.Min(int.MaxValue, (high + s - 1) / s - low / s + 1);
    }

    /// <summary>Whole local hours or days, at most this many.</summary>
    public static IReadOnlyList<DateTime> Times(DateTime from, DateTime to, int most)
    {
        foreach (var hours in new[] { 1, 2, 3, 6, 12 })
        {
            if ((to - from).TotalHours / hours > most) continue;
            return Steps(from.Date, t => t.AddHours(hours));
        }
        var days = new[] { 1, 2, 7, 14, 30, 60, 90, 180, 365, 730 }.FirstOrDefault(d => (to - from).TotalDays / d <= most, 3650);
        return Steps(from.Date, t => t.AddDays(days));

        List<DateTime> Steps(DateTime t, Func<DateTime, DateTime> next)
        {
            List<DateTime> times = [];
            for (; t <= to; t = next(t)) if (t >= from) times.Add(t);
            return times;
        }
    }

    public static string Units(long n) => n < 10_000 ? n.ToString("N0", CultureInfo.InvariantCulture)
        : n < 1_000_000 ? (n / 1000d).ToString("0.#", CultureInfo.InvariantCulture) + "K" : (n / 1_000_000d).ToString("0.#", CultureInfo.InvariantCulture) + "M";
}

/// <summary>What both charts share: colors, text, the grid and the box that follows the mouse.</summary>
public abstract class Chart : FrameworkElement
{
    protected static readonly Brush First = Frozen("#338CED"), Second = Frozen("#E76624"), Dim = Frozen("#1757AC");
    private static readonly Brush Surface = Frozen("#1C1F26"), Raised = Frozen("#272B34"), Line = Frozen("#2C313B"), Muted = Frozen("#98A0AE"), Words = Frozen("#E8EAEE");
    protected static readonly Pen Ring = FrozenPen(Surface, 2), Hair = FrozenPen(Line, 1), Cross = FrozenPen(Muted, 1);
    protected const double Top = 10, Bottom = 24, Right = 14;
    private Point? _mouse;

    protected Rect Plot { get; private set; }
    protected abstract bool IsEmpty { get; }
    protected abstract void Draw(DrawingContext dc);
    /// <summary>Where the box should point, and its lines: a color or none, the value, then what it is.</summary>
    protected abstract (double X, IReadOnlyList<(Brush? Color, string Value, string Label)> Lines)? At(Point mouse);
    protected virtual bool ShowsCross => true;

    protected static Brush Frozen(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    protected static Pen FrozenPen(Brush brush, double width)
    {
        var pen = new Pen(brush, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _mouse = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _mouse = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // so the mouse is noticed everywhere
        if (IsEmpty || ActualWidth < 120 || ActualHeight < 60) return;
        Draw(dc);
        if (_mouse is not { } mouse || !Plot.Contains(mouse) || At(mouse) is not { } at) return;
        if (ShowsCross) dc.DrawLine(Cross, new Point(at.X, Plot.Top), new Point(at.X, Plot.Bottom));

        var rows = at.Lines.Select(l => (l.Color, Value: Text(l.Value, Words, true), Label: Text(l.Label, Muted))).ToList();
        var values = rows.Max(r => r.Value.Width);
        var size = new Size(rows.Max(r => r.Label.Width) + values + 42, rows.Count * 18 + 10);
        var left = at.X + 12 + size.Width > ActualWidth ? Math.Max(0, at.X - 12 - size.Width) : at.X + 12;
        dc.DrawRoundedRectangle(Raised, Hair, new Rect(new Point(left, Plot.Top + 4), size), 5, 5);
        var y = Plot.Top + 9;
        foreach (var (color, value, label) in rows)
        {
            if (color is not null) dc.DrawLine(FrozenPen(color, 2), new Point(left + 10, y + 8), new Point(left + 20, y + 8));
            dc.DrawText(value, new Point(left + 26, y));
            dc.DrawText(label, new Point(left + 34 + values, y));
            y += 18;
        }
    }

    /// <summary>Draws the level lines and their labels, and makes room for them. Returns where a value goes.</summary>
    protected Func<double, double> Levels(DrawingContext dc, IReadOnlyList<long> ticks, Func<long, string> name)
    {
        var labels = ticks.Select(t => Text(name(t), Muted)).ToList();
        var left = labels.Max(l => l.Width) + 10;
        Plot = new Rect(left, Top, Math.Max(1, ActualWidth - left - Right), Math.Max(1, ActualHeight - Top - Bottom));
        var (plot, low, high) = (Plot, ticks[0], ticks[^1]);
        double Y(double value) => plot.Bottom - (value - low) / (high - low) * plot.Height;
        for (var i = 0; i < ticks.Count; i++)
        {
            var y = Math.Round(Y(ticks[i])) + 0.5;
            dc.DrawLine(Hair, new Point(plot.Left, y), new Point(plot.Right, y));
            dc.DrawText(labels[i], new Point(left - 10 - labels[i].Width, y - labels[i].Height / 2));
        }
        return Y;
    }

    /// <summary>A label under the plot, kept inside the chart.</summary>
    protected void Under(DrawingContext dc, string words, double x)
    {
        var text = Text(words, Muted);
        dc.DrawText(text, new Point(Math.Clamp(x - text.Width / 2, 0, Math.Max(0, ActualWidth - text.Width)), Plot.Bottom + 6));
    }

    private FormattedText Text(string words, Brush brush, bool strong = false) => new(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), 11.5, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected static DependencyProperty Input<T, TChart>(string name) => DependencyProperty.Register(name, typeof(IReadOnlyList<T>), typeof(TChart),
        new FrameworkPropertyMetadata(Array.Empty<T>(), FrameworkPropertyMetadataOptions.AffectsRender));
}

/// <summary>The market price and the cheapest price over time. The lines stop where the item wasn't listed or the data has a gap.</summary>
public sealed class PriceChart : Chart
{
    public static readonly DependencyProperty PointsProperty = Input<HistoryPoint, PriceChart>(nameof(Points));
    public IReadOnlyList<HistoryPoint> Points { get => (IReadOnlyList<HistoryPoint>)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    private static readonly TimeSpan Gap = TimeSpan.FromHours(2.5);
    private static readonly Pen Market = FrozenPen(First, 2), Cheapest = FrozenPen(Second, 2);
    protected override bool IsEmpty => Points.Count == 0;

    private double X(HistoryPoint p)
    {
        var (from, to) = (Points[0].TakenAt, Points[^1].TakenAt);
        return to == from ? Plot.Left + Plot.Width / 2 : Plot.Left + (p.TakenAt - from) / (to - from) * Plot.Width;
    }

    protected override void Draw(DrawingContext dc)
    {
        var y = Levels(dc, Axis.Ticks(Points.Min(p => Math.Min(p.Lowest, p.MarketValue)), Points.Max(p => Math.Max(p.Lowest, p.MarketValue))), Show.Money);
        var (from, to) = (Points[0].TakenAt.LocalDateTime, Points[^1].TakenAt.LocalDateTime);
        if (from == to) Under(dc, from.ToString("d MMM, h tt", CultureInfo.InvariantCulture), Plot.Left + Plot.Width / 2);
        else foreach (var t in Axis.Times(from, to, Math.Max(2, (int)(Plot.Width / 90))))
            Under(dc, t.ToString(t.TimeOfDay == TimeSpan.Zero ? "d MMM" : "h tt", CultureInfo.InvariantCulture), Plot.Left + (t - from) / (to - from) * Plot.Width);
        Trace(dc, Cheapest, Second, p => y(p.Lowest));
        Trace(dc, Market, First, p => y(p.MarketValue));
    }

    private void Trace(DrawingContext dc, Pen pen, Brush brush, Func<HistoryPoint, double> y)
    {
        List<Point> alone = [];
        var line = new StreamGeometry();
        using (var g = line.Open())
            for (var i = 0; i < Points.Count; i++)
            {
                var at = new Point(X(Points[i]), y(Points[i]));
                var starts = i == 0 || Points[i].TakenAt - Points[i - 1].TakenAt > Gap;
                if (starts) g.BeginFigure(at, false, false);
                else g.LineTo(at, true, true);
                if (starts && (i == Points.Count - 1 || Points[i + 1].TakenAt - Points[i].TakenAt > Gap)) alone.Add(at);
            }
        line.Freeze();
        dc.DrawGeometry(null, pen, line);
        foreach (var p in alone) dc.DrawEllipse(brush, null, p, 2, 2);
        dc.DrawEllipse(brush, Ring, new Point(X(Points[^1]), y(Points[^1])), 5, 5);
    }

    protected override (double, IReadOnlyList<(Brush?, string, string)>)? At(Point mouse)
    {
        var p = Points.MinBy(p => Math.Abs(X(p) - mouse.X))!;
        return (X(p), [(null, p.TakenAt.LocalDateTime.ToString("d MMM, h:mm tt", CultureInfo.InvariantCulture), ""),
            (First, Show.Money(p.MarketValue), "market price"), (Second, Show.Money(p.Lowest), "cheapest"), (null, Show.Number(p.Units), "listed")]);
    }
}

/// <summary>A column for each day: what clearly sold, with what may also have sold on top.</summary>
public sealed class SalesChart : Chart
{
    public static readonly DependencyProperty DaysProperty = Input<SaleDay, SalesChart>(nameof(Days));
    public IReadOnlyList<SaleDay> Days { get => (IReadOnlyList<SaleDay>)GetValue(DaysProperty); set => SetValue(DaysProperty, value); }
    protected override bool IsEmpty => Days.Count == 0;
    protected override bool ShowsCross => false;

    /// <summary>A few days keep their columns together on the left instead of spreading them out.</summary>
    private double Slot => Math.Min(64, Plot.Width / Days.Count);

    protected override void Draw(DrawingContext dc)
    {
        var y = Levels(dc, Axis.Ticks(0, Math.Max(1, Days.Max(d => d.Sold + d.Possible))), Axis.Units);
        var width = Math.Min(24, Slot - 2);
        var every = (int)Math.Ceiling(52 / Slot);
        for (var i = 0; i < Days.Count; i++)
        {
            var d = Days[i];
            var left = Plot.Left + Slot * i + (Slot - width) / 2;
            var (floor, sold, all) = (Plot.Bottom, y(d.Sold), y(d.Sold + d.Possible));
            Column(dc, First, left, width, sold, floor, d.Possible == 0);
            var bottom = d.Sold > 0 ? sold - 2 : floor; // a gap between the two parts
            Column(dc, Dim, left, width, all, bottom, true);
            if ((Days.Count - 1 - i) % every == 0) Under(dc, d.Day.ToString("d MMM", CultureInfo.InvariantCulture), left + width / 2);
        }
    }

    private static void Column(DrawingContext dc, Brush brush, double left, double width, double top, double bottom, bool rounded)
    {
        if (bottom - top < 0.5) return;
        var r = rounded ? Math.Min(4, Math.Min(width / 2, bottom - top)) : 0;
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(left, bottom), true, true);
            g.LineTo(new Point(left, top + r), false, false);
            g.ArcTo(new Point(left + r, top), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            g.LineTo(new Point(left + width - r, top), false, false);
            g.ArcTo(new Point(left + width, top + r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            g.LineTo(new Point(left + width, bottom), false, false);
        }
        dc.DrawGeometry(brush, null, shape);
    }

    protected override (double, IReadOnlyList<(Brush?, string, string)>)? At(Point mouse)
    {
        var i = (int)((mouse.X - Plot.Left) / Slot);
        if (i < 0 || i >= Days.Count) return null;
        var d = Days[i];
        return (Plot.Left + Slot * (i + 0.5), [(null, d.Day.ToString("d MMM", CultureInfo.InvariantCulture), d.Counted ? "" : $"{Show.Number(d.HoursSeen)} hours seen, too few to count"),
            (First, Show.Number(d.Sold), "clearly sold"), (Dim, Show.Number(d.Possible), "may have sold too")]);
    }
}
