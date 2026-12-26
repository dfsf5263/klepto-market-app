using System.Windows.Controls;
using System.Windows.Input;

namespace KleptoMarket.App.Views;

public partial class FavoritesView
{
    public FavoritesView() => InitializeComponent();

    /// <summary>Enter saves the box, just like leaving it.</summary>
    private void PriceKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}
