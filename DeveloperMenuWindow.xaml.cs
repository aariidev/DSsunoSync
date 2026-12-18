using System.Windows;
using System.Windows.Media;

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
        DialogTransitions.Attach(this, EntryTransform, DialogScale);
        Loaded += (_, _) => DialogTransitions.AnimateIn(
            this, EntryTransform, DialogScale,
            DialogHeader, DialogIntro, FeatureCard,
            OpenChangelogsButton, ConfigFolderButton,
            ExtensionFolderButton, CheckUpdatesDialogButton, DialogFooter);
    }

    private void FeatureCheckBox_Changed(object sender, RoutedEventArgs e) =>
        OpenChangelogsButton.IsEnabled = EnableChangelogsCheckBox.IsChecked == true;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        DeveloperModeEnabled = EnableChangelogsCheckBox.IsChecked == true;
        DialogTransitions.Close(this, true);
    }

    private void OpenChangelogs_Click(object sender, RoutedEventArgs e)
    {
        DeveloperModeEnabled = EnableChangelogsCheckBox.IsChecked == true;
        if (!DeveloperModeEnabled) return;
        OpenChangelogsRequested = true;
        DialogTransitions.Close(this, true);
    }

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        OpenConfigFolderRequested = true;
        DialogTransitions.Close(this, true);
    }

    private void OpenExtension_Click(object sender, RoutedEventArgs e)
    {
        OpenExtensionRequested = true;
        DialogTransitions.Close(this, true);
    }

    private void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesRequested = true;
        DialogTransitions.Close(this, true);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this, false);
    private void Close_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this);
}
