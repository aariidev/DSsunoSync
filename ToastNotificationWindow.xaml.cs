using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ArideevSunoPresence;

public enum ToastAction
{
    Dismissed,
    Primary,
    Secondary
}

public sealed class ToastRequest
{
    public required string Kind { get; init; }
    public required string Eyebrow { get; init; }
    public required string Title { get; init; }
    public string Body { get; init; } = "";
    public string? ImageUrl { get; init; }
    public string? PrimaryText { get; init; }
    public string? SecondaryText { get; init; }
    public double AutoCloseSeconds { get; init; } = 8;
}

public partial class ToastNotificationWindow : Window
{
    private const double ToastCornerRadius = 18;
    private static readonly HttpClient CoverClient = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly ToastRequest _request;
    private readonly TaskCompletionSource<ToastAction> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly DispatcherTimer _countdownTimer = new(DispatcherPriority.Render)
    {
        Interval = TimeSpan.FromMilliseconds(33)
    };
    private readonly double _totalSeconds;
    private double _remainingSeconds;
    private DateTime _lastCountdownUtc;
    private DispatcherTimer? _closeFallbackTimer;
    private bool _closing;

    public ToastNotificationWindow(ToastRequest request)
    {
        InitializeComponent();
        _request = request;
        _totalSeconds = Math.Max(3, request.AutoCloseSeconds);
        _remainingSeconds = _totalSeconds;
        EyebrowText.Text = request.Eyebrow;
        TitleText.Text = request.Title;
        BodyText.Text = request.Body;
        BodyText.Visibility = string.IsNullOrWhiteSpace(request.Body) ? Visibility.Collapsed : Visibility.Visible;
        KindIcon.Data = (Geometry)FindResource(IconKeyFor(request.Kind));
        ApplyKindAccent(request.Kind);
        if (!string.IsNullOrWhiteSpace(request.PrimaryText))
        {
            ToastShell.Cursor = Cursors.Hand;
            ToastShell.ToolTip = request.PrimaryText;
        }

        if (!string.IsNullOrWhiteSpace(request.PrimaryText) || !string.IsNullOrWhiteSpace(request.SecondaryText))
        {
            ActionsPanel.Visibility = Visibility.Visible;
            Height = 168;
            PrimaryButton.Content = request.PrimaryText ?? "";
            PrimaryButton.Visibility = string.IsNullOrWhiteSpace(request.PrimaryText) ? Visibility.Collapsed : Visibility.Visible;
            SecondaryButton.Content = request.SecondaryText ?? "";
            SecondaryButton.Visibility = string.IsNullOrWhiteSpace(request.SecondaryText) ? Visibility.Collapsed : Visibility.Visible;
        }

        _countdownTimer.Tick += (_, _) => AdvanceCountdown();

        Loaded += async (_, _) =>
        {
            ApplyToastClip();
            UpdateCountdownBar();
            PlayEnterAnimation();
            _lastCountdownUtc = DateTime.UtcNow;
            _countdownTimer.Start();
            await LoadCoverAsync();
        };
        Closed += (_, _) =>
        {
            _countdownTimer.Stop();
            _closeFallbackTimer?.Stop();
            _completion.TrySetResult(ToastAction.Dismissed);
        };
    }

    public Task<ToastAction> ShowAsync()
    {
        Show();
        return _completion.Task;
    }

