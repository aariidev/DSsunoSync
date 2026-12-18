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

    public static void AnimateIn(Window window, TranslateTransform translate, ScaleTransform scale)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            window.Opacity = 1;
            translate.Y = 0;
            scale.ScaleX = scale.ScaleY = 1;
            return;
        }

        var duration = TimeSpan.FromMilliseconds(190);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        window.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        translate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(12, 0, duration) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(scale.ScaleX, 1, duration) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(scale.ScaleY, 1, duration) { EasingFunction = easing });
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

        const double exitOffset = 7;
        const double exitScale = 0.985;
        var duration = TimeSpan.FromMilliseconds(160);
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
