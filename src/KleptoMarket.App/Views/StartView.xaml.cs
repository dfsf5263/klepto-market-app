using System.Windows;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Views;

public partial class StartView
{
    public StartView() => InitializeComponent();

    private void BrowseForGame(object sender, RoutedEventArgs e) => GameFolderPicker.Show(this, ((StartViewModel)DataContext).Addon);
}
