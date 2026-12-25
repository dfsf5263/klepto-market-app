using System.Runtime.InteropServices;
using KleptoMarket.App.ViewModels;
using Forms = System.Windows.Forms;
using Draw = System.Drawing;

namespace KleptoMarket.App.Shell;

/// <summary>The icon by the clock. It takes the window's color, and never shows a balloon or notification.</summary>
public sealed partial class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon = new() { Visible = true };
    private readonly Dictionary<Glow, Draw.Icon> _icons = Enum.GetValues<Glow>().ToDictionary(g => g, Paint);

    public TrayIcon(Action open, Action quit)
    {
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
        _icon.ContextMenuStrip = new Forms.ContextMenuStrip();
        _icon.ContextMenuStrip.Items.Add("Open KleptoMarket", null, (_, _) => open());
        _icon.ContextMenuStrip.Items.Add("Quit", null, (_, _) => quit());
        Show(Glow.None, "KleptoMarket");
    }

    public void Show(Glow glow, string text)
    {
        _icon.Icon = _icons[glow];
        _icon.Text = text.Length > 127 ? text[..127] : text; // Windows allows no more
    }

    private static Draw.Icon Paint(Glow glow)
    {
        var (back, letter) = glow switch
        {
            Glow.Blue => (Draw.Color.FromArgb(77, 163, 255), Draw.Color.FromArgb(20, 22, 27)),
            Glow.Gold => (Draw.Color.FromArgb(242, 193, 78), Draw.Color.FromArgb(20, 22, 27)),
            Glow.Grey => (Draw.Color.FromArgb(107, 114, 128), Draw.Color.White),
            _ => (Draw.Color.FromArgb(28, 31, 38), Draw.Color.FromArgb(242, 193, 78)),
        };
        using var picture = new Draw.Bitmap(32, 32);
        using (var g = Draw.Graphics.FromImage(picture))
        using (var fill = new Draw.SolidBrush(back))
        using (var pen = new Draw.SolidBrush(letter))
        using (var font = new Draw.Font("Segoe UI", 20, Draw.FontStyle.Bold, Draw.GraphicsUnit.Pixel))
        using (var middle = new Draw.StringFormat { Alignment = Draw.StringAlignment.Center, LineAlignment = Draw.StringAlignment.Center })
        {
            g.SmoothingMode = Draw.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = Draw.Text.TextRenderingHint.AntiAliasGridFit;
            g.FillEllipse(fill, 0, 0, 31, 31);
            g.DrawString("K", font, pen, new Draw.RectangleF(0, 0, 32, 32), middle);
        }
        var handle = picture.GetHicon();
        try { return (Draw.Icon)Draw.Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        foreach (var icon in _icons.Values) icon.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);
}
