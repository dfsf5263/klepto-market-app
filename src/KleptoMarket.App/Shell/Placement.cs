using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;

namespace KleptoMarket.App.Shell;

/// <summary>Remembers which monitor the window was on, where, and how big. Windows moves it back into view if that monitor is gone.</summary>
public static class Placement
{
    public static string? Read(Window window)
    {
        var place = new Native { Length = Marshal.SizeOf<Native>() };
        return GetWindowPlacement(new WindowInteropHelper(window).Handle, ref place)
            ? JsonSerializer.Serialize(new[] { place.ShowCommand == Maximized ? 1 : 0, place.Left, place.Top, place.Right, place.Bottom }) : null;
    }

    /// <summary>Puts the window back without showing or activating it. Returns true if it should be maximized.</summary>
    public static bool Restore(Window window, string? saved)
    {
        if (saved is null) return false;
        int[]? p;
        try { p = JsonSerializer.Deserialize<int[]>(saved); }
        catch (JsonException) { return false; }
        if (p is not { Length: 5 } || p[3] - p[1] < 200 || p[4] - p[2] < 200) return false;
        var place = new Native { Length = Marshal.SizeOf<Native>(), ShowCommand = Hidden, Left = p[1], Top = p[2], Right = p[3], Bottom = p[4] };
        SetWindowPlacement(new WindowInteropHelper(window).EnsureHandle(), ref place);
        return p[0] == 1;
    }

    private const int Hidden = 0, Maximized = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct Native
    {
        public int Length, Flags, ShowCommand, MinX, MinY, MaxX, MaxY, Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr window, ref Native place);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(IntPtr window, ref Native place);
}
