using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MediaColor = System.Windows.Media.Color;

namespace ArideevSunoPresence;

public partial class SettingsWindow : Window
{
    private readonly bool _canUseCorsairRgb;
    public string SelectedTheme { get; private set; }

    public SettingsWindow(string selectedTheme, bool canUseCorsairRgb = false)
    {
        InitializeComponent();
        _canUseCorsairRgb = canUseCorsairRgb;
        ThemeCorsairRgbCard.Visibility = canUseCorsairRgb ? Visibility.Visible : Visibility.Collapsed;
        SelectedTheme = IsValidTheme(selectedTheme, canUseCorsairRgb) ? selectedTheme : "rose";
        UpdateSelection();
        DialogTransitions.Attach(this, EntryTransform, DialogScale);
        Loaded += (_, _) => DialogTransitions.AnimateIn(
            this, EntryTransform, DialogScale,
            DialogHeader, DialogIntro,
            ThemeNote, DialogFooter);
    }

    private static bool IsValidTheme(string theme, bool canUseCorsairRgb) =>
        (theme is "rose" or "lavender" or "ocean" or "sunset" or "forest"
            or "midnight" or "aurora" or "cyber" or "ember" or "neon" or "synthwave")
        || canUseCorsairRgb && theme == "corsair-rgb";

    private void ThemePreview_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button button
            || button.Tag is not string theme
            || !IsValidTheme(theme, _canUseCorsairRgb)) return;
        SelectedTheme = theme;
        UpdateSelection();
        ThemeSelectionAnimation.StopAnimation();
        ThemeSelectionAnimation.PlayAnimation();
    }

    private void UpdateSelection()
    {
        UpdateCard(ThemeRoseCard, SelectedTheme == "rose", "#B56C91");
        UpdateCard(ThemeLavenderCard, SelectedTheme == "lavender", "#9A83E8");
        UpdateCard(ThemeOceanCard, SelectedTheme == "ocean", "#55B8C6");
        UpdateCard(ThemeSunsetCard, SelectedTheme == "sunset", "#D99679");
        UpdateCard(ThemeForestCard, SelectedTheme == "forest", "#67B996");
        UpdateCard(ThemeMidnightCard, SelectedTheme == "midnight", "#7C91D4");
        UpdateCard(ThemeAuroraCard, SelectedTheme == "aurora", "#72CFC1");
        UpdateCard(ThemeCyberCard, SelectedTheme == "cyber", "#7E88F6");
        UpdateCard(ThemeEmberCard, SelectedTheme == "ember", "#E39A63");
        UpdateCard(ThemeNeonCard, SelectedTheme == "neon", "#6488FF");
        UpdateCard(ThemeSynthwaveCard, SelectedTheme == "synthwave", "#A978E8");
        UpdateCard(ThemeCorsairRgbCard, SelectedTheme == "corsair-rgb", "#FF244C");
    }

    private static void UpdateCard(System.Windows.Controls.Border card, bool selected, string accentHex)
    {
        var accent = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(accentHex);
        AnimateBrush(card, true, selected ? accent : MediaColor.FromRgb(48, 45, 56));
        AnimateBrush(card, false, selected
            ? MediaColor.FromArgb(42, accent.R, accent.G, accent.B)
            : MediaColor.FromRgb(23, 21, 29));
    }

    private static void AnimateBrush(System.Windows.Controls.Border card, bool isBorder, MediaColor color)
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

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        DialogTransitions.Close(this, true);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this, false);
    private void Close_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this);
}
