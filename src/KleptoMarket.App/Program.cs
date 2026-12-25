using KleptoMarket.App.Settings;
using Velopack;

namespace KleptoMarket.App;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Must come first: the installer and updater start the app briefly to do their part. It also finishes an update that is waiting.
        VelopackApp.Build().OnBeforeUninstallFastCallback(_ => SignInStart.Remove()).Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
