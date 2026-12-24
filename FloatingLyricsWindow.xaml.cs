using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace ArideevSunoPresence;

public partial class FloatingLyricsWindow : Window
{
    private readonly MainWindow _owner;
    private string _mode;
    private bool _locked;
    private bool _clickThrough;

    public FloatingLyricsWindow(MainWindow owner, string mode)
    {
        InitializeComponent();
        _owner = owner;
        _mode = Normalize(mode);
        ApplyMode();
        var work = SystemParameters.WorkArea;
        Left = owner.FloatingLyricsLeft ?? work.Left + (work.Width - Width) / 2;
        Top = owner.FloatingLyricsTop ?? work.Top + 18;
        LocationChanged += (_, _) => _owner.RememberFloatingLyricsPosition(Left, Top);
        Loaded += (_, _) => Motion.PlayWindowEnter(this);
        foreach (var key in new[] { "ThemeAccentBrush", "ThemeAccentStrongBrush", "ThemeControlFillBrush" })
        {
            if (owner.Resources[key] is { } resource)
                Resources[key] = resource;
        }
    }

    public void UpdateLyric(string current, string next)
    {
        var text = string.IsNullOrWhiteSpace(current) ? "La letra aparecerá aquí" : current;
        if (!string.Equals(LyricText.Text, text, StringComparison.Ordinal))
        {
            LyricText.Text = text;
            LyricText.BeginAnimation(OpacityProperty, null);
            LyricText.Opacity = 1;
            if (Motion.AllowMovement)
                LyricText.BeginAnimation(OpacityProperty, Motion.Fade(0.35, 1, TimeSpan.FromMilliseconds(120)));
        }
        NextText.Text = _mode == "bar" ? "" : next;
        NextText.Visibility = _mode == "bar" || string.IsNullOrWhiteSpace(next) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ApplyMode()
    {
        ModeText.Text = _mode switch
        {
            "bar" => "Barra",
            "card" => "Tarjeta",
            _ => "Isla"
        };
        if (_mode == "bar")
        {
            Width = 640;
            Height = 64;
            LyricText.FontSize = 16;
        }
        else if (_mode == "card")
        {
            Width = 380;
            Height = 128;
            LyricText.FontSize = 18;
        }
        else
        {
            Width = 520;
            Height = 92;
            LyricText.FontSize = 18;
        }
        _owner.RememberFloatingLyricsMode(_mode);
    }

    private void CycleMode_Click(object sender, RoutedEventArgs e)
    {
        _mode = _mode switch
        {
            "island" => "bar",
            "bar" => "card",
            _ => "island"
        };
        ApplyMode();
    }

    private void Lock_Click(object sender, RoutedEventArgs e)
    {
        _locked = !_locked;
        LockButton.Content = _locked ? "Fijo" : "Bloquear";
    }

    private void ClickThrough_Click(object sender, RoutedEventArgs e)
    {
        _clickThrough = !_clickThrough;
        ClickThroughButton.Content = _clickThrough ? "Clics sí" : "Clics";
        SetClickThrough(_clickThrough);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => _owner.CloseFloatingLyrics();

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_locked || _clickThrough) return;
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void SetClickThrough(bool enabled)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var style = GetWindowLong(handle, -20);
        const int transparent = 0x20;
        const int layered = 0x80000;
        SetWindowLong(handle, -20, enabled ? style | transparent | layered : style & ~transparent);
    }

    private static string Normalize(string? mode) => mode is "bar" or "card" ? mode : "island";

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
