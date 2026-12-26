using System.IO;
using System.Windows;
using KleptoMarket.App.ViewModels;
using Microsoft.Win32;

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

    private void BrowseForGame(object sender, RoutedEventArgs e)
    {
        var addon = ((SettingsViewModel)DataContext).Addon;
        var picker = new OpenFolderDialog { Title = "Choose the WoW Forever folder" };
        picker.InitialDirectory = Directory.Exists(addon.Folder) ? addon.Folder : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (picker.ShowDialog(Window.GetWindow(this)) == true) addon.Choose(picker.FolderName);
    }

    private void TokenTyped(object sender, RoutedEventArgs e) => ((SettingsViewModel)DataContext).Token = TokenBox.Password;
}
