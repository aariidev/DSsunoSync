using System.Windows;

namespace ArideevSunoPresence;

public partial class AriDeveloperMenuWindow : Window
{
    public bool OpenChangelogsRequested { get; private set; }
    public bool TestDiscordRequested { get; private set; }
    public bool CopyDiagnosticsRequested { get; private set; }
    public bool RestartBridgeRequested { get; private set; }
    public bool OpenExtensionRequested { get; private set; }
    public bool OpenConfigRequested { get; private set; }
    public bool CheckUpdatesRequested { get; private set; }

    public AriDeveloperMenuWindow()
    {
        InitializeComponent();
        DialogTransitions.Attach(this, EntryTransform, DialogScale);
        Loaded += (_, _) => DialogTransitions.AnimateIn(
            this, EntryTransform, DialogScale,
            DialogHeader, AccessCard, ShortcutSection,
            UtilitiesSection, DialogFooter);
    }

    private void OpenChangelogs_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => OpenChangelogsRequested = true);

    private void TestDiscord_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => TestDiscordRequested = true);

    private void CopyDiagnostics_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => CopyDiagnosticsRequested = true);

    private void RestartBridge_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => RestartBridgeRequested = true);

    private void OpenExtension_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => OpenExtensionRequested = true);

    private void OpenConfig_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => OpenConfigRequested = true);

    private void CheckUpdates_Click(object sender, RoutedEventArgs e) =>
        RequestAction(() => CheckUpdatesRequested = true);

    private void RequestAction(Action markRequested)
    {
        markRequested();
        DialogTransitions.Close(this, true);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this);
}