    public Task CloseAnimatedAsync(ToastAction action)
    {
        if (_closing) return _completion.Task;
        _closing = true;
        _countdownTimer.Stop();
        _completion.TrySetResult(action);

        if (!SystemParameters.ClientAreaAnimation)
        {
            FinishClose();
            return _completion.Task;
        }

        var fade = new DoubleAnimation(AnimatedRoot.Opacity, 0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        var slide = new DoubleAnimation(EntryTransform.X, 36, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fade.Completed += (_, _) => FinishClose();
        AnimatedRoot.BeginAnimation(OpacityProperty, fade);
        EntryTransform.BeginAnimation(TranslateTransform.XProperty, slide);

        _closeFallbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _closeFallbackTimer.Tick += (_, _) => FinishClose();
        _closeFallbackTimer.Start();
        return _completion.Task;
    }

    private void AdvanceCountdown()
    {
        if (_closing) return;

        var now = DateTime.UtcNow;
        var delta = (now - _lastCountdownUtc).TotalSeconds;
        _lastCountdownUtc = now;
        if (delta < 0) delta = 0;

        // Pause only while the pointer is actually over the toast.
        // Checking IsMouseOver on every tick recovers if MouseLeave never fires.
        if (IsMouseOver) return;

        _remainingSeconds = Math.Max(0, _remainingSeconds - delta);
        UpdateCountdownBar();
        if (_remainingSeconds <= 0)
            _ = CloseAnimatedAsync(ToastAction.Dismissed);
    }

    private void UpdateCountdownBar()
    {
        var progress = _totalSeconds <= 0 ? 0 : Math.Clamp(_remainingSeconds / _totalSeconds, 0, 1);
        CountdownScale.ScaleX = progress;
    }

    private void ApplyToastClip()
    {
        var width = ToastShell.ActualWidth;
        var height = ToastShell.ActualHeight;
        if (width <= 0 || height <= 0) return;

        ToastShell.Clip = new RectangleGeometry(
            new Rect(0, 0, width, height),
            ToastCornerRadius,
            ToastCornerRadius);
    }

    private void ToastShell_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyToastClip();

    private void FinishClose()
    {
        _closeFallbackTimer?.Stop();
        _closeFallbackTimer = null;
        if (!_closing) return;
        try
        {
            Close();
        }
        catch (InvalidOperationException)
        {
            // The window may already be closed by the fade animation.
        }
    }

    private void PlayEnterAnimation()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            Opacity = 1;
            AnimatedRoot.Opacity = 1;
            EntryTransform.X = 0;
            return;
        }

        Opacity = 1;
        AnimatedRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        EntryTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(42, 0, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void ApplyKindAccent(string kind)
    {
        var color = kind switch
        {
            "error" => Color.FromRgb(255, 122, 148),
            "update" => Color.FromRgb(120, 224, 180),
            "upload" => Color.FromRgb(255, 158, 180),
            "discord" => Color.FromRgb(170, 160, 255),
            _ => (Color)ColorConverter.ConvertFromString("#F4A7C4")!
        };
        EyebrowText.Foreground = new SolidColorBrush(color);
        IconFrame.BorderBrush = new SolidColorBrush(color);
        KindIcon.Stroke = new SolidColorBrush(color);
    }

    private static string IconKeyFor(string kind) => kind switch
    {
        "update" => "IconUpdate",
        "upload" or "track" => "IconMusicNote",
        "discord" => "IconDiscord",
        "error" => "IconShield",
        _ => "IconBell"
    };

    private async Task LoadCoverAsync()
    {
        if (string.IsNullOrWhiteSpace(_request.ImageUrl) || !Uri.TryCreate(_request.ImageUrl, UriKind.Absolute, out var uri))
            return;
        try
        {
            var bytes = await CoverClient.GetByteArrayAsync(uri);
            if (bytes.Length == 0 || bytes.Length > 4 * 1024 * 1024) return;
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 96;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            CoverImage.Source = bitmap;
            CoverImage.Visibility = Visibility.Visible;
            KindIcon.Visibility = Visibility.Collapsed;
        }
        catch
        {
            // El icono del tipo de aviso se mantiene si la portada no carga.
        }
    }

    private void ToastShell_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_closing || string.IsNullOrWhiteSpace(_request.PrimaryText)) return;
        if (e.OriginalSource is DependencyObject source && FindAncestor<Button>(source) is not null) return;
        _ = CloseAnimatedAsync(ToastAction.Primary);
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private void Primary_Click(object sender, RoutedEventArgs e) => _ = CloseAnimatedAsync(ToastAction.Primary);
    private void Secondary_Click(object sender, RoutedEventArgs e) => _ = CloseAnimatedAsync(ToastAction.Secondary);
    private void Dismiss_Click(object sender, RoutedEventArgs e) => _ = CloseAnimatedAsync(ToastAction.Dismissed);
}
