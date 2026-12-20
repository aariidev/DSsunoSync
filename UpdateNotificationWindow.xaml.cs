using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ArideevSunoPresence;

public partial class UpdateNotificationWindow : Window
{
    private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly DispatcherTimer _dismissTimer = new() { Interval = TimeSpan.FromSeconds(12) };

    public UpdateNotificationWindow(string version)
    {
        InitializeComponent();
        VersionText.Text = $"v{version} está lista para descubrir";

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 20;
        Top = workArea.Bottom - Height - 20;

        _dismissTimer.Tick += (_, _) => Close();
        Loaded += (_, _) =>
        {
            AnimatedRoot.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            EntryTransform.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
                new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(280))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            _dismissTimer.Start();
        };
        Closed += (_, _) =>
        {
            _dismissTimer.Stop();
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

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) => _dismissTimer.Stop();

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) => _dismissTimer.Start();
}
