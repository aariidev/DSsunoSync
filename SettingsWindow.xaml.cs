using System.Windows;

namespace ArideevSunoPresence;

public partial class SettingsWindow : Window
{
    public string SelectedTheme { get; private set; }

    public SettingsWindow(string selectedTheme, bool canUseCorsairRgb = false)
    {
        InitializeComponent();
        ThemePickerControl.Configure(selectedTheme, canUseCorsairRgb);
        SelectedTheme = ThemePickerControl.SelectedTheme;
        ThemePickerControl.ThemeSelected += (_, theme) => SelectedTheme = theme;
        DialogTransitions.Attach(this, EntryTransform, DialogScale);
        Loaded += (_, _) => DialogTransitions.AnimateIn(
            this, EntryTransform, DialogScale,
            DialogHeader, DialogIntro, ThemePickerControl, DialogFooter);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        SelectedTheme = ThemePickerControl.SelectedTheme;
        DialogTransitions.Close(this, true);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this, false);
    private void Close_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this);
}
