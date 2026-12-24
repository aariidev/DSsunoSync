using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ArideevSunoPresence;

public partial class FullscreenLyricsWindow : Window
{
    private readonly MainWindow _owner;
    private readonly DispatcherTimer _scrollTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private int _renderedIndex = -2;
    private double _scrollFrom;
    private double _scrollTo;
    private DateTime _scrollStarted;

    public FullscreenLyricsWindow(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        CopyTheme();
        _scrollTimer.Tick += (_, _) => StepScroll();
        Loaded += (_, _) => Motion.PlayWindowEnter(this);
        Closed += (_, _) => _scrollTimer.Stop();
    }

    public void Refresh(string title, string artist, string style, BitmapSource? cover, IReadOnlyList<string> lines, int activeIndex)
    {
        TitleText.Text = title;
        ArtistText.Text = artist;
        StyleText.Text = style;
        CoverImage.Source = cover;
        BackdropImage.Source = cover;
        if (lines.Count == 0)
        {
            LyricsPanel.Children.Clear();
            LyricsPanel.Children.Add(Line("La letra aparecerá aquí cuando esté disponible.", true));
            _renderedIndex = -2;
            return;
        }

        if (LyricsPanel.Children.Count != lines.Count)
        {
            LyricsPanel.Children.Clear();
            foreach (var line in lines)
                LyricsPanel.Children.Add(Line(line, false));
        }

        if (activeIndex == _renderedIndex) return;
        _renderedIndex = activeIndex;
        for (var index = 0; index < LyricsPanel.Children.Count; index++)
        {
            if (LyricsPanel.Children[index] is not TextBlock block) continue;
            var active = index == activeIndex;
            var past = activeIndex >= 0 && index < activeIndex;
            block.FontSize = 26;
            block.FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold;
            block.Foreground = active
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(196, 190, 206));
            if (block.RenderTransform is not ScaleTransform scale)
            {
                scale = new ScaleTransform(1, 1);
                block.RenderTransformOrigin = new Point(0, 0.5);
                block.RenderTransform = scale;
            }
            var targetScale = active ? 1.08 : 1;
            var targetOpacity = active ? 1 : past ? 0.28 : 0.48;
            block.BeginAnimation(OpacityProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            block.Opacity = targetOpacity;
            scale.ScaleX = targetScale;
            scale.ScaleY = targetScale;
            if (Motion.AllowMovement)
            {
                block.BeginAnimation(OpacityProperty, Motion.Fade(active ? 0.55 : targetOpacity, targetOpacity, TimeSpan.FromMilliseconds(140)));
                block.Opacity = targetOpacity;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, Motion.Move(active ? 1 : targetScale, targetScale, TimeSpan.FromMilliseconds(160)));
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, Motion.Move(active ? 1 : targetScale, targetScale, TimeSpan.FromMilliseconds(160)));
                scale.ScaleX = targetScale;
                scale.ScaleY = targetScale;
            }
        }

        if (activeIndex >= 0 && activeIndex < LyricsPanel.Children.Count
            && LyricsPanel.Children[activeIndex] is FrameworkElement activeLine)
            ScrollActiveLine(activeLine);
    }

    private void ScrollActiveLine(FrameworkElement activeLine)
    {
        LyricsPanel.UpdateLayout();
        var offset = activeLine.TransformToAncestor(LyricsPanel).Transform(new Point(0, 0)).Y;
        var target = Math.Max(0, offset - LyricsScroll.ViewportHeight * 0.36);
        if (!Motion.AllowMovement)
        {
            LyricsScroll.ScrollToVerticalOffset(target);
            return;
        }

        _scrollFrom = LyricsScroll.VerticalOffset;
        _scrollTo = target;
        _scrollStarted = DateTime.UtcNow;
        _scrollTimer.Start();
    }

    private void StepScroll()
    {
        var progress = Math.Clamp((DateTime.UtcNow - _scrollStarted).TotalMilliseconds / 180, 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);
        LyricsScroll.ScrollToVerticalOffset(_scrollFrom + (_scrollTo - _scrollFrom) * eased);
        if (progress >= 1) _scrollTimer.Stop();
    }

    private static TextBlock Line(string text, bool empty) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 18),
        FontSize = empty ? 18 : 26,
        Opacity = empty ? 0.7 : 0.48,
        RenderTransformOrigin = new Point(0, 0.5),
        RenderTransform = new ScaleTransform(1, 1)
    };

    private void CopyTheme()
    {
        foreach (var key in new[] { "ThemeAccentBrush", "ThemeAccentStrongBrush", "ThemeControlFillBrush" })
        {
            if (_owner.Resources[key] is { } resource)
                Resources[key] = resource;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }
}
