using System.Runtime.InteropServices;

namespace KleptoMarket.App.Shell;

/// <summary>Windows remembers each program's icon. After an update this makes it look again, so the taskbar and Start menu don't keep an old one.</summary>
public static class Icons
{
    private const int IconsChanged = 0x08000000;

    public static void Refresh() => SHChangeNotify(IconsChanged, 0, 0, 0);

    [DllImport("shell32.dll")] private static extern void SHChangeNotify(int what, uint flags, nint first, nint second);
}
