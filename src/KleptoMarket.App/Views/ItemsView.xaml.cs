using System.ComponentModel;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Views;

public partial class ItemsView
{
    public ItemsView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) => { if (e.NewValue is ItemsViewModel items) items.PropertyChanged += Changed; };
    }

    /// <summary>Another item's details start from the top.</summary>
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ItemsViewModel.Detail)) Details.ScrollToTop();
    }
}
