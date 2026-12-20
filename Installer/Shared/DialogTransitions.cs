using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SunoSync.Setup;

/// <summary>Transiciones suaves compartidas por el instalador y el desinstalador.</summary>
public static class DialogTransitions
{
    private sealed class State
    {
        public TranslateTransform Translate { get; set; } = null;
        public ScaleTransform Scale { get; set; } = null;
        public bool IsClosing { get; set; }
        public bool AllowClose { get; set; }
    }

    private static readonly ConditionalWeakTable<Window, State> States = new ConditionalWeakTable<Window, State>();
    private static readonly ConditionalWeakTable<UIElement, TranslateTransform> SectionTransforms = new ConditionalWeakTable<UIElement, TranslateTransform>();

    public static bool AnimationsEnabled => SystemParameters.ClientAreaAnimation;

    public static void Attach(Window window, TranslateTransform translate, ScaleTransform scale, Func<bool> canClose = null)
    {
        var state = new State { Translate = translate, Scale = scale };
        States.Add(window, state);
        window.Closing += (_, args) =>
        {
            if (state.AllowClose) return;
            if (canClose != null && !canClose())
            {
                args.Cancel = true;
                return;
            }
            args.Cancel = true;
            BeginClose(window, state);
        };
    }

    public static void AnimateIn(Window window, TranslateTransform translate, ScaleTransform scale)
    {
        if (!AnimationsEnabled)
        {
            window.Opacity = 1;
            translate.Y = 0;
            scale.ScaleX = scale.ScaleY = 1;
            return;
        }

        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = easing });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.975, 1, TimeSpan.FromMilliseconds(290)) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.975, 1, TimeSpan.FromMilliseconds(290)) { EasingFunction = easing });
    }

    public static void AnimatePageIn(UIElement element, double offsetX = 22, double offsetY = 0)
    {
        var translate = GetSectionTransform(element);
        if (!AnimationsEnabled)
        {
            element.Opacity = 1;
            translate.X = 0;
            translate.Y = 0;
            return;
        }

        element.Opacity = 0;
        translate.X = offsetX;
        translate.Y = offsetY;
        var duration = TimeSpan.FromMilliseconds(240);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(offsetX, 0, duration) { EasingFunction = easing });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offsetY, 0, duration) { EasingFunction = easing });
    }

    public static void AnimateSectionIn(UIElement element, TimeSpan delay, double offset = 12)
    {
        var translate = GetSectionTransform(element, offsetX: false);
        if (!AnimationsEnabled)
        {
            element.Opacity = 1;
            translate.Y = 0;
            return;
        }

        element.Opacity = 0;
        translate.Y = offset;
        var duration = TimeSpan.FromMilliseconds(210);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0, 1, duration) { BeginTime = delay, EasingFunction = easing };
        element.BeginAnimation(UIElement.OpacityProperty, fade);
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offset, 0, duration) { BeginTime = delay, EasingFunction = easing });
    }

    private static TranslateTransform GetSectionTransform(UIElement element, bool offsetX = true)
    {
        if (SectionTransforms.TryGetValue(element, out var existingTransform)) return existingTransform;

        var translate = new TranslateTransform();
        var existing = element.RenderTransform;
        if (existing == null || ReferenceEquals(existing, Transform.Identity))
        {
            element.RenderTransform = translate;
        }
        else
        {
            var group = new TransformGroup();
            group.Children.Add(existing);
            group.Children.Add(translate);
            element.RenderTransform = group;
        }
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        SectionTransforms.Add(element, translate);
        return translate;
    }

    public static void Close(Window window)
    {
        if (!States.TryGetValue(window, out var state))
        {
            window.Close();
            return;
        }
        BeginClose(window, state);
    }

    private static void BeginClose(Window window, State state)
    {
        if (state.IsClosing) return;
        state.IsClosing = true;
        window.IsEnabled = false;

        Action completeClose = () =>
        {
            state.AllowClose = true;
            window.Close();
        };

        if (!AnimationsEnabled)
        {
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background, completeClose);
            return;
        }

        var duration = TimeSpan.FromMilliseconds(170);
        var easing = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(window.Opacity, 0, duration) { EasingFunction = easing };
        fade.Completed += (_, _) => completeClose();
        window.BeginAnimation(UIElement.OpacityProperty, fade);
        state.Translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(state.Translate.Y, -6, duration) { EasingFunction = easing });
        state.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(state.Scale.ScaleX, 0.985, duration) { EasingFunction = easing });
        state.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(state.Scale.ScaleY, 0.985, duration) { EasingFunction = easing });
    }
}
