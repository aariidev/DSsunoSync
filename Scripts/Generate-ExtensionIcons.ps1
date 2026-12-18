[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) "BrowserExtension\icons")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase, System.Xaml

$rendererSource = @'
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public static class SunoSyncExtensionIconRenderer
{
    private static Color C(byte r, byte g, byte b, byte a = 255)
    {
        return Color.FromArgb(a, r, g, b);
    }

    public static void Render(string path, int pixelSize)
    {
        const double canvas = 512;
        var visual = new DrawingVisual();
        visual.Transform = new ScaleTransform(pixelSize / canvas, pixelSize / canvas);

        using (var dc = visual.RenderOpen())
        {
            var tile = new LinearGradientBrush(C(23, 17, 38), C(50, 19, 76), new Point(0, 0), new Point(1, 1));
            dc.DrawRoundedRectangle(tile, null, new Rect(16, 16, 480, 480), 112, 112);

            var glow = new RadialGradientBrush();
            glow.GradientStops.Add(new GradientStop(C(162, 77, 255, 92), 0));
            glow.GradientStops.Add(new GradientStop(C(162, 77, 255, 0), 1));
            dc.DrawEllipse(glow, null, new Point(256, 248), 190, 190);

            var rimGlow = new RadialGradientBrush();
            rimGlow.GradientStops.Add(new GradientStop(C(142, 70, 217, 46), 0));
            rimGlow.GradientStops.Add(new GradientStop(C(142, 70, 217, 0), 1));
            dc.DrawEllipse(rimGlow, null, new Point(256, 264), 196, 196);

            var disc = new LinearGradientBrush(C(51, 40, 79), C(12, 16, 27), new Point(0, 0), new Point(1, 1));
            var rim = new Pen(new SolidColorBrush(C(148, 112, 221, 210)), 5);
            dc.DrawEllipse(disc, rim, new Point(256, 256), 171, 171);

            dc.DrawEllipse(null, new Pen(new SolidColorBrush(C(233, 216, 255, 31)), 2), new Point(256, 256), 151, 151);
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(C(233, 216, 255, 26)), 2), new Point(256, 256), 129, 129);
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(C(233, 216, 255, 31)), 2), new Point(256, 256), 106, 106);
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(C(233, 216, 255, 23)), 2), new Point(256, 256), 83, 83);

            var neon = new LinearGradientBrush(C(101, 231, 242), C(255, 97, 199), new Point(0, 0), new Point(1, 0));
            dc.PushTransform(new RotateTransform(-10, 256, 256));
            dc.DrawRoundedRectangle(neon, null, new Rect(230, 147, 30, 151), 14, 14);
            dc.DrawRoundedRectangle(neon, null, new Rect(323, 128, 30, 151), 14, 14);
            dc.DrawGeometry(neon, null, Geometry.Parse("M 241,158 C 274,135 314,130 352,144 L 352,171 C 313,159 272,164 241,187 Z"));
            dc.PushTransform(new RotateTransform(-20, 216, 298));
            dc.DrawEllipse(neon, null, new Point(216, 298), 35, 23);
            dc.Pop();
            dc.PushTransform(new RotateTransform(-20, 309, 279));
            dc.DrawEllipse(neon, null, new Point(309, 279), 35, 23);
            dc.Pop();
            dc.Pop();

            dc.DrawEllipse(new SolidColorBrush(C(21, 19, 33)), new Pen(new SolidColorBrush(C(182, 154, 255, 230)), 5), new Point(256, 256), 20, 20);
            dc.DrawEllipse(new SolidColorBrush(C(101, 231, 242)), null, new Point(256, 256), 6, 6);
        }

        var bitmap = new RenderTargetBitmap(pixelSize, pixelSize, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(path)) encoder.Save(stream);
    }
}
'@

$wpfReferences = [AppDomain]::CurrentDomain.GetAssemblies() |
    Where-Object { $_.GetName().Name -in @("WindowsBase", "PresentationCore", "PresentationFramework", "System.Xaml") } |
    Select-Object -ExpandProperty Location
if ($wpfReferences.Count -lt 4) {
    throw "No se pudieron resolver las referencias de WPF para generar los iconos."
}
Add-Type -TypeDefinition $rendererSource -ReferencedAssemblies $wpfReferences

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
foreach ($size in @(16, 32, 48, 128)) {
    [SunoSyncExtensionIconRenderer]::Render((Join-Path $OutputDirectory "icon$size.png"), $size)
}
Write-Host "Iconos de SunoSync generados en $OutputDirectory" -ForegroundColor Green
