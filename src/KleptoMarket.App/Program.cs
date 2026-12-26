using KleptoMarket.App.Settings;
using KleptoMarket.App.Shell;
using Velopack;

namespace KleptoMarket.App;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Must come first: the installer and updater start the app briefly to do their part. It also finishes an update that is waiting.
        VelopackApp.Build().OnAfterInstallFastCallback(_ => Icons.Refresh()).OnAfterUpdateFastCallback(_ => Icons.Refresh()).OnBeforeUninstallFastCallback(_ =>
        {
            SignInStart.Remove();
            Leftovers.Remove(SettingsStore.OwnFolder);
        }).Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
