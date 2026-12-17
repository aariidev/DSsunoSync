using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.IO;
using System.Text.Json;
using System.Reflection;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;

namespace ArideevSunoPresence;

public partial class MainWindow : Window
{
    private const string StartupValueName = "Arideev Suno Presence";
    private const string StartInBackgroundArgument = "--background";
    private readonly bool _startInBackground = Environment.GetCommandLineArgs()
        .Skip(1).Any(argument => string.Equals(argument, StartInBackgroundArgument, StringComparison.OrdinalIgnoreCase));
    private readonly DispatcherTimer _uiTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _retryTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _updateCheckTimer = new() { Interval = TimeSpan.FromHours(6) };
    private LocalBridge? _bridge;
    private readonly PresenceCoordinator _presence = new();
    private readonly GitHubUpdateService _updateService = new();
    private readonly SemaphoreSlim _updateCheckGate = new(1, 1);
    private readonly CancellationTokenSource _updateCheckCancellation = new();
    private string? _pendingUpdateInstaller;
    private static readonly HttpClient CoverHttp = CreateCoverHttpClient();
    private string? _lastCoverUrl;
    private Forms.NotifyIcon? _tray;
    private System.Drawing.Icon? _trayAppIcon;
    private Forms.ToolStripMenuItem? _trayPresenceItem;
    private Forms.ToolStripMenuItem? _trayInstallUpdateItem;
    private sealed class BrowserTrackState
    {
        public required TrackInfo Track { get; set; }
        public DateTimeOffset LastSeen { get; set; }
        public DateTimeOffset? StopRequestedAt { get; set; }
    }
    private readonly Dictionary<string, BrowserTrackState> _tracksBySource = new();
    private TrackInfo? _track;
    private string? _selectedSourceId;
    private DateTimeOffset? _startedAt;
    private DateTimeOffset? _lastExtensionReport;
    private bool _reallyExit;
    private bool _closingToTray;
    private bool _equalizerAnimating;
    private bool _loadingSettings = true;
    private int _themeTransitionGeneration;
    private string? _lastErrorNotification;
    private DateTimeOffset _lastErrorNotificationAt = DateTimeOffset.MinValue;
    private AppSettings _settings = new();
    private sealed record ThemePalette(
        string BackgroundStart, string BackgroundMid, string BackgroundEnd,
        string PanelStart, string PanelEnd,
        string PrimaryStart, string PrimaryEnd,
        string ProgressStart, string ProgressEnd,
        string Accent, string AccentStrong, string ControlFill);

    private static readonly IReadOnlyDictionary<string, ThemePalette> ThemePalettes = new Dictionary<string, ThemePalette>(StringComparer.OrdinalIgnoreCase)
    {
        ["rose"] = new("#211728", "#0B0B10", "#11101B", "#17161F", "#111118", "#A84F74", "#855AA5", "#FF647D", "#C183FF", "#B56C91", "#D985A6", "#211B26"),
        ["lavender"] = new("#211938", "#0B0A13", "#151126", "#1B1928", "#12111C", "#7659D8", "#A45AA7", "#927CFF", "#D278D5", "#9A83E8", "#C1A9FF", "#211D31"),
        ["ocean"] = new("#10242A", "#090E14", "#101A23", "#14212A", "#10161E", "#247D8D", "#5660B8", "#47C4CC", "#7983FF", "#55B8C6", "#8BDFE5", "#17262E")
    };

