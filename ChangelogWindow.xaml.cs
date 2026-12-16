using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;

namespace ArideevSunoPresence;

public partial class ChangelogWindow : Window
{
    private readonly GitHubUpdateService _releaseService = new();
    private readonly CancellationTokenSource _loadCancellation = new();

    public ChangelogWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            AnimateIn();
            await LoadReleasesAsync();
        };
        Closed += (_, _) => _loadCancellation.Cancel();
    }

    private async Task LoadReleasesAsync()
    {
        ReloadButton.IsEnabled = false;
        LoadingProgress.Visibility = Visibility.Visible;
        StatusText.Text = "Ari, estoy cargando los changelogs y las notas de parche…";
        ReleaseCardsPanel.Children.Clear();
        try
        {
            var releases = await _releaseService.GetRecentReleaseNotesAsync(12, _loadCancellation.Token);
            if (releases.Count == 0)
            {
                StatusText.Text = "Ari, aún no hay notas de versión publicadas.";
                return;
            }

            StatusText.Text = $"¡Listo, Ari! Hay {releases.Count} publicaciones de GitHub.";
            for (var index = 0; index < releases.Count; index++)
            {
                var card = CreateReleaseCard(releases[index]);
                ReleaseCardsPanel.Children.Add(card);
                var delay = TimeSpan.FromMilliseconds(index * 28);
                card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
                {
                    BeginTime = delay,
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
                var cardTransform = new TranslateTransform();
                card.RenderTransform = cardTransform;
                cardTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220))
                {
                    BeginTime = delay,
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
            }
        }
        catch (OperationCanceledException) when (_loadCancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            StatusText.Text = "Ari, esto no funciona: no se pudieron cargar las notas.";
            ReleaseCardsPanel.Children.Add(new TextBlock
            {
                Text = AriMessages.Error(ex.Message.Length > 500 ? ex.Message[..500] : ex.Message),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 142, 158)),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 4, 4, 12)
            });
        }
        finally
        {
            LoadingProgress.Visibility = Visibility.Collapsed;
            ReloadButton.IsEnabled = true;
        }
    }

    private static Border CreateReleaseCard(GitHubReleaseNotes release)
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
        var title = new TextBlock
        {
            Text = $"{release.Tag}  ·  {release.Name}",
            Foreground = new SolidColorBrush(MediaColor.FromRgb(245, 242, 247)),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        heading.Children.Add(title);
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
            Foreground = new SolidColorBrush(MediaColor.FromRgb(190, 185, 198)),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 17,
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
            BorderBrush = accentBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(17),
            Margin = new Thickness(0, 0, 0, 12),
            Child = content
        };
    }

    private static string FormatNotes(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "Sin notas adicionales para esta versión.";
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

    private async void Reload_Click(object sender, RoutedEventArgs e) => await LoadReleasesAsync();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void AnimateIn()
    {
        var duration = TimeSpan.FromMilliseconds(190);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        EntryTransform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(12, 0, duration) { EasingFunction = easing });
    }
}
