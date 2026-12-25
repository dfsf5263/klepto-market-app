using System.Windows;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Views;

public partial class SettingsView
{
    public SettingsView()
    {
        InitializeComponent();
        // A password box can't be bound, so clear it by hand once the token has been saved.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SettingsViewModel settings)
                settings.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(settings.Token) && settings.Token.Length == 0) TokenBox.Clear(); };
        };
    }

    private void TokenTyped(object sender, RoutedEventArgs e) => ((SettingsViewModel)DataContext).Token = TokenBox.Password;
}
