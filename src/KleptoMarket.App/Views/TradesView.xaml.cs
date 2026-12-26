namespace KleptoMarket.App.Views;

public partial class TradesView
{
    private const double RoomForBoth = 900, UnsoldWidth = 270;

    public TradesView()
    {
        InitializeComponent();
        // In a small window the trades need all the room.
        SizeChanged += (_, e) => UnsoldColumn.Width = new System.Windows.GridLength(e.NewSize.Width >= RoomForBoth ? UnsoldWidth : 0);
    }
}
