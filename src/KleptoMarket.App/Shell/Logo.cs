using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KleptoMarket.App.ViewModels;

namespace KleptoMarket.App.Shell;

/// <summary>
/// The K in braces on a coin. Every size and color is drawn from here: the top bar, the icon by the clock, and app.ico, which a test
/// writes and checks. While there is news the coin is filled with the window's color instead.
/// </summary>
public static class Logo
{
    private const string Left = "M19,15 C13.5,15 14.5,20 14.5,24.5 C14.5,29 13,32 8.5,32 C13,32 14.5,35 14.5,39.5 C14.5,44 13.5,49 19,49";
    private const string Right = "M45,15 C50.5,15 49.5,20 49.5,24.5 C49.5,29 51,32 55.5,32 C51,32 49.5,35 49.5,39.5 C49.5,44 50.5,49 45,49";
    private const string Letter = "M26,19 V45 M38.5,19 L27,32.5 L38.5,45";
    private const int Side = 64;
    private static readonly Color Gold = Color.FromRgb(242, 193, 78), Silver = Color.FromRgb(185, 191, 202), Dark = Color.FromRgb(28, 31, 38), Ink = Color.FromRgb(20, 22, 27);

    /// <summary>The sizes Windows asks an icon file for.</summary>
    public static readonly int[] IconSizes = [16, 20, 24, 32, 40, 48, 64, 256];

    /// <summary>For the top bar.</summary>
    public static ImageSource Picture { get; } = Frozen(new DrawingImage(Draw(Glow.None, small: true)));

    /// <summary>A small one gets a thinner rim, so there is room for the letter.</summary>
    private static DrawingGroup Draw(Glow glow, bool small)
    {
        var (back, letter, braces) = glow switch
        {
            Glow.Blue => (Color.FromRgb(77, 163, 255), Ink, Ink),
            Glow.Gold => (Gold, Ink, Ink),
            Glow.Grey => (Color.FromRgb(107, 114, 128), Colors.White, Colors.White),
            _ => (Dark, Gold, Silver),
        };
        var rim = glow != Glow.None ? 0 : small ? 3.5 : 4;
        var scale = glow != Glow.None ? 1 : small ? 0.92 : 0.86;
        var drawing = new DrawingGroup();
        using (var on = drawing.Open())
        {
            on.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Side, Side)); // keeps the picture square
            on.DrawEllipse(new SolidColorBrush(back), rim > 0 ? new Pen(new SolidColorBrush(Gold), rim) : null, new Point(32, 32), 31.5 - rim / 2, 31.5 - rim / 2);
            on.PushTransform(new ScaleTransform(scale, scale, 32, 32));
            foreach (var brace in new[] { Left, Right }) on.DrawGeometry(null, Line(braces, small ? 4.6 : 4.3), Geometry.Parse(brace));
            on.DrawGeometry(null, Line(letter, small ? 7 : 6.4), Geometry.Parse(Letter));
            on.Pop();
        }
        return Frozen(drawing);
    }

    private static Pen Line(Color color, double width) => new(new SolidColorBrush(color), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    private static T Frozen<T>(T thing) where T : Freezable
    {
        thing.Freeze();
        return thing;
    }

    private static BitmapSource Render(Glow glow, int size)
    {
        var visual = new DrawingVisual();
        using (var on = visual.RenderOpen())
        {
            on.PushTransform(new ScaleTransform((double)size / Side, (double)size / Side));
            on.DrawDrawing(Draw(glow, size <= 32));
        }
        var picture = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        return new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
    }

    /// <summary>An icon file holding these sizes. Only the largest is compressed, because parts of Windows can't read small compressed ones.</summary>
    public static byte[] Icon(Glow glow, params int[] sizes)
    {
        var images = sizes.Select(size => size >= 256 ? Png(Render(glow, size)) : Bitmap(Render(glow, size), size)).ToList();
        using var file = new MemoryStream();
        using var write = new BinaryWriter(file);
        write.Write((short)0); write.Write((short)1); write.Write((short)sizes.Length);
        var at = 6 + 16 * sizes.Length;
        for (var i = 0; i < sizes.Length; i++)
        {
            write.Write((byte)sizes[i]); write.Write((byte)sizes[i]); // 256 is written as 0
            write.Write((short)0); write.Write((short)1); write.Write((short)32);
            write.Write(images[i].Length); write.Write(at);
            at += images[i].Length;
        }
        foreach (var image in images) write.Write(image);
        return file.ToArray();
    }

    private static byte[] Png(BitmapSource picture)
    {
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = new MemoryStream();
        encoder.Save(file);
        return file.ToArray();
    }

    /// <summary>A header, the rows from the bottom up, then an empty mask, since the picture has its own transparency.</summary>
    private static byte[] Bitmap(BitmapSource picture, int size)
    {
        var (row, pixels) = (size * 4, new byte[size * size * 4]);
        picture.CopyPixels(pixels, row, 0);
        var mask = new byte[(size + 31) / 32 * 4 * size];
        using var file = new MemoryStream();
        using var write = new BinaryWriter(file);
        write.Write(40); write.Write(size); write.Write(size * 2); // both the picture and the mask
        write.Write((short)1); write.Write((short)32); write.Write(0); write.Write(pixels.Length + mask.Length);
        write.Write(0); write.Write(0); write.Write(0); write.Write(0);
        for (var y = size - 1; y >= 0; y--) write.Write(pixels, y * row, row);
        write.Write(mask);
        return file.ToArray();
    }
}
