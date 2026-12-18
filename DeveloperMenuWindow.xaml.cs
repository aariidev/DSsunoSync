using System.Windows;

namespace ArideevSunoPresence;

public partial class DeveloperMenuWindow : Window
{
    public bool DeveloperModeEnabled { get; private set; }
    public bool OpenChangelogsRequested { get; private set; }
    public bool OpenConfigFolderRequested { get; private set; }
    public bool OpenExtensionRequested { get; private set; }
    public bool CheckUpdatesRequested { get; private set; }
    public bool OpenCurrentTrackRequested { get; private set; }
    public bool CopyCurrentTrackRequested { get; private set; }
    public bool TestDiscordRequested { get; private set; }
    public bool OpenAppearanceRequested { get; private set; }
    public bool CopyDiagnosticsRequested { get; private set; }

    public DeveloperMenuWindow(bool developerModeEnabled, TrackInfo? track)
    {
        InitializeComponent();
        EnableChangelogsCheckBox.IsChecked = developerModeEnabled;
        DeveloperModeEnabled = developerModeEnabled;
        OpenChangelogsButton.IsEnabled = developerModeEnabled;

        if (track is { HasTrack: true })
        {
            CurrentTrackTitle.Text = track.Title;
            CurrentTrackArtist.Text = track.Artist;
            CurrentTrackState.Text = track.IsPlaying ? "REPRODUCIENDO" : "EN PAUSA";
            OpenCurrentTrackButton.IsEnabled = true;
            CopyCurrentTrackButton.IsEnabled = true;
        }

        DialogTransitions.Attach(this, EntryTransform, DialogScale);
        Loaded += (_, _) => DialogTransitions.AnimateIn(
            this, EntryTransform, DialogScale,
            DialogHeader, TrackCard, ShortcutSection,
            UtilitiesSection, DialogFooter);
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

    private void OpenCurrentTrack_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => OpenCurrentTrackRequested = true);

    private void CopyCurrentTrack_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => CopyCurrentTrackRequested = true);

    private void TestDiscord_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => TestDiscordRequested = true);

    private void OpenAppearance_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => OpenAppearanceRequested = true);

    private void CopyDiagnostics_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => CopyDiagnosticsRequested = true);

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => OpenConfigFolderRequested = true);

    private void OpenExtension_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => OpenExtensionRequested = true);

    private void CheckUpdates_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => CheckUpdatesRequested = true);

    private void RequestAction(Action markRequested)
    {
        DeveloperModeEnabled = EnableChangelogsCheckBox.IsChecked == true;
        markRequested();
        DialogTransitions.Close(this, true);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this, false);
    private void Close_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this);
}
