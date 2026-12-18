using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MediaColor = System.Windows.Media.Color;

namespace ArideevSunoPresence;

public partial class SettingsWindow : Window
{
    public string SelectedTheme { get; private set; }

    public SettingsWindow(string selectedTheme)
    {
        InitializeComponent();
        SelectedTheme = IsValidTheme(selectedTheme) ? selectedTheme : "rose";
        UpdateSelection();
        Loaded += (_, _) => AnimateIn();
    }

    private static bool IsValidTheme(string theme) =>
        theme is "rose" or "lavender" or "ocean";

    private void ThemePreview_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button button
            || button.Tag is not string theme
            || !IsValidTheme(theme)) return;
        SelectedTheme = theme;
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        UpdateCard(ThemeRoseCard, SelectedTheme == "rose", "#B56C91");
        UpdateCard(ThemeLavenderCard, SelectedTheme == "lavender", "#9A83E8");
        UpdateCard(ThemeOceanCard, SelectedTheme == "ocean", "#55B8C6");
    }

    private static void UpdateCard(System.Windows.Controls.Border card, bool selected, string accentHex)
    {
        var accent = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(accentHex);
        card.BorderBrush = new SolidColorBrush(selected ? accent : MediaColor.FromRgb(48, 45, 56));
        card.Background = new SolidColorBrush(selected
            ? MediaColor.FromArgb(42, accent.R, accent.G, accent.B)
            : MediaColor.FromRgb(23, 21, 29));
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void AnimateIn()
    {
        var duration = TimeSpan.FromMilliseconds(190);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        EntryTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(12, 0, duration) { EasingFunction = easing });
    }
}
