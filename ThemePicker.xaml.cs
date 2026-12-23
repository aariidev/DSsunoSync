using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using MediaColor = System.Windows.Media.Color;

namespace ArideevSunoPresence;

public partial class ThemePicker : UserControl
{
    private bool _canUseCorsairRgb;
    public string SelectedTheme { get; private set; } = "rose";
    public event EventHandler<string>? ThemeSelected;

    public ThemePicker()
    {
        InitializeComponent();
    }

    public static string DisplayName(string? theme) => theme switch
    {
        "lavender" => "Lavanda",
        "ocean" => "Océano",
        "sunset" => "Atardecer",
        "forest" => "Bosque",
        "midnight" => "Medianoche",
        "aurora" => "Aurora",
        "cyber" => "Cyberpunk",
        "ember" => "Brasas",
        "neon" => "Neón Tokio",
        "synthwave" => "Synthwave",
        "corsair-rgb" => "Corsair RGB",
        _ => "Rosa noche"
    };

    public void Configure(string selectedTheme, bool canUseCorsairRgb)
    {
        _canUseCorsairRgb = canUseCorsairRgb;
        ThemeCorsairRgbCard.Visibility = canUseCorsairRgb ? Visibility.Visible : Visibility.Collapsed;
        SelectedTheme = IsValidTheme(selectedTheme, canUseCorsairRgb) ? selectedTheme : "rose";
        UpdateSelection();
    }

    private static bool IsValidTheme(string theme, bool canUseCorsairRgb) =>
        (theme is "rose" or "lavender" or "ocean" or "sunset" or "forest"
            or "midnight" or "aurora" or "cyber" or "ember" or "neon" or "synthwave")
        || canUseCorsairRgb && theme == "corsair-rgb";

    private void ThemePreview_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button
            || button.Tag is not string theme
            || !IsValidTheme(theme, _canUseCorsairRgb)) return;
        SelectedTheme = theme;
        UpdateSelection();
        ThemeSelectionAnimation.StopAnimation();
        ThemeSelectionAnimation.PlayAnimation();
        ThemeSelected?.Invoke(this, theme);
    }

    private void UpdateSelection()
    {
        UpdateCard(ThemeRoseCard, SelectedTheme == "rose", "#FF6F9E");
        UpdateCard(ThemeLavenderCard, SelectedTheme == "lavender", "#B49CFF");
        UpdateCard(ThemeOceanCard, SelectedTheme == "ocean", "#32D4D8");
        UpdateCard(ThemeSunsetCard, SelectedTheme == "sunset", "#FF8A72");
        UpdateCard(ThemeForestCard, SelectedTheme == "forest", "#4BD69F");
        UpdateCard(ThemeMidnightCard, SelectedTheme == "midnight", "#6E9BFF");
        UpdateCard(ThemeAuroraCard, SelectedTheme == "aurora", "#44F0D1");
        UpdateCard(ThemeCyberCard, SelectedTheme == "cyber", "#35E7FF");
        UpdateCard(ThemeEmberCard, SelectedTheme == "ember", "#FF8A4C");
        UpdateCard(ThemeNeonCard, SelectedTheme == "neon", "#22E6FF");
        UpdateCard(ThemeSynthwaveCard, SelectedTheme == "synthwave", "#FF5CC8");
        UpdateCard(ThemeCorsairRgbCard, SelectedTheme == "corsair-rgb", "#FF244C");
    }

    private static void UpdateCard(Border card, bool selected, string accentHex)
    {
        var accent = (MediaColor)ColorConverter.ConvertFromString(accentHex);
        AnimateBrush(card, true, selected ? accent : MediaColor.FromRgb(48, 45, 56));
        AnimateBrush(card, false, selected
            ? MediaColor.FromArgb(52, accent.R, accent.G, accent.B)
            : MediaColor.FromRgb(23, 21, 29));

        if (card.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform(1, 1);
            card.RenderTransformOrigin = new Point(0.5, 0.5);
            card.RenderTransform = scale;
        }
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        scale.ScaleX = selected ? 1.028 : 1;
        scale.ScaleY = selected ? 1.028 : 1;
        if (selected && SystemParameters.ClientAreaAnimation)
        {
            var pop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(340) };
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0), new CubicEase { EasingMode = EasingMode.EaseOut }));
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.075, KeyTime.FromPercent(0.42), new CubicEase { EasingMode = EasingMode.EaseOut }));
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.028, KeyTime.FromPercent(1), new CubicEase { EasingMode = EasingMode.EaseInOut }));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop.Clone());
        }

        if (selected)
        {
            if (card.Effect is not DropShadowEffect shadow)
            {
                shadow = new DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 0,
                    Opacity = 0.38,
                    RenderingBias = RenderingBias.Performance
                };
                card.Effect = shadow;
            }
            shadow.BeginAnimation(DropShadowEffect.ColorProperty, null);
            shadow.Color = accent;
        }
        else if (card.Effect is DropShadowEffect)
        {
            card.Effect = null;
        }
    }

    private static void AnimateBrush(Border card, bool isBorder, MediaColor color)
    {
        var current = isBorder ? card.BorderBrush as SolidColorBrush : card.Background as SolidColorBrush;
        var brush = new SolidColorBrush(current?.Color ?? color);
        if (isBorder) card.BorderBrush = brush;
        else card.Background = brush;
        if (!SystemParameters.ClientAreaAnimation)
        {
            brush.Color = color;
            return;
        }

        brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(color, TimeSpan.FromMilliseconds(190))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }
}
