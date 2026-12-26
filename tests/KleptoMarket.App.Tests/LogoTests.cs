using System.Windows.Media.Imaging;
using KleptoMarket.App.Shell;
using KleptoMarket.App.ViewModels;
using Xunit;

namespace KleptoMarket.App.Tests;

public sealed class LogoTests
{
    /// <summary>To write it again after changing the logo, set WRITE_ICON to the file's path.</summary>
    [Fact]
    public void The_icon_file_has_every_size() => OnWindowThread(() =>
    {
        if (Environment.GetEnvironmentVariable("WRITE_ICON") is { Length: > 0 } to) File.WriteAllBytes(to, Logo.Icon(Glow.None, Logo.IconSizes));
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "app.ico"));
        Assert.Equal(Logo.IconSizes, BitmapDecoder.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.Select(f => f.PixelWidth).Order());
    });

    [Fact]
    public void Windows_can_read_every_color_at_every_size() => OnWindowThread(() =>
    {
        foreach (var size in Logo.IconSizes[..^1])
        {
            var middles = Enum.GetValues<Glow>().Select(glow =>
            {
                using var icon = new System.Drawing.Icon(new MemoryStream(Logo.Icon(glow, size)), size, size);
                using var picture = icon.ToBitmap();
                Assert.Equal((size, 0), (picture.Width, picture.GetPixel(0, 0).A)); // see-through corners
                return picture.GetPixel(size / 2, size / 8).ToArgb(); // the coin, above the K
            }).ToList();
            Assert.Equal(middles.Count, middles.Distinct().Count());
        }
    });

    private static void OnWindowThread(Action work)
    {
        Exception? failed = null;
        var thread = new Thread(() => { try { work(); } catch (Exception e) { failed = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failed is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
    }
}
