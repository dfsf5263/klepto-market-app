using System.Windows;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Views;

public partial class SettingsView
{
    public SettingsView()
    {
        InitializeComponent();
        // A password box can't be bound, so clear it by hand once the key has been saved.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SettingsViewModel settings)
                settings.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(settings.Key) && settings.Key.Length == 0) KeyBox.Clear(); };
        };
    }

    private void BrowseForGame(object sender, RoutedEventArgs e) => GameFolderPicker.Show(this, ((SettingsViewModel)DataContext).Addon);

    private void KeyTyped(object sender, RoutedEventArgs e) => ((SettingsViewModel)DataContext).Key = KeyBox.Password;
}
