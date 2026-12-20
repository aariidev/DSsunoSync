using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ArideevSunoPresence;

public enum SunoPopupAction
{
    Dismissed,
    OpenSong,
    OpenNotifications
}

public partial class SunoUploadNotificationWindow : Window
{
    private const double AutoCloseSeconds = 14;
    private static readonly HttpClient CoverClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly Uri _songUri;
    private readonly string? _coverUrl;
    private readonly TaskCompletionSource<SunoPopupAction> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly DispatcherTimer _countdownTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private double _remainingSeconds = AutoCloseSeconds;
    private bool _paused;

    public SunoUploadNotificationWindow(SunoProfileTrack track, bool isPreview = false)
    {
        InitializeComponent();
        _songUri = track.SongUri;
        _coverUrl = track.ImageUrl;

        EyebrowText.Text = isPreview
            ? "VISTA PREVIA  ·  @AARIDEEV"
            : "NUEVA SUBIDA  ·  @AARIDEEV";
        TitleText.Text = track.Title;
        var details = new List<string> { $"@{track.Handle}" };
        if (track.DurationSeconds > 0)
            details.Add(TimeSpan.FromSeconds(track.DurationSeconds).ToString(@"m\:ss"));
        SubtitleText.Text = string.Join("  ·  ", details);

        if (!string.IsNullOrWhiteSpace(track.Tags))
        {
            TagsText.Text = track.Tags.Length > 52 ? track.Tags[..49] + "…" : track.Tags;
            TagsText.Visibility = Visibility.Visible;
        }

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 20;
        Top = workArea.Bottom - Height - 20;

        _countdownTimer.Tick += (_, _) =>
        {
            if (_paused) return;
            _remainingSeconds = Math.Max(0, _remainingSeconds - 0.05);
            CountdownBar.Width = Width * (_remainingSeconds / AutoCloseSeconds);
            if (_remainingSeconds <= 0) Close();
        };

        Loaded += async (_, _) =>
        {
            if (SystemParameters.ClientAreaAnimation)
            {
                AnimatedRoot.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)));
                EntryTransform.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
                    new DoubleAnimation(32, 0, TimeSpan.FromMilliseconds(310))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
            }
            else
            {
                AnimatedRoot.Opacity = 1;
                EntryTransform.X = 0;
            }
            _countdownTimer.Start();
            await LoadCoverAsync();
        };

        Closed += (_, _) =>
        {
            _countdownTimer.Stop();
            _completion.TrySetResult(SunoPopupAction.Dismissed);
        };
    }

    public Task<SunoPopupAction> ShowAsync()
    {
        Show();
        return _completion.Task;
    }

    private async Task LoadCoverAsync()
    {
        if (string.IsNullOrWhiteSpace(_coverUrl) || !Uri.TryCreate(_coverUrl, UriKind.Absolute, out var uri))
            return;
        try
        {
            var bytes = await CoverClient.GetByteArrayAsync(uri);
            if (bytes.Length == 0 || bytes.Length > 4 * 1024 * 1024) return;
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 148;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            CoverImage.Source = bitmap;
            CoverImage.Visibility = Visibility.Visible;
        }
        catch
        {
            // Se mantiene el icono de nota si la portada no está disponible.
        }
    }

    private void OpenSong_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(_songUri.AbsoluteUri) { UseShellExecute = true });
        }
        catch { }
        _completion.TrySetResult(SunoPopupAction.OpenSong);
        Close();
    }

    private void OpenFeed_Click(object sender, RoutedEventArgs e)
    {
        _completion.TrySetResult(SunoPopupAction.OpenNotifications);
        Close();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) => _paused = true;

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) => _paused = false;
}
