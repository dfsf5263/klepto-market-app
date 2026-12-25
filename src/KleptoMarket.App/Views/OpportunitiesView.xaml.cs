using System.Windows.Controls;
using KleptoMarket.App.Collector;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Views;

public partial class OpportunitiesView
{
    private DealKey? _reading;

    public OpportunitiesView() => InitializeComponent();

    /// <summary>Starts another deal's details from the top. The hourly refresh chooses the same deal again, which shouldn't move them.</summary>
    private void DealChosen(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems is not [DealLine line] || line.Found.Key == _reading) return;
        _reading = line.Found.Key;
        Details.ScrollToTop();
    }
}