    private static HttpClient CreateCoverHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131 Safari/537.36");
        client.DefaultRequestHeaders.Referrer = new Uri("https://suno.com/");
        client.DefaultRequestHeaders.Accept.ParseAdd("image/avif,image/webp,image/apng,image/*,*/*;q=0.8");
        return client;
    }

    public MainWindow()
    {
        InitializeComponent();
        LoadSettings();
        _loadingSettings = false;
        ApplyTheme(_settings.Theme);
        InitializeTray();
        if (_startInBackground)
        {
            WindowState = WindowState.Minimized;
            ShowInTaskbar = false;
        }
        DiscordStatus.Text = "Ari, Discord está pendiente de prueba";
        BrowserStatus.Text = "Ari, abre Suno y recarga la pestaña";
        BrowserDiagnostics.Text = "Ari, esperando datos de Media Session y del reproductor.";
        _presence.StatusChanged += message => Dispatcher.BeginInvoke(new Action(() =>
        {
            SetAnimatedText(DiscordStatus, AriMessages.ForStatus(message));
            var normalized = message.ToLowerInvariant();
            var isError = IsErrorMessage(message);
            DiscordDot.Fill = isError
                ? new SolidColorBrush(MediaColor.FromRgb(255, 112, 133))
                : normalized.Contains("actualizado", StringComparison.Ordinal)
                    || normalized.Contains("conectado", StringComparison.Ordinal)
                    || normalized.Contains("aceptó", StringComparison.Ordinal)
                    || normalized.Contains("funcionan", StringComparison.Ordinal)
                    ? new SolidColorBrush(MediaColor.FromRgb(115, 224, 176))
                    : new SolidColorBrush(MediaColor.FromRgb(201, 169, 96));
            SetAnimatedText(LogText, AriMessages.ForStatus(message));
            if (isError) NotifyError("Ari, Discord necesita atención", message);
        }));
        _uiTimer.Tick += (_, _) => RefreshPlaybackUi();
        _retryTimer.Tick += async (_, _) => await RetryDiscordAsync();
        _updateCheckTimer.Tick += async (_, _) => await CheckForUpdatesAsync(_updateCheckCancellation.Token, automatic: true);
        _uiTimer.Start();
        _retryTimer.Start();
        Loaded += async (_, _) =>
        {
            if (_startInBackground) Hide();
            else AnimateMainWindowIn();
            await StartBridgeAsync();
            _ = CheckForUpdatesAsync(_updateCheckCancellation.Token);
            _updateCheckTimer.Start();
        };
    }

    private string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arideev", "SunoPresence", "settings.json");
    // The extension is embedded in the EXE and extracted to a writable per-user directory on first launch.
    private string ExtensionPath => Path.Combine(Path.GetDirectoryName(SettingsPath)!, "BrowserExtension");

    private void EnsureExtensionFiles()
    {
        Directory.CreateDirectory(ExtensionPath);
        var assembly = Assembly.GetExecutingAssembly();
        var extensionFiles = new[] { "manifest.json", "page-bridge.js", "content.js", "background.js", "popup.html", "popup.js" };
        foreach (var file in extensionFiles)
        {
            var resourceName = $"ArideevSunoPresence.BrowserExtension.{file}";
            using var resource = assembly.GetManifestResourceStream(resourceName)
                ?? throw new FileNotFoundException($"No se encontró el recurso integrado {resourceName}.");
            var target = Path.Combine(ExtensionPath, file);
            using var output = File.Create(target);
            resource.CopyTo(output);
        }
    }

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath)) _settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch { _settings = new(); }
        ClientIdBox.Text = _settings.DiscordApplicationId;
        PresenceEnabled.IsChecked = _settings.Enabled;
        StartWithWindows.IsChecked = _settings.StartWithWindows;
        PlayingDetailsTemplateBox.Text = _settings.PlayingDetailsTemplate;
        PlayingStateTemplateBox.Text = _settings.PlayingStateTemplate;
        PausedDetailsTemplateBox.Text = _settings.PausedDetailsTemplate;
        PausedPresenceTextBox.Text = _settings.PausedPresenceText;
        NotifyOnUpdates.IsChecked = _settings.NotifyOnUpdates;
        NotifyOnErrors.IsChecked = _settings.NotifyOnErrors;
        NotifyOnTrackChanges.IsChecked = _settings.NotifyOnTrackChanges;
        _settings.Theme = ThemePalettes.ContainsKey(_settings.Theme) ? _settings.Theme : "rose";
        ThemeSelector.SelectedValue = _settings.Theme;
        ChangelogsButton.Visibility = _settings.DeveloperModeEnabled ? Visibility.Visible : Visibility.Collapsed;
    }

    private static MediaColor ParseThemeColor(string value) =>
        (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(value);

    private static LinearGradientBrush CreateThemeGradient(params string[] stops)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 1)
        };
        for (var index = 0; index < stops.Length; index++)
            brush.GradientStops.Add(new GradientStop(ParseThemeColor(stops[index]), stops.Length == 1 ? 0 : (double)index / (stops.Length - 1)));
        return brush;
    }

    private void ApplyTheme(string themeName)
    {
        if (!ThemePalettes.TryGetValue(themeName, out var theme))
            theme = ThemePalettes["rose"];

        var appBackdrop = CreateThemeGradient(theme.BackgroundStart, theme.BackgroundMid, theme.BackgroundEnd);
        var panelFill = CreateThemeGradient(theme.PanelStart, theme.PanelEnd);
        var primaryFill = CreateThemeGradient(theme.PrimaryStart, theme.PrimaryEnd);
        var progressFill = CreateThemeGradient(theme.ProgressStart, theme.ProgressEnd);
        var accent = new SolidColorBrush(ParseThemeColor(theme.Accent));
        var accentStrong = new SolidColorBrush(ParseThemeColor(theme.AccentStrong));
        var controlFill = new SolidColorBrush(ParseThemeColor(theme.ControlFill));

        foreach (var resources in new[] { Resources, System.Windows.Application.Current.Resources })
        {
            resources["AppBackdrop"] = appBackdrop;
            resources["PanelFill"] = panelFill;
            resources["PrimaryFill"] = primaryFill;
            resources["ProgressFill"] = progressFill;
            resources["ThemeAccentBrush"] = accent;
            resources["ThemeAccentStrongBrush"] = accentStrong;
            resources["ThemeControlFillBrush"] = controlFill;
            resources["Accent"] = accent;
            resources["Panel"] = panelFill;
            resources["Background"] = appBackdrop;
        }
    }

    private void NotifyError(string title, string details)
    {
        if (!_settings.NotifyOnErrors || _tray is null) return;
        var now = DateTimeOffset.UtcNow;
        if (string.Equals(_lastErrorNotification, details, StringComparison.Ordinal)
            && now - _lastErrorNotificationAt < TimeSpan.FromMinutes(3)) return;

        _lastErrorNotification = details;
        _lastErrorNotificationAt = now;
        var body = AriMessages.Error(details);
        if (body.Length > 240) body = body[..237] + "…";
        _tray.ShowBalloonTip(4000, title, body, Forms.ToolTipIcon.Error);
    }

    private static bool IsErrorMessage(string message)
    {
        var normalized = message.ToLowerInvariant();
        return normalized.Contains("error", StringComparison.Ordinal)
            || normalized.Contains("desconectado", StringComparison.Ordinal)
            || normalized.Contains("rejected", StringComparison.Ordinal)
            || normalized.Contains("rechaz", StringComparison.Ordinal)
            || normalized.Contains("no se pudo", StringComparison.Ordinal)
            || normalized.Contains("no responde", StringComparison.Ordinal)
            || normalized.Contains("no funciona", StringComparison.Ordinal)
            || normalized.Contains("falló", StringComparison.Ordinal)
            || normalized.Contains("fallo", StringComparison.Ordinal)
            || normalized.Contains("failed", StringComparison.Ordinal);
    }

    private void ThemeSelector_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loadingSettings || ThemeSelector.SelectedValue is not string themeName || !ThemePalettes.ContainsKey(themeName)) return;
        if (string.Equals(_settings.Theme, themeName, StringComparison.OrdinalIgnoreCase)) return;

        _settings.Theme = themeName;
        var transitionGeneration = ++_themeTransitionGeneration;
        if (IsLoaded && IsVisible && !_closingToTray)
        {
            // Recover the base value first. The root starts at opacity 0 in XAML,
            // so a FillBehavior.Stop animation can otherwise reveal a black window.
            var startingOpacity = AnimatedRoot.Opacity;
            if (!double.IsFinite(startingOpacity) || startingOpacity < 0.1) startingOpacity = 1;
            AnimatedRoot.Opacity = startingOpacity;
            AnimatedRoot.BeginAnimation(OpacityProperty, null);

            var fadeOut = new DoubleAnimation(startingOpacity, 0.72, TimeSpan.FromMilliseconds(90))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (_, _) =>
            {
                if (transitionGeneration != _themeTransitionGeneration || _closingToTray) return;
                ApplyTheme(_settings.Theme);
                var fadeIn = new DoubleAnimation(0.72, 1, TimeSpan.FromMilliseconds(190))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                };
                fadeIn.Completed += (_, _) =>
                {
                    if (transitionGeneration != _themeTransitionGeneration) return;
                    AnimatedRoot.BeginAnimation(OpacityProperty, null);
                    AnimatedRoot.Opacity = 1;
                };
                AnimatedRoot.BeginAnimation(OpacityProperty, fadeIn);
            };
            AnimatedRoot.BeginAnimation(OpacityProperty, fadeOut);
        }
        else ApplyTheme(themeName);

        try
        {
            SaveSettings();
            SetAnimatedText(LogText, AriMessages.Success("tema actualizado y guardado."));
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, AriMessages.Error($"no pude guardar el tema: {ex.Message}"));
        }
    }

    private void InitializeTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir SunoSync by aarideev", null, (_, _) => Dispatcher.BeginInvoke(new Action(ShowFromTray)));
        menu.Items.Add(new Forms.ToolStripSeparator());
        _trayPresenceItem = new Forms.ToolStripMenuItem("Rich Presence activado", null, (_, _) => Dispatcher.BeginInvoke(new Action(() =>
        {
            PresenceEnabled.IsChecked = !(PresenceEnabled.IsChecked == true);
            _settings.Enabled = PresenceEnabled.IsChecked == true;
            SaveSettings();
            _ = _presence.ConfigureAsync(_settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates());
            UpdateTrayLabel();
        }))) { Checked = true, CheckOnClick = false };
        menu.Items.Add(_trayPresenceItem);
        menu.Items.Add("Abrir Suno", null, (_, _) => Dispatcher.BeginInvoke(new Action(OpenSuno)));
        menu.Items.Add("Probar conexión con Discord", null, (_, _) => Dispatcher.BeginInvoke(new Action(() => _ = TestDiscordFromTrayAsync())));
        menu.Items.Add("Comprobar actualizaciones", null, (_, _) => Dispatcher.BeginInvoke(new Action(() => _ = CheckForUpdatesAsync(_updateCheckCancellation.Token, notifyInTray: true))));
        _trayInstallUpdateItem = new Forms.ToolStripMenuItem("Instalar actualización y salir")
        {
            Enabled = false,
            Visible = false
        };
        _trayInstallUpdateItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(() => _ = ExitApplicationAsync(installUpdate: true)));
        menu.Items.Add(_trayInstallUpdateItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => Dispatcher.BeginInvoke(new Action(() => _ = ExitApplicationAsync())));
        var executablePath = Environment.ProcessPath;
        _trayAppIcon = !string.IsNullOrWhiteSpace(executablePath)
            ? System.Drawing.Icon.ExtractAssociatedIcon(executablePath) ?? (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone()
            : (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        _tray = new Forms.NotifyIcon
        {
            Icon = _trayAppIcon,
            Text = "SunoSync by aarideev",
            Visible = true,
            ContextMenuStrip = menu
        };
        _tray.DoubleClick += (_, _) => Dispatcher.BeginInvoke(new Action(ShowFromTray));
        UpdateTrayLabel();
    }

    private void UpdateTrayLabel()
    {
        if (_trayPresenceItem is null) return;
        var enabled = _settings.Enabled;
        _trayPresenceItem.Checked = enabled;
        _trayPresenceItem.Text = enabled ? "Rich Presence activado" : "Rich Presence desactivado";
    }

    private void ShowFromTray()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;
        Activate();
        AnimateMainWindowIn();
    }

    private void AnimateMainWindowIn()
    {
        if (AnimatedRoot is null || WindowEnterTransform is null) return;
        AnimatedRoot.Opacity = 0;
        WindowEnterTransform.Y = 10;
        var duration = TimeSpan.FromMilliseconds(260);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        AnimatedRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        WindowEnterTransform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, duration) { EasingFunction = easing });
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_reallyExit)
        {
            e.Cancel = true;
            if (!_closingToTray)
            {
                _closingToTray = true;
                var fade = new DoubleAnimation(AnimatedRoot.Opacity, 0, TimeSpan.FromMilliseconds(150));
                fade.Completed += (_, _) =>
                {
                    Hide();
                    ShowInTaskbar = false;
                    AnimatedRoot.Opacity = 0;
                    _closingToTray = false;
                    _tray?.ShowBalloonTip(1800, "SunoSync by aarideev", "Ari, sigo contigo desde la bandeja del sistema.", Forms.ToolTipIcon.Info);
                };
                AnimatedRoot.BeginAnimation(OpacityProperty, fade);
            }
            return;
        }
        base.OnClosing(e);
    }

    private async Task StartBridgeAsync()
    {
        try
        {
            EnsureExtensionFiles();
            _bridge = new LocalBridge(47831, OnTrackReceived, message => Dispatcher.BeginInvoke(new Action(() =>
            {
                SetAnimatedText(LogText, AriMessages.ForStatus(message));
                if (!_lastExtensionReport.HasValue || DateTimeOffset.UtcNow - _lastExtensionReport.Value > TimeSpan.FromSeconds(4))
                    SetAnimatedText(BrowserStatus, AriMessages.ForStatus(message));
            })));
            await _bridge.StartAsync();
            SetAnimatedText(ConnectionText, "Ari, el puente local ya está activo");
            StatusDot.Fill = new SolidColorBrush(MediaColor.FromRgb(115, 224, 176));
            SetAnimatedText(BrowserStatus, "Ari, el puente escucha en Chrome y Edge");
            BrowserDot.Fill = new SolidColorBrush(MediaColor.FromRgb(201, 169, 96));
            SetAnimatedText(LogText, "Ari, esperando el primer mensaje de la extensión");
            SetAnimatedText(BrowserStatus, "Ari, abre el popup y pulsa «Conectar con Arideev» para autorizar el puente.");
            SetAnimatedText(BrowserDiagnostics, "Ari, abre Suno, conecta la extensión desde su popup y recarga la pestaña con Ctrl+R.");
            await _presence.ConfigureAsync(_settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates());
        }
        catch (Exception ex)
        {
            SetAnimatedText(ConnectionText, "Ari, el puente local ha fallado");
            StatusDot.Fill = new SolidColorBrush(MediaColor.FromRgb(255, 112, 133));
            BrowserDot.Fill = new SolidColorBrush(MediaColor.FromRgb(255, 112, 133));
            SetAnimatedText(BrowserStatus, "Ari, el navegador no está disponible");
            SetAnimatedText(LogText, AriMessages.Error(ex.Message));
            NotifyError("Ari, no pude iniciar el conector", ex.Message);
        }
    }

    private void OnTrackReceived(TrackInfo track)
    {
        if (_reallyExit) return;
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            if (!_reallyExit) await HandleTrackAsync(track);
        }));
    }

    private async Task HandleTrackAsync(TrackInfo incoming)
    {
        var next = incoming.Sanitized();
        var sourceId = string.IsNullOrWhiteSpace(next.SourceId) ? "unknown" : next.SourceId;
        var now = DateTimeOffset.UtcNow;
        _lastExtensionReport = now;

        SetAnimatedText(BrowserDiagnostics, BuildPlaybackDiagnosis(next));

        if (next.DiagnosticMessage.StartsWith("Error", StringComparison.OrdinalIgnoreCase))
            NotifyError("Ari, falló el detector de Suno", next.DiagnosticMessage);

        if (next.HasTrack)
        {
            if (!_tracksBySource.TryGetValue(sourceId, out var state))
            {
                state = new BrowserTrackState { Track = next, LastSeen = now };
                _tracksBySource[sourceId] = state;
            }
            else
            {
                state.Track = next;
                state.LastSeen = now;
                state.StopRequestedAt = null;
            }

            SetAnimatedText(BrowserStatus, $"Ari, Suno ya se detectó en la pestaña {sourceId}");
            BrowserDot.Fill = new SolidColorBrush(MediaColor.FromRgb(115, 224, 176));
            SetAnimatedText(LogText, next.IsPlaying ? "Ari, canción recibida desde Suno" : "Ari, canción recibida; está en pausa");
        }
        else
        {
            if (_tracksBySource.TryGetValue(sourceId, out var existing))
            {
                // Brief grace interval smooths Suno's audio-element replacement.
                existing.StopRequestedAt ??= now;
                existing.LastSeen = now;
            }

            SetAnimatedText(BrowserStatus, "Ari, el conector está listo; esperando una canción");
            BrowserDot.Fill = new SolidColorBrush(MediaColor.FromRgb(115, 224, 176));
            if (_track is null)
            {
                SourceText.Text = "EXTENSIÓN";
                SetAnimatedText(PlaybackText, "Ari, la extensión habla, pero aún no detecto música");
                SetAnimatedText(PlaybackDetail, PlaybackText.Text);
                PlaybackDot.Fill = new SolidColorBrush(MediaColor.FromRgb(201, 169, 96));
                Equalizer.Opacity = 0.35;
                AnimateEqualizer(false);
                SetAnimatedText(LogText, "Ari, recibí datos de Suno; aún no hay una pista activa");
            }
        }

        await RefreshSelectedTrackAsync();
    }

    private static string BuildPlaybackDiagnosis(TrackInfo track)
    {
        var diagnostic = track.DiagnosticMessage ?? "";
        if (diagnostic.StartsWith("Error en el detector", StringComparison.OrdinalIgnoreCase)
            || diagnostic.StartsWith("Error en detector", StringComparison.OrdinalIgnoreCase))
        {
            var detail = diagnostic.Length > 210 ? diagnostic[..210] + "…" : diagnostic;
            return AriMessages.Error($"el detector de Suno encontró un problema. Recarga la pestaña; detalle: {detail}");
        }

        if (track.HasTrack)
            return track.IsPlaying
                ? $"¡Listo, Ari! Detecté «{track.Title}» de {track.Artist} y ya puedo compartirlo en Discord."
                : $"Ari, encontré «{track.Title}», pero Suno indica que está en pausa. Reanúdala para actualizar Discord.";

        var state = track.MediaSessionState.ToLowerInvariant();
        if (!track.MediaSessionAvailable && track.AudioElementCount == 0 && track.VideoElementCount == 0)
            return "Ari, la extensión ya habla con la app, pero aún no ve el reproductor. Abre Suno, recarga con Ctrl+R y pulsa reproducir.";

        if (track.MediaSessionState.Equals("paused", StringComparison.OrdinalIgnoreCase)
            || track.AudioElementCount > 0 && track.PlayingMediaCount == 0)
            return "Ari, encontré audio pero parece pausado. Reanuda la canción y comprueba que el volumen de la pestaña no esté silenciado.";

        if (track.VideoElementCount > 0 && track.AudioElementCount == 0)
            return "Ari, veo contenido en Suno, pero no una pista de audio. Abre una canción y espera a que empiece a sonar.";

        if (track.MediaSessionHasMetadata)
            return "Ari, Suno ya comparte los datos de la canción, pero la reproducción aún no arrancó. Pulsa Play y espera unos segundos.";

        if (!track.MediaSessionAvailable || state is "unknown" or "no disponible")
            return "Ari, el navegador no comparte el estado de reproducción. Usa Brave, Chrome o Edge, recarga Suno y vuelve a conectar la extensión.";

        return "Ari, la extensión está conectada y espera una canción reproducible. Abre Suno y pulsa Play.";
    }

    private async Task RefreshSelectedTrackAsync()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var key in _tracksBySource
            .Where(entry => (entry.Value.StopRequestedAt.HasValue && now - entry.Value.StopRequestedAt.Value > TimeSpan.FromSeconds(4))
                || now - entry.Value.LastSeen > TimeSpan.FromSeconds(8))
            .Select(entry => entry.Key).ToArray())
            _tracksBySource.Remove(key);

        var selected = _tracksBySource
            .OrderByDescending(entry => entry.Value.Track.IsPlaying)
            .ThenByDescending(entry => entry.Value.LastSeen)
            .FirstOrDefault();

        if (selected.Value is null)
        {
            if (_track is null) return;
            _track = null;
            _selectedSourceId = null;
            _startedAt = null;
            SetAnimatedText(TrackTitle, "Ari, pon una canción y la detecto");
            SetAnimatedText(TrackArtist, "Abre Suno en Brave, Chrome o Edge");
            SetAnimatedText(TrackAlbum, "En cuanto empiece a sonar, aparecerá aquí.");
            SourceText.Text = "SIN FUENTE";
            SetAnimatedText(PlaybackText, "Ari, no detecto reproducción");
            SetAnimatedText(PlaybackDetail, PlaybackText.Text);
            PlaybackDot.Fill = new SolidColorBrush(MediaColor.FromRgb(105, 103, 115));
            Equalizer.Opacity = 0.35;
            AnimateEqualizer(false);
            AnimateProgressTo(0);
            ElapsedText.Text = "00:00";
            DurationText.Text = "--:--";
            _lastCoverUrl = null;
            CoverImage.Source = null;
            CoverImage.Visibility = Visibility.Collapsed;
            await _presence.UpdateTrackAsync(new TrackInfo { HasTrack = false }, _settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates());
            return;
        }

        var sourceId = selected.Key;
        var track = selected.Value.Track;
        var changed = _track is null || _selectedSourceId != sourceId
            || !string.Equals(_track.TrackId ?? _track.Title, track.TrackId ?? track.Title, StringComparison.Ordinal)
            || !string.Equals(_track.Title, track.Title, StringComparison.Ordinal)
            || !string.Equals(_track.Artist, track.Artist, StringComparison.Ordinal)
            || !string.Equals(_track.Album, track.Album, StringComparison.Ordinal)
            || !string.Equals(_track.CoverUrl, track.CoverUrl, StringComparison.Ordinal)
            || !string.Equals(_track.PageUrl, track.PageUrl, StringComparison.Ordinal);
        if (changed) _startedAt = null;
        _selectedSourceId = sourceId;
        _track = track;
        if (track.IsPlaying) _startedAt = DateTimeOffset.UtcNow - TimeSpan.FromSeconds(Math.Max(0, track.PositionSeconds));
        else _startedAt = null;

        SetAnimatedText(TrackTitle, track.Title);
        SetAnimatedText(TrackArtist, track.Artist);
        SetAnimatedText(TrackAlbum, string.IsNullOrWhiteSpace(track.Album)
            ? "Reproduciendo desde Suno"
            : track.Album);
        SourceText.Text = track.Source.ToUpperInvariant();
        DurationText.Text = track.DurationSeconds > 0 ? TimeSpan.FromSeconds(track.DurationSeconds).ToString(@"mm\:ss") : "--:--";
        SetAnimatedText(PlaybackText, track.IsPlaying ? "Ari, reproduciendo ahora" : "Ari, la canción está en pausa");
        SetAnimatedText(PlaybackDetail, track.IsPlaying ? "Reproduciendo ahora" : "En pausa");
        PlaybackDot.Fill = track.IsPlaying
            ? new SolidColorBrush(MediaColor.FromRgb(115, 224, 176))
            : new SolidColorBrush(MediaColor.FromRgb(201, 169, 96));
        Equalizer.Opacity = track.IsPlaying ? 1 : 0.35;
        AnimateEqualizer(track.IsPlaying);
        SetAnimatedText(BrowserStatus, "Ari, Suno está conectado");
        BrowserDot.Fill = new SolidColorBrush(MediaColor.FromRgb(115, 224, 176));
        if (changed && track.IsPlaying && _settings.NotifyOnTrackChanges)
            _tray?.ShowBalloonTip(3000, "Ari, canción detectada", $"{track.Title} · {track.Artist}", Forms.ToolTipIcon.Info);

        // Publish metadata immediately; loading an artwork URL must never delay a song switch.
        var coverTask = UpdateCoverAsync(track.CoverUrl);
        await _presence.UpdateTrackAsync(track, _settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates());
        await coverTask;
    }

    private async Task UpdateCoverAsync(string? coverUrl)
    {
        if (string.Equals(_lastCoverUrl, coverUrl, StringComparison.Ordinal)) return;
        _lastCoverUrl = coverUrl;
        if (string.IsNullOrWhiteSpace(coverUrl) || !Uri.TryCreate(coverUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            CoverImage.Source = null;
            CoverImage.Visibility = Visibility.Collapsed;
            return;
        }
        try
        {
            var bytes = await CoverHttp.GetByteArrayAsync(uri);
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = stream;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 520;
            bitmap.EndInit();
            bitmap.Freeze();
            // A slower request for the previous song must not overwrite the new song's cover.
            if (!string.Equals(_lastCoverUrl, coverUrl, StringComparison.Ordinal)) return;
            CoverImage.Source = bitmap;
            CoverImage.Visibility = Visibility.Visible;
            CoverImage.Opacity = 1;
            CoverImage.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
            or FormatException or NotSupportedException or UnauthorizedAccessException
            or System.Runtime.InteropServices.COMException)
        {
            if (!string.Equals(_lastCoverUrl, coverUrl, StringComparison.Ordinal)) return;
            CoverImage.Source = null;
            CoverImage.Visibility = Visibility.Collapsed;
            SetAnimatedText(LogText, AriMessages.Error($"no se pudo cargar la portada: {ex.Message}"));
        }
    }

    private void RefreshPlaybackUi()
    {
        var now = DateTimeOffset.UtcNow;
        if (!_lastExtensionReport.HasValue || now - _lastExtensionReport.Value > TimeSpan.FromSeconds(8))
        {
            var hasNeverReported = !_lastExtensionReport.HasValue;
            SetAnimatedText(BrowserStatus, hasNeverReported
                ? "Ari, esperando la extensión del navegador"
                : "Ari, se perdió la señal del navegador");
            SetAnimatedText(BrowserDiagnostics, hasNeverReported
                ? "Ari, abre el icono de la extensión, pulsa Conectar y luego recarga Suno con Ctrl+R."
                : "Ari, la extensión dejó de enviar datos. Comprueba que Suno siga abierto y recarga la pestaña.");
            BrowserDot.Fill = new SolidColorBrush(MediaColor.FromRgb(201, 169, 96));
        }
        var hasExpiredSources = _tracksBySource.Any(entry =>
            (entry.Value.StopRequestedAt.HasValue && now - entry.Value.StopRequestedAt.Value > TimeSpan.FromSeconds(4))
            || now - entry.Value.LastSeen > TimeSpan.FromSeconds(8));
        if (hasExpiredSources) _ = RefreshSelectedTrackAsync();
        if (_track is null) return;
        var elapsed = _track.IsPlaying && _startedAt.HasValue
            ? DateTimeOffset.UtcNow - _startedAt.Value
            : TimeSpan.FromSeconds(Math.Max(0, _track.PositionSeconds));
        var elapsedSeconds = Math.Max(0, elapsed.TotalSeconds);
        if (_track.DurationSeconds > 0)
            elapsedSeconds = Math.Min(elapsedSeconds, _track.DurationSeconds);
        elapsed = TimeSpan.FromSeconds(elapsedSeconds);
        ElapsedText.Text = elapsed.ToString(@"mm\:ss");
        AnimateProgressTo(_track.DurationSeconds > 0
            ? Math.Clamp(elapsed.TotalSeconds / _track.DurationSeconds * 100, 0, 100)
            : 0);
    }

    private void SetAnimatedText(System.Windows.Controls.TextBlock textBlock, string value)
    {
        if (string.Equals(textBlock.Text, value, StringComparison.Ordinal)) return;
        textBlock.Text = value;
        textBlock.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }

    private void AnimateProgressTo(double value)
    {
        var current = TrackProgress.Value;
        if (Math.Abs(current - value) < 0.1)
        {
            TrackProgress.Value = value;
            return;
        }

        TrackProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
        TrackProgress.Value = value;
        TrackProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
            new DoubleAnimation(current, value, TimeSpan.FromMilliseconds(420))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
    }

    private void AnimateEqualizer(bool isPlaying)
    {
        if (_equalizerAnimating == isPlaying) return;
        _equalizerAnimating = isPlaying;
        for (var index = 0; index < Equalizer.Children.Count; index++)
        {
            if (Equalizer.Children[index] is not System.Windows.Controls.Border bar) continue;
            if (bar.RenderTransform is not ScaleTransform scale)
            {
                scale = new ScaleTransform(1, 1);
                bar.RenderTransformOrigin = new System.Windows.Point(0.5, 1);
                bar.RenderTransform = scale;
            }
            if (!isPlaying)
            {
                bar.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleY = 1;
                continue;
            }

            bar.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.45, 1, TimeSpan.FromMilliseconds(300))
                {
                    AutoReverse = true,
                    BeginTime = TimeSpan.FromMilliseconds(index * 90),
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                });
        }
    }

    private async Task RetryDiscordAsync()
    {
        await _presence.RetryAsync(_settings.Enabled);
    }

    private async Task TestDiscordFromTrayAsync()
    {
        try
        {
            await _presence.TestDiscordAsync(_settings.DiscordApplicationId, _settings.Enabled);
            _tray?.ShowBalloonTip(2500, "Discord conectado", "¡Listo, Ari! La prueba de Rich Presence salió bien.", Forms.ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            NotifyError("Ari, Discord no respondió", ex.Message);
        }
    }

    private async Task CheckForUpdatesAsync(CancellationToken cancellationToken, bool notifyInTray = false, bool automatic = false)
    {
        if (!IsInstalledBuild())
        {
            UpdateStatus.Text = "Ari, instala la app para activar las actualizaciones.";
            return;
        }
        if (!_updateCheckGate.Wait(0)) return;

        try
        {
            if (_pendingUpdateInstaller is not null && File.Exists(_pendingUpdateInstaller))
            {
                UpdateStatus.Text = "Ari, hay una actualización lista para instalar.";
                return;
            }
            _pendingUpdateInstaller = null;
            InstallUpdateButton.Visibility = Visibility.Collapsed;
            if (_trayInstallUpdateItem is not null)
            {
                _trayInstallUpdateItem.Enabled = false;
                _trayInstallUpdateItem.Visible = false;
            }

            UpdateStatus.Text = automatic ? "Ari, estoy buscando novedades…" : "Ari, buscando una nueva versión…";
            UpdateDetailsText.Text = "Consultando las publicaciones de GitHub…";
            UpdateProgress.Value = 0;
            UpdateProgress.Visibility = Visibility.Collapsed;
            var assemblyVersion = GetType().Assembly.GetName().Version
                ?? throw new InvalidOperationException("No se pudo determinar la versión instalada.");
            var currentVersion = new Version(assemblyVersion.Major, assemblyVersion.Minor, Math.Max(0, assemblyVersion.Build));
            var progress = new Progress<UpdateDownloadProgress>(download =>
            {
                UpdateProgress.Visibility = Visibility.Visible;
                if (download.TotalBytes is > 0)
                {
                    UpdateProgress.IsIndeterminate = false;
                    UpdateProgress.Value = Math.Clamp(download.DownloadedBytes * 100d / download.TotalBytes.Value, 0, 100);
                    UpdateStatus.Text = $"Ari, descarga al {UpdateProgress.Value:0}%";
                    UpdateDetailsText.Text = $"Ari, descargados {FormatBytes(download.DownloadedBytes)} de {FormatBytes(download.TotalBytes.Value)}";
                }
                else
                {
                    UpdateProgress.IsIndeterminate = true;
                    UpdateStatus.Text = "Ari, descargando la actualización…";
                    UpdateDetailsText.Text = $"Ari, descargados {FormatBytes(download.DownloadedBytes)}";
                }
            });
            var result = await _updateService.CheckAndDownloadAsync(
                currentVersion,
                cancellationToken,
                progress,
                updateFound: available => Dispatcher.Invoke(() => HandleUpdateFound(available)));
            switch (result.Status)
            {
                case UpdateCheckStatus.NoRelease:
                    UpdateStatus.Text = "Ari, todavía no hay versiones publicadas.";
                    UpdateDetailsText.Text = "En cuanto salga una, te aviso por aquí.";
                    if (notifyInTray && _settings.NotifyOnUpdates) _tray?.ShowBalloonTip(2500, "SunoSync", "Ari, todavía no hay versiones publicadas.", Forms.ToolTipIcon.Info);
                    break;
                case UpdateCheckStatus.UpToDate:
                    UpdateStatus.Text = $"Ari, ya tienes la versión {result.Version}.";
                    UpdateDetailsText.Text = "Todo al día; puedes seguir escuchando.";
                    if (notifyInTray && _settings.NotifyOnUpdates) _tray?.ShowBalloonTip(2500, "SunoSync", $"Ari, ya tienes la versión {result.Version}.", Forms.ToolTipIcon.Info);
                    break;
                case UpdateCheckStatus.Downloaded:
                    _pendingUpdateInstaller = result.InstallerPath
                        ?? throw new InvalidDataException("La descarga no devolvió la ruta del instalador.");
                    UpdateProgress.IsIndeterminate = false;
                    UpdateProgress.Value = 100;
                    UpdateProgress.Visibility = Visibility.Visible;
                    UpdateStatus.Text = $"Ari, la actualización {result.Version} está lista";
                    UpdateDetailsText.Text = AppendReleaseNotes("¡Listo, Ari! Descarga completada y SHA-256 verificado.", result.ReleaseNotes);
                    InstallUpdateButton.Visibility = Visibility.Visible;
                    _trayInstallUpdateItem!.Enabled = true;
                    _trayInstallUpdateItem.Visible = true;
                    if (_settings.NotifyOnUpdates)
                        _tray?.ShowBalloonTip(3500, "Actualización lista", $"Ari, la versión {result.Version} ya está lista para instalar.", Forms.ToolTipIcon.Info);
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            UpdateStatus.Text = "Ari, no pude comprobar las actualizaciones.";
            UpdateProgress.Visibility = Visibility.Collapsed;
            UpdateDetailsText.Text = AriMessages.Error(ex.Message.Length > 240 ? ex.Message[..240] : ex.Message);
            SetAnimatedText(LogText, AriMessages.Error($"falló la comprobación de actualizaciones: {ex.Message}"));
            NotifyError("Ari, falló la actualización", ex.Message);
        }
        finally { _updateCheckGate.Release(); }
    }

    private void HandleUpdateFound(UpdateAvailable update)
    {
        var version = update.Version.ToString();
        UpdateStatus.Text = $"Ari, encontré una versión nueva: {version}";
        UpdateDetailsText.Text = "Te aviso cuando termine de descargarse y verificar su instalador.";
        if (string.Equals(_settings.LastNotifiedUpdateVersion, version, StringComparison.OrdinalIgnoreCase)) return;

        _settings.LastNotifiedUpdateVersion = version;
        try { SaveSettings(); }
        catch (Exception ex) { SetAnimatedText(LogText, AriMessages.Error($"no pude guardar el aviso de actualización: {ex.Message}")); }
        if (_settings.NotifyOnUpdates)
            _tray?.ShowBalloonTip(4500, "Hay una versión nueva", $"Ari, ya está disponible la versión {version}. Estoy descargándola.", Forms.ToolTipIcon.Info);
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        try { await CheckForUpdatesAsync(_updateCheckCancellation.Token); }
        finally { CheckUpdatesButton.IsEnabled = true; }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdateInstaller is not null)
            await ExitApplicationAsync(installUpdate: true);
    }

    private static string FormatBytes(long bytes)
    {
        var units = new[] { "B", "KB", "MB", "GB" };
        double value = Math.Max(0, bytes);
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value:0.#} {units[unit]}";
    }

    private static string AppendReleaseNotes(string summary, string? notes)
    {
        var cleaned = (notes ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (cleaned.Length > 220) cleaned = cleaned[..220] + "…";
        return string.IsNullOrWhiteSpace(cleaned) ? summary : $"{summary} Novedades: {cleaned}";
    }

    private static bool IsInstalledBuild()
    {
        var executablePath = Environment.ProcessPath;
        return !string.IsNullOrWhiteSpace(executablePath)
            && File.Exists(Path.Combine(Path.GetDirectoryName(executablePath)!, "unins000.exe"));
    }

    private void SaveSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true }));
        UpdateTrayLabel();
    }

    private void SaveSettingsFromUi()
    {
        _settings.DiscordApplicationId = ClientIdBox.Text.Trim();
        _settings.Enabled = PresenceEnabled.IsChecked == true;
        _settings.StartWithWindows = StartWithWindows.IsChecked == true;
        _settings.PlayingDetailsTemplate = PlayingDetailsTemplateBox.Text.Trim();
        _settings.PlayingStateTemplate = PlayingStateTemplateBox.Text.Trim();
        _settings.PausedDetailsTemplate = PausedDetailsTemplateBox.Text.Trim();
        _settings.PausedPresenceText = PausedPresenceTextBox.Text.Trim();
        _settings.NotifyOnUpdates = NotifyOnUpdates.IsChecked == true;
        _settings.NotifyOnErrors = NotifyOnErrors.IsChecked == true;
        _settings.NotifyOnTrackChanges = NotifyOnTrackChanges.IsChecked == true;
        if (ThemeSelector.SelectedValue is string selectedTheme && ThemePalettes.ContainsKey(selectedTheme))
            _settings.Theme = selectedTheme;
        SaveSettings();
        UpdateStartupRegistration(_settings.StartWithWindows);
    }

    private static void UpdateStartupRegistration(bool enabled)
    {
        using var runKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true)
            ?? throw new InvalidOperationException("No se pudo abrir la configuración de inicio de Windows.");
        if (!enabled)
        {
            runKey.DeleteValue(StartupValueName, throwOnMissingValue: false);
            return;
        }

        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath))
            throw new InvalidOperationException("No se pudo determinar la ruta de la aplicación para iniciar con Windows.");
        runKey.SetValue(StartupValueName, $"\"{executablePath}\" {StartInBackgroundArgument}", RegistryValueKind.String);
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        try { SaveSettingsFromUi(); }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(AriMessages.Error($"no se pudo guardar la configuración: {ex.Message}"), "SunoSync by aarideev", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        await _presence.ConfigureAsync(_settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates());
        SetAnimatedText(LogText, AriMessages.Success("configuración guardada; tus cambios ya están aplicados."));
    }

    private async void TestDiscord_Click(object sender, RoutedEventArgs e)
    {
        try { SaveSettingsFromUi(); }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(AriMessages.Error($"no se pudo guardar la configuración: {ex.Message}"), "SunoSync by aarideev", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        try
        {
            await _presence.TestDiscordAsync(_settings.DiscordApplicationId, _settings.Enabled);
        }
        catch (Exception ex)
        {
            SetAnimatedText(DiscordStatus, AriMessages.Error($"Discord no pasó la prueba: {ex.Message}"));
            SetAnimatedText(LogText, AriMessages.Error("falló la prueba de Rich Presence."));
            NotifyError("Ari, Discord no pasó la prueba", ex.Message);
        }
    }

    private void OpenDiscordDeveloper_Click(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo("https://discord.com/developers/applications") { UseShellExecute = true });

    private void OpenSuno_Click(object sender, RoutedEventArgs e) => OpenSuno();

    private void OpenSuno() => Process.Start(new ProcessStartInfo("https://suno.com") { UseShellExecute = true });

    private void OpenDeveloperMenu_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new DeveloperMenuWindow(_settings.DeveloperModeEnabled) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _settings.DeveloperModeEnabled = dialog.DeveloperModeEnabled;
        SaveSettings();
        ChangelogsButton.Visibility = _settings.DeveloperModeEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (dialog.OpenChangelogsRequested) OpenChangelogs();
    }

    private void OpenChangelogs_Click(object sender, RoutedEventArgs e) => OpenChangelogs();

    private void OpenChangelogs()
    {
        if (!_settings.DeveloperModeEnabled) return;
        var window = new ChangelogWindow { Owner = this };
        window.ShowDialog();
    }

    private void OpenExtensionPage_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(ExtensionPath))
        {
            System.Windows.MessageBox.Show("Ari, no encuentro la extensión en AppData. Cierra y vuelve a abrir SunoSync para regenerarla.", "SunoSync by aarideev", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Process.Start(new ProcessStartInfo("explorer.exe", ExtensionPath) { UseShellExecute = true });
        System.Windows.MessageBox.Show($"Ari, vamos a conectar el navegador en unos pasos:\n\n1. Abre brave://extensions (Brave), chrome://extensions (Chrome) o edge://extensions (Edge).\n2. Activa Modo de desarrollador.\n3. Pulsa Cargar descomprimida.\n4. Selecciona la carpeta que se acaba de abrir en el Explorador.\n5. Si la extensión ya estaba instalada, pulsa Recargar.\n6. Pulsa el icono de Arideev en la barra del navegador y luego «Conectar con Arideev».\n7. Si el navegador pregunta por acceso local / loopback, pulsa «Permitir».\n8. Recarga Suno (Ctrl+R) y vuelve a reproducir la canción.\n\n¡Listo! Solo hay que hacer esto una vez en cada navegador.", "Conectar Suno con Ari", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async Task ExitApplicationAsync(bool installUpdate = false)
    {
        if (_reallyExit) return;
        _reallyExit = true;
        _updateCheckCancellation.Cancel();
        _updateCheckTimer.Stop();
        _uiTimer.Stop();
        _retryTimer.Stop();
        _bridge?.Dispose();
        try
        {
            await _presence.ConfigureAsync(_settings.DiscordApplicationId, enabled: false, templates: _settings.GetPresenceTemplates());
            await _presence.DisposeAsync();
        }
        catch { }
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
        _trayAppIcon?.Dispose();
        _trayAppIcon = null;
        if (installUpdate && _pendingUpdateInstaller is not null)
        {
            try
            {
                var updater = Process.Start(new ProcessStartInfo(
                    _pendingUpdateInstaller,
                    "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /AFTERUPDATE=1")
                {
                    UseShellExecute = true
                });
                if (updater is null) throw new InvalidOperationException("Windows no pudo iniciar el instalador.");
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(AriMessages.Error($"no se pudo iniciar la actualización: {ex.Message}"), "SunoSync by aarideev", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        Close();
    }
}

public sealed class AppSettings
{
    public string DiscordApplicationId { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public string PlayingDetailsTemplate { get; set; } = "{cancion}";
    public string PlayingStateTemplate { get; set; } = "{artista}";
    public string PausedDetailsTemplate { get; set; } = "{cancion}";
    public string PausedPresenceText { get; set; } = "En pausa · {artista}";
    public bool DeveloperModeEnabled { get; set; }
    public string LastNotifiedUpdateVersion { get; set; } = "";
    public string Theme { get; set; } = "rose";
    public bool NotifyOnUpdates { get; set; } = true;
    public bool NotifyOnErrors { get; set; } = true;
    public bool NotifyOnTrackChanges { get; set; }

    public PresenceTemplates GetPresenceTemplates() => new()
    {
        PlayingDetails = PlayingDetailsTemplate,
        PlayingState = PlayingStateTemplate,
        PausedDetails = PausedDetailsTemplate,
        PausedState = PausedPresenceText
    };
}
