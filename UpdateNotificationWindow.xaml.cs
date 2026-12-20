using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ArideevSunoPresence;

public partial class UpdateNotificationWindow : Window
{
    private const double AutoCloseSeconds = 14;
    private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly DispatcherTimer _countdownTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private double _remainingSeconds = AutoCloseSeconds;
    private bool _paused;

    public UpdateNotificationWindow(string version, string? currentVersion = null)
    {
        InitializeComponent();
        VersionText.Text = string.IsNullOrWhiteSpace(currentVersion)
            ? $"v{version} verificada con SHA-256"
            : $"v{currentVersion}  →  v{version}  ·  SHA-256 verificado";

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
        Loaded += (_, _) =>
        {
            if (SystemParameters.ClientAreaAnimation)
            {
                AnimatedRoot.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
                EntryTransform.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
                    new DoubleAnimation(30, 0, TimeSpan.FromMilliseconds(290))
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
        };
        Closed += (_, _) =>
        {
            _countdownTimer.Stop();
            _completion.TrySetResult(false);
        };
    }

    public Task<bool> ShowAsync()
    {
        Show();
        return _completion.Task;
    }

    private void OpenUpdate_Click(object sender, RoutedEventArgs e)
    {
        _completion.TrySetResult(true);
        Close();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) => _paused = true;

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) => _paused = false;
}
