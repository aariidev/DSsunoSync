using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ArideevSunoPresence;

public static class DialogTransitions
{
    private sealed class State
    {
        public required TranslateTransform Translate { get; init; }
        public required ScaleTransform Scale { get; init; }
        public bool IsClosing { get; set; }
        public bool AllowClose { get; set; }
        public bool? DialogResult { get; set; }
    }

    private static readonly ConditionalWeakTable<Window, State> States = new();
    private static readonly ConditionalWeakTable<UIElement, TranslateTransform> SectionTransforms = new();

    public static void Attach(Window window, TranslateTransform translate, ScaleTransform scale)
    {
        var state = new State { Translate = translate, Scale = scale };
        States.Add(window, state);
        window.Closing += (_, args) =>
        {
            if (state.AllowClose) return;
            args.Cancel = true;
            BeginClose(window, state);
        };
        window.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape) return;
            args.Handled = true;
            Close(window);
        };
    }

    public static void AnimateIn(
        Window window,
        TranslateTransform translate,
        ScaleTransform scale,
        params UIElement[] sections)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            window.Opacity = 1;
            translate.Y = 0;
            scale.ScaleX = scale.ScaleY = 1;
            foreach (var section in sections) SetSectionVisible(section, 0);
            return;
        }

        var fadeDuration = TimeSpan.FromMilliseconds(240);
        var movementDuration = TimeSpan.FromMilliseconds(340);
        var scaleDuration = TimeSpan.FromMilliseconds(330);
        var easing = new QuinticEase { EasingMode = EasingMode.EaseOut };
        window.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, fadeDuration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        translate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(22, 0, movementDuration) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.964, 1, scaleDuration) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.964, 1, scaleDuration) { EasingFunction = easing });

        for (var index = 0; index < sections.Length; index++)
            AnimateSectionIn(sections[index], TimeSpan.FromMilliseconds(34 * index), 14);
    }

    public static void AnimateSectionIn(UIElement element, TimeSpan delay, double offset = 12)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            SetSectionVisible(element, 0);
            return;
        }

        var translate = GetSectionTransform(element);
        element.Opacity = 0;
        translate.Y = offset;
        var duration = TimeSpan.FromMilliseconds(210);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0, 1, duration)
        {
            BeginTime = delay,
            EasingFunction = easing,
            FillBehavior = FillBehavior.Stop
        };
        fade.Completed += (_, _) => SetSectionVisible(element, 0);
        element.BeginAnimation(UIElement.OpacityProperty, fade);
        translate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(offset, 0, duration)
            {
                BeginTime = delay,
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            });
    }

    private static TranslateTransform GetSectionTransform(UIElement element)
    {
        if (SectionTransforms.TryGetValue(element, out var existingTransform)) return existingTransform;

        var translate = new TranslateTransform();
        var existing = element.RenderTransform;
        if (ReferenceEquals(existing, Transform.Identity))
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
        element.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        SectionTransforms.Add(element, translate);
        return translate;
    }

    private static void SetSectionVisible(UIElement element, double offset)
    {
        var translate = GetSectionTransform(element);
        element.BeginAnimation(UIElement.OpacityProperty, null);
        translate.BeginAnimation(TranslateTransform.YProperty, null);
        element.Opacity = 1;
        translate.Y = offset;
    }

    public static void Close(Window window, bool? dialogResult = null)
    {
        if (!States.TryGetValue(window, out var state))
        {
            if (dialogResult.HasValue) window.DialogResult = dialogResult.Value;
            else window.Close();
            return;
        }

        if (state.IsClosing) return;
        state.DialogResult = dialogResult;
        BeginClose(window, state);
    }

    private static void BeginClose(Window window, State state)
    {
        if (state.IsClosing) return;
        state.IsClosing = true;
        window.IsEnabled = false;

        void CompleteClose()
        {
            state.AllowClose = true;
            if (state.DialogResult.HasValue) window.DialogResult = state.DialogResult.Value;
            else window.Close();
        }

        if (!SystemParameters.ClientAreaAnimation)
        {
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(CompleteClose));
            return;
        }

        const double exitOffset = -9;
        const double exitScale = 0.98;
        var duration = TimeSpan.FromMilliseconds(190);
        var easing = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(window.Opacity, 0, duration) { EasingFunction = easing };
        fade.Completed += (_, _) => CompleteClose();
        window.BeginAnimation(UIElement.OpacityProperty, fade);
        state.Translate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(state.Translate.Y, exitOffset, duration) { EasingFunction = easing });
        state.Scale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(state.Scale.ScaleX, exitScale, duration) { EasingFunction = easing });
        state.Scale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(state.Scale.ScaleY, exitScale, duration) { EasingFunction = easing });
    }
}
