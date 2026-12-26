using System.Diagnostics;
using System.Windows.Media;

namespace KleptoMarket.App.Views;

/// <summary>Scrolls the favorites past forever. It waits while the mouse is over it, so an item can be read or clicked.</summary>
public partial class Ticker
{
    private const double PixelsPerSecond = 45;
    private readonly Stopwatch _clock = new();
    private double _moved;

    public Ticker()
    {
        InitializeComponent();
        // Only runs while it can be seen.
        IsVisibleChanged += (_, _) =>
        {
            CompositionTarget.Rendering -= Move;
            if (IsVisible) CompositionTarget.Rendering += Move;
            _clock.Restart();
        };
    }

    private void Move(object? sender, EventArgs e)
    {
        var seconds = Math.Min(0.1, _clock.Elapsed.TotalSeconds); // no jump after a pause
        _clock.Restart();
        if (!IsMouseOver) _moved += seconds * PixelsPerSecond;
        // At least as long as the window, so a short list isn't shown twice at once.
        var length = Math.Max(One.ActualWidth, View.ActualWidth);
        if (length <= 0) return;
        _moved %= length;
        (OneAt.X, TwoAt.X) = (-_moved, length - _moved);
    }
}
