using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;
using MediaColor = System.Windows.Media.Color;

namespace ArideevSunoPresence;

internal static class QrArtRenderer
{
    private const int QuietZone = 4;

    public static byte[] RenderPng(string payload, MediaColor accent, MediaColor accentStrong)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.H);
        var matrix = data.ModuleMatrix;
        var modules = matrix.Count;
        const int pixelsPerModule = 16;
        var size = modules * pixelsPerModule;

        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            var background = new LinearGradientBrush(
                MediaColor.FromRgb(255, 252, 254),
                MediaColor.FromRgb(246, 236, 244),
                45);
            drawing.DrawRectangle(background, null, new Rect(0, 0, size, size));

            var moduleBrush = new SolidColorBrush(Darken(accent, 0.62));
            var finderBrush = new SolidColorBrush(Darken(accentStrong, 0.28));
            moduleBrush.Freeze();
            finderBrush.Freeze();

            for (var y = 0; y < modules; y++)
            {
                for (var x = 0; x < modules; x++)
                {
                    if (!matrix[y][x] || IsFinderModule(x, y, modules) || IsLogoModule(x, y, modules))
                        continue;

                    var rect = new Rect(
                        x * pixelsPerModule + 1.1,
                        y * pixelsPerModule + 1.1,
                        pixelsPerModule - 2.2,
                        pixelsPerModule - 2.2);
                    drawing.DrawRoundedRectangle(moduleBrush, null, rect, 2.4, 2.4);
                }
            }

            DrawFinder(drawing, QuietZone, QuietZone, pixelsPerModule, finderBrush, background);
            DrawFinder(drawing, modules - QuietZone - 7, QuietZone, pixelsPerModule, finderBrush, background);
            DrawFinder(drawing, QuietZone, modules - QuietZone - 7, pixelsPerModule, finderBrush, background);
            DrawLogo(drawing, size, accentStrong);
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static void DrawFinder(
        DrawingContext drawing,
        int moduleX,
        int moduleY,
        int pixelsPerModule,
        Brush finderBrush,
        Brush background)
    {
        var outer = new Rect(
            moduleX * pixelsPerModule,
            moduleY * pixelsPerModule,
            7 * pixelsPerModule,
            7 * pixelsPerModule);
        drawing.DrawRoundedRectangle(finderBrush, null, outer, 10, 10);

        var middle = new Rect(
            outer.X + pixelsPerModule,
            outer.Y + pixelsPerModule,
            5 * pixelsPerModule,
            5 * pixelsPerModule);
        drawing.DrawRoundedRectangle(background, null, middle, 6, 6);

        var inner = new Rect(
            outer.X + 2 * pixelsPerModule,
            outer.Y + 2 * pixelsPerModule,
            3 * pixelsPerModule,
            3 * pixelsPerModule);
        drawing.DrawRoundedRectangle(finderBrush, null, inner, 4, 4);
    }

    private static void DrawLogo(DrawingContext drawing, int size, MediaColor accentStrong)
    {
        var logoSize = size * 0.15;
        var left = (size - logoSize) / 2;
        var top = (size - logoSize) / 2;
        var badge = new Rect(left - 7, top - 7, logoSize + 14, logoSize + 14);
        drawing.DrawRoundedRectangle(Brushes.White, new Pen(new SolidColorBrush(accentStrong), 2), badge, 16, 16);

        var logo = LoadLogo();
        if (logo is not null)
            drawing.DrawImage(logo, new Rect(left, top, logoSize, logoSize));
    }

    private static BitmapImage? LoadLogo()
    {
        foreach (var uri in new[]
                 {
                     "pack://application:,,,/Assets/Arideev.png",
                     "pack://application:,,,/SunoSync;component/Assets/Arideev.png"
                 })
        {
            try
            {
                var logo = new BitmapImage();
                logo.BeginInit();
                logo.UriSource = new Uri(uri, UriKind.Absolute);
                logo.CacheOption = BitmapCacheOption.OnLoad;
                logo.EndInit();
                logo.Freeze();
                return logo;
            }
            catch
            {
                // Prueba la siguiente ruta del logo.
            }
        }

        return null;
    }

    private static bool IsFinderModule(int x, int y, int modules)
    {
        return InFinder(x, y, QuietZone, QuietZone)
            || InFinder(x, y, modules - QuietZone - 7, QuietZone)
            || InFinder(x, y, QuietZone, modules - QuietZone - 7);
    }

    private static bool InFinder(int x, int y, int originX, int originY) =>
        x >= originX && x < originX + 7 && y >= originY && y < originY + 7;

    private static bool IsLogoModule(int x, int y, int modules)
    {
        var center = modules / 2.0;
        var radius = Math.Max(2.6, modules * 0.09);
        var dx = x + 0.5 - center;
        var dy = y + 0.5 - center;
        return dx * dx + dy * dy <= radius * radius;
    }

    private static MediaColor Darken(MediaColor color, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return MediaColor.FromRgb(
            (byte)(color.R * (1 - amount)),
            (byte)(color.G * (1 - amount)),
            (byte)(color.B * (1 - amount)));
    }
}
