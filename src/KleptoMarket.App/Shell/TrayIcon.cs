using System.IO;
using KleptoMarket.App.ViewModels;
using Forms = System.Windows.Forms;
using Draw = System.Drawing;

namespace KleptoMarket.App.Shell;

/// <summary>The icon by the clock. It takes the window's color, and never shows a balloon or notification.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon = new() { Visible = true };
    private readonly Dictionary<Glow, Draw.Icon> _icons = Enum.GetValues<Glow>().ToDictionary(g => g, Paint);

    public TrayIcon(Action open, Action quit)
    {
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
        _icon.ContextMenuStrip = new Forms.ContextMenuStrip();
        _icon.ContextMenuStrip.Items.Add("Open Klepto Market", null, (_, _) => open());
        _icon.ContextMenuStrip.Items.Add("Quit", null, (_, _) => quit());
        Show(Glow.None, "Klepto Market");
    }

    public void Show(Glow glow, string text)
    {
        _icon.Icon = _icons[glow];
        _icon.Text = text.Length > 127 ? text[..127] : text; // Windows allows no more
    }

    private static Draw.Icon Paint(Glow glow)
    {
        var size = Forms.SystemInformation.SmallIconSize;
        using var file = new MemoryStream(Logo.Icon(glow, size.Width));
        return new Draw.Icon(file, size);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        foreach (var icon in _icons.Values) icon.Dispose();
    }
}
