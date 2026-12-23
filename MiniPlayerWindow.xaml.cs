using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace ArideevSunoPresence;

public partial class MiniPlayerWindow : Window
{
    private readonly MainWindow _owner;

    public MiniPlayerWindow(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 18;
        Top = workArea.Bottom - Height - 18;
    }

    public void UpdateTrack(string title, string artist, BitmapSource? cover, double progress, string timeText)
    {
        TitleText.Text = title;
        ArtistText.Text = artist;
        CoverImage.Source = cover;
        TrackProgress.Value = Math.Clamp(progress, 0, 100);
        TimeText.Text = timeText;
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Cover_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _owner.OpenCurrentTrackFromMiniPlayer();
    }

    private void OpenMain_Click(object sender, RoutedEventArgs e) => _owner.ShowFromMiniPlayer();

    private void Close_Click(object sender, RoutedEventArgs e) => _owner.CloseMiniPlayer();
}
