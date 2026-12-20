using System.Windows;

namespace ArideevSunoPresence;

public partial class UpdatePromptWindow : Window
{
    public UpdatePromptWindow(string version, string? releaseNotes)
    {
        InitializeComponent();
        VersionText.Text = $"v{version}";
        ReleaseNotesText.Text = FormatNotes(releaseNotes);
        DialogTransitions.Attach(this, EntryTransform, DialogScale);
        Loaded += (_, _) => DialogTransitions.AnimateIn(
            this, EntryTransform, DialogScale,
            DialogHeader, VersionText, DialogFooter);
    }

    private static string FormatNotes(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return "Mejoras y correcciones para que SunoSync siga funcionando de maravilla.";

        var lines = body.Replace("\r", "").Split('\n').Select(line =>
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal)) return "";
            if (trimmed.StartsWith("### ", StringComparison.Ordinal)) return trimmed[4..];
            if (trimmed.StartsWith("## ", StringComparison.Ordinal)) return trimmed[3..];
            if (trimmed.StartsWith("# ", StringComparison.Ordinal)) return trimmed[2..];
            if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
                return "• " + trimmed[2..];
            return line;
        });
        return string.Join(Environment.NewLine, lines).Trim();
    }

    private void Update_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this, true);
    private void Later_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this, false);
}
