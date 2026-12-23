using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using MediaColor = System.Windows.Media.Color;

namespace ArideevSunoPresence;

public partial class MainWindow
{
    private string _atmosphereThemeKey = "";
    private double _atmosphereWidth;
    private double _atmosphereHeight;
    private bool _atmosphereBuilding;

    private void BuildThemeAtmosphere(string themeKey, ThemePalette palette, ThemeBackdropMotion motion)
    {
        if (AtmosphereLayer is null) return;

        var canvas = AtmosphereLayer;
        var keyChanged = !string.Equals(_atmosphereThemeKey, themeKey, StringComparison.OrdinalIgnoreCase);
        var width = canvas.ActualWidth > 200 ? canvas.ActualWidth : (ActualWidth > 200 ? ActualWidth : 1240);
        var height = canvas.ActualHeight > 200 ? canvas.ActualHeight : (ActualHeight > 200 ? ActualHeight : 880);
        var sizeChanged = Math.Abs(width - _atmosphereWidth) > 2 || Math.Abs(height - _atmosphereHeight) > 2;

        if (!keyChanged && !sizeChanged && canvas.Children.Count > 0 && SystemParameters.ClientAreaAnimation) return;

        _atmosphereThemeKey = themeKey;
        _atmosphereWidth = width;
        _atmosphereHeight = height;
        _atmosphereBuilding = true;
        try
        {
            canvas.Children.Clear();
            canvas.BeginAnimation(OpacityProperty, null);
            if (!SystemParameters.ClientAreaAnimation)
            {
                canvas.Opacity = 0;
                return;
            }

            var rng = new AtmosphereRng(StableSeed(themeKey));
            switch (motion.Atmosphere)
            {
                case ThemeAtmosphereKind.Petals:
                    BuildPetals(canvas, width, height, palette, rng, themeKey.Contains("lavender", StringComparison.OrdinalIgnoreCase));
                    break;
                case ThemeAtmosphereKind.Bubbles:
                    BuildBubbles(canvas, width, height, palette, rng);
                    break;
                case ThemeAtmosphereKind.SunRays:
                    BuildSunRays(canvas, width, height, palette, rng);
                    break;
                case ThemeAtmosphereKind.Leaves:
                    BuildLeaves(canvas, width, height, palette, rng);
                    break;
                case ThemeAtmosphereKind.Stars:
                    BuildStarfield(canvas, width, height, palette, rng);
                    break;
                case ThemeAtmosphereKind.Aurora:
                    BuildAurora(canvas, width, height, palette, rng);
                    break;
                case ThemeAtmosphereKind.NeonGrid:
                    BuildNeonGrid(canvas, width, height, palette, rng);
                    break;
                case ThemeAtmosphereKind.Embers:
                    BuildEmbers(canvas, width, height, palette, rng);
                    break;
                case ThemeAtmosphereKind.Synthwave:
                    BuildSynthwave(canvas, width, height, palette, rng);
                    break;
                case ThemeAtmosphereKind.RgbSweep:
                    BuildRgbSweep(canvas, width, height, rng);
                    break;
            }
        }
        finally
        {
            _atmosphereBuilding = false;
        }

        if (keyChanged)
        {
            canvas.Opacity = 0;
            canvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.92, TimeSpan.FromMilliseconds(650))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else
        {
            canvas.Opacity = 0.92;
        }
    }

    private void RefreshThemeAtmosphere()
    {
        if (_atmosphereBuilding || string.IsNullOrEmpty(_atmosphereThemeKey)) return;
        if (!ThemePalettes.TryGetValue(_atmosphereThemeKey, out var palette)
            || !ThemeBackdropMotions.TryGetValue(_atmosphereThemeKey, out var motion)) return;
        var width = AtmosphereLayer.ActualWidth;
        var height = AtmosphereLayer.ActualHeight;
        if (Math.Abs(width - _atmosphereWidth) < 2 && Math.Abs(height - _atmosphereHeight) < 2) return;
        BuildThemeAtmosphere(_atmosphereThemeKey, palette, motion);
    }

    private sealed class AtmosphereRng
    {
        private uint _state;

        public AtmosphereRng(int seed)
        {
            _state = (uint)seed;
            if (_state == 0) _state = 0x9E3779B9u;
        }

        public double NextDouble()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return _state / 4294967296.0;
        }

        public int Next(int maxExclusive) => maxExclusive <= 0 ? 0 : (int)(NextDouble() * maxExclusive);

