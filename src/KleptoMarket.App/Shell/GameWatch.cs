using System.Diagnostics;

namespace KleptoMarket.App.Shell;

/// <summary>Notices when WoW is launched. It only asks Windows which programs are running and never touches the game.</summary>
public sealed class GameWatch(Func<bool> isRunning)
{
    private bool _running;

    public GameWatch() : this(WowIsRunning) { }

    /// <summary>True once per launch, the first time the game is seen running.</summary>
    public bool JustLaunched()
    {
        var before = _running;
        _running = isRunning();
        return _running && !before;
    }

    private static bool WowIsRunning()
    {
        var found = Process.GetProcessesByName("Wow");
        foreach (var process in found) process.Dispose();
        return found.Length > 0;
    }
}
