using System.IO;
using System.Windows;
using KleptoMarket.App.ViewModels;
using Microsoft.Win32;

namespace KleptoMarket.App.Views;

public static class GameFolderPicker
{
    public static void Show(DependencyObject from, AddonViewModel addon)
    {
        var picker = new OpenFolderDialog { Title = "Choose the WoW Forever folder" };
        picker.InitialDirectory = Directory.Exists(addon.Folder) ? addon.Folder : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (picker.ShowDialog(Window.GetWindow(from)) == true) addon.Choose(picker.FolderName);
    }
}
