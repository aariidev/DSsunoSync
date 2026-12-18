using System.Windows;
using System.Windows.Media.Animation;

namespace ArideevSunoPresence;

public partial class DeveloperMenuWindow : Window
{
    public bool DeveloperModeEnabled { get; private set; }
    public bool OpenChangelogsRequested { get; private set; }
    public bool OpenConfigFolderRequested { get; private set; }
    public bool OpenExtensionRequested { get; private set; }
    public bool CheckUpdatesRequested { get; private set; }

    public DeveloperMenuWindow(bool developerModeEnabled)
    {
        InitializeComponent();
        EnableChangelogsCheckBox.IsChecked = developerModeEnabled;
        DeveloperModeEnabled = developerModeEnabled;
        OpenChangelogsButton.IsEnabled = developerModeEnabled;
        Loaded += (_, _) => AnimateIn();
    }

    private void FeatureCheckBox_Changed(object sender, RoutedEventArgs e) =>
        OpenChangelogsButton.IsEnabled = EnableChangelogsCheckBox.IsChecked == true;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        DeveloperModeEnabled = EnableChangelogsCheckBox.IsChecked == true;
        DialogResult = true;
    }

    private void OpenChangelogs_Click(object sender, RoutedEventArgs e)
    {
        DeveloperModeEnabled = EnableChangelogsCheckBox.IsChecked == true;
        if (!DeveloperModeEnabled) return;
        OpenChangelogsRequested = true;
        DialogResult = true;
    }

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        OpenConfigFolderRequested = true;
        DialogResult = true;
    }

    private void OpenExtension_Click(object sender, RoutedEventArgs e)
    {
        OpenExtensionRequested = true;
        DialogResult = true;
    }

    private void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesRequested = true;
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
