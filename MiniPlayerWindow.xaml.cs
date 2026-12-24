using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace ArideevSunoPresence;

public partial class MiniPlayerWindow : Window
{
    private readonly MainWindow _owner;
    private string _shape;

    public MiniPlayerWindow(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        _shape = Normalize(owner.MiniPlayerShape);
        ApplyShape();
        var workArea = SystemParameters.WorkArea;
        Left = owner.MiniPlayerLeft ?? workArea.Right - Width - 18;
        Top = owner.MiniPlayerTop ?? workArea.Bottom - Height - 18;
        LocationChanged += (_, _) => owner.RememberMiniPlayerPosition(Left, Top);
        Loaded += (_, _) => Motion.PlayWindowEnter(this);
    }

    public void UpdateTrack(string title, string artist, BitmapSource? cover, double progress, string timeText, string lyric)
    {
        TitleText.Text = title;
        ArtistText.Text = artist;
        CoverImage.Source = cover;
        CoverOnlyImage.Source = cover;
        TrackProgress.Value = Math.Clamp(progress, 0, 100);
        TimeText.Text = timeText;
        LyricText.Text = lyric;
        LyricText.Visibility = _shape != "cover" && !string.IsNullOrWhiteSpace(lyric) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyShape()
    {
        var coverOnly = _shape == "cover";
        CardLayout.Visibility = coverOnly ? Visibility.Collapsed : Visibility.Visible;
        CoverOnlyLayout.Visibility = coverOnly ? Visibility.Visible : Visibility.Collapsed;
        if (_shape == "bar")
        {
            Width = 420;
            Height = 124;
            CoverHost.Width = 56;
            CoverHost.Height = 56;
        }
        else if (_shape == "cover")
        {
            Width = 168;
            Height = 168;
        }
        else
        {
            Width = 360;
            Height = 188;
            CoverHost.Width = 72;
            CoverHost.Height = 72;
        }
        _owner.RememberMiniPlayerShape(_shape);
    }

    private void CycleShape_Click(object sender, RoutedEventArgs e)
    {
        _shape = _shape switch
        {
            "card" => "bar",
            "bar" => "cover",
            _ => "card"
        };
        ApplyShape();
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

    private void CopyLink_Click(object sender, RoutedEventArgs e) => _owner.CopyCurrentTrackLinkFromMiniPlayer();

    private void Close_Click(object sender, RoutedEventArgs e) => _owner.CloseMiniPlayer();

    private static string Normalize(string? shape) => shape is "bar" or "cover" ? shape : "card";
}
