using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MediaColor = System.Windows.Media.Color;

namespace ArideevSunoPresence;

public partial class ShareCardWindow : Window
{
    private readonly string _title;
    private readonly string _artist;
    private readonly string _style;
    private readonly IReadOnlyList<string> _lines;
    private readonly BitmapSource? _cover;
    private readonly MediaColor _accent;
    private byte[] _png = [];

    public ShareCardWindow(
        Window owner,
        string title,
        string artist,
        string style,
        IReadOnlyList<string> lines,
        BitmapSource? cover,
        MediaColor accent)
    {
        InitializeComponent();
        Owner = owner;
        _title = title;
        _artist = artist;
        _style = style;
        _lines = lines;
        _cover = cover;
        _accent = accent;
        if (owner.Resources["ThemeAccentStrongBrush"] is { } brush)
            Resources["ThemeAccentStrongBrush"] = brush;
        RenderPreview();
        Loaded += (_, _) => Motion.PlayWindowEnter(this);
    }

    private void Format_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        RenderPreview();
    }

    private void RenderPreview()
    {
        _png = ShareCardRenderer.RenderPng(_title, _artist, _style, _lines, _cover, _accent, StoryOption.IsChecked == true);
        using var stream = new MemoryStream(_png);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        PreviewImage.Source = image;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (PreviewImage.Source is BitmapSource bitmap)
            Clipboard.SetImage(bitmap);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Imagen PNG|*.png",
            FileName = "sunosync-tarjeta.png"
        };
        if (dialog.ShowDialog(this) == true)
            File.WriteAllBytes(dialog.FileName, _png);
    }
}
