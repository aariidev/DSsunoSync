using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ArideevSunoPresence;

/// <summary>Movimiento de SunoSync: ease-out fuerte, entradas cortas y respeto al movimiento reducido de Windows.</summary>
public static class Motion
{
    public static readonly IEasingFunction EaseOut = CreateEaseOut();

    public static bool AllowMovement =>
        SystemParameters.ClientAreaAnimation && (RenderCapability.Tier >> 16) > 0;

    public static void PlayWindowEnter(Window window)
    {
        if (window.Content is not FrameworkElement root) return;
        root.RenderTransformOrigin = new Point(0.5, 0.5);
        var translate = new TranslateTransform();
        var scale = new ScaleTransform(1, 1);
        root.RenderTransform = new TransformGroup { Children = { scale, translate } };

        if (!AllowMovement)
        {
            root.Opacity = 1;
            return;
        }

        root.Opacity = 1;
        translate.Y = 0;
        scale.ScaleX = 1;
        scale.ScaleY = 1;
        var duration = TimeSpan.FromMilliseconds(220);
        root.BeginAnimation(UIElement.OpacityProperty, Fade(0, 1, duration));
        translate.BeginAnimation(TranslateTransform.YProperty, Move(12, 0, duration));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Move(0.96, 1, duration));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Move(0.96, 1, duration));
    }

    public static void PlayMenuPage(FrameworkElement content, double fromX)
    {
        if (content.RenderTransform is not TranslateTransform transform)
        {
            transform = new TranslateTransform();
            content.RenderTransform = transform;
        }

        content.BeginAnimation(UIElement.OpacityProperty, null);
        transform.BeginAnimation(TranslateTransform.XProperty, null);
        content.Opacity = 1;
        transform.X = 0;

        if (!SystemParameters.ClientAreaAnimation) return;

        var duration = TimeSpan.FromMilliseconds(AllowMovement ? 180 : 120);
        content.BeginAnimation(UIElement.OpacityProperty, Fade(AllowMovement ? 0 : 0.35, 1, duration));
        if (AllowMovement)
            transform.BeginAnimation(TranslateTransform.XProperty, Move(fromX, 0, duration));
    }

    public static void PlaySnackbarIn(FrameworkElement snackbar, TranslateTransform translate)
    {
        snackbar.BeginAnimation(UIElement.OpacityProperty, null);
        translate.BeginAnimation(TranslateTransform.YProperty, null);
        if (!AllowMovement)
        {
            snackbar.Opacity = 1;
            translate.Y = 0;
            return;
        }

        snackbar.Opacity = 1;
        translate.Y = 0;
        var duration = TimeSpan.FromMilliseconds(180);
        snackbar.BeginAnimation(UIElement.OpacityProperty, Fade(0, 1, duration));
        translate.BeginAnimation(TranslateTransform.YProperty, Move(10, 0, duration));
    }

    public static void PlaySnackbarOut(FrameworkElement snackbar, TranslateTransform translate, Action completed)
    {
        if (!AllowMovement)
        {
            completed();
            return;
        }

        var duration = TimeSpan.FromMilliseconds(140);
        var fade = Fade(snackbar.Opacity, 0, duration);
        fade.FillBehavior = FillBehavior.HoldEnd;
        fade.Completed += (_, _) => completed();
        snackbar.BeginAnimation(UIElement.OpacityProperty, fade);
        translate.BeginAnimation(TranslateTransform.YProperty, Move(translate.Y, 8, duration));
    }

    public static DoubleAnimation Fade(double from, double to, TimeSpan duration) => new(from, to, duration)
    {
        EasingFunction = EaseOut,
        FillBehavior = FillBehavior.Stop
    };

    public static DoubleAnimation Move(double from, double to, TimeSpan duration) => new(from, to, duration)
    {
        EasingFunction = EaseOut,
        FillBehavior = FillBehavior.Stop
    };

    private static IEasingFunction CreateEaseOut()
    {
        // cubic-bezier(0.23, 1, 0.32, 1), la curva ease-out de la skill de animación.
        var spline = new KeySpline(0.23, 1, 0.32, 1);
        spline.Freeze();
        return new SplineEase(spline);
    }

    private sealed class SplineEase : EasingFunctionBase
    {
        private readonly KeySpline _spline;
        public SplineEase(KeySpline spline) => _spline = spline;
        protected override double EaseInCore(double normalizedTime) => _spline.GetSplineProgress(normalizedTime);
        protected override Freezable CreateInstanceCore() => new SplineEase(_spline);
    }
}
