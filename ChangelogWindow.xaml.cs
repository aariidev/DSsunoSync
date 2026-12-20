using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;

namespace ArideevSunoPresence;

public partial class ChangelogWindow : Window
{
    private readonly GitHubUpdateService _releaseService = new();
    private readonly CancellationTokenSource _loadCancellation = new();
    private readonly string _currentVersionTag;

    public ChangelogWindow()
    {
        InitializeComponent();
        _currentVersionTag = $"v{SyncVersion.syncV}";
        Loaded += async (_, _) =>
        {
            DialogTransitions.AnimateIn(
                this, EntryTransform, DialogScale,
                DialogHeader, LoadingSection, ReleaseScrollSection, DialogFooter);
            await LoadReleasesAsync();
        };
        DialogTransitions.Attach(this, EntryTransform, DialogScale);
        Closed += (_, _) => _loadCancellation.Cancel();
    }

    private async Task LoadReleasesAsync()
    {
        ReloadButton.IsEnabled = false;
        LoadingProgress.Visibility = Visibility.Visible;
        StatusText.Text = "Cargando changelogs y notas de versión…";
        ReleaseCardsPanel.Children.Clear();
        try
        {
            var releases = await _releaseService.GetRecentReleaseNotesAsync(15, _loadCancellation.Token);
            if (releases.Count == 0)
            {
                StatusText.Text = "Todavía no hay notas de versión publicadas.";
                return;
            }

            StatusText.Text = $"{releases.Count} publicaciones disponibles · Versión instalada: {_currentVersionTag}";
            for (var index = 0; index < releases.Count; index++)
            {
                var card = CreateReleaseCard(releases[index], isLatest: index == 0, isInstalled: string.Equals(releases[index].Tag, _currentVersionTag, StringComparison.OrdinalIgnoreCase));
                ReleaseCardsPanel.Children.Add(card);
                DialogTransitions.AnimateSectionIn(card, TimeSpan.FromMilliseconds(index * 36), offset: 12);
            }
        }
        catch (OperationCanceledException) when (_loadCancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            StatusText.Text = "No se pudieron cargar las notas de versión.";
            var message = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            ReleaseCardsPanel.Children.Add(new Border
            {
                Background = new SolidColorBrush(MediaColor.FromRgb(42, 22, 30)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(120, 48, 66)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 4, 0, 12),
                Child = new TextBlock
                {
                    Text = $"Error al consultar GitHub: {message}",
                    Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 165, 178)),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                }
            });
        }
        finally
        {
            LoadingProgress.Visibility = Visibility.Collapsed;
            ReloadButton.IsEnabled = true;
        }
    }

    private static Border CreateReleaseCard(GitHubReleaseNotes release, bool isLatest, bool isInstalled)
    {
        var accent = System.Windows.Application.Current.Resources["ThemeAccentStrongBrush"] as System.Windows.Media.Brush
            ?? new SolidColorBrush(MediaColor.FromRgb(211, 156, 175));
        var accentBorder = System.Windows.Application.Current.Resources["ThemeAccentBrush"] as System.Windows.Media.Brush
            ?? new SolidColorBrush(MediaColor.FromRgb(58, 48, 60));
        var cardFill = System.Windows.Application.Current.Resources["ThemeControlFillBrush"] as System.Windows.Media.Brush
            ?? new SolidColorBrush(MediaColor.FromRgb(24, 22, 31));
        var content = new StackPanel();
        var heading = new Grid();
        heading.ColumnDefinitions.Add(new ColumnDefinition());
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = release.Tag,
            Foreground = accent,
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (!string.Equals(release.Name, release.Tag, StringComparison.OrdinalIgnoreCase))
        {
            titleStack.Children.Add(new TextBlock
            {
                Text = $"  ·  {release.Name}",
                Foreground = new SolidColorBrush(MediaColor.FromRgb(245, 242, 247)),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        if (isLatest) titleStack.Children.Add(CreateBadge("ÚLTIMA", MediaColor.FromRgb(24, 42, 36), MediaColor.FromRgb(52, 128, 98), MediaColor.FromRgb(142, 232, 194)));
        if (isInstalled) titleStack.Children.Add(CreateBadge("INSTALADA", MediaColor.FromRgb(32, 28, 48), MediaColor.FromRgb(92, 82, 140), MediaColor.FromRgb(200, 192, 245)));
        heading.Children.Add(titleStack);

        var dateText = release.PublishedAt?.ToLocalTime().ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("es-ES")) ?? "";
        var date = new TextBlock
        {
            Text = dateText,
            Foreground = new SolidColorBrush(MediaColor.FromRgb(137, 132, 146)),
            FontSize = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };
        Grid.SetColumn(date, 1);
        heading.Children.Add(date);
        content.Children.Add(heading);

        var notes = new TextBlock
        {
            Text = FormatNotes(release.Body),
            Foreground = new SolidColorBrush(MediaColor.FromRgb(198, 194, 206)),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18,
            Margin = new Thickness(0, 11, 0, 0)
        };
        content.Children.Add(notes);

        var link = new WpfButton
        {
            Content = "Ver publicación en GitHub  ↗",
            Tag = release.PageUri,
            Background = System.Windows.Media.Brushes.Transparent,
            Foreground = accent,
            BorderBrush = accentBorder,
            FontSize = 10,
            Padding = new Thickness(10, 7, 10, 7),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Margin = new Thickness(0, 12, 0, 0)
        };
        link.Click += (_, _) =>
        {
            if (link.Tag is Uri uri)
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        };
        content.Children.Add(link);

        return new Border
        {
            Background = cardFill,
            BorderBrush = isInstalled || isLatest ? accentBorder : new SolidColorBrush(MediaColor.FromRgb(52, 49, 62)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(17),
            Margin = new Thickness(0, 0, 0, 12),
            Child = content
        };
    }

    private static Border CreateBadge(string text, MediaColor bg, MediaColor border, MediaColor fg) => new()
    {
        Background = new SolidColorBrush(bg),
        BorderBrush = new SolidColorBrush(border),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(999),
        Padding = new Thickness(8, 2, 8, 2),
        Margin = new Thickness(9, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = text,
            Foreground = new SolidColorBrush(fg),
            FontSize = 9.5,
            FontWeight = FontWeights.Bold
        }
    };

    private static string FormatNotes(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "Sin notas adicionales para esta versión.";
        var lines = body.Replace("\r", "").Split('\n').Select(line =>
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal)) return "";
            if (trimmed.StartsWith("### ", StringComparison.Ordinal)) return trimmed[4..].ToUpperInvariant();
            if (trimmed.StartsWith("## ", StringComparison.Ordinal)) return trimmed[3..];
            if (trimmed.StartsWith("# ", StringComparison.Ordinal)) return trimmed[2..];
            if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
                return "• " + trimmed[2..];
            return line;
        });
        return string.Join(Environment.NewLine, lines).Trim();
    }

    private void OpenAllReleases_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/aariidev/DSsunoSync/releases") { UseShellExecute = true });
        }
        catch { }
    }

    private async void Reload_Click(object sender, RoutedEventArgs e) => await LoadReleasesAsync();
    private void Close_Click(object sender, RoutedEventArgs e) => DialogTransitions.Close(this);
}
