using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaColor = System.Windows.Media.Color;

namespace ArideevSunoPresence;

public static class ShareCardRenderer
{
    public static byte[] RenderPng(
        string title,
        string artist,
        string style,
        IReadOnlyList<string> lines,
        BitmapSource? cover,
        MediaColor accent,
        bool story)
    {
        var width = story ? 720 : 720;
        var height = story ? 1280 : 720;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var background = new LinearGradientBrush(
                MediaColor.FromRgb(12, 10, 16),
                Blend(accent, MediaColor.FromRgb(18, 12, 22), 0.55),
                90);
            dc.DrawRectangle(background, null, new Rect(0, 0, width, height));

            var coverSize = story ? 420 : 280;
            var coverLeft = (width - coverSize) / 2d;
            var coverTop = story ? 90 : 48;
            if (cover is not null)
                dc.DrawImage(cover, new Rect(coverLeft, coverTop, coverSize, coverSize));
            else
                dc.DrawRoundedRectangle(new SolidColorBrush(Blend(accent, Colors.Black, 0.35)), null,
                    new Rect(coverLeft, coverTop, coverSize, coverSize), 28, 28);

            var textTop = coverTop + coverSize + 28;
            DrawCentered(dc, title, 28, FontWeights.SemiBold, Colors.White, width, textTop);
            DrawCentered(dc, artist, 18, FontWeights.Normal, MediaColor.FromRgb(210, 204, 214), width, textTop + 40);
            if (!string.IsNullOrWhiteSpace(style))
                DrawCentered(dc, style, 14, FontWeights.SemiBold, accent, width, textTop + 68);

            var lyricTop = textTop + (string.IsNullOrWhiteSpace(style) ? 78 : 100);
            foreach (var line in lines.Where(item => !string.IsNullOrWhiteSpace(item)).Take(4))
            {
                DrawCentered(dc, line, 20, FontWeights.SemiBold, Colors.White, width, lyricTop);
                lyricTop += 34;
            }

            DrawCentered(dc, "SunoSync · aarideev", 12, FontWeights.Bold, accent, width, height - 42);
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static void DrawCentered(DrawingContext dc, string text, double size, FontWeight weight, MediaColor color, double width, double top)
    {
        var formatted = new FormattedText(
            text,
            System.Globalization.CultureInfo.GetCultureInfo("es-ES"),
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            size,
            new SolidColorBrush(color),
            1.25)
        {
            MaxTextWidth = width - 64,
            TextAlignment = TextAlignment.Center,
            Trimming = TextTrimming.CharacterEllipsis,
            MaxLineCount = 2
        };
        dc.DrawText(formatted, new Point(32, top));
    }

    private static MediaColor Blend(MediaColor a, MediaColor b, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return MediaColor.FromRgb(
            (byte)Math.Round(a.R + (b.R - a.R) * amount),
            (byte)Math.Round(a.G + (b.G - a.G) * amount),
            (byte)Math.Round(a.B + (b.B - a.B) * amount));
    }
}