        public int Next(int minInclusive, int maxExclusive) => maxExclusive <= minInclusive ? minInclusive : minInclusive + Next(maxExclusive - minInclusive);
    }

    private static int StableSeed(string value)
    {
        var hash = 17;
        foreach (var ch in value) hash = unchecked(hash * 31 + ch);
        return hash & 0x7FFFFFFF;
    }

    private static double Rng(AtmosphereRng rng, double min, double max) => min + rng.NextDouble() * (max - min);

    private static MediaColor Alpha(MediaColor color, byte alpha) => MediaColor.FromArgb(alpha, color.R, color.G, color.B);

    private static MediaColor Mix(MediaColor first, MediaColor second, double amount) => MediaColor.FromRgb(
        (byte)Math.Clamp(Math.Round(first.R + (second.R - first.R) * amount), 0, 255),
        (byte)Math.Clamp(Math.Round(first.G + (second.G - first.G) * amount), 0, 255),
        (byte)Math.Clamp(Math.Round(first.B + (second.B - first.B) * amount), 0, 255));

    private static void Place(Canvas canvas, UIElement element, double left, double top)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        canvas.Children.Add(element);
    }

    private static RadialGradientBrush RadialBrush(MediaColor color, byte centerAlpha, byte edgeAlpha = 0)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        brush.GradientStops.Add(new GradientStop(Alpha(color, centerAlpha), 0));
        brush.GradientStops.Add(new GradientStop(Alpha(color, edgeAlpha), 1));
        return brush;
    }

    private static LinearGradientBrush LinearBrush(Point start, Point end, params (double Offset, MediaColor Color)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (offset, color) in stops)
            brush.GradientStops.Add(new GradientStop(color, offset));
        return brush;
    }

    private static DoubleAnimation LoopAnimation(
        double from,
        double to,
        double seconds,
        bool autoReverse = false,
        IEasingFunction? easing = null,
        double beginSeconds = 0)
    {
        var animation = new DoubleAnimation(from, to, TimeSpan.FromSeconds(Math.Max(0.05, seconds)))
        {
            AutoReverse = autoReverse,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = easing
        };
        if (Math.Abs(beginSeconds) > 0.001) animation.BeginTime = TimeSpan.FromSeconds(beginSeconds);
        return animation;
    }

    private static DoubleAnimationUsingKeyFrames FadeCycle(double peak, double seconds)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(Math.Max(0.1, seconds)),
            RepeatBehavior = RepeatBehavior.Forever
        };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromPercent(0.15), new SineEase { EasingMode = EasingMode.EaseOut }));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromPercent(0.76), new SineEase { EasingMode = EasingMode.EaseInOut }));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), new SineEase { EasingMode = EasingMode.EaseIn }));
        return animation;
    }

    private static void AddTwinkle(UIElement element, double minOpacity, double maxOpacity, double seconds, double beginSeconds = 0)
    {
        element.Opacity = minOpacity;
        var animation = new DoubleAnimation(minOpacity, maxOpacity, TimeSpan.FromSeconds(Math.Max(0.1, seconds)))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        if (beginSeconds > 0.001) animation.BeginTime = TimeSpan.FromSeconds(beginSeconds);
        element.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    private static void AddDepthBlobs(Canvas canvas, double width, double height, AtmosphereRng rng, MediaColor first, MediaColor second, int count)
    {
        for (var index = 0; index < count; index++)
        {
            var color = index % 2 == 0 ? first : second;
            var size = Rng(rng, 260, 460);
            var blob = new Ellipse
            {
                Width = size,
                Height = size * Rng(rng, 0.62, 0.82),
                Fill = RadialBrush(color, (byte)Rng(rng, 30, 58)),
                Opacity = 0.6,
                IsHitTestVisible = false
            };
            Place(canvas, blob, Rng(rng, -120, width - 140), Rng(rng, -90, height * 0.62));
            var translate = new TranslateTransform();
            blob.RenderTransform = translate;
            var sway = new SineEase { EasingMode = EasingMode.EaseInOut };
            translate.BeginAnimation(TranslateTransform.XProperty, LoopAnimation(-Rng(rng, 18, 44), Rng(rng, 18, 44), Rng(rng, 10, 16), true, sway));
            translate.BeginAnimation(TranslateTransform.YProperty, LoopAnimation(-Rng(rng, 12, 30), Rng(rng, 12, 30), Rng(rng, 12, 19), true, sway));
            blob.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.32, 0.66, Rng(rng, 4, 8), true, sway, Rng(rng, 0, 2)));
        }
    }

    private static void BuildPetals(Canvas canvas, double width, double height, ThemePalette palette, AtmosphereRng rng, bool lavender)
    {
        var colors = new[]
        {
            ParseThemeColor(palette.GlowPrimary),
            ParseThemeColor(palette.GlowSecondary),
            ParseThemeColor(palette.GlowTertiary),
            ParseThemeColor(palette.PrimaryStart),
            ParseThemeColor(palette.PrimaryEnd)
        };
        AddDepthBlobs(canvas, width, height, rng, colors[0], colors[1], 4);

        var count = lavender ? 20 : 18;
        for (var index = 0; index < count; index++)
        {
            var size = Rng(rng, 6.5, 13.5);
            var petalWidth = size;
            var petalHeight = size * Rng(rng, 1.35, 1.95);
            var color = colors[rng.Next(colors.Length)];
            var petal = new Ellipse
            {
                Width = petalWidth,
                Height = petalHeight,
                Fill = new SolidColorBrush(Alpha(color, (byte)Rng(rng, 70, 165))),
                Opacity = 0,
                IsHitTestVisible = false
            };
            var left = Rng(rng, -40, width + 10);
            var top = Rng(rng, -100, height * 0.72);
            Place(canvas, petal, left, top);

            var rotate = new RotateTransform(Rng(rng, 0, 360));
            var translate = new TranslateTransform();
            var group = new TransformGroup();
            group.Children.Add(rotate);
            group.Children.Add(translate);
            petal.RenderTransformOrigin = new Point(0.5, 0.5);
            petal.RenderTransform = group;

            var fallDistance = height + 170 - top;
            var fallSeconds = fallDistance / Rng(rng, 36, 62);
            translate.BeginAnimation(TranslateTransform.YProperty, LoopAnimation(0, fallDistance, fallSeconds));
            var sway = Rng(rng, 18, 46);
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-sway, sway, Rng(rng, 2.6, 4.8), true, new SineEase { EasingMode = EasingMode.EaseInOut }));
            var spin = rng.Next(2) == 0 ? 360 : -360;
            rotate.BeginAnimation(RotateTransform.AngleProperty, LoopAnimation(rotate.Angle, rotate.Angle + spin, Rng(rng, 7, 15)));
            petal.BeginAnimation(UIElement.OpacityProperty, FadeCycle(Rng(rng, 0.55, 0.92), fallSeconds));
        }

        // Destellos flotantes para dar profundidad a la escena.
        for (var index = 0; index < 10; index++)
        {
            var glow = new Ellipse
            {
                Width = Rng(rng, 2.4, 4.4),
                Height = Rng(rng, 2.4, 4.4),
                Fill = RadialBrush(colors[index % colors.Length], 220),
                IsHitTestVisible = false
            };
            Place(canvas, glow, Rng(rng, 0, width), Rng(rng, height * 0.12, height * 0.92));
            var translate = new TranslateTransform();
            glow.RenderTransform = translate;
            translate.BeginAnimation(TranslateTransform.YProperty,
                LoopAnimation(-Rng(rng, 14, 34), Rng(rng, 14, 34), Rng(rng, 4, 8), true, new SineEase { EasingMode = EasingMode.EaseInOut }));
            AddTwinkle(glow, 0.12, 0.8, Rng(rng, 2, 4.4), Rng(rng, 0, 2.5));
        }
    }

    private static void BuildBubbles(Canvas canvas, double width, double height, ThemePalette palette, AtmosphereRng rng)
    {
        var colors = new[]
        {
            ParseThemeColor(palette.GlowPrimary),
            ParseThemeColor(palette.GlowSecondary),
            ParseThemeColor(palette.GlowTertiary),
            ParseThemeColor(palette.PrimaryEnd)
        };
        AddDepthBlobs(canvas, width, height, rng, colors[0], colors[1], 4);

        for (var index = 0; index < 22; index++)
        {
            var color = colors[rng.Next(colors.Length)];
            var size = Rng(rng, 6, 28);
            var filled = rng.Next(4) == 0;
            var bubble = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = filled ? new SolidColorBrush(Alpha(color, (byte)Rng(rng, 16, 34))) : Brushes.Transparent,
                Stroke = new SolidColorBrush(Alpha(color, (byte)Rng(rng, 55, 125))),
                StrokeThickness = filled ? 0 : Rng(rng, 0.9, 1.6),
                Opacity = 0,
                IsHitTestVisible = false
            };
            var left = Rng(rng, -20, width + 10);
            var top = Rng(rng, height * 0.35, height + 30);
            Place(canvas, bubble, left, top);
            var translate = new TranslateTransform();
            bubble.RenderTransform = translate;
            var riseSeconds = Rng(rng, 9, 21);
            translate.BeginAnimation(TranslateTransform.YProperty, LoopAnimation(0, -(top + size + 80), riseSeconds));
            var wobble = Rng(rng, 10, 28);
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-wobble, wobble, Rng(rng, 2.2, 4.2), true, new SineEase { EasingMode = EasingMode.EaseInOut }));
            var fade = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(riseSeconds),
                RepeatBehavior = RepeatBehavior.Forever
            };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(Rng(rng, 0.45, 0.85), KeyTime.FromPercent(0.16), new SineEase { EasingMode = EasingMode.EaseOut }));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(Rng(rng, 0.4, 0.75), KeyTime.FromPercent(0.78), new SineEase { EasingMode = EasingMode.EaseInOut }));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), new SineEase { EasingMode = EasingMode.EaseIn }));
            bubble.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        // Peces de luz muy sutiles cruzando el fondo.
        for (var index = 0; index < 5; index++)
        {
            var color = colors[index % colors.Length];
            var fish = new Ellipse
            {
                Width = Rng(rng, 34, 64),
                Height = 4,
                Fill = LinearBrush(new Point(0, 0.5), new Point(1, 0.5), (0, Alpha(color, 0)), (0.5, Alpha(color, 110)), (1, Alpha(color, 0))),
                IsHitTestVisible = false
            };
            var left = Rng(rng, -80, width * 0.85);
            var top = Rng(rng, height * 0.14, height * 0.86);
            Place(canvas, fish, left, top);
            var translate = new TranslateTransform();
            fish.RenderTransform = translate;
            var direction = index % 2 == 0 ? 1 : -1;
            var travel = direction > 0 ? width + 160 : -(width + 160);
            translate.BeginAnimation(TranslateTransform.XProperty, LoopAnimation(0, travel, Rng(rng, 16, 28), false, null, -Rng(rng, 0, 14)));
            translate.BeginAnimation(TranslateTransform.YProperty,
                LoopAnimation(-12, 12, Rng(rng, 4, 7), true, new SineEase { EasingMode = EasingMode.EaseInOut }));
            fish.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.15, 0.55, Rng(rng, 2.4, 4.8), true, new SineEase { EasingMode = EasingMode.EaseInOut }));
        }
    }

    private static void BuildSunRays(Canvas canvas, double width, double height, ThemePalette palette, AtmosphereRng rng)
    {
        var warm = ParseThemeColor(palette.GlowPrimary);
        var gold = ParseThemeColor(palette.GlowSecondary);
        var rose = ParseThemeColor(palette.GlowTertiary);
        var colors = new[] { warm, gold, rose };

        // Sol difuso en el horizonte.
        var sunSize = Math.Min(width, height) * 0.62;
        var sun = new Ellipse
        {
            Width = sunSize,
            Height = sunSize,
            Fill = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.58),
                GradientOrigin = new Point(0.5, 0.58),
                RadiusX = 0.5,
                RadiusY = 0.5,
                GradientStops =
                {
                    new GradientStop(Alpha(gold, 125), 0),
                    new GradientStop(Alpha(warm, 75), 0.42),
                    new GradientStop(Alpha(warm, 0), 1)
                }
            },
            Opacity = 0.85,
            IsHitTestVisible = false
        };
        Place(canvas, sun, width - sunSize * 0.72, height - sunSize * 0.62);
        var sunScale = new ScaleTransform(1, 1);
        sun.RenderTransformOrigin = new Point(0.5, 0.5);
        sun.RenderTransform = sunScale;
        var softEase = new SineEase { EasingMode = EasingMode.EaseInOut };
        sunScale.BeginAnimation(ScaleTransform.ScaleXProperty, LoopAnimation(0.94, 1.06, 6.5, true, softEase));
        sunScale.BeginAnimation(ScaleTransform.ScaleYProperty, LoopAnimation(0.94, 1.06, 7.4, true, softEase, 0.6));
        sun.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.68, 0.96, 4.8, true, softEase));

        // Rayos diagonales de luz.
        var rayLength = Math.Max(width, height) * 1.55;
        for (var index = 0; index < 7; index++)
        {
            var rayHeight = Rng(rng, 24, 74);
            var color = colors[index % colors.Length];
            var ray = new Rectangle
            {
                Width = rayLength,
                Height = rayHeight,
                Fill = LinearBrush(new Point(0, 0.5), new Point(1, 0.5),
                    (0, Alpha(color, 0)),
                    (0.45, Alpha(color, (byte)Rng(rng, 34, 62))),
                    (0.68, Alpha(color, (byte)Rng(rng, 38, 70))),
                    (1, Alpha(color, 0))),
                Opacity = 0.5,
                IsHitTestVisible = false
            };
            Place(canvas, ray, width * 0.78 - rayLength / 2, height * 0.58 - rayHeight / 2);
            var rotate = new RotateTransform(Rng(rng, -108, -18));
            var translate = new TranslateTransform();
            var group = new TransformGroup();
            group.Children.Add(rotate);
            group.Children.Add(translate);
            ray.RenderTransformOrigin = new Point(0.5, 0.5);
            ray.RenderTransform = group;
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-Rng(rng, 18, 44), Rng(rng, 18, 44), Rng(rng, 5.5, 9), true, softEase, Rng(rng, 0, 2)));
            translate.BeginAnimation(TranslateTransform.YProperty,
                LoopAnimation(-Rng(rng, 8, 22), Rng(rng, 8, 22), Rng(rng, 6, 10), true, softEase, Rng(rng, 0.4, 2)));
            ray.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.24, 0.62, Rng(rng, 4.5, 8), true, softEase, Rng(rng, 0, 2)));
        }

        // Motas de polvo dorado flotando.
        for (var index = 0; index < 16; index++)
        {
            var color = colors[rng.Next(colors.Length)];
            var mote = new Ellipse
            {
                Width = Rng(rng, 2, 4.6),
                Height = Rng(rng, 2, 4.6),
                Fill = RadialBrush(Mix(color, MediaColor.FromRgb(255, 246, 224), 0.55), 220),
                IsHitTestVisible = false
            };
            Place(canvas, mote, Rng(rng, 0, width), Rng(rng, height * 0.15, height * 0.95));
            var translate = new TranslateTransform();
            mote.RenderTransform = translate;
            translate.BeginAnimation(TranslateTransform.YProperty,
                LoopAnimation(-Rng(rng, 20, 54), Rng(rng, 20, 54), Rng(rng, 5, 9), true, softEase, Rng(rng, 0, 2)));
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-Rng(rng, 12, 30), Rng(rng, 12, 30), Rng(rng, 4, 7), true, softEase, Rng(rng, 0, 2)));
            AddTwinkle(mote, 0.1, Rng(rng, 0.6, 0.9), Rng(rng, 2, 4.5), Rng(rng, 0, 2.4));
        }
    }

    private static void BuildLeaves(Canvas canvas, double width, double height, ThemePalette palette, AtmosphereRng rng)
    {
        var colors = new[]
        {
            ParseThemeColor(palette.GlowPrimary),
            ParseThemeColor(palette.GlowSecondary),
            ParseThemeColor(palette.GlowTertiary),
            ParseThemeColor(palette.PrimaryStart)
        };
        AddDepthBlobs(canvas, width, height, rng, colors[0], colors[1], 4);

        var leafGeometry = Geometry.Parse("M 0,8 C 5,-1 15,-1 20,8 C 15,17 5,17 0,8 Z");
        leafGeometry.Freeze();
        for (var index = 0; index < 15; index++)
        {
            var color = colors[rng.Next(colors.Length)];
            var scaleValue = Rng(rng, 0.7, 1.45);
            var leaf = new System.Windows.Shapes.Path
            {
                Data = leafGeometry,
                Width = 20 * scaleValue,
                Height = 16 * scaleValue,
                Stretch = Stretch.Fill,
                Fill = new SolidColorBrush(Alpha(color, (byte)Rng(rng, 90, 175))),
                Opacity = 0,
                IsHitTestVisible = false
            };
            var top = Rng(rng, -90, height * 0.72);
            Place(canvas, leaf, Rng(rng, -40, width + 10), top);
            var rotate = new RotateTransform(Rng(rng, 0, 360));
            var translate = new TranslateTransform();
            var group = new TransformGroup();
            group.Children.Add(rotate);
            group.Children.Add(translate);
            leaf.RenderTransformOrigin = new Point(0.5, 0.5);
            leaf.RenderTransform = group;
            var fallDistance = height + 160 - top;
            var fallSeconds = fallDistance / Rng(rng, 30, 52);
            translate.BeginAnimation(TranslateTransform.YProperty, LoopAnimation(0, fallDistance, fallSeconds));
            var sway = Rng(rng, 26, 58);
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-sway, sway, Rng(rng, 3.2, 5.6), true, new SineEase { EasingMode = EasingMode.EaseInOut }));
            var spin = rng.Next(2) == 0 ? 360 : -360;
            rotate.BeginAnimation(RotateTransform.AngleProperty, LoopAnimation(rotate.Angle, rotate.Angle + spin, Rng(rng, 8, 16)));
            leaf.BeginAnimation(UIElement.OpacityProperty, FadeCycle(Rng(rng, 0.5, 0.85), fallSeconds));
        }

        // Luciérnagas entre la vegetación.
        for (var index = 0; index < 20; index++)
        {
            var color = index % 3 == 0 ? colors[2] : colors[1];
            var firefly = new Ellipse
            {
                Width = Rng(rng, 3, 6),
                Height = Rng(rng, 3, 6),
                Fill = RadialBrush(Mix(color, MediaColor.FromRgb(245, 255, 200), 0.5), 235),
                IsHitTestVisible = false
            };
            Place(canvas, firefly, Rng(rng, 0, width), Rng(rng, height * 0.22, height * 0.94));
            var translate = new TranslateTransform();
            firefly.RenderTransform = translate;
            var softEase = new SineEase { EasingMode = EasingMode.EaseInOut };
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-Rng(rng, 14, 40), Rng(rng, 14, 40), Rng(rng, 3.6, 7), true, softEase, Rng(rng, 0, 2)));
            translate.BeginAnimation(TranslateTransform.YProperty,
                LoopAnimation(-Rng(rng, 12, 34), Rng(rng, 12, 34), Rng(rng, 4, 8), true, softEase, Rng(rng, 0, 2)));
            AddTwinkle(firefly, 0.04, Rng(rng, 0.65, 0.95), Rng(rng, 1.6, 3.8), Rng(rng, 0, 2.6));
        }
    }

    private static void AddStars(Canvas canvas, double width, double height, AtmosphereRng rng, MediaColor cool, MediaColor warm, int count)
    {
        for (var index = 0; index < count; index++)
        {
            var size = Rng(rng, 1.1, 2.7);
            if (rng.Next(0, 9) == 0) size = Rng(rng, 3.2, 4.8);
            var color = rng.Next(0, 3) == 0 ? warm : cool;
            var star = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = size > 3.4
                    ? RadialBrush(color, 235)
                    : new SolidColorBrush(Alpha(Mix(color, MediaColor.FromRgb(255, 255, 255), 0.55), (byte)Rng(rng, 130, 230))),
                IsHitTestVisible = false
            };
            Place(canvas, star, Rng(rng, 0, width), Rng(rng, 0, height * 0.84));
            AddTwinkle(star, Rng(rng, 0.05, 0.22), Rng(rng, 0.6, 0.98), Rng(rng, 1.8, 4.8), Rng(rng, 0, 3.6));
        }
    }

    private static void AddShootingStar(Canvas canvas, double width, double height, AtmosphereRng rng, double startX, double startY, double deltaX, double deltaY, double periodSeconds, double beginSeconds, MediaColor color)
    {
        var streak = new Rectangle
        {
            Width = 120,
            Height = 2,
            Fill = LinearBrush(new Point(0, 0.5), new Point(1, 0.5),
                (0, Alpha(color, 0)),
                (0.72, Alpha(color, 130)),
                (1, MediaColor.FromArgb(245, 255, 255, 255))),
            Opacity = 0,
            IsHitTestVisible = false
        };
        Place(canvas, streak, startX, startY);
        var rotate = new RotateTransform(Math.Atan2(deltaY, deltaX) * 180 / Math.PI);
        var translate = new TranslateTransform();
        var group = new TransformGroup();
        group.Children.Add(rotate);
        group.Children.Add(translate);
        streak.RenderTransformOrigin = new Point(1, 0.5);
        streak.RenderTransform = group;

        var period = TimeSpan.FromSeconds(periodSeconds);
        var moveX = new DoubleAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever };
        moveX.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        moveX.KeyFrames.Add(new EasingDoubleKeyFrame(deltaX, KeyTime.FromPercent(0.22), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        moveX.KeyFrames.Add(new LinearDoubleKeyFrame(deltaX, KeyTime.FromPercent(1)));
        var moveY = new DoubleAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever };
        moveY.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        moveY.KeyFrames.Add(new EasingDoubleKeyFrame(deltaY, KeyTime.FromPercent(0.22), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        moveY.KeyFrames.Add(new LinearDoubleKeyFrame(deltaY, KeyTime.FromPercent(1)));
        var fade = new DoubleAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.08)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromPercent(0.11)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.24)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        if (beginSeconds > 0.001)
        {
            moveX.BeginTime = moveY.BeginTime = fade.BeginTime = TimeSpan.FromSeconds(beginSeconds);
        }
        translate.BeginAnimation(TranslateTransform.XProperty, moveX);
        translate.BeginAnimation(TranslateTransform.YProperty, moveY);
        streak.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    private static void BuildStarfield(Canvas canvas, double width, double height, ThemePalette palette, AtmosphereRng rng)
    {
        var cool = ParseThemeColor(palette.GlowPrimary);
        var warm = ParseThemeColor(palette.GlowSecondary);
        var violet = ParseThemeColor(palette.GlowTertiary);
        AddDepthBlobs(canvas, width, height, rng, cool, violet, 4);
        AddStars(canvas, width, height, rng, Mix(cool, MediaColor.FromRgb(255, 255, 255), 0.6), Mix(warm, MediaColor.FromRgb(255, 255, 255), 0.5), 58);
        AddShootingStar(canvas, width, height, rng, width * 0.12, height * 0.08, width * 0.42, height * 0.24, 7.5, 1.2, Mix(cool, MediaColor.FromRgb(255, 255, 255), 0.7));
        AddShootingStar(canvas, width, height, rng, width * 0.58, height * 0.04, width * 0.34, height * 0.18, 11.5, 4.8, Mix(warm, MediaColor.FromRgb(255, 255, 255), 0.7));
    }

    private static System.Windows.Shapes.Path BuildAuroraRibbon(double width, double height, double top, double amplitude, double thickness, MediaColor first, MediaColor second)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(-140, top), true, true);
            context.BezierTo(new Point(width * 0.22, top - amplitude), new Point(width * 0.42, top + amplitude), new Point(width * 0.62, top - amplitude * 0.45), true, false);
            context.BezierTo(new Point(width * 0.8, top - amplitude * 1.25), new Point(width * 0.9, top + amplitude * 0.35), new Point(width + 140, top - amplitude * 0.55), true, false);
            context.LineTo(new Point(width + 140, top - amplitude * 0.55 + thickness), true, false);
            context.BezierTo(new Point(width * 0.9, top + amplitude * 0.35 + thickness), new Point(width * 0.8, top - amplitude * 1.25 + thickness), new Point(width * 0.62, top - amplitude * 0.45 + thickness), true, false);
            context.BezierTo(new Point(width * 0.42, top + amplitude + thickness), new Point(width * 0.22, top - amplitude + thickness), new Point(-140, top + thickness), true, false);
        }
        geometry.Freeze();
        return new System.Windows.Shapes.Path
        {
            Data = geometry,
            Fill = LinearBrush(new Point(0, 0), new Point(0, 1),
                (0, Alpha(first, 0)),
                (0.2, Alpha(first, 120)),
                (0.62, Alpha(second, 92)),
                (1, Alpha(second, 0))),
            Opacity = 0.45,
            Effect = new BlurEffect { Radius = 20, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance },
            IsHitTestVisible = false
        };
    }

    private static void BuildAurora(Canvas canvas, double width, double height, ThemePalette palette, AtmosphereRng rng)
    {
        var teal = ParseThemeColor(palette.GlowPrimary);
        var violet = ParseThemeColor(palette.GlowSecondary);
        var pink = ParseThemeColor(palette.GlowTertiary);
        var blue = ParseThemeColor(palette.PrimaryEnd);
        AddStars(canvas, width, height, rng, Mix(teal, MediaColor.FromRgb(255, 255, 255), 0.5), Mix(pink, MediaColor.FromRgb(255, 255, 255), 0.5), 42);

        var ribbons = new (MediaColor First, MediaColor Second, double Top, double Amp, double Thickness)[]
        {
            (teal, blue, height * 0.16, height * 0.11, 122),
            (violet, pink, height * 0.28, height * 0.14, 150),
            (teal, pink, height * 0.40, height * 0.09, 108),
            (blue, violet, height * 0.08, height * 0.08, 96)
        };
        var softEase = new SineEase { EasingMode = EasingMode.EaseInOut };
        for (var index = 0; index < ribbons.Length; index++)
        {
            var data = ribbons[index];
            var ribbon = BuildAuroraRibbon(width, height, data.Top + Rng(rng, -18, 18), data.Amp, data.Thickness, data.First, data.Second);
            canvas.Children.Add(ribbon);
            var scale = new ScaleTransform(1, 1);
            var translate = new TranslateTransform();
            var group = new TransformGroup();
            group.Children.Add(scale);
            group.Children.Add(translate);
            ribbon.RenderTransformOrigin = new Point(0.5, 0.5);
            ribbon.RenderTransform = group;
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, LoopAnimation(0.86, 1.16, Rng(rng, 5, 8.5), true, softEase, index * 0.7));
            translate.BeginAnimation(TranslateTransform.XProperty, LoopAnimation(-70, 70, Rng(rng, 6.5, 10.5), true, softEase, index * 0.5));
            translate.BeginAnimation(TranslateTransform.YProperty, LoopAnimation(-10, 12, Rng(rng, 5, 8), true, softEase, index * 0.4));
            ribbon.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.2, 0.56, Rng(rng, 4, 7.5), true, softEase, index * 0.6));
        }

        // Brillo inferior que refleja la aurora sobre el horizonte.
        var horizon = new Rectangle
        {
            Width = width,
            Height = height * 0.32,
            Fill = LinearBrush(new Point(0, 1), new Point(0, 0),
                (0, Alpha(teal, 52)),
                (0.45, Alpha(violet, 22)),
                (1, Alpha(violet, 0))),
            IsHitTestVisible = false
        };
        Place(canvas, horizon, 0, height * 0.68);
        horizon.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.45, 0.9, 5.5, true, softEase));
    }

    private static void AddScanSweep(Canvas canvas, double width, double height, MediaColor color, double periodSeconds, double heightPixels = 2.4)
    {
        var sweep = new Rectangle
        {
            Width = width * 0.82,
            Height = heightPixels,
            Fill = LinearBrush(new Point(0, 0.5), new Point(1, 0.5),
                (0, Alpha(color, 0)),
                (0.5, Alpha(color, 150)),
                (1, Alpha(color, 0))),
            Opacity = 0.65,
            IsHitTestVisible = false
        };
        Place(canvas, sweep, width * 0.09, 0);
        var translate = new TranslateTransform();
        sweep.RenderTransform = translate;
        translate.BeginAnimation(TranslateTransform.YProperty, LoopAnimation(-8, height + 8, periodSeconds));
    }

    private static void AddPerspectiveGrid(Canvas canvas, double width, double height, double horizonY, MediaColor primary, MediaColor secondary, bool withGlow)
    {
        var vanishX = width * 0.5;
        for (var index = 0; index <= 14; index++)
        {
            var bottomX = -width * 0.55 + index * (width * 2.1 / 14);
            var color = index % 2 == 0 ? primary : secondary;
            var vertical = new Line
            {
                X1 = vanishX + (bottomX - vanishX) * 0.08,
                Y1 = horizonY,
                X2 = bottomX,
                Y2 = height + 50,
                Stroke = new SolidColorBrush(Alpha(color, 92)),
                StrokeThickness = 1.15,
                IsHitTestVisible = false
            };
            canvas.Children.Add(vertical);
        }

        var horizon = new Line
        {
            X1 = 0,
            Y1 = horizonY,
            X2 = width,
            Y2 = horizonY,
            Stroke = new SolidColorBrush(Alpha(primary, 165)),
            StrokeThickness = 1.7,
            IsHitTestVisible = false
        };
        canvas.Children.Add(horizon);
        if (withGlow)
        {
            horizon.Effect = new DropShadowEffect
            {
                Color = primary,
                BlurRadius = 18,
                ShadowDepth = 0,
                Opacity = 0.85,
                RenderingBias = RenderingBias.Performance
            };
        }

        var band = new Rectangle
        {
            Width = width,
            Height = 110,
            Fill = LinearBrush(new Point(0, 0.5), new Point(0, 1),
                (0, Alpha(primary, 0)),
                (0, Alpha(primary, 0)),
                (0.42, Alpha(primary, 58)),
                (1, Alpha(primary, 0))),
            IsHitTestVisible = false
        };
        Place(canvas, band, 0, horizonY - 55);
        band.Fill = LinearBrush(new Point(0, 0), new Point(0, 1),
            (0, Alpha(primary, 0)),
            (0.45, Alpha(primary, 58)),
            (1, Alpha(primary, 0)));
        band.Opacity = 0.7;
        band.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.35, 0.85, 3.8, true, new SineEase { EasingMode = EasingMode.EaseInOut }));

        const int rows = 8;
        var previous = horizonY;
        for (var row = 1; row <= rows; row++)
        {
            var t = (double)row / rows;
            var y = horizonY + (height - horizonY + 70) * Math.Pow(t, 2.05);
            var gap = Math.Max(10, y - previous);
            previous = y;
            var color = row % 2 == 0 ? secondary : primary;
            var horizontal = new Line
            {
                X1 = 0,
                Y1 = y,
                X2 = width,
                Y2 = y,
                Stroke = new SolidColorBrush(Alpha(color, (byte)(96 + row * 6))),
                StrokeThickness = 1.05 + row * 0.05,
                IsHitTestVisible = false
            };
            var translate = new TranslateTransform();
            horizontal.RenderTransform = translate;
            canvas.Children.Add(horizontal);
            translate.BeginAnimation(TranslateTransform.YProperty, LoopAnimation(0, gap, 1.1 + gap * 0.045, false, null, -gap * 0.02));
        }
    }

    private static void BuildNeonGrid(Canvas canvas, double width, double height, ThemePalette palette, AtmosphereRng rng)
    {
        var primary = ParseThemeColor(palette.GlowPrimary);
        var secondary = ParseThemeColor(palette.GlowSecondary);
        var tertiary = ParseThemeColor(palette.GlowTertiary);
        var isCyber = string.Equals(palette.GlowPrimary, "#35E7FF", StringComparison.OrdinalIgnoreCase);
        var horizonY = height * (isCyber ? 0.56 : 0.58);

        AddStars(canvas, width, height * 0.75, rng,
            Mix(primary, MediaColor.FromRgb(255, 255, 255), 0.5),
            Mix(secondary, MediaColor.FromRgb(255, 255, 255), 0.5), 26);

        // Resplandor lejano de ciudad.
        for (var index = 0; index < 3; index++)
        {
            var color = index == 0 ? primary : index == 1 ? secondary : tertiary;
            var glow = new Ellipse
            {
                Width = Rng(rng, 320, 520),
                Height = Rng(rng, 180, 260),
                Fill = RadialBrush(color, 52),
                IsHitTestVisible = false
            };
            Place(canvas, glow, Rng(rng, -80, width - 220), horizonY - Rng(rng, 110, 190));
            var translate = new TranslateTransform();
            glow.RenderTransform = translate;
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-24, 24, Rng(rng, 8, 13), true, new SineEase { EasingMode = EasingMode.EaseInOut }, Rng(rng, 0, 2)));
            glow.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.35, 0.72, Rng(rng, 4, 7), true, new SineEase { EasingMode = EasingMode.EaseInOut }));
        }

        AddPerspectiveGrid(canvas, width, height, horizonY, primary, secondary, withGlow: true);
        AddScanSweep(canvas, width, height, primary, isCyber ? 4.2 : 5.2);

        // Partículas de neón flotando.
        var colors = new[] { primary, secondary, tertiary };
        for (var index = 0; index < 18; index++)
        {
            var color = colors[rng.Next(colors.Length)];
            var spark = rng.Next(3) == 0
                ? (Shape)new Rectangle { Width = Rng(rng, 2, 4), Height = Rng(rng, 2, 4), Fill = new SolidColorBrush(Alpha(color, 200)), IsHitTestVisible = false }
                : new Ellipse { Width = Rng(rng, 2, 4.6), Height = Rng(rng, 2, 4.6), Fill = RadialBrush(color, 220), IsHitTestVisible = false };
            Place(canvas, spark, Rng(rng, 0, width), Rng(rng, height * 0.1, height * 0.92));
            var translate = new TranslateTransform();
            spark.RenderTransform = translate;
            var softEase = new SineEase { EasingMode = EasingMode.EaseInOut };
            translate.BeginAnimation(TranslateTransform.YProperty,
                LoopAnimation(-Rng(rng, 16, 44), Rng(rng, 16, 44), Rng(rng, 4, 8), true, softEase, Rng(rng, 0, 2)));
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-Rng(rng, 12, 34), Rng(rng, 12, 34), Rng(rng, 5, 9), true, softEase, Rng(rng, 0, 2)));
            AddTwinkle(spark, 0.08, Rng(rng, 0.65, 0.95), Rng(rng, 1.8, 4.2), Rng(rng, 0, 2.4));
        }
    }

    private static void BuildEmbers(Canvas canvas, double width, double height, ThemePalette palette, AtmosphereRng rng)
    {
        var fire = ParseThemeColor(palette.GlowPrimary);
        var amber = ParseThemeColor(palette.GlowSecondary);
        var rose = ParseThemeColor(palette.GlowTertiary);
        var colors = new[] { fire, amber, rose, ParseThemeColor(palette.PrimaryEnd) };

        // Calor en la base.
        for (var index = 0; index < 4; index++)
        {
            var color = colors[index % colors.Length];
            var glow = new Ellipse
            {
                Width = Rng(rng, 300, 460),
                Height = Rng(rng, 180, 260),
                Fill = RadialBrush(color, 58),
                IsHitTestVisible = false
            };
            Place(canvas, glow, Rng(rng, -80, width - 180), height - Rng(rng, 130, 210));
            var translate = new TranslateTransform();
            glow.RenderTransform = translate;
            var softEase = new SineEase { EasingMode = EasingMode.EaseInOut };
            translate.BeginAnimation(TranslateTransform.YProperty, LoopAnimation(-14, 10, Rng(rng, 3.2, 5.6), true, softEase, Rng(rng, 0, 1.5)));
            glow.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.36, 0.78, Rng(rng, 2.8, 5.2), true, softEase, Rng(rng, 0, 1.5)));
        }

        for (var index = 0; index < 30; index++)
        {
            var color = colors[rng.Next(colors.Length)];
            var size = Rng(rng, 2.2, 5.8);
            var ember = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = index % 3 == 0
                    ? RadialBrush(Mix(color, MediaColor.FromRgb(255, 236, 190), 0.55), 235)
                    : new SolidColorBrush(Alpha(color, (byte)Rng(rng, 150, 230))),
                Opacity = 0,
                IsHitTestVisible = false
            };
            var left = Rng(rng, -10, width + 10);
            var top = Rng(rng, height * 0.38, height + 20);
            Place(canvas, ember, left, top);
            var translate = new TranslateTransform();
            ember.RenderTransform = translate;
            var riseSeconds = Rng(rng, 5.5, 12);
            translate.BeginAnimation(TranslateTransform.YProperty, LoopAnimation(0, -(top + size + 70), riseSeconds));
            var wobble = Rng(rng, 12, 32);
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-wobble, wobble, Rng(rng, 1.6, 3.2), true, new SineEase { EasingMode = EasingMode.EaseInOut }));
            var fade = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(riseSeconds),
                RepeatBehavior = RepeatBehavior.Forever
            };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(Rng(rng, 0.7, 0.98), KeyTime.FromPercent(0.12), new SineEase { EasingMode = EasingMode.EaseOut }));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(Rng(rng, 0.45, 0.85), KeyTime.FromPercent(0.55), new SineEase { EasingMode = EasingMode.EaseInOut }));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), new SineEase { EasingMode = EasingMode.EaseIn }));
            ember.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }

    private static void BuildSynthwave(Canvas canvas, double width, double height, ThemePalette palette, AtmosphereRng rng)
    {
        var violet = ParseThemeColor(palette.GlowPrimary);
        var magenta = ParseThemeColor(palette.GlowSecondary);
        var orange = ParseThemeColor(palette.GlowTertiary);
        var horizonY = height * 0.60;

        AddStars(canvas, width, height * 0.62, rng,
            Mix(violet, MediaColor.FromRgb(255, 255, 255), 0.55),
            Mix(magenta, MediaColor.FromRgb(255, 255, 255), 0.5), 44);

        var sunSize = Math.Min(width, height) * 0.36;
        var sunLeft = width * 0.64 - sunSize / 2;
        var sunTop = horizonY - sunSize * 0.78;
        var softEase = new SineEase { EasingMode = EasingMode.EaseInOut };

        var halo = new Ellipse
        {
            Width = sunSize * 1.9,
            Height = sunSize * 1.9,
            Fill = RadialBrush(magenta, 72),
            IsHitTestVisible = false
        };
        Place(canvas, halo, sunLeft + sunSize / 2 - sunSize * 0.95, sunTop + sunSize / 2 - sunSize * 0.95);
        halo.BeginAnimation(UIElement.OpacityProperty, LoopAnimation(0.45, 0.85, 4.6, true, softEase));

        var sun = new Ellipse
        {
            Width = sunSize,
            Height = sunSize,
            Fill = LinearBrush(new Point(0, 0), new Point(0, 1),
                (0, Mix(orange, MediaColor.FromRgb(255, 245, 170), 0.4)),
                (0.46, magenta),
                (1, violet)),
            OpacityMask = BuildRetroSunMask(),
            IsHitTestVisible = false
        };
        Place(canvas, sun, sunLeft, sunTop);
        var sunScale = new ScaleTransform(1, 1);
        sun.RenderTransformOrigin = new Point(0.5, 0.5);
        sun.RenderTransform = sunScale;
        sunScale.BeginAnimation(ScaleTransform.ScaleXProperty, LoopAnimation(0.97, 1.035, 6.5, true, softEase));
        sunScale.BeginAnimation(ScaleTransform.ScaleYProperty, LoopAnimation(0.97, 1.045, 7.2, true, softEase, 0.5));

        AddPerspectiveGrid(canvas, width, height, horizonY, magenta, violet, withGlow: true);
        AddScanSweep(canvas, width, height, magenta, 5.6, 2.2);

        // Destellos retro flotando sobre la ciudad.
        var colors = new[] { violet, magenta, orange };
        for (var index = 0; index < 14; index++)
        {
            var color = colors[rng.Next(colors.Length)];
            var spark = new Rectangle
            {
                Width = Rng(rng, 2, 4),
                Height = Rng(rng, 2, 4),
                Fill = new SolidColorBrush(Alpha(color, 205)),
                IsHitTestVisible = false
            };
            Place(canvas, spark, Rng(rng, 0, width), Rng(rng, height * 0.14, height * 0.9));
            var translate = new TranslateTransform();
            spark.RenderTransform = translate;
            translate.BeginAnimation(TranslateTransform.YProperty,
                LoopAnimation(-Rng(rng, 14, 38), Rng(rng, 14, 38), Rng(rng, 4, 8), true, softEase, Rng(rng, 0, 2)));
            AddTwinkle(spark, 0.08, Rng(rng, 0.65, 0.95), Rng(rng, 1.8, 4.2), Rng(rng, 0, 2.4));
        }
    }

    private static LinearGradientBrush BuildRetroSunMask()
    {
        var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        var solid = MediaColor.FromArgb(255, 0, 0, 0);
        var cut = MediaColor.FromArgb(0, 0, 0, 0);
        mask.GradientStops.Add(new GradientStop(solid, 0));
        mask.GradientStops.Add(new GradientStop(solid, 0.48));
        var positions = new (double Start, double End)[]
        {
            (0.50, 0.545), (0.585, 0.625), (0.665, 0.71), (0.75, 0.80), (0.84, 0.905)
        };
        foreach (var (start, end) in positions)
        {
            mask.GradientStops.Add(new GradientStop(cut, start));
            mask.GradientStops.Add(new GradientStop(cut, end));
            mask.GradientStops.Add(new GradientStop(solid, end + 0.004));
        }
        mask.GradientStops.Add(new GradientStop(cut, 0.965));
        mask.GradientStops.Add(new GradientStop(solid, 1));
        return mask;
    }

    private static void BuildRgbSweep(Canvas canvas, double width, double height, AtmosphereRng rng)
    {
        var travel = width + 900;
        for (var bandIndex = 0; bandIndex < 4; bandIndex++)
        {
            var bandWidth = Rng(rng, 210, 300);
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            var offsets = new[] { 0.0, 0.16, 0.34, 0.52, 0.7, 0.86, 1.0 };
            var alpha = new byte[] { 0, 34, 56, 62, 52, 30, 0 };
            for (var index = 0; index < offsets.Length; index++)
            {
                var color = CorsairRainbowColors[((index - bandIndex) % CorsairRainbowColors.Length + CorsairRainbowColors.Length) % CorsairRainbowColors.Length];
                brush.GradientStops.Add(new GradientStop(Alpha(color, alpha[index]), offsets[index]));
            }
            var band = new Rectangle
            {
                Width = bandWidth,
                Height = height * 1.9,
                Fill = brush,
                Opacity = 0.8,
                IsHitTestVisible = false
            };
            var top = -height * 0.45 + bandIndex * (bandWidth * 0.55);
            Place(canvas, band, -420, top);
            var rotate = new RotateTransform(18);
            var translate = new TranslateTransform();
            var group = new TransformGroup();
            group.Children.Add(rotate);
            group.Children.Add(translate);
            band.RenderTransformOrigin = new Point(0.5, 0.5);
            band.RenderTransform = group;
            var duration = Rng(rng, 6.5, 9.5);
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(0, travel, duration, false, null, -duration * bandIndex / 4));
            band.BeginAnimation(UIElement.OpacityProperty,
                LoopAnimation(0.55, 0.95, Rng(rng, 2.6, 5), true, new SineEase { EasingMode = EasingMode.EaseInOut }, Rng(rng, 0, 2)));
        }

        // Chispas de color viajando en diagonal.
        for (var index = 0; index < 26; index++)
        {
            var color = CorsairRainbowColors[index % CorsairRainbowColors.Length];
            var spark = new Ellipse
            {
                Width = Rng(rng, 2, 4.4),
                Height = Rng(rng, 2, 4.4),
                Fill = RadialBrush(color, 235),
                IsHitTestVisible = false
            };
            Place(canvas, spark, Rng(rng, 0, width), Rng(rng, 0, height));
            var translate = new TranslateTransform();
            spark.RenderTransform = translate;
            var softEase = new SineEase { EasingMode = EasingMode.EaseInOut };
            translate.BeginAnimation(TranslateTransform.YProperty,
                LoopAnimation(-Rng(rng, 18, 50), Rng(rng, 18, 50), Rng(rng, 4, 8), true, softEase, Rng(rng, 0, 2)));
            translate.BeginAnimation(TranslateTransform.XProperty,
                LoopAnimation(-Rng(rng, 16, 42), Rng(rng, 16, 42), Rng(rng, 5, 9), true, softEase, Rng(rng, 0, 2)));
            AddTwinkle(spark, 0.08, Rng(rng, 0.7, 1), Rng(rng, 1.6, 4.2), Rng(rng, 0, 2.4));
        }
    }
}
