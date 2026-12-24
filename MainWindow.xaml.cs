using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.IO;
using System.Text.Json;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using Microsoft.Win32;
using ArideevSunoPresence.Projects;
using Hardcodet.Wpf.TaskbarNotification;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using System.Windows.Documents;
using MediaColor = System.Windows.Media.Color;
using WpfAnimatedGif;

namespace ArideevSunoPresence;

public partial class MainWindow : Window
{
    private enum DrawerSection { Home, Settings, Themes, Player, System, Updates, Notifications, Functions, About, Developer, Projects, Tools }

    private const int MaximumPrivateProjects = 200;

    private const string StartupValueName = "Arideev Suno Presence";
    private const string StartInBackgroundArgument = "--background";
    private const string PackagedExecutionAliasFileName = "ArideevSunoSync.exe";
    private const string StartupApprovedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private static readonly byte[] EnabledStartupApproval = [0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    private const string CorsairRgbThemeName = "corsair-rgb";
    private static readonly string ExclusiveDeveloperDiscordUserId =
        Environment.GetEnvironmentVariable("SUNOSYNC_DEVELOPER_DISCORD_USER_ID", EnvironmentVariableTarget.User)?.Trim() ?? "";
    private readonly bool _startInBackground = Environment.GetCommandLineArgs()
        .Skip(1).Any(argument => string.Equals(argument, StartInBackgroundArgument, StringComparison.OrdinalIgnoreCase));
    private readonly DispatcherTimer _uiTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _playbackUiTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _lyricsTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DispatcherTimer _retryTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _updateCheckTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly DispatcherTimer _sunoFeedCheckTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly DispatcherTimer _developerDaemonTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private LocalBridge? _bridge;
    private readonly object _trackQueueGate = new();
    private TrackInfo? _queuedTrack;
    private bool _handlingTrack;
    private readonly PresenceCoordinator _presence = new();
    private readonly GitHubUpdateService _updateService = new();
    private readonly GitHubRepositoryService _githubRepositoryService = new();
    private readonly SunoProfileFeedService _sunoFeedService;
    private readonly SemaphoreSlim _updateCheckGate = new(1, 1);
    private readonly SemaphoreSlim _sunoFeedCheckGate = new(1, 1);
    private readonly CancellationTokenSource _updateCheckCancellation = new();
    private static readonly HttpClient DeveloperDaemonHttpClient = new() { Timeout = TimeSpan.FromSeconds(3) };
    private string? _pendingUpdateInstaller;
    private string? _pendingUpdateVersion;
    private string? _pendingUpdateNotes;
    private string? _lastUpdateNotificationVersion;
    private bool _sunoFeedLoadedFromDisk;
    private static readonly HttpClient CoverHttp = CreateCoverHttpClient();
    private string? _lastCoverUrl;
    private TaskbarIcon? _tray;
    private MenuItem? _trayPresenceItem;
    private TextBlock? _trayTooltipTrack;
    private TextBlock? _trayTooltipMeta;
    private sealed class BrowserTrackState
    {
        public required TrackInfo Track { get; set; }
        public DateTimeOffset LastSeen { get; set; }
        public DateTimeOffset? StopRequestedAt { get; set; }
    }
    private sealed class LyricWordVisual
    {
        public required TextBlock TextBlock { get; init; }
        public required ScaleTransform Scale { get; init; }
        public required SolidColorBrush Brush { get; init; }
    }
    private readonly Dictionary<string, BrowserTrackState> _tracksBySource = new();
    private TrackInfo? _track;
    private readonly LyricsViewModel _lyricsViewModel = new();
    private readonly List<LyricWordVisual> _lyricWords = new();
    private bool _lyricLiveAnimating;
    private DropShadowEffect? _lyricWordGlow;
    private string? _sunoApiKey;
    private string? _selectedSourceId;
    private readonly PlaybackClock _playbackClock = new();
    private DateTimeOffset? _lastExtensionReport;
    private DateTimeOffset _lastDeveloperIdentityProbeAt = DateTimeOffset.MinValue;
    private string? _lastExtensionVersion;
    private string? _lastExtensionSource;
    private bool _reallyExit;
    private bool _closingToTray;
    private bool _menuScreenOpen;
    private bool _menuScreenAnimating;
    private bool _menuScreenClosing;
    private int _menuMotionGeneration;
    private DrawerSection _activeDrawerSection = DrawerSection.Home;
    private bool _equalizerAnimating;
    private bool _coverPulseAnimating;
    private bool _developerBridgeRestarting;
    private bool _developerDaemonEnabled;
    private bool _developerDaemonProbeInProgress;
    private DateTimeOffset? _lastDeveloperDaemonRecoveryAt;
    private bool _loadingSettings = true;
    private bool _aarideevRepositoriesLoaded;
    private bool _loadingAarideevRepositories;
    private int _themeTransitionGeneration;
    private int _coverTransitionGeneration;
    private int _ambientTransitionGeneration;
    private readonly Dictionary<System.Windows.Controls.TextBlock, int> _textTransitionVersions = new();
    private MediaColor? _artworkAccent;
    private string? _lastErrorNotification;
    private DateTimeOffset _lastErrorNotificationAt = DateTimeOffset.MinValue;
    private byte[]? _generatedQrBytes;
    private readonly DateTimeOffset _sessionStartedAt = DateTimeOffset.Now;
    private readonly System.Text.StringBuilder _startupConsole = new();
    private readonly DispatcherTimer _copySnackbarTimer = new() { Interval = TimeSpan.FromSeconds(2.2) };
    private bool _loadingSourcePicker;
    private bool _startupSequencePlayed;
    private MiniPlayerWindow? _miniPlayer;
    private readonly List<SongHistoryItem> _songHistory = [];
    private readonly List<ToastHistoryItem> _toastHistory = [];
    private readonly List<string> _recentErrors = [];
    private string? _lastHistoryFingerprint;
    private string _projectStatusFilter = "Todos";
    private AppSettings _settings = new();
    private static readonly byte[] SunoApiKeyEntropy = Encoding.UTF8.GetBytes("ArideevSunoPresence.SunoAPI.org.v1");
    private enum ThemeAtmosphereKind
    {
        Petals,
        Bubbles,
        SunRays,
        Leaves,
        Stars,
        Aurora,
        NeonGrid,
        Embers,
        Synthwave,
        RgbSweep
    }

    private sealed record ThemePalette(
        string BackgroundStart, string BackgroundMid, string BackgroundEnd,
        string PanelStart, string PanelEnd,
        string PrimaryStart, string PrimaryEnd,
        string ProgressStart, string ProgressEnd,
        string Accent, string AccentStrong, string ControlFill,
        string GlowPrimary, string GlowSecondary, string GlowTertiary);
    private sealed record ThemeBackdropMotion(
        string FirstPulse, string MiddlePulse, string LastPulse,
        double CycleSeconds, double DriftX, double DriftY,
        double SecondaryDriftX, double SecondaryDriftY,
        ThemeAtmosphereKind Atmosphere);
    private static readonly MediaColor[] CorsairRainbowColors =
    {
        MediaColor.FromRgb(255, 36, 76),
        MediaColor.FromRgb(255, 134, 36),
        MediaColor.FromRgb(255, 221, 52),
        MediaColor.FromRgb(64, 230, 112),
        MediaColor.FromRgb(46, 222, 230),
        MediaColor.FromRgb(67, 126, 255),
        MediaColor.FromRgb(166, 76, 255),
        MediaColor.FromRgb(255, 66, 193)
    };

    private static readonly IReadOnlyDictionary<string, ThemePalette> ThemePalettes = new Dictionary<string, ThemePalette>(StringComparer.OrdinalIgnoreCase)
    {
        ["rose"] = new("#271228", "#0C0710", "#1A0C1E", "#211724", "#150E19", "#C95C86", "#8A4FBF", "#FF6B8A", "#D18AFF", "#D178A0", "#F4A7C4", "#2A1E2E", "#FF6F9E", "#B46CFF", "#FFB27A"),
        ["lavender"] = new("#261A45", "#0C0917", "#19122F", "#1D1832", "#141021", "#7C63E6", "#B15ED0", "#A08CFF", "#F08AE8", "#A691F2", "#D4C4FF", "#28203F", "#8A70FF", "#E08CFF", "#6FC7FF"),
        ["ocean"] = new("#0C2A36", "#061018", "#0C2131", "#10232D", "#0A151E", "#1F8FA3", "#3E63C8", "#32D4D8", "#6E8CFF", "#5CCBD8", "#A2EFF2", "#16303B", "#22C7D6", "#3F7CFF", "#6CFFD2"),
        ["sunset"] = new("#3A1826", "#150A12", "#2B141B", "#2A1820", "#191016", "#D6616E", "#D88C4E", "#FF7A72", "#FFD06B", "#F08B73", "#FFD08A", "#3A2228", "#FF6F7D", "#FFB24D", "#B458D6"),
        ["forest"] = new("#0D2B22", "#06110D", "#0C1F18", "#10261E", "#0B1712", "#2F9E78", "#7AA85A", "#4BD69F", "#C4E36F", "#6FD3A8", "#B8EFA0", "#183428", "#2CD08F", "#A4D85C", "#4CC7D8"),
        ["midnight"] = new("#0E1835", "#060916", "#101533", "#101A33", "#0C1124", "#3E62BF", "#735CCB", "#5E9BFF", "#B48BFF", "#819BEA", "#B8C7FF", "#182546", "#3D7BFF", "#8C6CFF", "#35D6D0"),
        ["aurora"] = new("#0C2730", "#071118", "#1D1130", "#11252D", "#121020", "#2AA6A0", "#9958C9", "#44F0D1", "#F27CE0", "#6FE6D5", "#F0B4FF", "#17313A", "#2DF5C4", "#B066FF", "#FF6EC7"),
        ["cyber"] = new("#14143A", "#070710", "#211040", "#171632", "#0F0F21", "#5D6BFF", "#D944B5", "#35E7FF", "#FF4FCB", "#4FE8FF", "#FF8ADB", "#22224C", "#35E7FF", "#FF3DBE", "#7B5CFF"),
        ["ember"] = new("#3B140E", "#120806", "#2A1009", "#2A1914", "#180E0B", "#C4482C", "#E58C3A", "#FF6A3D", "#FFD166", "#F08C5B", "#FFD08F", "#3A2218", "#FF5A2A", "#FFB03A", "#E04E7A"),
        ["neon"] = new("#15123A", "#070712", "#24103E", "#1A1836", "#111023", "#2F87FF", "#DC3CC0", "#32F0FF", "#FF45D0", "#4CE7FF", "#FF8CE2", "#24224E", "#22E6FF", "#FF3CCB", "#7A5CFF"),
        ["synthwave"] = new("#321443", "#0C0718", "#43183A", "#261734", "#181022", "#8A4CFF", "#E94C8A", "#FF5CC8", "#FFB86B", "#C77DFF", "#FF9EC4", "#31203F", "#B55CFF", "#FF4F9A", "#FF9A4D"),
        [CorsairRgbThemeName] = new("#17111B", "#090A10", "#15101C", "#1B1721", "#111019", "#FF244C", "#A64CFF", "#FF244C", "#2EDEE6", "#FF244C", "#2EDEE6", "#211924", "#FF244C", "#A64CFF", "#2EDEE6")
    };

    private static readonly IReadOnlyDictionary<string, ThemeBackdropMotion> ThemeBackdropMotions = new Dictionary<string, ThemeBackdropMotion>(StringComparer.OrdinalIgnoreCase)
    {
        ["rose"] = new("#4C2547", "#28142A", "#3D214F", 13, 24, 16, -26, -20, ThemeAtmosphereKind.Petals),
        ["lavender"] = new("#3D2B68", "#1B1532", "#42275F", 11, -22, 28, 30, -18, ThemeAtmosphereKind.Petals),
        ["ocean"] = new("#15525B", "#0A1B2A", "#1B3860", 17, 40, -14, -35, 25, ThemeAtmosphereKind.Bubbles),
        ["sunset"] = new("#552731", "#1B1119", "#503020", 12, 27, 24, -32, -20, ThemeAtmosphereKind.SunRays),
        ["forest"] = new("#1D4B35", "#0C1A13", "#263C27", 19, -28, 20, 34, -22, ThemeAtmosphereKind.Leaves),
        ["midnight"] = new("#22386A", "#0B1020", "#2C2852", 21, 21, -30, -32, 22, ThemeAtmosphereKind.Stars),
        ["aurora"] = new("#17615C", "#101B2A", "#472950", 15, -37, -20, 30, 31, ThemeAtmosphereKind.Aurora),
        ["cyber"] = new("#37246E", "#12112D", "#501B50", 9, 32, -24, -27, 22, ThemeAtmosphereKind.NeonGrid),
        ["ember"] = new("#682C1D", "#20100B", "#5B260F", 10, -26, 19, 36, -18, ThemeAtmosphereKind.Embers),
        ["neon"] = new("#243B73", "#14132A", "#5A1C54", 8, 36, 22, -34, -24, ThemeAtmosphereKind.NeonGrid),
        ["synthwave"] = new("#54266E", "#201336", "#672D4B", 14, -34, 26, 28, -30, ThemeAtmosphereKind.Synthwave),
        [CorsairRgbThemeName] = new("#321323", "#10111C", "#241236", 12, 26, -20, -30, 23, ThemeAtmosphereKind.RgbSweep)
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
        _sunoFeedService = new SunoProfileFeedService(Path.GetDirectoryName(SettingsPath)!);
        _presence.DiscordUserChanged += userId => Dispatcher.BeginInvoke(new Action(() => UpdatePrivateDeveloperMenu(userId)));
        UpdatePrivateDeveloperMenu(_presence.CurrentDiscordUserId);
        LyricsBox.DataContext = _lyricsViewModel;
        LyricsStatus.DataContext = _lyricsViewModel;
        _lyricsViewModel.PositionProvider = () => GetElapsedTrackSeconds() + CurrentLyricsOffsetSeconds();
        AlignedLyricsCache.Updated += OnAlignedLyricsCached;
        _lyricsViewModel.PropertyChanged += (_, args) =>
        {
            void ApplyLyricsPropertyChange()
            {
                if (args.PropertyName == nameof(LyricsViewModel.CurrentLine))
                {
                    RenderCurrentLyric();
                    if (!string.IsNullOrEmpty(_lyricsViewModel.CurrentLine)) AnimateLyricIn();
                }
                else if (args.PropertyName == nameof(LyricsViewModel.LineProgress))
                {
                    UpdateLyricProgressVisual();
                }
                else if (args.PropertyName == nameof(LyricsViewModel.CurrentWords)
                    || args.PropertyName == nameof(LyricsViewModel.ActiveWordIndex))
                {
                    UpdateLyricWordStyles(animate: true);
                }
                else if (args.PropertyName is nameof(LyricsViewModel.HasLyrics) or nameof(LyricsViewModel.HasActiveTrack)
                    or nameof(LyricsViewModel.IsEstimated) or nameof(LyricsViewModel.IsWordSynced)
                    or nameof(LyricsViewModel.LyricsMeta) or nameof(LyricsViewModel.Status))
                {
                    LyricsBox.Visibility = _lyricsViewModel.HasLyrics ? Visibility.Visible : Visibility.Collapsed;
                    LyricsStatus.Visibility = _lyricsViewModel.HasActiveTrack
                        && (!_lyricsViewModel.HasLyrics || _lyricsViewModel.Status.Contains("Inicia sesión", StringComparison.Ordinal))
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                    RefreshLyricLiveLabel();
                }
            }

            if (Dispatcher.CheckAccess()) ApplyLyricsPropertyChange();
            else Dispatcher.BeginInvoke(new Action(ApplyLyricsPropertyChange));
        };
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == System.Windows.Input.Key.Escape
                && (CommandPaletteOverlay.Visibility == Visibility.Visible || ShortcutsOverlay.Visibility == Visibility.Visible))
            {
                args.Handled = true;
                CommandPaletteOverlay.Visibility = Visibility.Collapsed;
                ShortcutsOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            if (args.Key == System.Windows.Input.Key.Escape && _menuScreenOpen)
            {
                args.Handled = true;
                CloseMenuScreen();
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control
                && args.Key == System.Windows.Input.Key.F)
            {
                args.Handled = true;
                OpenMenuScreen(DrawerSection.Projects, toggle: false);
                ProjectsSearchBox.Focus();
                ProjectsSearchBox.SelectAll();
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)
                && args.Key == System.Windows.Input.Key.T)
            {
                args.Handled = true;
                OpenMenuScreen(DrawerSection.Themes, toggle: false);
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)
                && args.Key == System.Windows.Input.Key.C)
            {
                args.Handled = true;
                CopyCurrentTrackFromMenu();
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)
                && args.Key == System.Windows.Input.Key.O)
            {
                args.Handled = true;
                OpenCurrentTrackFromMenu();
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)
                && args.Key == System.Windows.Input.Key.L)
            {
                args.Handled = true;
                CopyCurrentLyric();
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)
                && args.Key == System.Windows.Input.Key.F)
            {
                args.Handled = true;
                OpenFullscreenLyrics_Click(this, new RoutedEventArgs());
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)
                && args.Key == System.Windows.Input.Key.G)
            {
                args.Handled = true;
                ToggleFloatingLyrics_Click(this, new RoutedEventArgs());
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)
                && args.Key == System.Windows.Input.Key.H)
            {
                args.Handled = true;
                TogglePrivateMode();
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control
                && args.Key == System.Windows.Input.Key.K)
            {
                args.Handled = true;
                ToggleCommandPalette();
                return;
            }

            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control
                && (args.Key == System.Windows.Input.Key.OemQuestion || args.Key == System.Windows.Input.Key.Oem2))
            {
                args.Handled = true;
                ToggleShortcutsOverlay();
            }
        };
        SizeChanged += (_, _) =>
        {
            RefreshThemeAtmosphere();
            if (!_menuScreenOpen || _menuScreenAnimating) return;
            var center = GetMenuGearCenter();
            MenuScreenRevealClip.Center = center;
            MenuScreenRevealClip.RadiusX = Math.Max(MenuScreen.ActualWidth * 1.5, 200);
            MenuScreenRevealClip.RadiusY = Math.Max(MenuScreen.ActualHeight * 1.5, 200);
        };
        VersionText.Text = GetCurrentAppVersionText();
        MenuNavVersionText.Text = $"v{GetCurrentAppVersionText()} · by aarideev";
        LoadSettings();
        LoadSongHistory();
        LoadToastHistory();
        LoadErrorLog();
        InitializeListeningFeatures();
        RestoreWindowPlacement();
        PlayingDetailsTemplateBox.TextChanged += (_, _) => RefreshPresencePreview();
        PlayingStateTemplateBox.TextChanged += (_, _) => RefreshPresencePreview();
        PausedDetailsTemplateBox.TextChanged += (_, _) => RefreshPresencePreview();
        PausedPresenceTextBox.TextChanged += (_, _) => RefreshPresencePreview();
        RefreshProjectsPage();
        EnsureBridgeToken();
        _loadingSettings = false;
        ApplyTheme(_settings.Theme);
        RefreshThemeLabels();
        InitializeTray();
        TrySyncStartupRegistration();
        DiscordStatus.Text = "Pendiente de prueba";
        BrowserStatus.Text = "Abre Suno y recarga la pestaña";
        BrowserDiagnostics.Text = "Esperando datos de Media Session y del reproductor.";
        _presence.StatusChanged += message => Dispatcher.BeginInvoke(new Action(() =>
        {
            SetAnimatedText(DiscordStatus, message);
            var normalized = message.ToLowerInvariant();
            var isError = IsErrorMessage(message);
            var discordBrush = isError
                ? new SolidColorBrush(MediaColor.FromRgb(255, 112, 133))
                : normalized.Contains("actualizado", StringComparison.Ordinal)
                    || normalized.Contains("conectado", StringComparison.Ordinal)
                    || normalized.Contains("aceptó", StringComparison.Ordinal)
                    || normalized.Contains("funcionan", StringComparison.Ordinal)
                    || normalized.Contains("correctamente", StringComparison.Ordinal)
                    ? new SolidColorBrush(MediaColor.FromRgb(115, 224, 176))
                    : new SolidColorBrush(MediaColor.FromRgb(201, 169, 96));
            DiscordDot.Fill = discordBrush;
            if (MenuDiscordDot is not null) MenuDiscordDot.Fill = discordBrush;
            SetAnimatedText(LogText, message);
            if (isError) NotifyError("Discord necesita atención", message);
        }));
        _uiTimer.Tick += (_, _) => RefreshPlaybackUi();
        _playbackUiTimer.Tick += (_, _) => RefreshPlaybackClockUi();
        _copySnackbarTimer.Tick += (_, _) =>
        {
            _copySnackbarTimer.Stop();
            Motion.PlaySnackbarOut(CopySnackbar, CopySnackbarTransform, () => CopySnackbar.Visibility = Visibility.Collapsed);
        };
        _developerDaemonTimer.Tick += async (_, _) => await ProbeDeveloperDaemonAsync();
        _lyricsTimer.Tick += (_, _) => UpdateLyricsPosition();
        _retryTimer.Tick += async (_, _) => await RetryDiscordAsync();
        _updateCheckTimer.Tick += async (_, _) => await CheckForUpdatesAsync(_updateCheckCancellation.Token, automatic: true);
        _sunoFeedCheckTimer.Tick += async (_, _) => await CheckSunoFeedAsync(_updateCheckCancellation.Token, automatic: true);
        _uiTimer.Start();
        _playbackUiTimer.Start();
        _lyricsTimer.Start();
        _retryTimer.Start();
        Loaded += async (_, _) =>
        {
            if (_startInBackground)
            {
                // Minimizar antes de mostrar la ventana hace que Windows cierre el proceso
                // al iniciar sesión. Ocultarla ya cargada la deja en la bandeja.
                WindowState = WindowState.Normal;
                ShowInTaskbar = false;
                Hide();
                StartupOverlay.Visibility = Visibility.Collapsed;
            }
            else
            {
                await PlayStartupSequenceAsync();
                AnimateMainWindowIn();
                BringMainWindowToForeground();
            }
            RenderCachedSunoNotifications();
            RefreshSystemStatusUi();
            RefreshPresencePreview();
            if (_settings.MiniPlayerOpen) ToggleMiniPlayer();
            if (_settings.FloatingLyricsOpen) ToggleFloatingLyrics_Click(this, new RoutedEventArgs());
            MaybeShowOnboarding();
            _ = CheckForUpdatesAsync(_updateCheckCancellation.Token, automatic: true);
            _ = CheckSunoFeedAsync(_updateCheckCancellation.Token, automatic: true);
            _updateCheckTimer.Start();
            _sunoFeedCheckTimer.Start();
            if (_startInBackground)
                await StartBridgeAsync();
        };
    }

    private string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arideev", "SunoPresence", "settings.json");
    // The extension is embedded in the EXE and extracted to a writable per-user directory on first launch.
    private string ExtensionPath => Path.Combine(Path.GetDirectoryName(SettingsPath)!, "BrowserExtension");
    private string UpdateDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence", "Updates");

    private void EnsureExtensionFiles()
    {
        Directory.CreateDirectory(ExtensionPath);
        var assembly = Assembly.GetExecutingAssembly();
        var extensionFiles = new[]
        {
            "manifest.json", "page-bridge.js", "content.js", "background.js", "popup.html", "popup.js",
            "icons/icon16.png", "icons/icon32.png", "icons/icon48.png", "icons/icon128.png"
        };
        foreach (var file in extensionFiles)
        {
            var resourceName = $"ArideevSunoPresence.BrowserExtension.{file.Replace('/', '.')}";
            using var resource = assembly.GetManifestResourceStream(resourceName)
                ?? throw new FileNotFoundException($"No se encontró el recurso integrado {resourceName}.");
            var target = Path.Combine(ExtensionPath, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (file == "background.js")
            {
                using var reader = new StreamReader(resource, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                var script = reader.ReadToEnd();
                const string tokenPlaceholder = "__SUNOSYNC_BRIDGE_TOKEN__";
                if (!script.Contains(tokenPlaceholder, StringComparison.Ordinal))
                    throw new InvalidDataException("La extensión no contiene el marcador del token del puente.");
                script = script.Replace(tokenPlaceholder, _settings.BridgeToken, StringComparison.Ordinal);
                File.WriteAllText(target, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                continue;
            }
            if (file == "manifest.json")
            {
                using var reader = new StreamReader(resource, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                var manifest = reader.ReadToEnd();
                const string versionPlaceholder = "__SUNOSYNC_VERSION__";
                if (!manifest.Contains(versionPlaceholder, StringComparison.Ordinal))
                    throw new InvalidDataException("La extensión no contiene el marcador de versión.");
                manifest = manifest.Replace(versionPlaceholder, SyncVersion.syncV, StringComparison.Ordinal);
                File.WriteAllText(target, manifest, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                continue;
            }
            using var output = File.Create(target);
            resource.CopyTo(output);
        }
    }

    private void EnsureBridgeToken()
    {
        // Settings are user-editable JSON and may explicitly contain null.
        var existingToken = _settings.BridgeToken ?? string.Empty;
        if (existingToken.Length == 64 && existingToken.All(Uri.IsHexDigit)) return;

        _settings.BridgeToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        SaveSettings();
    }

    private void LoadSettings()
    {
        _settings = TryReadSettings(SettingsPath)
            ?? TryReadSettings(SettingsPath + ".bak")
            ?? new();
        _settings.Projects ??= new List<PrivateProject>();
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
        NotifyOnSunoUploadsCheckBox.IsChecked = _settings.NotifyOnSunoUploads;
        ToastDurationBox.SelectedIndex = _settings.ToastDuration switch
        {
            "short" => 0,
            "long" => 2,
            _ => 1
        };
        QuietHoursCheckBox.IsChecked = _settings.QuietHoursEnabled;
        QuietHoursStartBox.Text = _settings.QuietHoursStart.ToString();
        QuietHoursEndBox.Text = _settings.QuietHoursEnd.ToString();
        CompactModeCheckBox.IsChecked = _settings.CompactMode;
        CoverTintCheckBox.IsChecked = _settings.CoverTintEnabled;
        PrivateModeCheckBox.IsChecked = _settings.PrivateMode;
        DiscordSecondButtonCheckBox.IsChecked = _settings.DiscordSecondButton;
        ApplyCompactMode();
        EnableChangelogsMenuCheckBox.IsChecked = _settings.DeveloperModeEnabled;
        OpenChangelogsMenuButton.IsEnabled = _settings.DeveloperModeEnabled;
        _settings.Theme = ThemePalettes.ContainsKey(_settings.Theme) ? _settings.Theme : "rose";
        _sunoApiKey = null;
        SunoApiKeyStatus.Text = "Clave opcional para sincronizar cada palabra con SunoAPI.org.";
        if (!string.IsNullOrWhiteSpace(_settings.SunoApiKeyProtected))
        {
            try
            {
                var encryptedKey = Convert.FromBase64String(_settings.SunoApiKeyProtected);
                var clearKey = ProtectedData.Unprotect(
                    encryptedKey, SunoApiKeyEntropy, DataProtectionScope.CurrentUser);
                try
                {
                    var decryptedKey = Encoding.UTF8.GetString(clearKey);
                    if (string.IsNullOrWhiteSpace(decryptedKey)
                        || decryptedKey.Length > 512 || decryptedKey.Any(char.IsControl))
                    {
                        _sunoApiKey = null;
                        SunoApiKeyStatus.Text = "La clave guardada no es válida; vuelve a introducirla.";
                    }
                    else
                    {
                        _sunoApiKey = decryptedKey;
                        SunoApiKeyStatus.Text = "Clave guardada cifrada para este usuario de Windows.";
                    }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(clearKey);
                    CryptographicOperations.ZeroMemory(encryptedKey);
                }
            }
            catch (FormatException)
            {
                SunoApiKeyStatus.Text = "La clave guardada no tiene un formato válido; vuelve a introducirla.";
            }
            catch (CryptographicException)
            {
                SunoApiKeyStatus.Text = "No se pudo descifrar la clave en este usuario; vuelve a introducirla.";
            }
        }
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

    private static MediaColor BlendColors(MediaColor baseColor, MediaColor artworkColor, double artworkWeight) => MediaColor.FromRgb(
        (byte)Math.Clamp(Math.Round(baseColor.R + (artworkColor.R - baseColor.R) * artworkWeight), 0, 255),
        (byte)Math.Clamp(Math.Round(baseColor.G + (artworkColor.G - baseColor.G) * artworkWeight), 0, 255),
        (byte)Math.Clamp(Math.Round(baseColor.B + (artworkColor.B - baseColor.B) * artworkWeight), 0, 255));

    private static LinearGradientBrush CreateHorizontalGradient(MediaColor start, MediaColor end) => new()
    {
        StartPoint = new System.Windows.Point(0, 0),
        EndPoint = new System.Windows.Point(1, 0),
        GradientStops = new GradientStopCollection { new(start, 0), new(end, 1) }
    };

    private static RadialGradientBrush CreateAmbientGlow(MediaColor color, byte opacity = 72) => new()
    {
        Center = new System.Windows.Point(0.5, 0.5),
        GradientOrigin = new System.Windows.Point(0.5, 0.5),
        RadiusX = 0.68,
        RadiusY = 0.68,
        GradientStops = new GradientStopCollection
        {
            new(MediaColor.FromArgb(opacity, color.R, color.G, color.B), 0),
            new(MediaColor.FromArgb(0, color.R, color.G, color.B), 1)
        }
    };

    private static void StartThemeBackdropAnimation(ThemeBackdropMotion motion, LinearGradientBrush backdrop)
    {
        if (backdrop.GradientStops.Count < 3 || !SystemParameters.ClientAreaAnimation) return;

        var first = ParseThemeColor(motion.FirstPulse);
        var middle = ParseThemeColor(motion.MiddlePulse);
        var last = ParseThemeColor(motion.LastPulse);
        AnimateGradientStop(backdrop.GradientStops[0], first, motion.CycleSeconds);
        AnimateGradientStop(backdrop.GradientStops[1], middle, motion.CycleSeconds * 1.21);
        AnimateGradientStop(backdrop.GradientStops[2], last, motion.CycleSeconds * 0.83);
    }

    private static void AnimateGradientStop(
        GradientStop stop,
        MediaColor to,
        double seconds)
    {
        var from = stop.Color;
        stop.BeginAnimation(
            GradientStop.ColorProperty,
            new ColorAnimation(from, to, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            });
    }

    private void StartAmbientGlowAnimation(ThemeBackdropMotion motion)
    {
        AmbientGlowTransform.BeginAnimation(TranslateTransform.XProperty, null);
        AmbientGlowTransform.BeginAnimation(TranslateTransform.YProperty, null);
        AmbientGlowSecondaryTransform.BeginAnimation(TranslateTransform.XProperty, null);
        AmbientGlowSecondaryTransform.BeginAnimation(TranslateTransform.YProperty, null);
        AmbientGlowTertiaryTransform.BeginAnimation(TranslateTransform.XProperty, null);
        AmbientGlowTertiaryTransform.BeginAnimation(TranslateTransform.YProperty, null);
        AmbientGlow.BeginAnimation(OpacityProperty, null);
        AmbientGlowSecondary.BeginAnimation(OpacityProperty, null);
        AmbientGlowTransform.X = 0;
        AmbientGlowTransform.Y = 0;
        AmbientGlowSecondaryTransform.X = 0;
        AmbientGlowSecondaryTransform.Y = 0;
        AmbientGlowTertiaryTransform.X = 0;
        AmbientGlowTertiaryTransform.Y = 0;
        AmbientGlow.Opacity = 0.8;
        AmbientGlowSecondary.Opacity = 0.48;
        AmbientGlowTertiary.Opacity = 0.5;
        if (!SystemParameters.ClientAreaAnimation) return;

        var easing = new SineEase { EasingMode = EasingMode.EaseInOut };
        AnimateGlowAxis(AmbientGlowTransform, TranslateTransform.XProperty, motion.DriftX, motion.CycleSeconds * 1.7, easing);
        AnimateGlowAxis(AmbientGlowTransform, TranslateTransform.YProperty, motion.DriftY, motion.CycleSeconds * 2.1, easing);
        AnimateGlowAxis(AmbientGlowSecondaryTransform, TranslateTransform.XProperty, motion.SecondaryDriftX, motion.CycleSeconds * 1.9, easing);
        AnimateGlowAxis(AmbientGlowSecondaryTransform, TranslateTransform.YProperty, motion.SecondaryDriftY, motion.CycleSeconds * 1.5, easing);
        AnimateGlowAxis(AmbientGlowTertiaryTransform, TranslateTransform.XProperty, -motion.DriftX * 0.85, motion.CycleSeconds * 1.6, easing);
        AnimateGlowAxis(AmbientGlowTertiaryTransform, TranslateTransform.YProperty, -motion.SecondaryDriftY * 0.9, motion.CycleSeconds * 2.0, easing);
        AmbientGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(0.58, 0.84, TimeSpan.FromSeconds(motion.CycleSeconds * 1.3))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = easing
        });
        AmbientGlowSecondary.BeginAnimation(OpacityProperty, new DoubleAnimation(0.34, 0.56, TimeSpan.FromSeconds(motion.CycleSeconds * 1.6))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = easing
        });
        AmbientGlowTertiary.BeginAnimation(OpacityProperty, new DoubleAnimation(0.28, 0.58, TimeSpan.FromSeconds(motion.CycleSeconds * 1.85))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = easing
        });
    }

    private static void AnimateGlowAxis(TranslateTransform transform, DependencyProperty property, double distance, double seconds, IEasingFunction easing) =>
        transform.BeginAnimation(property, new DoubleAnimation(0, distance, TimeSpan.FromSeconds(seconds))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = easing
        });

    private static void StartCorsairRgbAnimation(Animatable target, DependencyProperty property, int colorOffset, double seconds, double brightness = 1)
    {
        if (!SystemParameters.ClientAreaAnimation) return;

        var animation = new ColorAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(seconds),
            RepeatBehavior = RepeatBehavior.Forever
        };
        for (var index = 0; index <= CorsairRainbowColors.Length; index++)
        {
            var color = CorsairRainbowColors[(index + colorOffset) % CorsairRainbowColors.Length];
            color = MediaColor.FromArgb(
                color.A,
                (byte)Math.Clamp(Math.Round(color.R * brightness), 0, 255),
                (byte)Math.Clamp(Math.Round(color.G * brightness), 0, 255),
                (byte)Math.Clamp(Math.Round(color.B * brightness), 0, 255));
            animation.KeyFrames.Add(new LinearColorKeyFrame(color, KeyTime.FromPercent((double)index / CorsairRainbowColors.Length)));
        }
        target.BeginAnimation(property, animation);
    }

    private static LinearGradientBrush CreateMultiStopHorizontalGradient(params MediaColor[] colors)
    {
        var brush = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(1, 0) };
        if (colors.Length == 1)
        {
            brush.GradientStops.Add(new GradientStop(colors[0], 0));
            brush.GradientStops.Add(new GradientStop(colors[0], 1));
            return brush;
        }
        for (var index = 0; index < colors.Length; index++)
            brush.GradientStops.Add(new GradientStop(colors[index], (double)index / (colors.Length - 1)));
        return brush;
    }

    private void StartCorsairRgbTheme(
        LinearGradientBrush appBackdrop,
        LinearGradientBrush panelFill,
        LinearGradientBrush primaryFill,
        LinearGradientBrush progressFill,
        LinearGradientBrush rgbStrip,
        SolidColorBrush accent,
        SolidColorBrush accentStrong,
        SolidColorBrush controlFill,
        SolidColorBrush panelBorder,
        SolidColorBrush headerBorder,
        SolidColorBrush cardFill,
        SolidColorBrush cardBorder,
        RadialGradientBrush ambientGlow,
        RadialGradientBrush secondaryGlow,
        RadialGradientBrush tertiaryGlow,
        DropShadowEffect coverShadow,
        DropShadowEffect panelShadow)
    {
        for (var index = 0; index < appBackdrop.GradientStops.Count; index++)
            StartCorsairRgbAnimation(appBackdrop.GradientStops[index], GradientStop.ColorProperty, index * 2, 16, 0.14);
        for (var index = 0; index < panelFill.GradientStops.Count; index++)
            StartCorsairRgbAnimation(panelFill.GradientStops[index], GradientStop.ColorProperty, index * 3 + 1, 14, 0.15);
        for (var index = 0; index < primaryFill.GradientStops.Count; index++)
            StartCorsairRgbAnimation(primaryFill.GradientStops[index], GradientStop.ColorProperty, index * 2, 7, 0.92);
        for (var index = 0; index < progressFill.GradientStops.Count; index++)
            StartCorsairRgbAnimation(progressFill.GradientStops[index], GradientStop.ColorProperty, index * 2, 6);
        for (var index = 0; index < rgbStrip.GradientStops.Count; index++)
            StartCorsairRgbAnimation(rgbStrip.GradientStops[index], GradientStop.ColorProperty, index, 5.5);

        StartCorsairRgbAnimation(accent, SolidColorBrush.ColorProperty, 0, 8);
        StartCorsairRgbAnimation(accentStrong, SolidColorBrush.ColorProperty, 3, 6.5);
        StartCorsairRgbAnimation(controlFill, SolidColorBrush.ColorProperty, 5, 11, 0.22);
        StartCorsairRgbAnimation(panelBorder, SolidColorBrush.ColorProperty, 1, 7.5, 0.62);
        StartCorsairRgbAnimation(headerBorder, SolidColorBrush.ColorProperty, 4, 6.5, 0.72);
        StartCorsairRgbAnimation(cardFill, SolidColorBrush.ColorProperty, 6, 13, 0.16);
        StartCorsairRgbAnimation(cardBorder, SolidColorBrush.ColorProperty, 2, 8.5, 0.56);

        StartCorsairRgbAnimation(ambientGlow.GradientStops[0], GradientStop.ColorProperty, 0, 8.5, 0.95);
        StartCorsairRgbAnimation(secondaryGlow.GradientStops[0], GradientStop.ColorProperty, 3, 9.5, 0.9);
        StartCorsairRgbAnimation(tertiaryGlow.GradientStops[0], GradientStop.ColorProperty, 6, 10.5, 0.85);
        StartCorsairRgbAnimation(coverShadow, DropShadowEffect.ColorProperty, 2, 6.5);
        StartCorsairRgbAnimation(panelShadow, DropShadowEffect.ColorProperty, 4, 8.5);
        StartCorsairRgbAnimation(RgbHeaderStripGlow, DropShadowEffect.ColorProperty, 1, 5.5);
        StartCorsairRgbAnimation(RgbFooterStripGlow, DropShadowEffect.ColorProperty, 5, 5.5);
    }

    private void ApplyTheme(string themeName)
    {
        var selectedTheme = ThemePalettes.ContainsKey(themeName)
            && (!string.Equals(themeName, CorsairRgbThemeName, StringComparison.OrdinalIgnoreCase) || IsExclusiveDeveloper)
            ? themeName
            : "rose";
        var theme = ThemePalettes[selectedTheme];
        var backdropMotion = ThemeBackdropMotions[selectedTheme];
        var isCorsairRgb = string.Equals(selectedTheme, CorsairRgbThemeName, StringComparison.OrdinalIgnoreCase);

        var appBackdrop = CreateThemeGradient(theme.BackgroundStart, theme.BackgroundMid, theme.BackgroundEnd);
        StartThemeBackdropAnimation(backdropMotion, appBackdrop);
        var panelFill = CreateThemeGradient(theme.PanelStart, theme.PanelEnd);
        var artworkColor = _artworkAccent;
        var accentColor = ParseThemeColor(theme.Accent);
        var accentStrongColor = ParseThemeColor(theme.AccentStrong);
        var primaryStart = ParseThemeColor(theme.PrimaryStart);
        var primaryEnd = ParseThemeColor(theme.PrimaryEnd);
        var progressStart = ParseThemeColor(theme.ProgressStart);
        var progressEnd = ParseThemeColor(theme.ProgressEnd);
        if (!isCorsairRgb && _settings.CoverTintEnabled && artworkColor is { } sampledColor)
        {
            accentColor = BlendColors(accentColor, sampledColor, 0.52);
            accentStrongColor = BlendColors(accentStrongColor, sampledColor, 0.46);
            primaryStart = BlendColors(primaryStart, sampledColor, 0.40);
            primaryEnd = BlendColors(primaryEnd, sampledColor, 0.46);
            progressStart = BlendColors(progressStart, sampledColor, 0.44);
            progressEnd = BlendColors(progressEnd, sampledColor, 0.52);
        }

        var primaryFill = isCorsairRgb
            ? CreateMultiStopHorizontalGradient(
                CorsairRainbowColors[0],
                CorsairRainbowColors[2],
                CorsairRainbowColors[4],
                CorsairRainbowColors[6])
            : CreateHorizontalGradient(primaryStart, primaryEnd);
        var progressFill = isCorsairRgb
            ? CreateMultiStopHorizontalGradient(
                CorsairRainbowColors[0],
                CorsairRainbowColors[2],
                CorsairRainbowColors[3],
                CorsairRainbowColors[4],
                CorsairRainbowColors[6])
            : CreateHorizontalGradient(progressStart, progressEnd);
        var rgbStrip = CreateMultiStopHorizontalGradient(
            CorsairRainbowColors[0],
            CorsairRainbowColors[1],
            CorsairRainbowColors[2],
            CorsairRainbowColors[3],
            CorsairRainbowColors[4],
            CorsairRainbowColors[6]);
        var accent = new SolidColorBrush(accentColor);
        var accentStrong = new SolidColorBrush(accentStrongColor);
        var controlFillColor = ParseThemeColor(theme.ControlFill);
        var controlFill = new SolidColorBrush(controlFillColor);
        var panelBase = BlendColors(controlFillColor, MediaColor.FromRgb(22, 17, 30), 0.42);
        var panelBorderColor = BlendColors(panelBase, accentColor, 0.34);
        var headerBorderColor = BlendColors(panelBase, accentStrongColor, 0.30);
        var cardFillColor = BlendColors(controlFillColor, MediaColor.FromRgb(15, 12, 21), 0.30);
        var cardBorderColor = BlendColors(cardFillColor, accentStrongColor, 0.42);
        var panelBorder = new SolidColorBrush(isCorsairRgb ? MediaColor.FromArgb(145, 255, 36, 76) : MediaColor.FromArgb(152, panelBorderColor.R, panelBorderColor.G, panelBorderColor.B));
        var headerBorder = new SolidColorBrush(isCorsairRgb ? MediaColor.FromArgb(170, 46, 222, 230) : MediaColor.FromArgb(108, headerBorderColor.R, headerBorderColor.G, headerBorderColor.B));
        var cardFill = new SolidColorBrush(isCorsairRgb ? MediaColor.FromRgb(22, 18, 30) : cardFillColor);
        var cardBorder = new SolidColorBrush(isCorsairRgb ? MediaColor.FromArgb(135, 166, 76, 255) : MediaColor.FromArgb(155, cardBorderColor.R, cardBorderColor.G, cardBorderColor.B));

        var glowPrimaryColor = ParseThemeColor(theme.GlowPrimary);
        var glowSecondaryColor = ParseThemeColor(theme.GlowSecondary);
        var glowTertiaryColor = ParseThemeColor(theme.GlowTertiary);
        if (!isCorsairRgb && _settings.CoverTintEnabled && artworkColor is { } tintColor)
        {
            glowPrimaryColor = BlendColors(glowPrimaryColor, tintColor, 0.42);
            glowSecondaryColor = BlendColors(glowSecondaryColor, tintColor, 0.34);
            glowTertiaryColor = BlendColors(glowTertiaryColor, tintColor, 0.30);
        }

        AmbientGlow.Fill = CreateAmbientGlow(isCorsairRgb ? CorsairRainbowColors[0] : glowPrimaryColor, isCorsairRgb ? (byte)96 : (byte)78);
        AmbientGlowSecondary.Fill = CreateAmbientGlow(isCorsairRgb ? CorsairRainbowColors[4] : glowSecondaryColor, isCorsairRgb ? (byte)82 : (byte)54);
        AmbientGlowTertiary.Fill = CreateAmbientGlow(isCorsairRgb ? CorsairRainbowColors[6] : glowTertiaryColor, isCorsairRgb ? (byte)78 : (byte)60);
        AmbientGlowTertiary.Opacity = isCorsairRgb ? 0.62 : 0.46;
        StartAmbientGlowAnimation(backdropMotion);
        BuildThemeAtmosphere(selectedTheme, theme, backdropMotion);

        RgbHeaderStrip.Visibility = isCorsairRgb ? Visibility.Visible : Visibility.Collapsed;
        RgbFooterStrip.Visibility = isCorsairRgb ? Visibility.Visible : Visibility.Collapsed;
        if (!isCorsairRgb)
        {
            RgbHeaderStripGlow.BeginAnimation(DropShadowEffect.ColorProperty, null);
            RgbFooterStripGlow.BeginAnimation(DropShadowEffect.ColorProperty, null);
        }

        var coverShadow = new DropShadowEffect
        {
            Color = accentColor,
            BlurRadius = isCorsairRgb ? 30 : 24,
            ShadowDepth = 0,
            Opacity = isCorsairRgb ? 0.42 : 0.26,
            RenderingBias = RenderingBias.Performance
        };
        CoverFrame.Effect = coverShadow;

        var panelShadow = new DropShadowEffect
        {
            Color = isCorsairRgb ? CorsairRainbowColors[6] : BlendColors(accentColor, MediaColor.FromRgb(0, 0, 0), 0.22),
            BlurRadius = isCorsairRgb ? 26 : 34,
            ShadowDepth = 0,
            Opacity = isCorsairRgb ? 0.22 : 0.20,
            RenderingBias = RenderingBias.Performance
        };
        PlayerPanel.Effect = panelShadow;
        if (isCorsairRgb)
        {
            StartCorsairRgbTheme(
                appBackdrop, panelFill, primaryFill, progressFill, rgbStrip,
                accent, accentStrong, controlFill,
                panelBorder, headerBorder, cardFill, cardBorder,
                (RadialGradientBrush)AmbientGlow.Fill,
                (RadialGradientBrush)AmbientGlowSecondary.Fill,
                (RadialGradientBrush)AmbientGlowTertiary.Fill,
                coverShadow, panelShadow);
        }

        if (_coverPulseAnimating)
            ApplyCoverAuraAnimation(isPlaying: true);
        foreach (var resources in new[] { Resources, System.Windows.Application.Current.Resources })
        {
            resources["AppBackdrop"] = appBackdrop;
            resources["PanelFill"] = panelFill;
            resources["PrimaryFill"] = primaryFill;
            resources["ProgressFill"] = progressFill;
            resources["RgbStripBrush"] = rgbStrip;
            resources["ThemeAccentBrush"] = accent;
            resources["ThemeAccentStrongBrush"] = accentStrong;
            resources["ThemeControlFillBrush"] = controlFill;
            resources["PanelBorderBrush"] = panelBorder;
            resources["HeaderBorderBrush"] = headerBorder;
            resources["CardFillBrush"] = cardFill;
            resources["CardBorderBrush"] = cardBorder;
            resources["Accent"] = accent;
            resources["Panel"] = panelFill;
            resources["Background"] = appBackdrop;
        }
        UpdateLyricsTheme(accentStrongColor, isCorsairRgb);
        RefreshThemeLabels();
        CopyThemeToMiniPlayer();
        ApplyStartupTheme(accentColor, accentStrongColor);
    }

    private void NotifyError(string title, string details)
    {
        if (!_settings.NotifyOnErrors || _tray is null) return;
        var now = DateTimeOffset.UtcNow;
        if (string.Equals(_lastErrorNotification, details, StringComparison.Ordinal)
            && now - _lastErrorNotificationAt < TimeSpan.FromMinutes(3)) return;

        _lastErrorNotification = details;
        _lastErrorNotificationAt = now;
        RememberError($"{title}: {details}");
        var body = details.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (string.IsNullOrWhiteSpace(body)) body = "Revisa la configuración o los registros.";
        if (body.Length > 240) body = body[..237] + "…";
        _ = ShowToastAsync(new ToastRequest
        {
            Kind = "error",
            Eyebrow = "SUNOSYNC  ·  ERROR",
            Title = title,
            Body = body,
            AutoCloseSeconds = 9
        });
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

    private void ApplyThemeChoice(string themeName)
    {
        if (_loadingSettings
            || !ThemePalettes.ContainsKey(themeName)
            || (string.Equals(themeName, CorsairRgbThemeName, StringComparison.OrdinalIgnoreCase) && !IsExclusiveDeveloper)) return;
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
                EasingFunction = Motion.EaseOut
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
            SetAnimatedText(LogText, "Tema actualizado y guardado.");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo guardar el tema: {ex.Message}");
        }
    }

    private void InitializeTray()
    {
        var trayMenu = new ContextMenu
        {
            Style = (Style)FindResource("TrayContextMenuStyle")
        };
        var menuItemStyle = (Style)FindResource("TrayMenuItemStyle");
        var separatorStyle = (Style)FindResource("TrayMenuSeparatorStyle");

        System.Windows.Shapes.Path CreateTrayIcon(string iconKey, Brush? stroke = null) => new()
        {
            Data = (Geometry)FindResource(iconKey),
            Style = (Style)FindResource("IconPathStyle"),
            Width = 17,
            Height = 17,
            Stroke = stroke ?? (Brush)FindResource("ThemeAccentStrongBrush")
        };

        void AddItem(string header, string iconKey, Action onClick, Brush? iconStroke = null)
        {
            var item = new MenuItem
            {
                Header = header,
                Icon = CreateTrayIcon(iconKey, iconStroke),
                Style = menuItemStyle
            };
            item.Click += (_, _) => onClick();
            trayMenu.Items.Add(item);
        }

        void AddSeparator() => trayMenu.Items.Add(new Separator { Style = separatorStyle });

        void OpenTraySection(DrawerSection section)
        {
            if (!IsVisible) ShowFromTray();
            OpenMenuScreen(section, toggle: false);
        }

        void ReturnToPlayerFromTray()
        {
            if (!IsVisible) ShowFromTray();
            if (_menuScreenOpen) CloseMenuScreen();
        }

        trayMenu.Items.Add(new Border
        {
            Padding = new Thickness(10, 9, 10, 6),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = "SUNOSYNC  /  MENÚ",
                        Foreground = (Brush)FindResource("ThemeAccentStrongBrush"),
                        FontSize = 9,
                        FontWeight = FontWeights.Bold
                    },
                    new TextBlock
                    {
                        Text = "by aarideev",
                        Foreground = new SolidColorBrush(MediaColor.FromRgb(138, 133, 148)),
                        FontSize = 10,
                        Margin = new Thickness(0, 3, 0, 0)
                    }
                }
            }
        });
        AddSeparator();
        AddItem("Abrir SunoSync by aarideev", "IconAarideev", ShowFromTray);
        AddSeparator();
        _trayPresenceItem = new MenuItem
        {
            Header = "Rich Presence activado",
            Icon = CreateTrayIcon("IconDiscord"),
            IsCheckable = true,
            IsChecked = true,
            Style = menuItemStyle
        };
        _trayPresenceItem.Click += (_, _) =>
        {
            PresenceEnabled.IsChecked = !_settings.Enabled;
            _settings.Enabled = PresenceEnabled.IsChecked == true;
            SaveSettings();
            _ = _presence.ConfigureAsync(_settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates(), options: CurrentPresenceOptions());
            UpdateTrayLabel();
        };
        trayMenu.Items.Add(_trayPresenceItem);
        AddItem("Abrir reproductor", "IconMusicNote", ReturnToPlayerFromTray);
        AddItem("Abrir canción actual", "IconExternalLink", OpenCurrentTrackFromMenu);
        AddItem("Copiar canción", "IconCopy", CopyCurrentTrackFromMenu);
        AddItem("Copiar enlace", "IconExternalLink", CopyCurrentTrackLink);
        AddItem("Mini reproductor", "IconMusicNote", ToggleMiniPlayer);
        AddItem("Silenciar avisos 30 min", "IconBell", MuteNotificationsForHalfHour);
        AddItem("Abrir Suno", "IconBrowser", OpenSuno);
        AddItem("Probar conexión con Discord", "IconDiscord", () => _ = TestDiscordFromTrayAsync());
        AddItem("Temas", "IconPalette", () => OpenTraySection(DrawerSection.Themes));
        AddItem("Actualizaciones", "IconUpdate", () => OpenTraySection(DrawerSection.Updates));
        AddItem("Notificaciones de @aarideev", "IconBell", () => OpenTraySection(DrawerSection.Notifications));
        AddSeparator();
        AddItem("Salir", "IconExit", () => _ = ExitApplicationAsync(),
            new SolidColorBrush(MediaColor.FromRgb(255, 156, 180)));

        var tooltipTrack = new TextBlock
        {
            Text = "SunoSync by aarideev",
            Foreground = new SolidColorBrush(MediaColor.FromRgb(245, 242, 247)),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var tooltipMeta = new TextBlock
        {
            Text = "Esperando una canción",
            Foreground = new SolidColorBrush(MediaColor.FromRgb(165, 159, 174)),
            FontSize = 10,
            Margin = new Thickness(0, 4, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _trayTooltipTrack = tooltipTrack;
        _trayTooltipMeta = tooltipMeta;
        var trayToolTip = new Border
        {
            Width = 260,
            Padding = new Thickness(14, 11, 14, 12),
            Background = new SolidColorBrush(MediaColor.FromRgb(23, 22, 31)),
            BorderBrush = new SolidColorBrush(MediaColor.FromRgb(58, 53, 65)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = new StackPanel
            {
                Children =
                {
                    tooltipTrack,
                    tooltipMeta
                }
            }
        };

        _tray = TaskbarTrayIcon;
        _tray.TrayToolTip = trayToolTip;
        _tray.ContextMenu = trayMenu;
        _tray.MenuActivation = PopupActivationMode.RightClick;
        _tray.TrayMouseDoubleClick += (_, _) => ShowFromTray();
        UpdateTrayLabel();
    }

    private void UpdateTrayLabel()
    {
        if (_trayPresenceItem is null) return;
        var enabled = _settings.Enabled;
        _trayPresenceItem.IsChecked = enabled;
        _trayPresenceItem.Header = enabled ? "Rich Presence activado" : "Rich Presence desactivado";
        UpdateTrayTooltip();
    }

    private void UpdateTrayTooltip()
    {
        if (_trayTooltipTrack is null || _trayTooltipMeta is null) return;
        if (_track is { HasTrack: true } track)
        {
            _trayTooltipTrack.Text = _settings.PrivateMode ? "Modo privado" : track.Title;
            var playback = track.IsPlaying ? "Reproduciendo" : "En pausa";
            var elapsed = FormatPlaybackTime(TimeSpan.FromSeconds(GetElapsedTrackSeconds()));
            _trayTooltipMeta.Text = track.DurationSeconds > 0
                ? $"{playback} · {track.Artist} · {elapsed}"
                : $"{playback} · {track.Artist}";
        }
        else
        {
            _trayTooltipTrack.Text = "SunoSync by aarideev";
            _trayTooltipMeta.Text = "Esperando una canción";
        }
    }

    private void ShowTrayNotification(string title, string body, BalloonIcon icon = BalloonIcon.Info)
    {
        _ = ShowToastAsync(new ToastRequest
        {
            Kind = icon == BalloonIcon.Error ? "error" : "info",
            Eyebrow = icon == BalloonIcon.Error ? "SUNOSYNC  ·  ERROR" : "SUNOSYNC  ·  AVISO",
            Title = title,
            Body = body,
            AutoCloseSeconds = 8
        });
    }

    private Task<ToastAction> ShowToastAsync(ToastRequest request)
    {
        var timed = WithToastDuration(request);
        RememberToast(timed);
        if (AreNotificationsMuted())
            return Task.FromResult(ToastAction.Dismissed);
        return ToastCenter.ShowAsync(this, timed);
    }

    private void ShowFromTray()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;
        BringMainWindowToForeground();
        AnimateMainWindowIn();
    }

    private void BringMainWindowToForeground()
    {
        if (!IsVisible) Show();
        ShowInTaskbar = true;
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
            SetForegroundWindow(handle);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);

    private async Task PlayStartupSequenceAsync()
    {
        if (_startupSequencePlayed)
        {
            StartupOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        _startupSequencePlayed = true;
        StartupOverlay.Visibility = Visibility.Visible;
        StartupOverlay.Opacity = 1;
        AnimatedRoot.Opacity = 1;
        try
        {
        StartupVersionText.Text = $"Versión {GetCurrentAppVersionText()} · enlace local";
        _startupConsole.Clear();
        StartupConsoleText.Text = "";
        SetStartupProgress(4, "Iniciando el enlace de arranque…");
        AppendStartupLog("Enlace de arranque iniciado.");
        await PauseStartupAsync(180);

        SetStartupProgress(16, "Cargando preferencias y tema…");
        AppendStartupLog($"Tema activo: {_settings.Theme}.");
        AppendStartupLog("Ajustes leídos desde el perfil local.");
        await PauseStartupAsync(160);

        SetStartupProgress(34, "Abriendo el puente local…");
        AppendStartupLog("Puente local en 127.0.0.1.");
        var bridgeReady = await StartBridgeAsync();
        AppendStartupLog(bridgeReady ? "Puente local activo." : "El puente local no pudo iniciarse.");
        await PauseStartupAsync(140);

        SetStartupProgress(58, "Preparando la extensión del navegador…");
        AppendStartupLog($"Extensión integrada: {GetExtensionVersion()}.");
        AppendStartupLog($"Carpeta de la extensión: {ExtensionPath}");
        await PauseStartupAsync(160);

        SetStartupProgress(78, "Conectando Discord Rich Presence…");
        AppendStartupLog(_settings.Enabled ? "Rich Presence activado." : "Rich Presence en pausa.");
        AppendStartupLog(string.IsNullOrWhiteSpace(_settings.DiscordApplicationId)
            ? "Application ID de Discord pendiente."
            : "Application ID de Discord cargado.");
        await PauseStartupAsync(160);

        SetStartupProgress(92, "Preparando reproductor y avisos…");
        AppendStartupLog("Reproductor, letras y notificaciones listos.");
        await PauseStartupAsync(160);

        SetStartupProgress(100, "SunoSync listo.");
        AppendStartupLog("Arranque completado.");
        await PauseStartupAsync(280);

        if (SystemParameters.ClientAreaAnimation)
        {
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = Motion.EaseOut
            };
            var completed = new TaskCompletionSource();
            fade.Completed += (_, _) => completed.TrySetResult();
            StartupOverlay.BeginAnimation(OpacityProperty, fade);
            await completed.Task;
        }

        }
        finally
        {
            StartupOverlay.BeginAnimation(OpacityProperty, null);
            StartupOverlay.Visibility = Visibility.Collapsed;
            StartupOverlay.Opacity = 1;
        }
    }

    private void SetStartupProgress(int percent, string status)
    {
        StartupProgress.Value = percent;
        StartupPercentText.Text = $"{percent}%";
        StartupStatusText.Text = status;
    }

    private void AppendStartupLog(string message)
    {
        if (_startupConsole.Length > 0) _startupConsole.AppendLine();
        _startupConsole.Append('[').Append(DateTime.Now.ToString("HH:mm:ss")).Append("] ").Append(message);
        StartupConsoleText.Text = _startupConsole.ToString();
        StartupConsoleScroll.ScrollToEnd();
    }

    private void SetBrowserDot(MediaColor color)
    {
        var brush = new SolidColorBrush(color);
        BrowserDot.Fill = brush;
        if (MenuBrowserDot is not null) MenuBrowserDot.Fill = brush;
    }

    private void RefreshSystemStatusUi()
    {
        if (SystemVersionText is null) return;

        SystemVersionText.Text = $"v{GetCurrentAppVersionText()}";
        SystemBridgeText.Text = _bridge is null ? "Detenido" : "Activo en 127.0.0.1";
        SystemExtensionText.Text = string.IsNullOrWhiteSpace(_lastExtensionVersion) ? "Sin señal" : _lastExtensionVersion;
        SystemLastReportText.Text = _lastExtensionReport.HasValue
            ? $"hace {Math.Max(0, (int)(DateTimeOffset.UtcNow - _lastExtensionReport.Value).TotalSeconds)} s"
            : "Nunca";
        SystemPresenceText.Text = _settings.Enabled ? "Activado" : "En pausa";
        SystemThemeText.Text = string.IsNullOrWhiteSpace(CurrentThemeText.Text) ? _settings.Theme : CurrentThemeText.Text;
        SystemLyricsText.Text = !_lyricsViewModel.HasActiveTrack
            ? "En espera"
            : _lyricsViewModel.HasLyrics
                ? (string.IsNullOrWhiteSpace(_lyricsViewModel.LyricsMeta) ? "Sincronizadas" : _lyricsViewModel.LyricsMeta)
                : "Buscando letra";
        var uptime = DateTimeOffset.Now - _sessionStartedAt;
        SystemUptimeText.Text = uptime.TotalHours >= 1
            ? $"{(int)uptime.TotalHours} h {uptime.Minutes} min"
            : $"{Math.Max(0, (int)uptime.TotalMinutes)} min";
        SystemPlayerText.Text = _track is { HasTrack: true } currentTrack
            ? $"{(currentTrack.IsPlaying ? "Reproduciendo" : "En pausa")} · {currentTrack.Title}"
            : "Reproductor en espera";
        RefreshTrafficLight();
        RefreshPresencePreview();
        RefreshMuteButtons();
        var extensionNotice = GetExtensionVersionNotice(_lastExtensionVersion, requireVersion: false);
        SystemExtensionWarningText.Text = extensionNotice ?? "";
        SystemExtensionWarningText.Visibility = string.IsNullOrWhiteSpace(extensionNotice) ? Visibility.Collapsed : Visibility.Visible;
        RefreshMiniPlayer();
    }

    private void AnimateMainWindowIn()
    {
        if (AnimatedRoot is null || WindowEnterTransform is null) return;
        if (!SystemParameters.ClientAreaAnimation)
        {
            AnimatedRoot.BeginAnimation(OpacityProperty, null);
            WindowEnterTransform.BeginAnimation(TranslateTransform.YProperty, null);
            WindowEnterScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            WindowEnterScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            AnimatedRoot.Opacity = 1;
            WindowEnterTransform.Y = 0;
            WindowEnterScale.ScaleX = WindowEnterScale.ScaleY = 1;
            AnimateMainWindowSectionsIn();
            return;
        }

        AnimatedRoot.Opacity = 0;
        WindowEnterTransform.Y = 22;
        WindowEnterScale.ScaleX = WindowEnterScale.ScaleY = 0.965;
        var fadeDuration = TimeSpan.FromMilliseconds(280);
        var movementDuration = TimeSpan.FromMilliseconds(400);
        var scaleDuration = TimeSpan.FromMilliseconds(380);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        AnimatedRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, fadeDuration) { EasingFunction = easing });
        WindowEnterTransform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(22, 0, movementDuration) { EasingFunction = easing });
        WindowEnterScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.965, 1, scaleDuration) { EasingFunction = easing });
        WindowEnterScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.965, 1, scaleDuration) { EasingFunction = easing });
        AnimateMainWindowSectionsIn();
    }

    private void AnimateMainWindowSectionsIn()
    {
        DialogTransitions.AnimateSectionIn(MainHeader, TimeSpan.FromMilliseconds(25), offset: 10);
        DialogTransitions.AnimateSectionIn(PlayerPanel, TimeSpan.FromMilliseconds(75), offset: 18);
        DialogTransitions.AnimateSectionIn(AlbumArtworkStage, TimeSpan.FromMilliseconds(145), offset: 14);
        DialogTransitions.AnimateSectionIn(TrackDetails, TimeSpan.FromMilliseconds(190), offset: 11);
        DialogTransitions.AnimateSectionIn(PlaybackTimeline, TimeSpan.FromMilliseconds(245), offset: 9);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_reallyExit)
        {
            e.Cancel = true;
            if (!_closingToTray)
            {
                _closingToTray = true;
                SaveWindowPlacement();
                if (!SystemParameters.ClientAreaAnimation)
                {
                    Hide();
                    ShowInTaskbar = false;
                    AnimatedRoot.Opacity = 0;
                    WindowEnterTransform.Y = -10;
                    WindowEnterScale.ScaleX = WindowEnterScale.ScaleY = 0.99;
                    _closingToTray = false;
                    return;
                }

                var easing = Motion.EaseOut;
                var fade = new DoubleAnimation(AnimatedRoot.Opacity, 0, TimeSpan.FromMilliseconds(185))
                {
                    EasingFunction = easing
                };
                fade.Completed += (_, _) =>
                {
                    AnimatedRoot.BeginAnimation(OpacityProperty, null);
                    WindowEnterTransform.BeginAnimation(TranslateTransform.YProperty, null);
                    WindowEnterScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    WindowEnterScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    Hide();
                    ShowInTaskbar = false;
                    AnimatedRoot.Opacity = 0;
                    WindowEnterTransform.Y = -10;
                    WindowEnterScale.ScaleX = WindowEnterScale.ScaleY = 0.99;
                    _closingToTray = false;
                    ShowTrayNotification("SunoSync by aarideev", "SunoSync sigue activo en la bandeja del sistema.");
                };
                WindowEnterTransform.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(WindowEnterTransform.Y, -10, TimeSpan.FromMilliseconds(185)) { EasingFunction = easing });
                WindowEnterScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                    new DoubleAnimation(WindowEnterScale.ScaleX, 0.99, TimeSpan.FromMilliseconds(185)) { EasingFunction = easing });
                WindowEnterScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                    new DoubleAnimation(WindowEnterScale.ScaleY, 0.99, TimeSpan.FromMilliseconds(185)) { EasingFunction = easing });
                AnimatedRoot.BeginAnimation(OpacityProperty, fade);
            }
            return;
        }
        base.OnClosing(e);
    }

    private async Task<bool> StartBridgeAsync(bool notifyOnFailure = true)
    {
        try
        {
            EnsureExtensionFiles();
            _bridge = new LocalBridge(47831, _settings.BridgeToken, OnTrackReceived, message => Dispatcher.BeginInvoke(new Action(() =>
            {
                SetAnimatedText(LogText, message);
                if (!_lastExtensionReport.HasValue || DateTimeOffset.UtcNow - _lastExtensionReport.Value > TimeSpan.FromSeconds(4))
                    SetAnimatedText(BrowserStatus, message);
            })), () => ThemePalettes.ContainsKey(_settings.Theme)
                && (!string.Equals(_settings.Theme, CorsairRgbThemeName, StringComparison.OrdinalIgnoreCase) || IsExclusiveDeveloper)
                ? _settings.Theme
                : "rose",
                OnAlignedLyricsReceived);
            await _bridge.StartAsync();
            SetAnimatedText(ConnectionText, "Puente local activo");
            StatusDot.Fill = new SolidColorBrush(MediaColor.FromRgb(115, 224, 176));
            SetAnimatedText(BrowserStatus, "Escuchando en Brave, Chrome y Edge");
            SetBrowserDot(MediaColor.FromRgb(201, 169, 96));
            SetAnimatedText(LogText, "Esperando el primer mensaje de la extensión");
            SetAnimatedText(BrowserStatus, "Abre el popup de la extensión y pulsa «Conectar con SunoSync».");
            SetAnimatedText(BrowserDiagnostics, "Abre Suno, conecta la extensión desde su popup y recarga la pestaña con Ctrl+R.");
            await _presence.ConfigureAsync(_settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates(), options: CurrentPresenceOptions());
            _ = ProbeDeveloperIdentityAsync();
            return true;
        }
        catch (Exception ex)
        {
            _bridge?.Dispose();
            _bridge = null;
            SetAnimatedText(ConnectionText, "Error en el puente local");
            StatusDot.Fill = new SolidColorBrush(MediaColor.FromRgb(255, 112, 133));
            SetBrowserDot(MediaColor.FromRgb(255, 112, 133));
            SetAnimatedText(BrowserStatus, "Conector no disponible");
            SetAnimatedText(LogText, $"Error: {ex.Message}");
            if (notifyOnFailure) NotifyError("No se pudo iniciar el conector", ex.Message);
            return false;
        }
    }

    private void OnTrackReceived(TrackInfo track)
    {
        if (_reallyExit) return;
        lock (_trackQueueGate) _queuedTrack = track;
        Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(StartDrainTrackQueue));
    }

    private void StartDrainTrackQueue() => _ = DrainTrackQueueAsync();

    private void OnAlignedLyricsReceived(string audioId, string json)
    {
        try
        {
            if (json.Contains("\"status\":\"login\"", StringComparison.Ordinal))
            {
                Dispatcher.BeginInvoke(new Action(() => _lyricsViewModel.NoteSunoLoginRequired(audioId)));
                return;
            }
            var parsed = SunoAlignedLyrics.Parse(json);
            if (parsed.Lines.Count == 0) return;
            AlignedLyricsCache.Set(audioId, parsed);
        }
        catch (System.Text.Json.JsonException)
        {
            // Una respuesta incompleta de Suno no debe cortar la letra de respaldo.
        }
    }

    private void OnAlignedLyricsCached(string audioId)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_reallyExit) return;
            if (_lyricsViewModel.TryApplyAligned(audioId))
                UpdateLyricsPosition();
        }));
    }

    private async Task DrainTrackQueueAsync()
    {
        if (_handlingTrack) return;
        _handlingTrack = true;
        try
        {
            while (!_reallyExit)
            {
                TrackInfo? next;
                lock (_trackQueueGate)
                {
                    next = _queuedTrack;
                    _queuedTrack = null;
                }
                if (next is null) break;
                await HandleTrackAsync(next);
            }
        }
        finally
        {
            _handlingTrack = false;
            var more = false;
            lock (_trackQueueGate) more = _queuedTrack is not null;
            if (more && !_reallyExit)
                StartDrainTrackQueue();
        }
    }

    private async Task HandleTrackAsync(TrackInfo incoming)
    {
        var next = incoming.Sanitized();
        var sourceId = string.IsNullOrWhiteSpace(next.SourceId) ? "unknown" : next.SourceId;
        var now = DateTimeOffset.UtcNow;
        _lastExtensionReport = now;
        if (!string.IsNullOrWhiteSpace(next.ExtensionVersion)) _lastExtensionVersion = next.ExtensionVersion;
        _lastExtensionSource = next.Source;

        var extensionVersionNotice = GetExtensionVersionNotice(next.ExtensionVersion, next.Source.Equals("suno", StringComparison.OrdinalIgnoreCase));
        SetAnimatedText(BrowserDiagnostics, BuildPlaybackDiagnosis(next));

        if (next.DiagnosticMessage.StartsWith("Error", StringComparison.OrdinalIgnoreCase))
            NotifyError("Error en el detector de Suno", next.DiagnosticMessage);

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

            SetAnimatedText(BrowserStatus, extensionVersionNotice ?? $"Suno detectado en la pestaña {sourceId}");
            SetBrowserDot(extensionVersionNotice is null
                ? MediaColor.FromRgb(115, 224, 176)
                : MediaColor.FromRgb(201, 169, 96));
            SetAnimatedText(LogText, next.IsPlaying ? "Canción recibida desde Suno" : "Canción recibida (en pausa)");
        }
        else
        {
            if (_tracksBySource.TryGetValue(sourceId, out var existing))
            {
                // Brief grace interval smooths Suno's audio-element replacement.
                existing.StopRequestedAt ??= now;
                existing.LastSeen = now;
            }

            SetAnimatedText(BrowserStatus, extensionVersionNotice ?? "Conector listo; esperando una canción");
            SetBrowserDot(extensionVersionNotice is null
                ? MediaColor.FromRgb(115, 224, 176)
                : MediaColor.FromRgb(201, 169, 96));
            if (_track is null)
            {
                SourceText.Text = "EXTENSIÓN";
                SetAnimatedText(PlaybackText, "Extensión conectada; sin música activa");
                SetAnimatedText(PlaybackDetail, PlaybackText.Text);
                PlaybackDot.Fill = new SolidColorBrush(MediaColor.FromRgb(201, 169, 96));
                Equalizer.Opacity = 0.35;
                AnimateEqualizer(false);
                SetAnimatedText(LogText, "Datos recibidos de Suno; aún no hay pista activa");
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
            return $"El detector de Suno encontró un problema. Recarga la pestaña; detalle: {detail}";
        }

        var versionNotice = GetExtensionVersionNotice(track.ExtensionVersion, track.Source.Equals("suno", StringComparison.OrdinalIgnoreCase));
        if (versionNotice is not null)
            return versionNotice;

        if (track.HasTrack)
            return track.IsPlaying
                ? $"Detectada «{track.Title}» de {track.Artist} y lista para compartir en Discord."
                : $"Encontrada «{track.Title}», pero está en pausa. Reanúdala para actualizar Discord.";

        var state = track.MediaSessionState.ToLowerInvariant();
        if (!track.MediaSessionAvailable && track.AudioElementCount == 0 && track.VideoElementCount == 0)
            return "La extensión responde, pero aún no ve el reproductor. Abre Suno, recarga con Ctrl+R y pulsa reproducir.";

        if (track.MediaSessionState.Equals("paused", StringComparison.OrdinalIgnoreCase)
            || track.AudioElementCount > 0 && track.PlayingMediaCount == 0)
            return "Se detectó audio pero parece pausado. Reanuda la canción y comprueba que la pestaña no esté silenciada.";

        if (track.VideoElementCount > 0 && track.AudioElementCount == 0)
            return "Se detectó contenido en Suno, pero no una pista de audio. Abre una canción y espera a que empiece a sonar.";

        if (track.MediaSessionHasMetadata)
            return "Suno comparte los datos de la canción, pero la reproducción aún no arrancó. Pulsa Play y espera unos segundos.";

        if (!track.MediaSessionAvailable || state is "unknown" or "no disponible")
            return "El navegador no comparte el estado de reproducción. Usa Brave, Chrome o Edge, recarga Suno y reconecta la extensión.";

        return "La extensión está conectada y espera una canción reproducible. Abre Suno y pulsa Play.";
    }

    private static string? GetExtensionVersionNotice(string? extensionVersionText, bool requireVersion = false)
    {
        if (string.IsNullOrWhiteSpace(extensionVersionText))
            return requireVersion
                ? "No se recibe la versión de la extensión. Recárgala desde brave://extensions, chrome://extensions o edge://extensions."
                : null;
        if (!Version.TryParse(extensionVersionText, out var extensionVersion))
            return "No se pudo leer la versión de la extensión. Recárgala desde la página de extensiones del navegador.";

        var appVersion = GetCurrentAppVersion();
        extensionVersion = new Version(extensionVersion.Major, extensionVersion.Minor, Math.Max(0, extensionVersion.Build));
        if (extensionVersion == appVersion) return null;
        return extensionVersion < appVersion
            ? $"La extensión v{extensionVersion} está desactualizada. Recárgala una vez desde brave://extensions, chrome://extensions o edge://extensions; las siguientes versiones se actualizarán automáticamente junto a SunoSync."
            : $"La app v{appVersion} es anterior a la extensión v{extensionVersion}. Actualiza SunoSync para que coincidan.";
    }

    private static Version GetCurrentAppVersion() => SyncVersion.Current;

    private static string GetCurrentAppVersionText() => SyncVersion.syncV;

    private async Task RefreshSelectedTrackAsync()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var key in _tracksBySource
            .Where(entry => (entry.Value.StopRequestedAt.HasValue && now - entry.Value.StopRequestedAt.Value > TimeSpan.FromSeconds(4))
                || now - entry.Value.LastSeen > TimeSpan.FromSeconds(8))
            .Select(entry => entry.Key).ToArray())
            _tracksBySource.Remove(key);

        RefreshSourcePicker();
        var selected = !string.IsNullOrWhiteSpace(_settings.PreferredSourceId)
            && _tracksBySource.TryGetValue(_settings.PreferredSourceId, out var preferred)
            ? new KeyValuePair<string, BrowserTrackState>(_settings.PreferredSourceId, preferred)
            : _tracksBySource
                .OrderByDescending(entry => entry.Value.Track.IsPlaying)
                .ThenByDescending(entry => entry.Value.LastSeen)
                .FirstOrDefault();

        if (selected.Value is null)
        {
            ResetLyrics();
            if (_track is null)
            {
                UpdateTrayTooltip();
                return;
            }
            _track = null;
            _selectedSourceId = null;
            _playbackClock.Reset();
            SetAnimatedText(TrackTitle, "Pon una canción y la detecto");
            SetAnimatedText(TrackArtist, "Abre Suno en Brave, Chrome o Edge");
            SetAnimatedText(TrackAlbum, "En cuanto empiece a sonar, aparecerá aquí.");
            SourceText.Text = "SIN FUENTE";
            SetAnimatedText(PlaybackText, "Sin reproducción activa");
            SetAnimatedText(PlaybackDetail, PlaybackText.Text);
            PlaybackDot.Fill = new SolidColorBrush(MediaColor.FromRgb(105, 103, 115));
            Equalizer.Opacity = 0.35;
            AnimateEqualizer(false);
            AnimateLyricLiveDot(false);
            AnimateProgressTo(0);
            AnimateCoverPulse(false);
            UpdateTrayTooltip();
            ElapsedText.Text = "00:00";
            RemainingText.Text = "";
            DurationText.Text = "--:--";
            _lastCoverUrl = null;
            ResetCoverArtwork();
            _listeningStats.CloseOpen(DateTimeOffset.Now);
            RefreshEmptyListenState();
            RefreshTaskbar();
            await _presence.UpdateTrackAsync(new TrackInfo { HasTrack = false }, _settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates(), options: CurrentPresenceOptions());
            return;
        }

        var sourceId = selected.Key;
        var track = selected.Value.Track;
        var changed = _track is null || _selectedSourceId != sourceId
            || !string.Equals(_track.TrackId ?? _track.Title, track.TrackId ?? track.Title, StringComparison.Ordinal)
            || !string.Equals(_track.Title, track.Title, StringComparison.Ordinal)
            || !string.Equals(_track.Artist, track.Artist, StringComparison.Ordinal)
            || !string.Equals(_track.Album, track.Album, StringComparison.Ordinal)
            || _track.DurationSeconds != track.DurationSeconds
            || !string.Equals(_track.CoverUrl, track.CoverUrl, StringComparison.Ordinal)
            || !string.Equals(_track.PageUrl, track.PageUrl, StringComparison.Ordinal)
            || !string.Equals(_track.AudioId, track.AudioId, StringComparison.Ordinal)
            || !string.Equals(_track.TaskId, track.TaskId, StringComparison.Ordinal);
        if (changed) _playbackClock.Reset();
        _selectedSourceId = sourceId;
        _track = track;
        UpdateTrayTooltip();
        _playbackClock.Update(
            track.PositionSeconds,
            track.IsPlaying,
            track.DurationSeconds,
            track.CapturedAtUnixMs);
        if (changed)
            _ = _lyricsViewModel.LoadTrackAsync(track, _sunoApiKey);

        SetAnimatedText(TrackTitle, track.Title);
        SetAnimatedText(TrackArtist, track.Artist);
        SetAnimatedText(TrackAlbum, string.IsNullOrWhiteSpace(track.Album)
            ? "Reproduciendo desde Suno"
            : track.Album);
        ShowTrackStyle(track.Style);
        RefreshEmptyListenState();
        RefreshLyricsOffsetLabel();
        SourceText.Text = track.IsPlaying ? "EN VIVO" : "EN PAUSA";
        if (track.DurationSeconds > 0)
        {
            var duration = TimeSpan.FromSeconds(track.DurationSeconds);
            DurationText.Text = duration.TotalHours >= 1
                ? $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}"
                : duration.ToString(@"mm\:ss");
        }
        else
        {
            DurationText.Text = "--:--";
        }
        SetAnimatedText(PlaybackText, track.IsPlaying ? "Reproduciendo ahora" : "En pausa");
        SetAnimatedText(PlaybackDetail, track.IsPlaying ? "Reproduciendo ahora" : "En pausa");
        PlaybackDot.Fill = track.IsPlaying
            ? new SolidColorBrush(MediaColor.FromRgb(115, 224, 176))
            : new SolidColorBrush(MediaColor.FromRgb(201, 169, 96));
        Equalizer.Opacity = track.IsPlaying ? 1 : 0.35;
        AnimateEqualizer(track.IsPlaying);
        AnimateCoverPulse(track.IsPlaying);
        AnimateLyricLiveDot(track.IsPlaying);
        var extensionVersionNotice = GetExtensionVersionNotice(
            track.ExtensionVersion,
            track.Source.Equals("suno", StringComparison.OrdinalIgnoreCase));
        SetAnimatedText(BrowserStatus, extensionVersionNotice ?? "Suno está conectado");
        SetBrowserDot(extensionVersionNotice is null
            ? MediaColor.FromRgb(115, 224, 176)
            : MediaColor.FromRgb(201, 169, 96));
        if (changed)
            RememberSong(track);
        NoteListening(track, changed);
        if (changed)
            _ = EnsureTrackStyleAsync(track);
        if (changed && track.IsPlaying && _settings.NotifyOnTrackChanges)
            _ = ShowTrackToastAndOpenAsync(track);
        RefreshMiniPlayer();

        // Publish metadata immediately; loading an artwork URL must never delay a song switch.
        var coverTask = UpdateCoverAsync(track.CoverUrl);
        await _presence.UpdateTrackAsync(track, _settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates(), options: CurrentPresenceOptions());
        await coverTask;
    }

    private async Task UpdateCoverAsync(string? coverUrl)
    {
        if (string.Equals(_lastCoverUrl, coverUrl, StringComparison.Ordinal)) return;
        _lastCoverUrl = coverUrl;
        if (string.IsNullOrWhiteSpace(coverUrl) || !Uri.TryCreate(coverUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            ResetCoverArtwork();
            return;
        }
        try
        {
            using var response = await CoverHttp.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync();
            var isGif = string.Equals(response.Content.Headers.ContentType?.MediaType, "image/gif", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetExtension(uri.AbsolutePath), ".gif", StringComparison.OrdinalIgnoreCase);
            BitmapSource bitmap;
            var animateCover = false;
            if (isGif)
            {
                using var gifStream = new MemoryStream(bytes);
                var gif = new GifBitmapDecoder(gifStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                bitmap = gif.Frames[0];
                animateCover = gif.Frames.Count > 1;
                if (bitmap.CanFreeze && !bitmap.IsFrozen) bitmap.Freeze();
            }
            else
            {
                using var stream = new MemoryStream(bytes);
                var still = new BitmapImage();
                still.BeginInit();
                still.StreamSource = stream;
                still.CacheOption = BitmapCacheOption.OnLoad;
                still.DecodePixelWidth = 520;
                still.EndInit();
                still.Freeze();
                bitmap = still;
            }
            // A slower request for the previous song must not overwrite the new song's cover.
            if (!string.Equals(_lastCoverUrl, coverUrl, StringComparison.Ordinal)) return;
            _artworkAccent = ExtractArtworkAccent(bitmap);
            ApplyTheme(_settings.Theme);
            TransitionAmbientArtwork(bitmap);
            if (animateCover)
            {
                CoverImage.Source = null;
                ImageBehavior.SetAnimatedSource(CoverImage, bitmap);
            }
            else
            {
                ImageBehavior.SetAnimatedSource(CoverImage, null);
                CoverImage.Source = bitmap;
            }
            CoverImage.Visibility = Visibility.Visible;
            AnimateCoverIn();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
            or FormatException or NotSupportedException or UnauthorizedAccessException
            or System.Runtime.InteropServices.COMException)
        {
            if (!string.Equals(_lastCoverUrl, coverUrl, StringComparison.Ordinal)) return;
            ResetCoverArtwork();
            SetAnimatedText(LogText, $"No se pudo cargar la portada: {ex.Message}");
        }
    }

    private static MediaColor? ExtractArtworkAccent(BitmapSource source)
    {
        if (source.PixelWidth <= 0 || source.PixelHeight <= 0) return null;
        var pixels = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var stride = pixels.PixelWidth * 4;
        var data = new byte[stride * pixels.PixelHeight];
        pixels.CopyPixels(data, stride, 0);

        double red = 0, green = 0, blue = 0, totalWeight = 0;
        var stepX = Math.Max(1, pixels.PixelWidth / 32);
        var stepY = Math.Max(1, pixels.PixelHeight / 32);
        for (var y = stepY / 2; y < pixels.PixelHeight; y += stepY)
        for (var x = stepX / 2; x < pixels.PixelWidth; x += stepX)
        {
            var index = y * stride + x * 4;
            var b = data[index];
            var g = data[index + 1];
            var r = data[index + 2];
            var maximum = Math.Max(r, Math.Max(g, b));
            var minimum = Math.Min(r, Math.Min(g, b));
            var brightness = (r + g + b) / 3d;
            var saturation = maximum == 0 ? 0 : (maximum - minimum) / (double)maximum;
            if (brightness < 32 || brightness > 238 || saturation < 0.18) continue;

            var brightnessWeight = 0.35 + 0.65 * (1 - Math.Abs(brightness - 138) / 138);
            var weight = saturation * brightnessWeight;
            red += r * weight;
            green += g * weight;
            blue += b * weight;
            totalWeight += weight;
        }

        if (totalWeight <= 0) return null;
        return MediaColor.FromRgb(
            (byte)Math.Clamp(Math.Round(red / totalWeight), 0, 255),
            (byte)Math.Clamp(Math.Round(green / totalWeight), 0, 255),
            (byte)Math.Clamp(Math.Round(blue / totalWeight), 0, 255));
    }

    private void ResetCoverArtwork()
    {
        _coverTransitionGeneration++;
        CoverImage.BeginAnimation(OpacityProperty, null);
        CoverImage.Opacity = 1;
        CoverImageScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CoverImageScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CoverImageSlide.BeginAnimation(TranslateTransform.XProperty, null);
        CoverImageScale.ScaleX = 1;
        CoverImageScale.ScaleY = 1;
        CoverImageSlide.X = 0;
        ImageBehavior.SetAnimatedSource(CoverImage, null);
        CoverImage.Source = null;
        CoverImage.Visibility = Visibility.Collapsed;
        _artworkAccent = null;
        ApplyTheme(_settings.Theme);
        TransitionAmbientArtwork(null);
    }

    private void AnimateCoverIn()
    {
        var generation = ++_coverTransitionGeneration;
        CoverImage.BeginAnimation(OpacityProperty, null);
        CoverImage.Opacity = 0;
        CoverImageScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CoverImageScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CoverImageSlide.BeginAnimation(TranslateTransform.XProperty, null);
        CoverImageScale.ScaleX = 0.96;
        CoverImageScale.ScaleY = 0.96;
        CoverImageSlide.X = 18;

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = Motion.EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        fade.Completed += (_, _) =>
        {
            if (generation != _coverTransitionGeneration) return;
            CoverImage.BeginAnimation(OpacityProperty, null);
            CoverImage.Opacity = 1;
        };
        CoverImage.BeginAnimation(OpacityProperty, fade);

        var scaleX = new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = Motion.EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        scaleX.Completed += (_, _) =>
        {
            if (generation != _coverTransitionGeneration) return;
            CoverImageScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            CoverImageScale.ScaleX = 1;
        };
        var scaleY = new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = Motion.EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        scaleY.Completed += (_, _) =>
        {
            if (generation != _coverTransitionGeneration) return;
            CoverImageScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            CoverImageScale.ScaleY = 1;
        };
        CoverImageScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        CoverImageScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
        var slide = new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = Motion.EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        slide.Completed += (_, _) =>
        {
            if (generation != _coverTransitionGeneration) return;
            CoverImageSlide.BeginAnimation(TranslateTransform.XProperty, null);
            CoverImageSlide.X = 0;
        };
        CoverImageSlide.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    private void TransitionAmbientArtwork(BitmapSource? artwork)
    {
        const double targetOpacity = 0.19;
        var generation = ++_ambientTransitionGeneration;
        var mainOpacity = AmbientCoverImage.Visibility == Visibility.Visible ? AmbientCoverImage.Opacity : 0;
        var nextOpacity = AmbientCoverNext.Visibility == Visibility.Visible ? AmbientCoverNext.Opacity : 0;
        var nextIsCurrent = nextOpacity > mainOpacity && AmbientCoverNext.Source is BitmapSource;
        var currentArtwork = nextIsCurrent
            ? AmbientCoverNext.Source as BitmapSource
            : AmbientCoverImage.Source as BitmapSource;
        var hasCurrent = currentArtwork is not null && Math.Max(mainOpacity, nextOpacity) > 0.001;

        AmbientCoverImage.BeginAnimation(OpacityProperty, null);
        AmbientCoverNext.BeginAnimation(OpacityProperty, null);
        AmbientCoverImage.Source = hasCurrent ? currentArtwork : null;
        AmbientCoverImage.Visibility = hasCurrent ? Visibility.Visible : Visibility.Collapsed;
        AmbientCoverImage.Opacity = hasCurrent ? targetOpacity : 0;
        AmbientCoverNext.Source = null;
        AmbientCoverNext.Visibility = Visibility.Collapsed;
        AmbientCoverNext.Opacity = 0;

        if (artwork is null)
        {
            if (!hasCurrent) return;
            var fadeOut = new DoubleAnimation(targetOpacity, 0, TimeSpan.FromMilliseconds(420))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            fadeOut.Completed += (_, _) =>
            {
                if (generation != _ambientTransitionGeneration) return;
                AmbientCoverImage.BeginAnimation(OpacityProperty, null);
                AmbientCoverImage.Opacity = 0;
                AmbientCoverImage.Source = null;
                AmbientCoverImage.Visibility = Visibility.Collapsed;
            };
            AmbientCoverImage.BeginAnimation(OpacityProperty, fadeOut);
            return;
        }

        if (!hasCurrent)
        {
            AmbientCoverImage.Source = artwork;
            AmbientCoverImage.Visibility = Visibility.Visible;
            var fadeIn = new DoubleAnimation(0, targetOpacity, TimeSpan.FromMilliseconds(700))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            fadeIn.Completed += (_, _) =>
            {
                if (generation != _ambientTransitionGeneration) return;
                AmbientCoverImage.BeginAnimation(OpacityProperty, null);
                AmbientCoverImage.Opacity = targetOpacity;
            };
            AmbientCoverImage.BeginAnimation(OpacityProperty, fadeIn);
            return;
        }

        if (ReferenceEquals(currentArtwork, artwork)) return;
        AmbientCoverNext.Source = artwork;
        AmbientCoverNext.Visibility = Visibility.Visible;
        var fadeOld = new DoubleAnimation(targetOpacity, 0, TimeSpan.FromMilliseconds(620))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };
        var fadeNew = new DoubleAnimation(0, targetOpacity, TimeSpan.FromMilliseconds(620))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };
        fadeNew.Completed += (_, _) =>
        {
            if (generation != _ambientTransitionGeneration) return;
            var settledArtwork = AmbientCoverNext.Source;
            AmbientCoverImage.BeginAnimation(OpacityProperty, null);
            AmbientCoverImage.Source = settledArtwork;
            AmbientCoverImage.Visibility = Visibility.Visible;
            AmbientCoverImage.Opacity = targetOpacity;
            AmbientCoverNext.BeginAnimation(OpacityProperty, null);
            AmbientCoverNext.Source = null;
            AmbientCoverNext.Visibility = Visibility.Collapsed;
            AmbientCoverNext.Opacity = 0;
        };
        AmbientCoverImage.BeginAnimation(OpacityProperty, fadeOld);
        AmbientCoverNext.BeginAnimation(OpacityProperty, fadeNew);
    }
    private void AnimateLyricIn()
    {
        LyricCurrentHost.BeginAnimation(OpacityProperty, null);
        LyricCurrentTransform.BeginAnimation(TranslateTransform.YProperty, null);
        LyricPrev.BeginAnimation(OpacityProperty, null);
        LyricPrevTransform.BeginAnimation(TranslateTransform.YProperty, null);
        LyricNext.BeginAnimation(OpacityProperty, null);
        LyricNextTransform.BeginAnimation(TranslateTransform.YProperty, null);

        LyricCurrentHost.Opacity = 1;
        LyricCurrentTransform.Y = 0;
        LyricPrev.Opacity = 1;
        LyricPrevTransform.Y = 0;
        LyricNext.Opacity = 1;
        LyricNextTransform.Y = 0;
        if (!SystemParameters.ClientAreaAnimation) return;

        var easing = Motion.EaseOut;
        LyricCurrentHost.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.72, 1, TimeSpan.FromMilliseconds(110))
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            });
        LyricCurrentTransform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(5, 0, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            });
        LyricPrev.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            });
        LyricPrevTransform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-3, 0, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            });
        LyricNext.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            });
        LyricNextTransform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(3, 0, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            });
    }

    private void ResetLyrics() => _lyricsViewModel.Reset();

    private double GetElapsedTrackSeconds()
    {
        if (_track is null) return 0;
        var seconds = Math.Max(0, _playbackClock.GetPositionSeconds());
        return _track.DurationSeconds > 0 ? Math.Min(seconds, _track.DurationSeconds) : seconds;
    }

    private void UpdateLyricsPosition()
    {
        if (_track is not null) _lyricsViewModel.UpdatePosition(GetElapsedTrackSeconds() + CurrentLyricsOffsetSeconds());
        RefreshLyricSurfaces();
        RefreshMiniPlayer();
        RefreshTaskbar();
    }

    private void RefreshPlaybackUi()
    {
        var now = DateTimeOffset.UtcNow;
        if (!_lastExtensionReport.HasValue || now - _lastExtensionReport.Value > TimeSpan.FromSeconds(8))
        {
            var hasNeverReported = !_lastExtensionReport.HasValue;
            SetAnimatedText(BrowserStatus, hasNeverReported
                ? "Esperando la extensión del navegador"
                : "Se perdió la señal del navegador");
            SetAnimatedText(BrowserDiagnostics, hasNeverReported
                ? "Abre el icono de la extensión, pulsa Conectar y luego recarga Suno con Ctrl+R."
                : "La extensión dejó de enviar datos. Comprueba que Suno siga abierto y recarga la pestaña.");
            SetBrowserDot(MediaColor.FromRgb(201, 169, 96));
        }
        var hasExpiredSources = _tracksBySource.Any(entry =>
            (entry.Value.StopRequestedAt.HasValue && now - entry.Value.StopRequestedAt.Value > TimeSpan.FromSeconds(4))
            || now - entry.Value.LastSeen > TimeSpan.FromSeconds(8));
        if (hasExpiredSources) _ = RefreshSelectedTrackAsync();
        RefreshPlaybackClockUi();
    }

    private void RefreshPlaybackClockUi()
    {
        RefreshHeaderNowPlaying();
        if (_track is null) return;
        var elapsed = TimeSpan.FromSeconds(GetElapsedTrackSeconds());
        var elapsedSeconds = elapsed.TotalSeconds;
        _lyricsViewModel.UpdatePosition(elapsedSeconds + CurrentLyricsOffsetSeconds());
        ElapsedText.Text = FormatPlaybackTime(elapsed);
        if (_track.DurationSeconds > 0)
        {
            var remaining = TimeSpan.FromSeconds(Math.Max(0, _track.DurationSeconds - elapsed.TotalSeconds));
            RemainingText.Text = "-" + FormatPlaybackTime(remaining);
        }
        else RemainingText.Text = "";
        var progress = _track.DurationSeconds > 0
            ? Math.Clamp(elapsed.TotalSeconds / _track.DurationSeconds * 100, 0, 100)
            : 0;
        TrackProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
        TrackProgress.Value = progress;
        UpdateTrayTooltip();
        RefreshSystemStatusUi();
    }

    private void RenderCurrentLyric()
    {
        LyricWordPanel.Children.Clear();
        _lyricWords.Clear();
        var words = _lyricsViewModel.CurrentWords;
        if (words.Count == 0)
        {
            LyricWordPanel.Visibility = Visibility.Collapsed;
            LyricCurrentLine.Visibility = Visibility.Visible;
            LyricCurrentLine.Text = _lyricsViewModel.CurrentLine;
            return;
        }

        LyricCurrentLine.Visibility = Visibility.Collapsed;
        LyricWordPanel.Visibility = Visibility.Visible;
        foreach (var word in words)
        {
            var brush = new SolidColorBrush(MediaColor.FromRgb(165, 159, 180));
            var scale = new ScaleTransform(1, 1);
            var block = new TextBlock
            {
                Text = word.Text,
                FontSize = 24,
                FontWeight = FontWeights.SemiBold,
                Foreground = brush,
                Margin = new Thickness(0, 0, 7, 2),
                LineHeight = 29,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                RenderTransformOrigin = new Point(0.5, 0.85),
                RenderTransform = scale
            };
            LyricWordPanel.Children.Add(block);
            _lyricWords.Add(new LyricWordVisual
            {
                TextBlock = block,
                Scale = scale,
                Brush = brush
            });
        }
        UpdateLyricWordStyles(animate: false);
    }

    private void UpdateLyricWordStyles(bool animate)
    {
        if (_lyricWords.Count == 0) return;

        var accent = TryFindResource("ThemeAccentStrongBrush") as SolidColorBrush;
        var activeColor = accent?.Color ?? MediaColor.FromRgb(255, 165, 195);
        if (_lyricWordGlow is null || _lyricWordGlow.Color != activeColor)
        {
            var glow = new DropShadowEffect
            {
                Color = activeColor,
                BlurRadius = 11,
                ShadowDepth = 0,
                Opacity = 0.55,
                RenderingBias = RenderingBias.Performance
            };
            glow.Freeze();
            _lyricWordGlow = glow;
        }

        var passedColor = MediaColor.FromRgb(232, 226, 240);
        var futureColor = MediaColor.FromRgb(165, 159, 180);
        var activeIndex = _lyricsViewModel.ActiveWordIndex;
        var canAnimate = false;

        for (var index = 0; index < _lyricWords.Count; index++)
        {
            var visual = _lyricWords[index];
            var isActive = index == activeIndex;
            var targetColor = isActive
                ? activeColor
                : index < activeIndex ? passedColor : futureColor;
            var startColor = visual.Brush.Color;

            visual.Brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            visual.Brush.Color = targetColor;
            if (canAnimate && startColor != targetColor)
            {
                visual.Brush.BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(startColor, targetColor, TimeSpan.FromMilliseconds(95))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                        FillBehavior = FillBehavior.Stop
                    });
            }

            visual.TextBlock.FontWeight = isActive ? FontWeights.Bold : FontWeights.SemiBold;
            visual.TextBlock.Effect = isActive ? _lyricWordGlow : null;

            var targetScale = isActive ? 1.07 : 1.0;
            var fromX = visual.Scale.ScaleX;
            var fromY = visual.Scale.ScaleY;
            visual.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            visual.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            visual.Scale.ScaleX = targetScale;
            visual.Scale.ScaleY = targetScale;
            if (canAnimate)
            {
                if (Math.Abs(fromX - targetScale) > 0.0001)
                {
                    visual.Scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                        new DoubleAnimation(fromX, targetScale, TimeSpan.FromMilliseconds(115))
                        {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                            FillBehavior = FillBehavior.Stop
                        });
                }
                if (Math.Abs(fromY - targetScale) > 0.0001)
                {
                    visual.Scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                        new DoubleAnimation(fromY, targetScale, TimeSpan.FromMilliseconds(115))
                        {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                            FillBehavior = FillBehavior.Stop
                        });
                }
            }
        }
    }

    private void UpdateLyricProgressVisual()
    {
        LyricLineProgressScale.ScaleX = Math.Clamp(_lyricsViewModel.LineProgress, 0, 1);
    }

    private void RefreshLyricLiveLabel()
    {
        if (LyricLiveLabel is null) return;
        LyricLiveLabel.Text = !_lyricsViewModel.HasLyrics
            ? "Letra en vivo"
            : _lyricsViewModel.LyricsMeta.Contains("inicia sesión", StringComparison.OrdinalIgnoreCase)
                ? "Inicia sesión en Suno"
                : _lyricsViewModel.IsEstimated
                    ? "Letra estimada"
                    : _lyricsViewModel.IsWordSynced
                        ? "Letra en vivo"
                        : "Letra sincronizada";
    }

    private void AnimateLyricLiveDot(bool isPlaying)
    {
        if (LyricLiveDot is null) return;
        if (_lyricLiveAnimating == isPlaying) return;
        _lyricLiveAnimating = isPlaying;
        LyricLiveDot.BeginAnimation(OpacityProperty, null);
        LyricLiveDot.Opacity = 1;
        if (!isPlaying || !Motion.AllowMovement) return;

        var pulse = new DoubleAnimation(0.45, 1, TimeSpan.FromMilliseconds(900))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        LyricLiveDot.BeginAnimation(OpacityProperty, pulse);
    }

    private void UpdateLyricsTheme(MediaColor accentColor, bool isCorsairRgb)
    {
        if (LyricsBox is null) return;
        LyricsBox.Effect = new DropShadowEffect
        {
            Color = accentColor,
            BlurRadius = isCorsairRgb ? 28 : 24,
            ShadowDepth = 0,
            Opacity = isCorsairRgb ? 0.24 : 0.15,
            RenderingBias = RenderingBias.Performance
        };
        if (LyricLiveDot is not null)
        {
            var dotGlow = new DropShadowEffect
            {
                Color = accentColor,
                BlurRadius = 9,
                ShadowDepth = 0,
                Opacity = 0.8,
                RenderingBias = RenderingBias.Performance
            };
            dotGlow.Freeze();
            LyricLiveDot.Effect = dotGlow;
        }
        RefreshLyricLiveLabel();
        _lyricWordGlow = null;
        UpdateLyricWordStyles(animate: false);
    }

    private void SaveSunoApiKey_Click(object sender, RoutedEventArgs e)
    {
        var apiKey = SunoApiKeyBox.Password.Trim();
        SunoApiKeyBox.Clear();
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Any(char.IsControl))
        {
            SunoApiKeyStatus.Text = "Introduce una clave válida de SunoAPI.org.";
            return;
        }

        byte[]? clearBytes = null;
        byte[]? encryptedBytes = null;
        var previousSetting = _settings.SunoApiKeyProtected;
        try
        {
            clearBytes = Encoding.UTF8.GetBytes(apiKey);
            encryptedBytes = ProtectedData.Protect(clearBytes, SunoApiKeyEntropy, DataProtectionScope.CurrentUser);
            _settings.SunoApiKeyProtected = Convert.ToBase64String(encryptedBytes);
            try { SaveSettings(); }
            catch
            {
                _settings.SunoApiKeyProtected = previousSetting;
                throw;
            }

            _sunoApiKey = apiKey;
            SunoApiKeyStatus.Text = "Clave guardada cifrada para este usuario de Windows.";
            if (_track is not null) _ = _lyricsViewModel.LoadTrackAsync(_track, _sunoApiKey);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException
            or UnauthorizedAccessException or System.Security.SecurityException)
        {
            SunoApiKeyStatus.Text = $"No se pudo guardar la clave: {ex.Message}";
        }
        finally
        {
            if (clearBytes is not null) CryptographicOperations.ZeroMemory(clearBytes);
            if (encryptedBytes is not null) CryptographicOperations.ZeroMemory(encryptedBytes);
        }
    }

    private void ClearSunoApiKey_Click(object sender, RoutedEventArgs e)
    {
        var previousSetting = _settings.SunoApiKeyProtected;
        _settings.SunoApiKeyProtected = "";
        try { SaveSettings(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or System.Security.SecurityException)
        {
            _settings.SunoApiKeyProtected = previousSetting;
            SunoApiKeyStatus.Text = $"No se pudo eliminar la clave: {ex.Message}";
            return;
        }

        _sunoApiKey = null;
        SunoApiKeyBox.Clear();
        SunoApiKeyStatus.Text = "Clave eliminada. Se usarán las letras de LRCLIB.";
        if (_track is not null) _ = _lyricsViewModel.LoadTrackAsync(_track, null);
    }

    private void SetAnimatedText(System.Windows.Controls.TextBlock textBlock, string value)
    {
        if (string.Equals(textBlock.Text, value, StringComparison.Ordinal)) return;
        textBlock.Text = value;
        var transitionVersion = _textTransitionVersions.TryGetValue(textBlock, out var previousVersion)
            ? previousVersion + 1
            : 1;
        _textTransitionVersions[textBlock] = transitionVersion;
        textBlock.BeginAnimation(OpacityProperty, null);
        textBlock.Opacity = 0;
        if (textBlock.RenderTransform is not TranslateTransform translate)
        {
            translate = new TranslateTransform();
            textBlock.RenderTransform = translate;
        }
        translate.BeginAnimation(TranslateTransform.YProperty, null);
        translate.Y = 6;
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(210))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        fade.Completed += (_, _) =>
        {
            if (!_textTransitionVersions.TryGetValue(textBlock, out var currentVersion) || currentVersion != transitionVersion) return;
            textBlock.BeginAnimation(OpacityProperty, null);
            textBlock.Opacity = 1;
        };
        var slide = new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        slide.Completed += (_, _) =>
        {
            if (!_textTransitionVersions.TryGetValue(textBlock, out var currentVersion) || currentVersion != transitionVersion) return;
            translate.BeginAnimation(TranslateTransform.YProperty, null);
            translate.Y = 0;
        };
        textBlock.BeginAnimation(OpacityProperty, fade);
        translate.BeginAnimation(TranslateTransform.YProperty, slide);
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

            var bounceEase = new SineEase { EasingMode = EasingMode.EaseInOut };
            var bounce = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(520 + index * 85),
                BeginTime = TimeSpan.FromMilliseconds(index * 65),
                RepeatBehavior = RepeatBehavior.Forever
            };
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(0.4, KeyTime.FromPercent(0), bounceEase));
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(0.28), bounceEase));
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(0.55, KeyTime.FromPercent(0.55), bounceEase));
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(0.88, KeyTime.FromPercent(0.78), bounceEase));
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(0.4, KeyTime.FromPercent(1), bounceEase));
            bar.BeginAnimation(ScaleTransform.ScaleYProperty, bounce);
        }
    }

    private void AnimateCoverPulse(bool isPlaying)
    {
        if (_coverPulseAnimating == isPlaying) return;
        _coverPulseAnimating = isPlaying;
        ApplyCoverAuraAnimation(isPlaying);
    }

    private void ApplyCoverAuraAnimation(bool isPlaying)
    {
        if (CoverFrame.Effect is not DropShadowEffect aura) return;
        aura.BeginAnimation(DropShadowEffect.OpacityProperty, null);
        aura.BeginAnimation(DropShadowEffect.BlurRadiusProperty, null);

        if (!isPlaying)
        {
            aura.Opacity = 0.26;
            aura.BlurRadius = 24;
            return;
        }

        if (!SystemParameters.ClientAreaAnimation)
        {
            aura.Opacity = 0.52;
            aura.BlurRadius = 34;
            return;
        }

        var pulse = new DoubleAnimation(0.32, 0.78, TimeSpan.FromSeconds(1.8))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        var blur = new DoubleAnimation(20, 38, TimeSpan.FromSeconds(1.8))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        aura.BeginAnimation(DropShadowEffect.OpacityProperty, pulse);
        aura.BeginAnimation(DropShadowEffect.BlurRadiusProperty, blur);
    }

    private async Task RetryDiscordAsync()
    {
        await _presence.RetryAsync(_settings.Enabled);
        await ProbeDeveloperIdentityAsync();
    }

    private async Task ProbeDeveloperIdentityAsync()
    {
        if (_reallyExit || !string.IsNullOrWhiteSpace(_presence.CurrentDiscordUserId)) return;
        var now = DateTimeOffset.UtcNow;
        if (now - _lastDeveloperIdentityProbeAt < TimeSpan.FromSeconds(30)) return;
        _lastDeveloperIdentityProbeAt = now;
        await _presence.ProbeDiscordUserAsync(_settings.DiscordApplicationId, _updateCheckCancellation.Token);
    }

    private async Task TestDiscordFromTrayAsync()
    {
        try
        {
            await _presence.TestDiscordAsync(_settings.DiscordApplicationId, _settings.Enabled);
            _ = ShowToastAsync(new ToastRequest
            {
                Kind = "discord",
                Eyebrow = "SUNOSYNC  ·  DISCORD",
                Title = "Discord conectado",
                Body = "La prueba de Rich Presence se completó correctamente.",
                AutoCloseSeconds = 7
            });
        }
        catch (Exception ex)
        {
            NotifyError("Discord no respondió", ex.Message);
        }
    }

    private void SetUpdateBadge(string text, MediaColor dotColor)
    {
        UpdateStatusBadgeText.Text = text;
        UpdateStatusDot.Fill = new SolidColorBrush(dotColor);
    }

    private static string FormatUpdateNotesPreview(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
            return "Sin notas adicionales publicadas para esta versión.";
        var lines = notes.Replace("\r", "").Split('\n')
            .Select(line =>
            {
                var trimmed = line.TrimStart();
                if (trimmed.StartsWith("```", StringComparison.Ordinal)) return "";
                if (trimmed.StartsWith("### ", StringComparison.Ordinal)) return trimmed[4..];
                if (trimmed.StartsWith("## ", StringComparison.Ordinal)) return trimmed[3..];
                if (trimmed.StartsWith("# ", StringComparison.Ordinal)) return trimmed[2..];
                if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
                    return "• " + trimmed[2..];
                return line;
            })
            .Where(line => !string.IsNullOrWhiteSpace(line));
        var combined = string.Join(Environment.NewLine, lines).Trim();
        return combined.Length > 520 ? combined[..517] + "…" : combined;
    }

    private void SetPendingUpdateVisual(bool ready)
    {
        var visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        MenuGearReadyDot.Visibility = visibility;
        HomeUpdatesReadyPill.Visibility = visibility;
        MenuNavUpdatesDot.Visibility = visibility;
    }

    private void MarkUpdateReadyUi(string version, string? notes)
    {
        UpdateProgress.IsIndeterminate = false;
        UpdateProgress.Value = 100;
        UpdateProgress.Visibility = Visibility.Visible;
        UpdateAvailableVersionText.Text = $"v{version}";
        UpdateLatestNotesText.Text = FormatUpdateNotesPreview(notes);
        UpdateStatus.Text = $"Actualización v{version} lista para instalar";
        UpdateDetailsText.Text = AppendReleaseNotes("Descarga completada y SHA-256 verificado.", notes);
        SetUpdateBadge("LISTA", MediaColor.FromRgb(115, 224, 176));
        InstallUpdateButton.Visibility = Visibility.Visible;
        SetPendingUpdateVisual(true);
    }

    private async Task CheckForUpdatesAsync(CancellationToken cancellationToken, bool automatic = false)
    {
        if (!IsInstalledBuild())
        {
            UpdateStatus.Text = "Instala la aplicación para activar las actualizaciones automáticas.";
            SetUpdateBadge("PORTABLE", MediaColor.FromRgb(201, 169, 96));
            return;
        }
        if (automatic)
        {
            if (!await _updateCheckGate.WaitAsync(0, cancellationToken)) return;
        }
        else if (!await _updateCheckGate.WaitAsync(0, cancellationToken))
        {
            UpdateStatus.Text = "Terminando la comprobación en curso…";
            UpdateDetailsText.Text = "En cuanto acabe, se buscará otra vez la versión disponible.";
            SetUpdateBadge("BUSCANDO", MediaColor.FromRgb(168, 152, 240));
            await _updateCheckGate.WaitAsync(cancellationToken);
        }

        var checkAttempted = false;
        string? readyVersion = null;
        string? readyNotes = null;
        try
        {
            if (_pendingUpdateInstaller is not null && _pendingUpdateVersion is not null && File.Exists(_pendingUpdateInstaller))
            {
                MarkUpdateReadyUi(_pendingUpdateVersion, _pendingUpdateNotes);
                readyVersion = _pendingUpdateVersion;
                readyNotes = _pendingUpdateNotes;
            }
            else
            {
                _pendingUpdateInstaller = null;
                _pendingUpdateVersion = null;
                _pendingUpdateNotes = null;
                InstallUpdateButton.Visibility = Visibility.Collapsed;
                SetPendingUpdateVisual(false);
                UpdateStatus.Text = automatic ? "Comprobando actualizaciones en segundo plano…" : "Buscando una nueva versión…";
                UpdateDetailsText.Text = "Consultando GitHub Releases…";
                UpdateAvailableVersionText.Text = "…";
                SetUpdateBadge("BUSCANDO", MediaColor.FromRgb(168, 152, 240));
                UpdateProgress.Value = 0;
                UpdateProgress.IsIndeterminate = false;
                UpdateProgress.Visibility = Visibility.Collapsed;
                var currentVersion = GetCurrentAppVersion();
                string? downloadingVersion = null;
                var progress = new Progress<UpdateDownloadProgress>(download =>
                {
                    if (download.AvailableVersion is { } availableVersion)
                    {
                        downloadingVersion = availableVersion.ToString();
                        UpdateAvailableVersionText.Text = $"v{downloadingVersion}";
                    }

                    var availableLabel = downloadingVersion is null ? "actualización" : $"v{downloadingVersion}";
                    UpdateProgress.Visibility = Visibility.Visible;
                    SetUpdateBadge("DESCARGANDO", MediaColor.FromRgb(102, 204, 255));
                    if (download.TotalBytes is > 0)
                    {
                        UpdateProgress.IsIndeterminate = false;
                        UpdateProgress.Value = Math.Clamp(download.DownloadedBytes * 100d / download.TotalBytes.Value, 0, 100);
                        UpdateStatus.Text = automatic
                            ? $"Descargando {availableLabel} en segundo plano ({UpdateProgress.Value:0}%)"
                            : $"Descargando {availableLabel} ({UpdateProgress.Value:0}%)";
                        UpdateDetailsText.Text = $"Descargados {FormatBytes(download.DownloadedBytes)} de {FormatBytes(download.TotalBytes.Value)}";
                    }
                    else
                    {
                        UpdateProgress.IsIndeterminate = download.DownloadedBytes > 0;
                        UpdateStatus.Text = automatic
                            ? $"Descargando {availableLabel} en segundo plano…"
                            : $"Descargando {availableLabel}…";
                        UpdateDetailsText.Text = download.DownloadedBytes > 0
                            ? $"Descargados {FormatBytes(download.DownloadedBytes)}"
                            : $"Preparando la descarga de {availableLabel}…";
                    }
                });
                checkAttempted = true;
                var result = await CheckAndDownloadWithRetryAsync(currentVersion, cancellationToken, progress);
                switch (result.Status)
                {
                    case UpdateCheckStatus.NoRelease:
                        UpdateStatus.Text = "Todavía no hay versiones publicadas.";
                        UpdateDetailsText.Text = "Cuando se publique una versión nueva aparecerá aquí.";
                        UpdateAvailableVersionText.Text = "—";
                        UpdateProgress.Visibility = Visibility.Collapsed;
                        SetPendingUpdateVisual(false);
                        SetUpdateBadge("ESTABLE", MediaColor.FromRgb(165, 162, 178));
                        break;
                    case UpdateCheckStatus.UpToDate:
                        UpdateStatus.Text = $"SunoSync está al día (v{result.Version}).";
                        UpdateDetailsText.Text = "No hay actualizaciones pendientes en el canal estable.";
                        UpdateAvailableVersionText.Text = $"v{result.Version}";
                        UpdateProgress.Visibility = Visibility.Collapsed;
                        SetPendingUpdateVisual(false);
                        SetUpdateBadge("AL DÍA", MediaColor.FromRgb(115, 224, 176));
                        break;
                    case UpdateCheckStatus.Downloaded:
                        _pendingUpdateInstaller = result.InstallerPath
                            ?? throw new InvalidDataException("La descarga no devolvió la ruta del instalador.");
                        _pendingUpdateVersion = (result.Version
                            ?? throw new InvalidDataException("La descarga no devolvió la versión.")).ToString();
                        _pendingUpdateNotes = result.ReleaseNotes;
                        MarkUpdateReadyUi(_pendingUpdateVersion, _pendingUpdateNotes);
                        SetAnimatedText(LogText, $"Actualización v{_pendingUpdateVersion} lista para instalar (SHA-256 verificado).");
                        readyVersion = _pendingUpdateVersion;
                        readyNotes = _pendingUpdateNotes;
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            UpdateStatus.Text = "No se pudieron comprobar las actualizaciones.";
            UpdateProgress.Visibility = Visibility.Collapsed;
            SetPendingUpdateVisual(false);
            var message = ex.Message.Length > 240 ? ex.Message[..240] : ex.Message;
            UpdateDetailsText.Text = message;
            SetUpdateBadge("ERROR", MediaColor.FromRgb(255, 112, 133));
            SetAnimatedText(LogText, $"Error al comprobar actualizaciones: {ex.Message}");
            NotifyError("Error en la actualización", ex.Message);
        }
        finally
        {
            if (checkAttempted)
                UpdateLastCheckedText.Text = $"Última comprobación: {DateTime.Now:t}";
            _updateCheckGate.Release();
        }

        if (readyVersion is null) return;
        if (automatic) await NotifyReadyUpdateAsync(readyVersion, readyNotes);
        else await PromptToInstallReadyUpdateAsync(readyVersion, readyNotes);
    }

    private async Task NotifyReadyUpdateAsync(string version, string? releaseNotes)
    {
        if (_pendingUpdateInstaller is null || !File.Exists(_pendingUpdateInstaller)) return;
        if (!_settings.NotifyOnUpdates) return;
        if (string.Equals(_lastUpdateNotificationVersion, version, StringComparison.OrdinalIgnoreCase)) return;
        if (string.Equals(_settings.LastDeclinedUpdateVersion, version, StringComparison.OrdinalIgnoreCase)) return;

        _lastUpdateNotificationVersion = version;
        var action = await ShowUpdateToastAsync(version);
        if (action != ToastAction.Primary) return;
        if (!IsVisible) ShowFromTray();
        await PromptToInstallReadyUpdateAsync(version, releaseNotes);
    }

    private async Task PromptToInstallReadyUpdateAsync(string version, string? releaseNotes)
    {
        if (_pendingUpdateInstaller is null || !File.Exists(_pendingUpdateInstaller)) return;
        if (!IsVisible) ShowFromTray();

        var prompt = new UpdatePromptWindow(version, releaseNotes, GetCurrentAppVersionText()) { Owner = this };
        var accepted = prompt.ShowDialog() == true;
        var previousDeclined = _settings.LastDeclinedUpdateVersion;
        _settings.LastDeclinedUpdateVersion = accepted ? "" : version;
        try { SaveSettings(); }
        catch (Exception ex)
        {
            _settings.LastDeclinedUpdateVersion = previousDeclined;
            SetAnimatedText(LogText, $"No se pudo guardar el aviso de actualización: {ex.Message}");
        }
        if (!accepted)
        {
            UpdateStatus.Text = $"Actualización v{version} lista para instalar";
            UpdateDetailsText.Text = AppendReleaseNotes(
                "Descarga completada y SHA-256 verificado. Puedes instalarla cuando quieras desde este menú.", releaseNotes);
            SetUpdateBadge("LISTA", MediaColor.FromRgb(115, 224, 176));
            InstallUpdateButton.Visibility = Visibility.Visible;
            SetPendingUpdateVisual(true);
            SetAnimatedText(LogText, $"Actualización v{version} pospuesta; ya está lista para instalar.");
            return;
        }

        UpdateStatus.Text = $"Instalando la versión v{version}…";
        UpdateDetailsText.Text = AppendReleaseNotes(
            "Descarga completada y SHA-256 verificado. La app se reiniciará en un momento.", releaseNotes);
        SetUpdateBadge("INSTALANDO", MediaColor.FromRgb(115, 224, 176));
        await ExitApplicationAsync(installUpdate: true);
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        try { await CheckForUpdatesAsync(_updateCheckCancellation.Token); }
        finally { CheckUpdatesButton.IsEnabled = true; }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdateInstaller is null || !File.Exists(_pendingUpdateInstaller))
        {
            _pendingUpdateInstaller = null;
            _pendingUpdateVersion = null;
            _pendingUpdateNotes = null;
            InstallUpdateButton.Visibility = Visibility.Collapsed;
            SetPendingUpdateVisual(false);
            UpdateStatus.Text = "No se encontró el instalador descargado.";
            UpdateDetailsText.Text = "Vuelve a buscar actualizaciones para descargarlo y verificarlo de nuevo.";
            SetUpdateBadge("ERROR", MediaColor.FromRgb(255, 112, 133));
            return;
        }
        var version = _pendingUpdateVersion ?? "";
        UpdateStatus.Text = $"Instalando la versión v{version}…";
        UpdateDetailsText.Text = "La actualización se instalará en silencio y la app se reiniciará.";
        SetUpdateBadge("INSTALANDO", MediaColor.FromRgb(115, 224, 176));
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
        if (IsRunningAsPackagedApp()) return true;
        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath)) return false;
        var directory = Path.GetDirectoryName(executablePath);
        if (string.IsNullOrWhiteSpace(directory)) return false;
        return File.Exists(Path.Combine(directory, "unins000.exe"))
            || File.Exists(Path.Combine(directory, "Uninstall.exe"));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFamilyName(ref int packageFamilyNameLength, StringBuilder? packageFamilyName);

    private static bool IsRunningAsPackagedApp()
    {
        var length = 0;
        var result = GetCurrentPackageFamilyName(ref length, null);
        if (result == 0) return true;
        const int ErrorInsufficientBuffer = 122;
        if (result != ErrorInsufficientBuffer || length <= 0) return false;
        var buffer = new StringBuilder(length);
        return GetCurrentPackageFamilyName(ref length, buffer) == 0;
    }

    private static string PackagedExecutionAliasPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Microsoft", "WindowsApps", PackagedExecutionAliasFileName);

    private void RestoreWindowPlacement()
    {
        if (_settings.WindowWidth is double width && width >= MinWidth)
            Width = width;
        if (_settings.WindowHeight is double height && height >= MinHeight)
            Height = height;

        if (_settings.WindowLeft is double left
            && _settings.WindowTop is double top
            && IsWindowPlacementVisible(left, top, Width, Height))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }

        if (_settings.WindowMaximized)
            WindowState = WindowState.Maximized;
    }

    private void SaveWindowPlacement()
    {
        try
        {
            if (!IsLoaded) return;
            var bounds = WindowState == WindowState.Normal
                ? new Rect(Left, Top, Width, Height)
                : RestoreBounds;
            if (bounds.Width < MinWidth || bounds.Height < MinHeight) return;

            _settings.WindowLeft = bounds.Left;
            _settings.WindowTop = bounds.Top;
            _settings.WindowWidth = bounds.Width;
            _settings.WindowHeight = bounds.Height;
            _settings.WindowMaximized = WindowState == WindowState.Maximized;
            SaveSettings();
        }
        catch
        {
            // La posición de la ventana es opcional y no debe impedir el cierre.
        }
    }

    private static bool IsWindowPlacementVisible(double left, double top, double width, double height)
    {
        var screen = new Rect(
            SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight);
        var window = new Rect(left, top, Math.Max(width, 100), Math.Max(height, 100));
        window.Intersect(screen);
        return window.Width >= 80 && window.Height >= 80;
    }

    private void SaveSettings()
    {
        var directory = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
        var temporaryPath = SettingsPath + ".tmp";
        var backupPath = SettingsPath + ".bak";
        File.WriteAllText(temporaryPath, json);
        if (File.Exists(SettingsPath))
            File.Replace(temporaryPath, SettingsPath, backupPath, ignoreMetadataErrors: true);
        else
            File.Move(temporaryPath, SettingsPath);
        UpdateTrayLabel();
    }

    private static AppSettings? TryReadSettings(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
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
        _settings.ToastDuration = ToastDurationBox.SelectedItem is System.Windows.Controls.ComboBoxItem { Tag: string duration }
            ? duration
            : "normal";
        _settings.QuietHoursEnabled = QuietHoursCheckBox.IsChecked == true;
        _settings.QuietHoursStart = ParseHour(QuietHoursStartBox.Text, 23);
        _settings.QuietHoursEnd = ParseHour(QuietHoursEndBox.Text, 8);
        _settings.CompactMode = CompactModeCheckBox.IsChecked == true;
        _settings.CoverTintEnabled = CoverTintCheckBox.IsChecked == true;
        _settings.PrivateMode = PrivateModeCheckBox.IsChecked == true;
        _settings.DiscordSecondButton = DiscordSecondButtonCheckBox.IsChecked == true;
        ApplyCompactMode();
        ApplyTheme(_settings.Theme);
        SaveSettings();
        UpdateStartupRegistration(_settings.StartWithWindows);
    }

    private void TrySyncStartupRegistration()
    {
        try
        {
            UpdateStartupRegistration(_settings.StartWithWindows);
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo aplicar el inicio con Windows: {ex.Message}");
        }
    }

    private static void UpdateStartupRegistration(bool enabled)
    {
        using var runKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true)
            ?? throw new InvalidOperationException("No se pudo abrir la configuración de inicio de Windows.");
        if (!enabled)
        {
            runKey.DeleteValue(StartupValueName, throwOnMissingValue: false);
            SetStartupApproved(enabled: false);
            return;
        }

        var executablePath = ResolveStartupExecutablePath();
        var command = $"\"{executablePath}\" {StartInBackgroundArgument}";
        var current = runKey.GetValue(StartupValueName) as string;
        if (!string.Equals(current, command, StringComparison.OrdinalIgnoreCase))
            runKey.SetValue(StartupValueName, command, RegistryValueKind.String);
        SetStartupApproved(enabled: true);
    }

    private static void SetStartupApproved(bool enabled)
    {
        using var approvedKey = Registry.CurrentUser.CreateSubKey(StartupApprovedPath, writable: true);
        if (approvedKey is null) return;
        if (!enabled)
        {
            approvedKey.DeleteValue(StartupValueName, throwOnMissingValue: false);
            return;
        }

        // Windows ignora la clave Run si el primer byte es 03 (desactivado en el Administrador de tareas).
        if (approvedKey.GetValue(StartupValueName) is byte[] current && current.Length > 0 && current[0] == 0x02)
            return;
        approvedKey.SetValue(StartupValueName, EnabledStartupApproval, RegistryValueKind.Binary);
    }

    private static string ResolveStartupExecutablePath()
    {
        if (IsRunningAsPackagedApp())
        {
            var aliasPath = PackagedExecutionAliasPath;
            if (IsLaunchableExecutable(aliasPath))
                return Path.GetFullPath(aliasPath);
        }

        foreach (var candidate in EnumerateStartupExecutableCandidates())
        {
            if (IsLaunchableExecutable(candidate))
                return Path.GetFullPath(candidate!);
        }

        throw new InvalidOperationException("No se pudo determinar la ruta de la aplicación para iniciar con Windows.");
    }

    private static IEnumerable<string?> EnumerateStartupExecutableCandidates()
    {
        yield return Environment.ProcessPath;
        string? modulePath = null;
        try { modulePath = Process.GetCurrentProcess().MainModule?.FileName; }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
        yield return modulePath;

        using var installKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\ArideevSunoSync");
        var location = (installKey?.GetValue("InstallLocation") as string ?? "").Trim().Trim('"');
        if (location.Length > 0)
            yield return Path.Combine(location, "SunoSync.exe");
    }

    private static bool IsLaunchableExecutable(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('"', StringComparison.Ordinal)) return false;
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        if (!File.Exists(full) || !full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
        if (string.Equals(Path.GetFileName(full), "dotnet.exe", StringComparison.OrdinalIgnoreCase)) return false;

        var tempRoot = Path.GetFullPath(Path.GetTempPath());
        var extractionMarker = $"{Path.DirectorySeparatorChar}.net{Path.DirectorySeparatorChar}";
        return !full.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)
            || !full.Contains(extractionMarker, StringComparison.OrdinalIgnoreCase);
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        try { SaveSettingsFromUi(); }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"No se pudo guardar la configuración: {ex.Message}", "SunoSync by aarideev", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        await _presence.ConfigureAsync(_settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates(), options: CurrentPresenceOptions());
        SetAnimatedText(LogText, "Configuración guardada y aplicada.");
    }

    private async void TestDiscord_Click(object sender, RoutedEventArgs e)
    {
        try { SaveSettingsFromUi(); }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"No se pudo guardar la configuración: {ex.Message}", "SunoSync by aarideev", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        try
        {
            await _presence.TestDiscordAsync(_settings.DiscordApplicationId, _settings.Enabled);
        }
        catch (Exception ex)
        {
            SetAnimatedText(DiscordStatus, $"Discord no pasó la prueba: {ex.Message}");
            SetAnimatedText(LogText, "Falló la prueba de Rich Presence.");
            NotifyError("Discord no pasó la prueba", ex.Message);
        }
    }

    private void OpenDiscordDeveloper_Click(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo("https://discord.com/developers/applications") { UseShellExecute = true });

    private void OpenSuno_Click(object sender, RoutedEventArgs e) => OpenSuno();

    private void OpenSuno() => Process.Start(new ProcessStartInfo("https://suno.com") { UseShellExecute = true });

    private async void RefreshAarideevRepos_Click(object sender, RoutedEventArgs e)
    {
        _aarideevRepositoriesLoaded = false;
        await LoadAarideevRepositoriesAsync();
    }

    private async Task LoadAarideevRepositoriesAsync()
    {
        if (_aarideevRepositoriesLoaded || _loadingAarideevRepositories) return;

        _loadingAarideevRepositories = true;
        AarideevReposRefreshButton.IsEnabled = false;
        AarideevReposStatus.Text = "Buscando proyectos públicos…";
        try
        {
            var repositories = await _githubRepositoryService.GetRepositoriesAsync(_updateCheckCancellation.Token);
            AarideevRepositoriesList.ItemsSource = repositories;
            AarideevReposStatus.Text = repositories.Count == 0
                ? "No se encontraron repositorios públicos para mostrar."
                : $"Proyectos públicos de aarideev · {repositories.Count} repositorios";
            _aarideevRepositoriesLoaded = true;
        }
        catch (OperationCanceledException) when (_updateCheckCancellation.IsCancellationRequested)
        {
            AarideevReposStatus.Text = "La carga de repositorios se canceló.";
        }
        catch (Exception ex)
        {
            AarideevReposStatus.Text = $"No se pudieron cargar los repositorios: {ex.Message}";
        }
        finally
        {
            _loadingAarideevRepositories = false;
            AarideevReposRefreshButton.IsEnabled = true;
        }
    }

    private void OpenAarideevProfile_Click(object sender, RoutedEventArgs e) =>
        OpenGitHubLink("https://github.com/aariidev?tab=repositories");

    private void OpenAarideevRepositoryLink_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string url }) return;
        OpenGitHubLink(url);
    }

    private void OpenGitHubLink(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            System.Windows.MessageBox.Show(
                this,
                "El enlace de GitHub no es válido.",
                "SunoSync by aarideev",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"No se pudo abrir GitHub: {ex.Message}",
                "SunoSync by aarideev",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void MenuTestDiscord_Click(object sender, RoutedEventArgs e) =>
        _ = TestDiscordFromTrayAsync();

    private void EnableChangelogsMenuCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        var enabled = EnableChangelogsMenuCheckBox.IsChecked == true;
        OpenChangelogsMenuButton.IsEnabled = enabled;
        if (_loadingSettings || _settings.DeveloperModeEnabled == enabled) return;

        var previousValue = _settings.DeveloperModeEnabled;
        _settings.DeveloperModeEnabled = enabled;
        try
        {
            SaveSettings();
        }
        catch (Exception ex)
        {
            _settings.DeveloperModeEnabled = previousValue;
            _loadingSettings = true;
            EnableChangelogsMenuCheckBox.IsChecked = previousValue;
            _loadingSettings = false;
            OpenChangelogsMenuButton.IsEnabled = previousValue;
            System.Windows.MessageBox.Show(
                $"No se pudo guardar la preferencia de changelogs: {ex.Message}",
                "SunoSync by aarideev",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private bool IsExclusiveDeveloper =>
        IsValidDiscordUserId(ExclusiveDeveloperDiscordUserId)
        && string.Equals(_presence.CurrentDiscordUserId, ExclusiveDeveloperDiscordUserId, StringComparison.Ordinal);

    private void UpdatePrivateDeveloperMenu(string? discordUserId)
    {
        var authorized = IsValidDiscordUserId(ExclusiveDeveloperDiscordUserId)
            && string.Equals(discordUserId, ExclusiveDeveloperDiscordUserId, StringComparison.Ordinal);
        var visibility = authorized ? Visibility.Visible : Visibility.Collapsed;
        MenuNavDeveloper.Visibility = visibility;
        HomeDeveloperTile.Visibility = visibility;
        if (!authorized && _developerDaemonEnabled) StopDeveloperDaemon();
        if (string.Equals(_settings.Theme, CorsairRgbThemeName, StringComparison.OrdinalIgnoreCase))
            ApplyTheme(_settings.Theme);
        if (!authorized && _activeDrawerSection == DrawerSection.Developer)
        {
            if (_menuScreenOpen)
            {
                var previous = _activeDrawerSection;
                SetMenuSection(DrawerSection.Home);
                AnimateMenuPageTransition(previous, DrawerSection.Home);
            }
            else
            {
                _activeDrawerSection = DrawerSection.Home;
            }
        }
        UpdateMenuNavButtonStates();
    }

    private static bool IsValidDiscordUserId(string? value) =>
        value is { Length: >= 17 and <= 20 } && value.All(char.IsDigit);

    private void OpenChangelogsDirect_Click(object sender, RoutedEventArgs e)
    {
        var window = new ChangelogWindow { Owner = this };
        window.ShowDialog();
    }

    private void OpenReleasePage_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://github.com/aariidev/DSsunoSync/releases") { UseShellExecute = true });

    private void OpenAarideevSunoProfile_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(SunoProfileFeedService.DefaultProfileUrl) { UseShellExecute = true });

    private async void CheckSunoFeed_Click(object sender, RoutedEventArgs e)
    {
        CheckSunoFeedButton.IsEnabled = false;
        try { await CheckSunoFeedAsync(_updateCheckCancellation.Token, automatic: false); }
        finally { CheckSunoFeedButton.IsEnabled = true; }
    }

    private void NotifyOnSunoUploads_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _settings.NotifyOnSunoUploads = NotifyOnSunoUploadsCheckBox.IsChecked == true;
        try { SaveSettings(); }
        catch (Exception ex) { SetAnimatedText(LogText, $"No se pudo guardar la preferencia de notificaciones: {ex.Message}"); }
    }

    private void MarkAllSunoNotificationsRead_Click(object sender, RoutedEventArgs e)
    {
        _sunoFeedService.MarkAllAsRead();
        RenderCachedSunoNotifications();
        SetAnimatedText(LogText, "Notificaciones marcadas como leídas.");
    }

    private void OpenSunoNotificationSong_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string rawUrl }
            || !Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !(uri.Host.Equals("suno.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".suno.com", StringComparison.OrdinalIgnoreCase)))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo abrir la canción en Suno: {ex.Message}");
        }
    }

    private void RenderCachedSunoNotifications()
    {
        var state = _sunoFeedService.LoadState();
        var items = SunoProfileFeedService.BuildItems(state);
        SunoNotificationsList.ItemsSource = items;
        SunoFeedEmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateNotificationsBadge(state.UnreadTrackIds.Count);
        if (state.LastCheckedAt is { } lastChecked)
            SunoFeedLastCheckedText.Text = $"Última comprobación: {lastChecked.ToLocalTime():t}";
        _sunoFeedLoadedFromDisk = true;
    }

    private void UpdateNotificationsBadge(int unreadCount)
    {
        var hasUnread = unreadCount > 0;
        MenuNavNotificationsDot.Visibility = hasUnread ? Visibility.Visible : Visibility.Collapsed;
        SunoFeedUnreadText.Visibility = hasUnread ? Visibility.Visible : Visibility.Collapsed;
        SunoFeedUnreadText.Text = unreadCount == 1 ? "1 nueva" : $"{unreadCount} nuevas";
        MarkAllNotificationsReadButton.Visibility = hasUnread ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task CheckSunoFeedAsync(CancellationToken cancellationToken, bool automatic)
    {
        if (!_sunoFeedCheckGate.Wait(0)) return;
        try
        {
            if (!_sunoFeedLoadedFromDisk) RenderCachedSunoNotifications();
            SunoFeedStatus.Text = "Consultando suno.com/@aarideev…";
            SunoFeedDot.Fill = new SolidColorBrush(MediaColor.FromRgb(168, 152, 240));

            var result = await _sunoFeedService.CheckForNewTracksAsync(cancellationToken);
            RenderCachedSunoNotifications();
            SunoFeedDot.Fill = new SolidColorBrush(MediaColor.FromRgb(115, 224, 176));

            if (result.Tracks.Count == 0)
            {
                SunoFeedStatus.Text = "Conectado a @aarideev, pero todavía no hay canciones públicas visibles.";
                return;
            }

            if (result.IsInitialSync)
            {
                SunoFeedStatus.Text = $"Sincronizado con @aarideev ({result.Tracks.Count} canciones recientes). Te avisaré cuando subas una nueva.";
                return;
            }

            if (result.NewTracks.Count > 0)
            {
                SunoFeedStatus.Text = result.NewTracks.Count == 1
                    ? $"Nueva canción detectada: «{result.NewTracks[0].Title}»."
                    : $"{result.NewTracks.Count} nuevas canciones detectadas en @aarideev.";
                SetAnimatedText(LogText, SunoFeedStatus.Text);

                if (_settings.NotifyOnSunoUploads)
                {
                    var latestNew = result.NewTracks[0];
                    await ShowSunoUploadPopupAsync(latestNew, isPreview: false);
                }
            }
            else
            {
                SunoFeedStatus.Text = automatic
                    ? $"Al día con @aarideev ({result.Tracks.Count} canciones en el feed)."
                    : $"No hay subidas nuevas desde la última revisión ({result.Tracks.Count} canciones cargadas).";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            SunoFeedDot.Fill = new SolidColorBrush(MediaColor.FromRgb(255, 112, 133));
            var message = ex.Message.Length > 220 ? ex.Message[..220] : ex.Message;
            SunoFeedStatus.Text = message;
            if (!automatic)
                SetAnimatedText(LogText, $"Error al comprobar @aarideev: {message}");
        }
        finally
        {
            _sunoFeedCheckGate.Release();
        }
    }

    private async Task ShowSunoUploadPopupAsync(SunoProfileTrack track, bool isPreview)
    {
        var details = new List<string> { $"@{track.Handle}" };
        if (track.DurationSeconds > 0)
            details.Add(TimeSpan.FromSeconds(track.DurationSeconds).ToString(@"m\:ss"));
        if (!string.IsNullOrWhiteSpace(track.Tags))
            details.Add(track.Tags.Length > 42 ? track.Tags[..39] + "…" : track.Tags);

        var action = await ShowToastAsync(new ToastRequest
        {
            Kind = "upload",
            Eyebrow = isPreview ? "VISTA PREVIA  ·  @AARIDEEV" : "NUEVA SUBIDA  ·  @AARIDEEV",
            Title = track.Title,
            Body = string.Join("  ·  ", details),
            ImageUrl = track.ImageUrl,
            PrimaryText = "Escuchar",
            SecondaryText = "Ver feed",
            AutoCloseSeconds = 12
        });

        if (action == ToastAction.Primary)
        {
            try { Process.Start(new ProcessStartInfo(track.SongUri.AbsoluteUri) { UseShellExecute = true }); }
            catch { }
        }
        else if (action == ToastAction.Secondary)
        {
            if (!IsVisible) ShowFromTray();
            OpenMenuScreen(DrawerSection.Notifications, toggle: false);
        }
    }

    private Task<ToastAction> ShowUpdateToastAsync(string version) => ShowToastAsync(new ToastRequest
    {
        Kind = "update",
        Eyebrow = "SUNOSYNC  ·  ACTUALIZACIÓN",
        Title = $"Lista para instalar v{version}",
        Body = $"v{GetCurrentAppVersionText()}  →  v{version}  ·  SHA-256 verificado",
        PrimaryText = "Ver e instalar",
        SecondaryText = "Más tarde",
        AutoCloseSeconds = 12
    });

    private Task<ToastAction> ShowTrackToastAsync(TrackInfo track) => ShowToastAsync(new ToastRequest
    {
        Kind = "track",
        Eyebrow = "SUNOSYNC  ·  AHORA SUENA",
        Title = _settings.PrivateMode ? "Nueva canción detectada" : track.Title,
        Body = _settings.PrivateMode ? "Modo privado" : track.Artist,
        ImageUrl = track.CoverUrl,
        PrimaryText = "Abrir en Suno",
        AutoCloseSeconds = 8
    });

    private async Task ShowTrackToastAndOpenAsync(TrackInfo track)
    {
        var action = await ShowTrackToastAsync(track);
        if (action == ToastAction.Primary)
            OpenTrackUrl(track.PageUrl);
    }

    private void PrivateDeveloperPreviewSunoPopup_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        var sample = new SunoProfileTrack(
            "preview",
            "Midnight Neon Pulse (Preview)",
            SunoProfileFeedService.DefaultHandle,
            "aarideev",
            _track?.CoverUrl,
            "synthwave, electronic, ambient",
            194,
            128,
            24,
            DateTimeOffset.Now,
            new Uri(SunoProfileFeedService.DefaultProfileUrl));
        _ = ShowSunoUploadPopupAsync(sample, isPreview: true);
    }

    private void PrivateDeveloperPreviewUpdateToast_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        _ = ShowUpdateToastAsync("1.4.4");
    }

    private void PrivateDeveloperPreviewTrackToast_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        var sample = _track ?? new TrackInfo
        {
            Title = "Midnight Neon Pulse",
            Artist = "aarideev",
            CoverUrl = null,
            IsPlaying = true
        };
        _ = ShowTrackToastAndOpenAsync(sample);
    }

    private void PrivateDeveloperPreviewDiscordToast_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        _ = ShowToastAsync(new ToastRequest
        {
            Kind = "discord",
            Eyebrow = "SUNOSYNC  ·  DISCORD",
            Title = "Discord conectado",
            Body = "Vista previa de la prueba de Rich Presence.",
            AutoCloseSeconds = 7
        });
    }

    private void PrivateDeveloperPreviewErrorToast_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        _ = ShowToastAsync(new ToastRequest
        {
            Kind = "error",
            Eyebrow = "SUNOSYNC  ·  ERROR",
            Title = "No se pudo completar la acción",
            Body = "Vista previa de un aviso de error de SunoSync.",
            AutoCloseSeconds = 8
        });
    }

    private void PrivateDeveloperPreviewInfoToast_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        _ = ShowToastAsync(new ToastRequest
        {
            Kind = "info",
            Eyebrow = "SUNOSYNC  ·  AVISO",
            Title = "SunoSync sigue activo",
            Body = "Vista previa de un aviso general de la aplicación.",
            AutoCloseSeconds = 7
        });
    }

    private void MenuOpenCurrentTrack_Click(object sender, RoutedEventArgs e) => OpenCurrentTrackFromMenu();

    private void MenuCopyCurrentTrack_Click(object sender, RoutedEventArgs e) => CopyCurrentTrackFromMenu();

    private void PrivateDeveloperChangelogs_Click(object sender, RoutedEventArgs e)
    {
        if (IsExclusiveDeveloper) OpenChangelogs(privateDeveloperAccess: true);
    }

    private void PrivateDeveloperTestDiscord_Click(object sender, RoutedEventArgs e)
    {
        if (IsExclusiveDeveloper) _ = TestDiscordFromTrayAsync();
    }

    private void PrivateDeveloperCopyDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (IsExclusiveDeveloper) CopyDiagnostics_Click(sender, e);
    }

    private async void PrivateDeveloperRestartBridge_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper || _developerBridgeRestarting) return;
        _developerBridgeRestarting = true;
        try
        {
            _bridge?.Dispose();
            _bridge = null;
            if (await StartBridgeAsync())
                SetAnimatedText(LogText, "Ari, el puente local se reinició desde el menú developer.");
        }
        finally
        {
            _developerBridgeRestarting = false;
        }
    }

    private async void PrivateDeveloperDaemon_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        if (_developerDaemonEnabled)
        {
            StopDeveloperDaemon();
            SetAnimatedText(LogText, "Ari, el guardián /daemon quedó pausado.");
            return;
        }

        _developerDaemonEnabled = true;
        _developerDaemonTimer.Start();
        UpdateDeveloperDaemonUi();
        SetAnimatedText(LogText, "Ari, /daemon está vigilando la salud del puente local.");
        await ProbeDeveloperDaemonAsync();
    }

    private void StopDeveloperDaemon()
    {
        _developerDaemonEnabled = false;
        _developerDaemonTimer.Stop();
        UpdateDeveloperDaemonUi();
    }

    private void UpdateDeveloperDaemonUi(string? status = null, string? details = null, MediaColor? statusColor = null)
    {
        if (DeveloperDaemonStatusText is null) return;
        DeveloperDaemonButtonText.Text = _developerDaemonEnabled ? "Pausar" : "Activar";
        DeveloperDaemonStatusText.Text = status ?? (_developerDaemonEnabled
            ? "ACTIVO · comprobación cada 15 s"
            : "INACTIVO · supervisión pausada");
        DeveloperDaemonDetailsText.Text = details ?? "Vigila el puente local y lo reinicia si deja de responder.";
        DeveloperDaemonStatusText.Foreground = new SolidColorBrush(statusColor ??
            (_developerDaemonEnabled ? MediaColor.FromRgb(131, 217, 181) : MediaColor.FromRgb(170, 164, 177)));
    }

    private async Task ProbeDeveloperDaemonAsync()
    {
        if (!_developerDaemonEnabled || _developerDaemonProbeInProgress || _reallyExit) return;
        _developerDaemonProbeInProgress = true;
        try
        {
            var stopwatch = Stopwatch.StartNew();
            using var response = await DeveloperDaemonHttpClient.GetAsync(
                "http://127.0.0.1:47831/health", HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            using var health = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = health.RootElement;
            if (!root.TryGetProperty("ok", out var ok)
                || ok.ValueKind != JsonValueKind.True
                || !root.TryGetProperty("service", out var service)
                || !string.Equals(service.GetString(), "SunoSync by aarideev", StringComparison.Ordinal))
                throw new InvalidDataException("La respuesta de salud no corresponde al puente de SunoSync.");

            stopwatch.Stop();
            if (!_developerDaemonEnabled || _reallyExit) return;
            var extensionStatus = _lastExtensionReport is { } lastReport
                ? $"Último reporte de la extensión: hace {Math.Max(0, (int)(DateTimeOffset.UtcNow - lastReport).TotalSeconds)} s."
                : "Puente disponible; aún no se ha conectado la extensión.";
            UpdateDeveloperDaemonUi(
                $"VIGILANDO · {stopwatch.ElapsedMilliseconds} ms",
                extensionStatus,
                MediaColor.FromRgb(131, 217, 181));
        }
        catch (Exception)
        {
            if (_developerDaemonEnabled && !_reallyExit)
                await RecoverBridgeFromDaemonAsync();
        }
        finally
        {
            _developerDaemonProbeInProgress = false;
        }
    }

    private async Task RecoverBridgeFromDaemonAsync()
    {
        var now = DateTimeOffset.UtcNow;
        if (_lastDeveloperDaemonRecoveryAt is { } lastRecovery
            && now - lastRecovery < TimeSpan.FromSeconds(30))
        {
            var retryIn = Math.Max(1, (int)Math.Ceiling((TimeSpan.FromSeconds(30) - (now - lastRecovery)).TotalSeconds));
            UpdateDeveloperDaemonUi(
                "SIN RESPUESTA · esperando reintento",
                $"El puente no responde; nuevo intento automático en {retryIn} s.",
                MediaColor.FromRgb(255, 190, 110));
            return;
        }
        if (_developerBridgeRestarting) return;

        _lastDeveloperDaemonRecoveryAt = now;
        _developerBridgeRestarting = true;
        UpdateDeveloperDaemonUi(
            "RECUPERANDO · reiniciando puente",
            "El endpoint /health no respondió; se está reabriendo el conector local.",
            MediaColor.FromRgb(255, 190, 110));
        try
        {
            _bridge?.Dispose();
            _bridge = null;
            var recovered = await StartBridgeAsync(notifyOnFailure: false);
            if (!_developerDaemonEnabled || _reallyExit) return;
            UpdateDeveloperDaemonUi(
                recovered ? "PUENTE RECUPERADO · verificando" : "RECUPERACIÓN PENDIENTE",
                recovered
                    ? "Conector reabierto; se comprobará de nuevo en el siguiente ciclo."
                    : "No se pudo iniciar el conector; /daemon volverá a intentarlo en 30 s.",
                recovered ? MediaColor.FromRgb(131, 217, 181) : MediaColor.FromRgb(255, 112, 133));
            SetAnimatedText(LogText, recovered
                ? "Ari, /daemon recuperó el puente local automáticamente."
                : "Ari, /daemon no pudo recuperar el puente; volverá a intentarlo.");
        }
        finally
        {
            _developerBridgeRestarting = false;
        }
    }

    private void PrivateDeveloperOpenExtension_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        if (!Directory.Exists(ExtensionPath)) EnsureExtensionFiles();
        Process.Start(new ProcessStartInfo("explorer.exe", ExtensionPath) { UseShellExecute = true });
    }

    private void PrivateDeveloperOpenConfig_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        var configDirectory = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(configDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", configDirectory) { UseShellExecute = true });
    }

    private void PrivateDeveloperOpenUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        Directory.CreateDirectory(UpdateDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", UpdateDirectory) { UseShellExecute = true });
    }

    private void PrivateDeveloperCopyEnvironment_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        try
        {
            var report = string.Join(Environment.NewLine,
                "SunoSync · Información técnica",
                $"Aplicación: {GetCurrentAppVersionText()}",
                $"Windows: {Environment.OSVersion.VersionString}",
                $"Arquitectura del proceso: {(Environment.Is64BitProcess ? "x64" : "x86")}",
                $".NET: {Environment.Version}",
                $"Extensión integrada: {GetExtensionVersion()}",
                $"Puente local: {(_bridge is null ? "detenido" : "activo")}");
            System.Windows.Clipboard.SetText(report);
            SetAnimatedText(LogText, "Ari, copié la información técnica sin claves ni datos de escucha.");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, AriMessages.Error($"no pude copiar la información del entorno: {ex.Message}"));
        }
    }

    private void RefreshDeveloperStatus()
    {
        DeveloperBridgeStatusText.Text = _bridge is null ? "Detenido" : "Activo";
        DeveloperExtensionVersionText.Text = GetExtensionVersion();
        DeveloperVersionText.Text = GetCurrentAppVersionText();
    }

    private void PrivateDeveloperRefreshStatus_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        RefreshDeveloperStatus();
        SetAnimatedText(LogText, "Estado del entorno actualizado.");
    }

    private void PrivateDeveloperCopyVersion_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        try
        {
            System.Windows.Clipboard.SetText(
                $"SunoSync {GetCurrentAppVersionText()} · extensión {GetExtensionVersion()}");
            SetAnimatedText(LogText, "Versión de la app copiada al portapapeles.");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, AriMessages.Error($"no pude copiar la versión: {ex.Message}"));
        }
    }

    private void PrivateDeveloperOpenManifest_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        var manifestPath = Path.Combine(ExtensionPath, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            SetAnimatedText(LogText, "El manifiesto de la extensión aún no está extraído.");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(manifestPath) { UseShellExecute = true });
            SetAnimatedText(LogText, "Manifiesto de la extensión abierto.");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, AriMessages.Error($"no pude abrir el manifiesto: {ex.Message}"));
        }
    }

    private string GetExtensionVersion()
    {
        var manifestPath = Path.Combine(ExtensionPath, "manifest.json");
        if (!File.Exists(manifestPath)) return "no extraída";
        using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        return manifest.RootElement.TryGetProperty("version", out var version)
            ? version.GetString() ?? "desconocida"
            : "desconocida";
    }

    private void PrivateDeveloperOpenRepository_Click(object sender, RoutedEventArgs e)
    {
        if (!IsExclusiveDeveloper) return;
        Process.Start(new ProcessStartInfo("https://github.com/aariidev/DSsunoSync") { UseShellExecute = true });
    }

    private void OpenCurrentTrackFromMenu()
    {
        if (_track is not { HasTrack: true } track) return;
        OpenTrackUrl(track.PageUrl);
    }

    private void OpenTrackUrl(string? pageUrl)
    {
        try
        {
            Process.Start(new ProcessStartInfo(pageUrl ?? "https://suno.com") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo abrir la pista en Suno: {ex.Message}");
        }
    }

    private void CoverFrame_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenCurrentTrackFromMenu();

    private void TrackTitle_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenCurrentTrackFromMenu();

    private void LyricsBox_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => CopyCurrentLyric();

    private void CopyCurrentLyric()
    {
        var line = _lyricsViewModel.CurrentLine?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(line)) return;

        try
        {
            System.Windows.Clipboard.SetText(line);
            SetAnimatedText(LogText, "Línea de la letra copiada al portapapeles.");
            ShowCopySnackbar("Línea copiada");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo copiar la letra: {ex.Message}");
        }
    }

    private void CopyCurrentTrackFromMenu()
    {
        if (_track is not { HasTrack: true } track) return;

        try
        {
            System.Windows.Clipboard.SetText($"{track.Title} — {track.Artist}");
            SetAnimatedText(LogText, "Título y artista copiados al portapapeles.");
            ShowCopySnackbar("Canción copiada");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo copiar la canción: {ex.Message}");
        }
    }

    private void MenuCopyCurrentTrackLink_Click(object sender, RoutedEventArgs e) => CopyCurrentTrackLink();

    private void CopyCurrentTrackLink()
    {
        if (_track is not { HasTrack: true } track) return;
        var link = string.IsNullOrWhiteSpace(track.PageUrl) ? "https://suno.com" : track.PageUrl;
        try
        {
            System.Windows.Clipboard.SetText(link);
            SetAnimatedText(LogText, "Enlace de la canción copiado al portapapeles.");
            ShowCopySnackbar("Enlace copiado");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo copiar el enlace: {ex.Message}");
        }
    }

    private void ToggleMiniPlayer_Click(object sender, RoutedEventArgs e) => ToggleMiniPlayer();

    private void ToggleMiniPlayer()
    {
        if (_miniPlayer is { IsVisible: true })
        {
            CloseMiniPlayer();
            return;
        }

        _miniPlayer = new MiniPlayerWindow(this);
        CopyThemeToMiniPlayer();
        _miniPlayer.Show();
        _settings.MiniPlayerOpen = true;
        try { SaveSettings(); } catch { }
        RefreshMiniPlayer();
    }

    public void CloseMiniPlayer()
    {
        if (_miniPlayer is null) return;
        _miniPlayer.Close();
        _miniPlayer = null;
        _settings.MiniPlayerOpen = false;
        try { SaveSettings(); } catch { }
    }

    public void CopyCurrentTrackLinkFromMiniPlayer() => CopyCurrentTrackLink();

    public double? MiniPlayerLeft => _settings.MiniPlayerLeft;
    public double? MiniPlayerTop => _settings.MiniPlayerTop;

    public void RememberMiniPlayerPosition(double left, double top)
    {
        _settings.MiniPlayerLeft = left;
        _settings.MiniPlayerTop = top;
        try { SaveSettings(); } catch { }
    }

    public void ShowFromMiniPlayer() => ShowFromTray();

    public void OpenCurrentTrackFromMiniPlayer() => OpenCurrentTrackFromMenu();

    private void CopyThemeToMiniPlayer()
    {
        if (_miniPlayer is null) return;
        foreach (var key in new[] { "AppBackdrop", "PanelFill", "ThemeAccentBrush", "ThemeAccentStrongBrush", "ThemeControlFillBrush", "ProgressFill" })
        {
            if (Resources[key] is { } resource)
                _miniPlayer.Resources[key] = resource;
        }
    }

    private void RefreshMiniPlayer()
    {
        if (_miniPlayer is not { IsVisible: true }) return;
        if (_track is { HasTrack: true } track)
        {
            var elapsed = TimeSpan.FromSeconds(GetElapsedTrackSeconds());
            var progress = track.DurationSeconds > 0
                ? Math.Clamp(elapsed.TotalSeconds / track.DurationSeconds * 100, 0, 100)
                : 0;
            _miniPlayer.UpdateTrack(
                _settings.PrivateMode ? "Modo privado" : track.Title,
                _settings.PrivateMode ? "SunoSync" : track.Artist,
                CoverImage.Source as System.Windows.Media.Imaging.BitmapSource,
                progress,
                FormatPlaybackTime(elapsed),
                _lyricsViewModel.CurrentLine);
            return;
        }

        _miniPlayer.UpdateTrack("Esperando una canción", "SunoSync", null, 0, "00:00", "");
    }

    private void RememberSong(TrackInfo track)
    {
        var fingerprint = $"{track.Title}|{track.Artist}|{track.PageUrl}";
        if (string.Equals(_lastHistoryFingerprint, fingerprint, StringComparison.Ordinal)) return;
        _lastHistoryFingerprint = fingerprint;
        _songHistory.RemoveAll(item => string.Equals($"{item.Title}|{item.Artist}|{item.PageUrl}", fingerprint, StringComparison.Ordinal));
        _songHistory.Insert(0, new SongHistoryItem
        {
            Title = track.Title,
            Artist = track.Artist,
            PageUrl = track.PageUrl,
            CoverUrl = track.CoverUrl,
            Style = track.Style,
            PlayedAt = DateTimeOffset.Now
        });
        if (_songHistory.Count > 80) _songHistory.RemoveRange(80, _songHistory.Count - 80);
        SaveSongHistory();
        RenderSongHistory();
    }

    private void LoadSongHistory()
    {
        try
        {
            var path = SongHistoryPath;
            if (!File.Exists(path)) return;
            var items = JsonSerializer.Deserialize<List<SongHistoryItem>>(File.ReadAllText(path));
            if (items is null) return;
            _songHistory.Clear();
            _songHistory.AddRange(items.Take(80));
        }
        catch
        {
            _songHistory.Clear();
        }
        RenderSongHistory();
    }

    private void SaveSongHistory()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SongHistoryPath)!);
            File.WriteAllText(SongHistoryPath, JsonSerializer.Serialize(_songHistory));
        }
        catch
        {
            // El historial es opcional.
        }
    }

    private void RenderSongHistory()
    {
        if (SongHistoryList is null) return;
        var visible = VisibleSongHistory().ToList();
        SongHistoryList.ItemsSource = null;
        SongHistoryList.ItemsSource = visible;
        SongHistoryEmptyText.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenSongHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string pageUrl })
            OpenTrackUrl(pageUrl);
    }

    private void RememberToast(ToastRequest request)
    {
        _toastHistory.Insert(0, new ToastHistoryItem
        {
            Kind = request.Kind,
            Title = request.Title,
            Body = request.Body,
            At = DateTimeOffset.Now
        });
        if (_toastHistory.Count > 20) _toastHistory.RemoveRange(20, _toastHistory.Count - 20);
        SaveToastHistory();
        RenderToastHistory();
    }

    private void RenderToastHistory()
    {
        if (ToastHistoryList is null) return;
        ToastHistoryList.ItemsSource = null;
        ToastHistoryList.ItemsSource = _toastHistory.ToList();
        ToastHistoryEmptyText.Visibility = _toastHistory.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool AreNotificationsMuted() =>
        (_settings.NotificationsMutedUntil is { } until && until > DateTimeOffset.Now)
        || IsQuietHoursActive();

    private void MuteNotifications_Click(object sender, RoutedEventArgs e) => MuteNotificationsForHalfHour();

    private void MuteNotificationsForHalfHour()
    {
        _settings.NotificationsMutedUntil = DateTimeOffset.Now.AddMinutes(30);
        try { SaveSettings(); } catch { }
        SetAnimatedText(LogText, "Avisos silenciados durante 30 minutos.");
        RefreshMuteButtons();
    }

    private void UnmuteNotifications_Click(object sender, RoutedEventArgs e) => UnmuteNotifications();

    private void UnmuteNotifications()
    {
        _settings.NotificationsMutedUntil = null;
        try { SaveSettings(); } catch { }
        SetAnimatedText(LogText, "Avisos reactivados.");
        RefreshMuteButtons();
    }

    private void RefreshMuteButtons()
    {
        if (UnmuteNotificationsButton is null) return;
        UnmuteNotificationsButton.Visibility = AreNotificationsMuted() ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void RestartBridge_Click(object sender, RoutedEventArgs e)
    {
        if (_developerBridgeRestarting) return;
        _developerBridgeRestarting = true;
        try
        {
            _bridge?.Dispose();
            _bridge = null;
            if (await StartBridgeAsync())
                SetAnimatedText(LogText, "Puente local reiniciado.");
            RefreshSystemStatusUi();
        }
        finally
        {
            _developerBridgeRestarting = false;
        }
    }

    private static Task PauseStartupAsync(int milliseconds) =>
        Task.Delay(SystemParameters.ClientAreaAnimation ? milliseconds : Math.Min(20, milliseconds));

    private ToastRequest WithToastDuration(ToastRequest request)
    {
        var factor = _settings.ToastDuration switch
        {
            "short" => 0.6,
            "long" => 1.6,
            _ => 1.0
        };
        return new ToastRequest
        {
            Kind = request.Kind,
            Eyebrow = request.Eyebrow,
            Title = request.Title,
            Body = request.Body,
            ImageUrl = request.ImageUrl,
            PrimaryText = request.PrimaryText,
            SecondaryText = request.SecondaryText,
            AutoCloseSeconds = Math.Max(3, request.AutoCloseSeconds * factor)
        };
    }

    private void RefreshPresencePreview()
    {
        if (PresencePreviewDetails is null || PresencePreviewState is null) return;
        var templates = new PresenceTemplates
        {
            PlayingDetails = PlayingDetailsTemplateBox.Text,
            PlayingState = PlayingStateTemplateBox.Text,
            PausedDetails = PausedDetailsTemplateBox.Text,
            PausedState = PausedPresenceTextBox.Text
        }.Sanitized();

        if (_track is { HasTrack: true } track)
        {
            PresencePreviewDetails.Text = FormatPresenceTemplate(track.IsPlaying ? templates.PlayingDetails : templates.PausedDetails, track);
            PresencePreviewState.Text = FormatPresenceTemplate(track.IsPlaying ? templates.PlayingState : templates.PausedState, track);
        }
        else
        {
            PresencePreviewDetails.Text = "Pon una canción para ver la primera línea.";
            PresencePreviewState.Text = "La segunda línea aparecerá aquí.";
        }

        if (DiscordHealthText is null) return;
        var appId = ClientIdBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(appId) || appId.Length is < 17 or > 20 || !appId.All(char.IsDigit))
            DiscordHealthText.Text = "El Application ID no es válido. Debe tener entre 17 y 20 dígitos.";
        else if (!_presence.IsConnected)
            DiscordHealthText.Text = "Discord no responde. Abre la app de escritorio y pulsa Probar conexión.";
        else
            DiscordHealthText.Text = "Discord está conectado. Así se verá la presencia con la plantilla actual.";
    }

    private static string FormatPresenceTemplate(string template, TrackInfo track) =>
        template
            .Replace("{artista}", track.Artist, StringComparison.OrdinalIgnoreCase)
            .Replace("{cancion}", track.Title, StringComparison.OrdinalIgnoreCase)
            .Replace("{album}", track.Album, StringComparison.OrdinalIgnoreCase)
            .Replace("{estado}", track.IsPlaying ? "Reproduciendo" : "En pausa", StringComparison.OrdinalIgnoreCase);

    private async void ClearPresence_Click(object sender, RoutedEventArgs e)
    {
        await _presence.ClearPresenceNowAsync();
        SetAnimatedText(LogText, "Presencia de Discord limpiada. Rich Presence sigue activado.");
        RefreshPresencePreview();
    }

    private void RefreshTrafficLight()
    {
        if (SystemTrafficText is null || SystemTrafficDot is null) return;
        // El texto y el color se aplican también en la cabecera al final de este método.
        var extensionMissing = _bridge is null
            || !_lastExtensionReport.HasValue
            || DateTimeOffset.UtcNow - _lastExtensionReport.Value > TimeSpan.FromSeconds(8)
            || !string.IsNullOrWhiteSpace(GetExtensionVersionNotice(_lastExtensionVersion));
        var appId = _settings.DiscordApplicationId.Trim();
        var discordDown = _settings.Enabled && (
            appId.Length is < 17 or > 20 || !appId.All(char.IsDigit) || !_presence.IsConnected);

        if (!extensionMissing && !discordDown)
        {
            SystemTrafficText.Text = "Todo bien";
            SystemTrafficDot.Fill = new SolidColorBrush(MediaColor.FromRgb(115, 224, 176));
        }
        else if (extensionMissing)
        {
            SystemTrafficText.Text = "Falta la extensión";
            SystemTrafficDot.Fill = new SolidColorBrush(MediaColor.FromRgb(201, 169, 96));
        }
        else
        {
            SystemTrafficText.Text = "Discord no responde";
            SystemTrafficDot.Fill = new SolidColorBrush(MediaColor.FromRgb(255, 112, 133));
        }

        if (HeaderTrafficText is not null && HeaderTrafficDot is not null)
        {
            HeaderTrafficText.Text = SystemTrafficText.Text;
            HeaderTrafficDot.Fill = SystemTrafficDot.Fill;
        }
    }

    private void OpenExtensionFolder_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(ExtensionPath)) EnsureExtensionFiles();
        Process.Start(new ProcessStartInfo("explorer.exe", ExtensionPath) { UseShellExecute = true });
    }

    private void OpenBrowserExtensions_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("brave://extensions") { UseShellExecute = true });
        }
        catch
        {
            try { Process.Start(new ProcessStartInfo("chrome://extensions") { UseShellExecute = true }); }
            catch
            {
                Process.Start(new ProcessStartInfo("edge://extensions") { UseShellExecute = true });
            }
        }
    }

    private void RememberError(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {message.Replace('\r', ' ').Replace('\n', ' ').Trim()}";
        _recentErrors.Insert(0, line);
        if (_recentErrors.Count > 8) _recentErrors.RemoveRange(8, _recentErrors.Count - 8);
        SaveErrorLog();
        RenderErrorLog();
    }

    private void LoadErrorLog()
    {
        try
        {
            if (!File.Exists(ErrorLogPath)) return;
            var items = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(ErrorLogPath));
            if (items is null) return;
            _recentErrors.Clear();
            _recentErrors.AddRange(items.Take(8));
        }
        catch
        {
            _recentErrors.Clear();
        }
        RenderErrorLog();
    }

    private void SaveErrorLog()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ErrorLogPath)!);
            File.WriteAllText(ErrorLogPath, JsonSerializer.Serialize(_recentErrors));
        }
        catch { }
    }

    private void RenderErrorLog()
    {
        if (SystemErrorLogText is null) return;
        SystemErrorLogText.Text = _recentErrors.Count == 0
            ? "Sin errores recientes."
            : string.Join(Environment.NewLine, _recentErrors);
    }

    private void CopyErrorLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(SystemErrorLogText.Text);
            SetAnimatedText(LogText, "Registro de errores copiado.");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo copiar el registro: {ex.Message}");
        }
    }

    private void LoadToastHistory()
    {
        try
        {
            if (!File.Exists(ToastHistoryPath)) return;
            var items = JsonSerializer.Deserialize<List<ToastHistoryItem>>(File.ReadAllText(ToastHistoryPath));
            if (items is null) return;
            _toastHistory.Clear();
            _toastHistory.AddRange(items.Take(20));
        }
        catch
        {
            _toastHistory.Clear();
        }
        RenderToastHistory();
    }

    private void SaveToastHistory()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ToastHistoryPath)!);
            File.WriteAllText(ToastHistoryPath, JsonSerializer.Serialize(_toastHistory));
        }
        catch { }
    }

    private void ApplyStartupTheme(MediaColor accent, MediaColor accentStrong)
    {
        if (StartupGlow is not null) StartupGlow.Color = accent;
        if (StartupEyebrow is not null) StartupEyebrow.Foreground = new SolidColorBrush(accentStrong);
    }

    private void RefreshHeaderNowPlaying()
    {
        if (HeaderNowPlayingText is null) return;
        if (_track is { HasTrack: true } track)
        {
            HeaderNowPlayingText.Text = track.Title;
            HeaderNowPlayingMeta.Text = $"{track.Artist} · {(track.IsPlaying ? "Reproduciendo" : "En pausa")}";
            return;
        }

        HeaderNowPlayingText.Text = "Sin canción activa";
        HeaderNowPlayingMeta.Text = "Abre Suno para empezar";
    }

    private void RefreshSourcePicker()
    {
        if (SourcePicker is null) return;
        _loadingSourcePicker = true;
        var sources = _tracksBySource.Keys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToList();
        SourcePicker.ItemsSource = sources;
        SourcePicker.Visibility = sources.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (!string.IsNullOrWhiteSpace(_settings.PreferredSourceId) && sources.Contains(_settings.PreferredSourceId))
            SourcePicker.SelectedItem = _settings.PreferredSourceId;
        else if (sources.Count > 0)
            SourcePicker.SelectedIndex = 0;
        _loadingSourcePicker = false;
    }

    private void SourcePicker_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loadingSourcePicker || SourcePicker.SelectedItem is not string sourceId) return;
        _settings.PreferredSourceId = sourceId;
        try { SaveSettings(); } catch { }
        _ = RefreshSelectedTrackAsync();
    }

    private void CopyFullLyrics_Click(object sender, RoutedEventArgs e) => CopyFullLyrics();

    private void CopyFullLyrics()
    {
        var lyrics = _lyricsViewModel.GetFullLyricsText();
        if (string.IsNullOrWhiteSpace(lyrics))
        {
            ShowCopySnackbar("Todavía no hay letra para copiar");
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(lyrics);
            ShowCopySnackbar("Letra completa copiada");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo copiar la letra: {ex.Message}");
        }
    }

    private void ShowCopySnackbar(string message)
    {
        if (CopySnackbar is null) return;
        CopySnackbarText.Text = message;
        CopySnackbar.Visibility = Visibility.Visible;
        Motion.PlaySnackbarIn(CopySnackbar, CopySnackbarTransform);
        _copySnackbarTimer.Stop();
        _copySnackbarTimer.Start();
    }

    private void ToggleCommandPalette()
    {
        var open = CommandPaletteOverlay.Visibility != Visibility.Visible;
        CommandPaletteOverlay.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        ShortcutsOverlay.Visibility = Visibility.Collapsed;
        if (!open) return;
        CommandPaletteBox.Text = "";
        RefreshCommandPalette();
        CommandPaletteBox.Focus();
    }

    private void ToggleShortcutsOverlay()
    {
        ShortcutsOverlay.Visibility = ShortcutsOverlay.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
        CommandPaletteOverlay.Visibility = Visibility.Collapsed;
    }

    private void RefreshCommandPalette()
    {
        var query = CommandPaletteBox.Text.Trim();
        var items = BuildCommandItems()
            .Where(item => string.IsNullOrWhiteSpace(query)
                || item.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(12)
            .ToList();
        CommandPaletteList.ItemsSource = items;
        if (items.Count > 0) CommandPaletteList.SelectedIndex = 0;
    }

    private IEnumerable<string> BuildCommandItems()
    {
        yield return "Abrir temas";
        yield return "Abrir reproductor";
        yield return "Abrir estado del sistema";
        yield return "Abrir notificaciones";
        yield return "Abrir actualizaciones";
        yield return "Abrir configuración";
        yield return "Abrir Aarideev About";
        yield return "Copiar canción";
        yield return "Copiar enlace";
        yield return "Copiar letra completa";
        yield return "Mini reproductor";
        yield return "Letras a pantalla completa";
        yield return "Letras flotantes";
        yield return "Modo privado";
        foreach (var song in _songHistory.Take(6))
            yield return $"Canción · {song.Title} — {song.Artist}";
    }

    private void RunSelectedCommand()
    {
        if (CommandPaletteList.SelectedItem is not string command) return;
        CommandPaletteOverlay.Visibility = Visibility.Collapsed;
        if (command.StartsWith("Canción · ", StringComparison.Ordinal))
        {
            var song = _songHistory.FirstOrDefault(item => command.Contains(item.Title, StringComparison.Ordinal));
            if (song?.PageUrl is { } url) OpenTrackUrl(url);
            return;
        }

        switch (command)
        {
            case "Abrir temas": OpenMenuScreen(DrawerSection.Themes, toggle: false); break;
            case "Abrir reproductor": OpenMenuScreen(DrawerSection.Player, toggle: false); break;
            case "Abrir estado del sistema": OpenMenuScreen(DrawerSection.System, toggle: false); break;
            case "Abrir notificaciones": OpenMenuScreen(DrawerSection.Notifications, toggle: false); break;
            case "Abrir actualizaciones": OpenMenuScreen(DrawerSection.Updates, toggle: false); break;
            case "Abrir configuración": OpenMenuScreen(DrawerSection.Settings, toggle: false); break;
            case "Abrir Aarideev About": OpenMenuScreen(DrawerSection.About, toggle: false); break;
            case "Copiar canción": CopyCurrentTrackFromMenu(); break;
            case "Copiar enlace": CopyCurrentTrackLink(); break;
            case "Copiar letra completa": CopyFullLyrics(); break;
            case "Mini reproductor": ToggleMiniPlayer(); break;
            case "Letras a pantalla completa": OpenFullscreenLyrics_Click(this, new RoutedEventArgs()); break;
            case "Letras flotantes": ToggleFloatingLyrics_Click(this, new RoutedEventArgs()); break;
            case "Modo privado": TogglePrivateMode(); break;
        }
    }

    private void CommandPaletteBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => RefreshCommandPalette();

    private void CommandPaletteBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            e.Handled = true;
            RunSelectedCommand();
        }
        else if (e.Key == System.Windows.Input.Key.Down && CommandPaletteList.Items.Count > 0)
        {
            e.Handled = true;
            CommandPaletteList.SelectedIndex = Math.Min(CommandPaletteList.Items.Count - 1, CommandPaletteList.SelectedIndex + 1);
        }
        else if (e.Key == System.Windows.Input.Key.Up && CommandPaletteList.Items.Count > 0)
        {
            e.Handled = true;
            CommandPaletteList.SelectedIndex = Math.Max(0, CommandPaletteList.SelectedIndex - 1);
        }
    }

    private void CommandPaletteList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => RunSelectedCommand();

    private void CommandPaletteOverlay_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource == CommandPaletteOverlay)
            CommandPaletteOverlay.Visibility = Visibility.Collapsed;
    }

    private void ShortcutsOverlay_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource == ShortcutsOverlay)
            ShortcutsOverlay.Visibility = Visibility.Collapsed;
    }

    private bool IsQuietHoursActive()
    {
        if (!_settings.QuietHoursEnabled) return false;
        var hour = DateTime.Now.Hour;
        var start = Math.Clamp(_settings.QuietHoursStart, 0, 23);
        var end = Math.Clamp(_settings.QuietHoursEnd, 0, 23);
        return start == end || (start < end ? hour >= start && hour < end : hour >= start || hour < end);
    }

    private static int ParseHour(string? text, int fallback) =>
        int.TryParse(text, out var hour) ? Math.Clamp(hour, 0, 23) : fallback;

    private void ApplyCompactMode()
    {
        if (PlayerPanel is null) return;
        PlayerPanel.Padding = _settings.CompactMode ? new Thickness(18) : new Thickness(28);
        TrackTitle.FontSize = _settings.CompactMode ? 22 : 27;
    }

    private string SongHistoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence", "song-history.json");

    private string ToastHistoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence", "toast-history.json");

    private string ErrorLogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence", "error-log.json");

    private void ToggleMenuScreen_Click(object sender, RoutedEventArgs e)
    {
        if (_menuScreenOpen && !_menuScreenClosing)
        {
            CloseMenuScreen();
            return;
        }
        OpenMenuScreen(DrawerSection.Home);
    }

    private void CloseMenuScreen_Click(object sender, RoutedEventArgs e) => CloseMenuScreen();

    private void MenuNavItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton { Tag: string tag }
            || !Enum.TryParse<DrawerSection>(tag, out var section))
            return;
        OpenMenuScreen(section, toggle: false);
        UpdateMenuNavButtonStates();
    }

    private void MenuHubTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }
            || !Enum.TryParse<DrawerSection>(tag, out var section))
            return;
        OpenMenuScreen(section, toggle: false);
    }

    private void NewProject_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.Projects.Count >= MaximumPrivateProjects)
        {
            System.Windows.MessageBox.Show($"Puedes guardar hasta {MaximumPrivateProjects} proyectos.", "SunoSync · Proyectos", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var editor = CreateProjectEditor();
        if (editor.ShowDialog() != true || editor.Result is not { } project) return;
        var previousProjects = _settings.Projects.ToList();
        _settings.Projects.Add(project);
        SaveProjects(previousProjects);
    }

    private void EditProject_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PrivateProject project }) return;
        var editor = CreateProjectEditor(project);
        if (editor.ShowDialog() != true || editor.Result is not { } updatedProject) return;
        var index = _settings.Projects.FindIndex(item => string.Equals(item.Id, project.Id, StringComparison.Ordinal));
        if (index < 0) return;

        var previousProjects = _settings.Projects.ToList();
        _settings.Projects[index] = updatedProject;
        SaveProjects(previousProjects);
    }

    private void DeleteProject_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PrivateProject project }) return;
        if (System.Windows.MessageBox.Show(
                $"¿Quieres eliminar el proyecto «{project.Name}»? Esta acción no se puede deshacer.",
                "Eliminar proyecto",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var previousProjects = _settings.Projects.ToList();
        _settings.Projects.RemoveAll(item => string.Equals(item.Id, project.Id, StringComparison.Ordinal));
        SaveProjects(previousProjects);
    }

    private void ToggleProjectPin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PrivateProject project }) return;
        var index = _settings.Projects.FindIndex(item => string.Equals(item.Id, project.Id, StringComparison.Ordinal));
        if (index < 0) return;

        var previousProjects = _settings.Projects.ToList();
        var updated = new PrivateProject
        {
            Id = project.Id,
            Name = project.Name,
            Description = project.Description,
            Notes = project.Notes,
            Link = project.Link,
            Status = project.Status,
            IsPinned = !project.IsPinned,
            CreatedAt = project.CreatedAt,
            UpdatedAt = project.UpdatedAt
        };
        _settings.Projects[index] = updated;
        if (!SaveProjects(previousProjects)) return;
        SetAnimatedText(LogText, updated.IsPinned
            ? $"«{project.Name}» queda fijado arriba."
            : $"«{project.Name}» ya no está fijado.");
    }

    private void DuplicateProject_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PrivateProject project }) return;
        if (_settings.Projects.Count >= MaximumPrivateProjects)
        {
            System.Windows.MessageBox.Show($"Puedes guardar hasta {MaximumPrivateProjects} proyectos.", "SunoSync · Proyectos", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        const string suffix = " (copia)";
        var baseName = project.Name.Trim();
        var name = baseName.Length + suffix.Length <= 64
            ? baseName + suffix
            : baseName[..(64 - suffix.Length)].TrimEnd() + suffix;
        var copy = new PrivateProject
        {
            Name = name,
            Description = project.Description,
            Notes = project.Notes,
            Link = project.Link,
            Status = project.Status,
            IsPinned = false
        };
        var previousProjects = _settings.Projects.ToList();
        _settings.Projects.Add(copy);
        if (!SaveProjects(previousProjects)) return;
        SetAnimatedText(LogText, $"Copia creada: «{name}».");
    }

    private void CopyProjectNotes_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PrivateProject project } || string.IsNullOrWhiteSpace(project.Notes)) return;
        try
        {
            System.Windows.Clipboard.SetText(project.Notes);
            SetAnimatedText(LogText, "Notas copiadas al portapapeles.");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"No se pudieron copiar las notas: {ex.Message}", "SunoSync · Proyectos", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ProjectsSearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshProjectsPage();

    private void SelectProjectFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton { Tag: string filter }) return;
        _projectStatusFilter = filter;
        ProjectFilterAll.IsChecked = filter == "Todos";
        ProjectFilterIdea.IsChecked = filter == PrivateProject.IdeaStatus;
        ProjectFilterProgress.IsChecked = filter == PrivateProject.InProgressStatus;
        ProjectFilterReady.IsChecked = filter == PrivateProject.ReadyStatus;
        RefreshProjectsPage();
    }

    private void OpenProjectLink_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PrivateProject project }
            || !TryGetSafeProjectUri(project.Link, out var uri))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"No se pudo abrir el enlace: {ex.Message}", "SunoSync · Proyectos", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static bool TryGetSafeProjectUri(string? link, out Uri uri)
    {
        if (string.IsNullOrWhiteSpace(link)
            || link.Length > 2048
            || !Uri.TryCreate(link, UriKind.Absolute, out var parsedUri)
            || parsedUri is null
            || (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(parsedUri.UserInfo))
        {
            uri = null!;
            return false;
        }

        uri = parsedUri;
        return true;
    }

    private ProjectEditorWindow CreateProjectEditor(PrivateProject? project = null)
    {
        var editor = new ProjectEditorWindow(project) { Owner = this };
        foreach (var resourceKey in new[]
                 {
                     "AppBackdrop", "PrimaryFill", "ThemeAccentBrush", "ThemeAccentStrongBrush",
                     "ThemeControlFillBrush", "CardBorderBrush"
                 })
        {
            if (Resources[resourceKey] is { } resource)
                editor.Resources[resourceKey] = resource;
        }
        return editor;
    }

    private bool SaveProjects(List<PrivateProject> previousProjects)
    {
        try
        {
            SaveSettings();
            SetAnimatedText(LogText, "Proyectos guardados en este equipo.");
            return true;
        }
        catch (Exception ex)
        {
            _settings.Projects = previousProjects;
            System.Windows.MessageBox.Show($"No se pudieron guardar los proyectos: {ex.Message}", "SunoSync · Proyectos", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        finally
        {
            RefreshProjectsPage();
        }
    }

    private void RefreshProjectsPage()
    {
        var projects = _settings.Projects ?? new List<PrivateProject>();
        var count = projects.Count;
        var query = ProjectsSearchBox?.Text.Trim() ?? "";
        var filtered = projects.Where(project => ProjectMatches(project, query, _projectStatusFilter))
            .OrderByDescending(project => project.IsPinned)
            .ThenByDescending(project => project.UpdatedAt)
            .ToList();
        ProjectsCountText.Text = $"{count} {(count == 1 ? "proyecto" : "proyectos")}";
        MenuNavProjectsCount.Text = count.ToString(CultureInfo.InvariantCulture);
        HomeProjectsCountText.Text = count == 0 ? "Aún no tienes proyectos" : $"{count} {(count == 1 ? "proyecto guardado" : "proyectos guardados")}";
        var showingEmpty = filtered.Count == 0;
        ProjectsEmptyState.Visibility = showingEmpty ? Visibility.Visible : Visibility.Collapsed;
        if (showingEmpty && count > 0)
        {
            ProjectsEmptyTitle.Text = "Ningún proyecto coincide";
            ProjectsEmptyBody.Text = "Prueba con otra búsqueda o vuelve a Todos.";
        }
        else if (showingEmpty)
        {
            ProjectsEmptyTitle.Text = "Todavía no hay proyectos";
            ProjectsEmptyBody.Text = "Crea uno para empezar a ordenar tus ideas, notas y enlaces.";
        }
        ProjectsItemsList.ItemsSource = filtered;
    }

    private static bool ProjectMatches(PrivateProject project, string query, string statusFilter)
    {
        if (statusFilter is PrivateProject.IdeaStatus or PrivateProject.InProgressStatus or PrivateProject.ReadyStatus
            && !string.Equals(project.Status, statusFilter, StringComparison.Ordinal))
            return false;
        if (query.Length == 0) return true;
        return project.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || project.Description.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || project.Notes.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || project.Link.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || project.Status.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void SelectToolTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton { Tag: string tab }) return;
        ToolTextTab.IsChecked = tab == "Text";
        ToolQrTab.IsChecked = tab == "Qr";
        ToolCodeTab.IsChecked = tab == "Code";
        ToolTextPanel.Visibility = tab == "Text" ? Visibility.Visible : Visibility.Collapsed;
        ToolQrPanel.Visibility = tab == "Qr" ? Visibility.Visible : Visibility.Collapsed;
        ToolCodePanel.Visibility = tab == "Code" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToolInputText_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ToolTextStats is null) return;
        ToolTextStats.Text = DescribeTextCounts(ToolInputText.Text);
    }

    private void ConvertText_Click(object sender, RoutedEventArgs e)
    {
        var input = ToolInputText.Text;
        var operation = (TextOperationBox.SelectedItem as ComboBoxItem)?.Content?.ToString();
        if (operation is "Formatear JSON" or "Codificar Base64" or "Decodificar Base64" or "Hash SHA-256"
            && input.Length == 0)
        {
            ToolOutputText.Clear();
            ToolTextStatus.Text = "Escribe o pega texto antes de convertir.";
            return;
        }

        try
        {
            ToolOutputText.Text = operation switch
            {
                "MAYÚSCULAS" => input.ToUpperInvariant(),
                "minúsculas" => input.ToLowerInvariant(),
                "Tipo título" => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(input.ToLower(CultureInfo.CurrentCulture)),
                "Limpiar espacios" => string.Join(Environment.NewLine, input.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
                    .Select(line => string.Join(" ", line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))),
                "Ordenar líneas" => string.Join(Environment.NewLine, input.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
                    .OrderBy(line => line, StringComparer.CurrentCultureIgnoreCase)),
                "Convertir a slug" => CreateSlug(input),
                "Formatear JSON" => FormatJson(input),
                "Codificar Base64" => Convert.ToBase64String(Encoding.UTF8.GetBytes(input)),
                "Decodificar Base64" => DecodeBase64Text(input),
                "Contar texto" => DescribeTextCounts(input).Replace(" · ", Environment.NewLine, StringComparison.Ordinal),
                "Hash SHA-256" => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant(),
                _ => input
            };
            ToolTextStatus.Text = "Listo. Este resultado no sale de la aplicación.";
        }
        catch (JsonException)
        {
            ToolOutputText.Clear();
            ToolTextStatus.Text = "Ese texto no es JSON válido.";
        }
        catch (FormatException)
        {
            ToolOutputText.Clear();
            ToolTextStatus.Text = "Ese texto no es Base64 válido.";
        }
    }

    private static string FormatJson(string input)
    {
        using var document = JsonDocument.Parse(input);
        return JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string DecodeBase64Text(string input)
    {
        var compact = new string(input.Where(character => !char.IsWhiteSpace(character)).ToArray());
        return Encoding.UTF8.GetString(Convert.FromBase64String(compact));
    }

    private static string DescribeTextCounts(string input)
    {
        var characters = input.Length;
        var withoutSpaces = input.Count(character => !char.IsWhiteSpace(character));
        var words = input.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var lines = input.Length == 0 ? 0 : input.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Length;
        return $"{characters} caracteres · {withoutSpaces} sin espacios · {words} palabras · {lines} líneas";
    }

    private static string CreateSlug(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(normalized.Length);
        var separatorPending = false;
        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(character))
            {
                if (separatorPending && result.Length > 0) result.Append('-');
                result.Append(char.ToLowerInvariant(character));
                separatorPending = false;
            }
            else
            {
                separatorPending = result.Length > 0;
            }
        }
        return result.ToString();
    }

    private void CopyToolOutput_Click(object sender, RoutedEventArgs e) => CopyToolText(ToolOutputText.Text, "Resultado copiado.");

    private void CopyGeneratedCode_Click(object sender, RoutedEventArgs e) => CopyToolText(GeneratedCodeText.Text, "Código copiado.");

    private void CopyToolText(string text, string successMessage)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            System.Windows.Clipboard.SetText(text);
            SetAnimatedText(LogText, successMessage);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"No se pudo copiar el texto: {ex.Message}", "Caja de herramientas", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CodeTemplateBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CustomCodeTemplatePanel is not null && CodeTemplateBox is not null)
            CustomCodeTemplatePanel.Visibility = CodeTemplateBox.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void GenerateCode_Click(object sender, RoutedEventArgs e)
    {
        var language = CodeLanguageBox.Text.Trim();
        if (language.Length == 0)
        {
            CodeGeneratorStatusText.Text = "Escribe el lenguaje para generar la plantilla.";
            return;
        }

        var name = MakeCodeIdentifier(CodeNameBox.Text);
        var functionName = char.ToLowerInvariant(name[0]) + name[1..];
        var templateIndex = CodeTemplateBox.SelectedIndex;
        string? generated;
        if (templateIndex == 3)
        {
            var customTemplate = CustomCodeTemplateBox.Text;
            generated = string.IsNullOrWhiteSpace(customTemplate)
                ? null
                : customTemplate.Replace("{name}", name, StringComparison.Ordinal)
                    .Replace("{language}", language, StringComparison.Ordinal)
                    .Replace("{function}", functionName, StringComparison.Ordinal);
        }
        else
        {
            generated = CreateCodeTemplate(language, templateIndex, name, functionName);
        }

        if (generated is null)
        {
            GeneratedCodeText.Clear();
            CodeGeneratorStatusText.Text = "Para este lenguaje, elige «Personalizada» y escribe tu estructura con {name}, {language} y {function}.";
            return;
        }

        GeneratedCodeText.Text = generated;
        CodeGeneratorStatusText.Text = "Plantilla lista para editar o copiar; no se ejecuta ni se envía.";
    }

    private static string MakeCodeIdentifier(string? value)
    {
        var identifier = new string((value ?? "").Trim().Where(character => char.IsLetterOrDigit(character) || character == '_').ToArray());
        if (identifier.Length == 0) return "MyProject";
        return char.IsDigit(identifier[0]) ? "_" + identifier : identifier;
    }

    private static string? CreateCodeTemplate(string language, int template, string name, string functionName)
    {
        var normalized = language.Trim().ToLowerInvariant().Replace(" ", "", StringComparison.Ordinal);
        return normalized switch
        {
            "c#" or "csharp" => template switch
            {
                1 => $"static string {functionName}(string name) => $\"Hello, {{name}}!\";",
                2 => $"public sealed class {name}\n{{\n}}",
                _ => $"using System;\n\ninternal static class {name}\n{{\n    private static void Main()\n    {{\n        Console.WriteLine(\"Hello, world!\");\n    }}\n}}"
            },
            "javascript" or "js" or "typescript" or "ts" => template switch
            {
                1 => $"function {functionName}(name) {{\n  return `Hello, ${{name}}!`;\n}}",
                2 => $"class {name} {{\n}}",
                _ => $"function main() {{\n  console.log(\"Hello, world!\");\n}}\n\nmain();"
            },
            "python" or "py" => template switch
            {
                1 => $"def {functionName}(name: str) -> str:\n    return f\"Hello, {{name}}!\"",
                2 => $"class {name}:\n    pass",
                _ => $"def main():\n    print(\"Hello, world!\")\n\nif __name__ == \"__main__\":\n    main()"
            },
            "java" => template switch
            {
                1 => $"static String {functionName}(String name) {{\n    return \"Hello, \" + name + \"!\";\n}}",
                2 => $"public class {name} {{\n}}",
                _ => $"public class {name} {{\n    public static void main(String[] args) {{\n        System.out.println(\"Hello, world!\");\n    }}\n}}"
            },
            "go" or "golang" => template switch
            {
                1 => $"func {functionName}(name string) string {{\n    return \"Hello, \" + name + \"!\"\n}}",
                2 => $"type {name} struct {{\n}}",
                _ => $"package main\n\nimport \"fmt\"\n\nfunc main() {{\n    fmt.Println(\"Hello, world!\")\n}}"
            },
            "rust" or "rs" => template switch
            {
                1 => $"fn {functionName}(name: &str) -> String {{\n    format!(\"Hello, {{}}!\", name)\n}}",
                2 => $"struct {name} {{\n}}",
                _ => "fn main() {\n    println!(\"Hello, world!\");\n}"
            },
            "c++" or "cpp" => template switch
            {
                1 => $"std::string {functionName}(const std::string& name) {{\n    return \"Hello, \" + name + \"!\";\n}}",
                2 => $"class {name} {{\n}};",
                _ => "#include <iostream>\n\nint main() {\n    std::cout << \"Hello, world!\" << std::endl;\n    return 0;\n}"
            },
            "html" => template switch
            {
                1 => "<script>\n  function greet(name) {\n    return `Hello, ${name}!`;\n  }\n</script>",
                2 => $"<section class=\"{name}\">\n  <!-- Content -->\n</section>",
                _ => "<!doctype html>\n<html lang=\"en\">\n<head>\n  <meta charset=\"utf-8\">\n  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n  <title>New page</title>\n</head>\n<body>\n</body>\n</html>"
            },
            "css" => template switch
            {
                1 => $"@mixin {functionName} {{\n  /* styles */\n}}",
                2 => $".{name.ToLowerInvariant()} {{\n  /* styles */\n}}",
                _ => "/* Styles */\n:root {\n  color-scheme: light dark;\n}\n\nbody {\n  margin: 0;\n}"
            },
            "sql" => template switch
            {
                1 => $"CREATE FUNCTION {functionName}()\nRETURNS TEXT\nLANGUAGE SQL\nAS $$\n    SELECT 'Hello, world!';\n$$;",
                2 => $"CREATE TABLE {name} (\n    id INTEGER PRIMARY KEY\n);",
                _ => "SELECT 'Hello, world!' AS message;"
            },
            "powershell" or "ps" => template switch
            {
                1 => $"function {functionName} {{\n    param([string]$Name)\n    \"Hello, $Name!\"\n}}",
                2 => $"class {name} {{\n}}",
                _ => "Write-Output 'Hello, world!'"
            },
            "bash" or "shell" => template switch
            {
                1 => $"{functionName}() {{\n  printf 'Hello, %s!\\n' \"$1\"\n}}",
                2 => $"# {name}\n",
                _ => "#!/usr/bin/env bash\nset -euo pipefail\n\nprintf '%s\\n' 'Hello, world!'"
            },
            _ => null
        };
    }

    private void GenerateQr_Click(object sender, RoutedEventArgs e)
    {
        var payload = QrInputText.Text.Trim();
        if (payload.Length == 0)
        {
            QrStatusText.Text = "Escribe algo para generar el código QR.";
            SaveQrButton.IsEnabled = false;
            CopyQrButton.IsEnabled = false;
            return;
        }

        try
        {
            var accent = FindResource("ThemeAccentBrush") is SolidColorBrush accentBrush
                ? accentBrush.Color
                : MediaColor.FromRgb(209, 120, 160);
            var accentStrong = FindResource("ThemeAccentStrongBrush") is SolidColorBrush strongBrush
                ? strongBrush.Color
                : MediaColor.FromRgb(244, 167, 196);
            _generatedQrBytes = QrArtRenderer.RenderPng(payload, accent, accentStrong);
            using var stream = new MemoryStream(_generatedQrBytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            QrPreviewImage.Source = image;
            SaveQrButton.IsEnabled = true;
            CopyQrButton.IsEnabled = true;
            QrThemeCaption.Text = string.IsNullOrWhiteSpace(CurrentThemeText.Text)
                ? "Marco del tema actual"
                : $"Marco · {CurrentThemeText.Text}";
            QrStatusText.Text = "QR generado con el estilo de SunoSync. Puedes guardarlo o copiarlo.";
        }
        catch (Exception ex)
        {
            _generatedQrBytes = null;
            QrPreviewImage.Source = null;
            SaveQrButton.IsEnabled = false;
            CopyQrButton.IsEnabled = false;
            QrStatusText.Text = $"No se pudo generar el QR: {ex.Message}";
        }
    }

    private void SaveQr_Click(object sender, RoutedEventArgs e)
    {
        if (_generatedQrBytes is null) return;
        var dialog = new SaveFileDialog
        {
            Title = "Guardar código QR",
            FileName = "SunoSync-QR.png",
            DefaultExt = ".png",
            Filter = "Imagen PNG (*.png)|*.png"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllBytes(dialog.FileName, _generatedQrBytes);
            QrStatusText.Text = $"QR guardado: {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"No se pudo guardar el QR: {ex.Message}", "Caja de herramientas", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CopyQr_Click(object sender, RoutedEventArgs e)
    {
        if (_generatedQrBytes is null || QrPreviewImage.Source is not BitmapSource image) return;
        try
        {
            System.Windows.Clipboard.SetImage(image);
            QrStatusText.Text = "QR copiado al portapapeles.";
        }
        catch (Exception ex)
        {
            QrStatusText.Text = $"No se pudo copiar el QR: {ex.Message}";
        }
    }

    private Point GetMenuGearCenter()
    {
        var gearCenter = new Point(MenuGearButton.ActualWidth / 2, MenuGearButton.ActualHeight / 2);
        if (MenuGearButton.ActualWidth <= 0 || MenuGearButton.ActualHeight <= 0)
            gearCenter = new Point(27, 27);
        try
        {
            if (PresentationSource.FromVisual(MenuGearButton) is not null
                && PresentationSource.FromVisual(MenuScreen) is not null)
                return MenuGearButton.TranslatePoint(gearCenter, MenuScreen);
        }
        catch
        {
        }
        return new Point(Math.Max(0, MenuScreen.ActualWidth - 56), Math.Max(0, MenuScreen.ActualHeight / 2));
    }

    private static double GetMenuRevealRadius(Point center, double width, double height)
    {
        var dx = Math.Max(center.X, Math.Max(0, width - center.X));
        var dy = Math.Max(center.Y, Math.Max(0, height - center.Y));
        return Math.Sqrt(dx * dx + dy * dy) + 28;
    }

    private void OpenMenuScreen(DrawerSection section, bool toggle = false)
    {
        if (section == DrawerSection.Developer && !IsExclusiveDeveloper) return;

        if (_menuScreenOpen && !_menuScreenClosing)
        {
            if (_activeDrawerSection == section)
            {
                if (toggle) CloseMenuScreen();
                return;
            }
            var previous = _activeDrawerSection;
            SetMenuSection(section);
            AnimateMenuPageTransition(previous, section);
            return;
        }

        var reversingClose = _menuScreenClosing;
        var generation = ++_menuMotionGeneration;
        _activeDrawerSection = section;
        SetMenuSection(section);
        _menuScreenOpen = true;
        _menuScreenClosing = false;
        _menuScreenAnimating = true;
        MenuScreen.Visibility = Visibility.Visible;
        MenuScreen.IsHitTestVisible = true;
        MenuGearButton.IsEnabled = true;
        MenuGearButton.ToolTip = "Cerrar centro de menús";

        MenuScreen.UpdateLayout();
        var width = MenuScreen.ActualWidth;
        var height = MenuScreen.ActualHeight;
        var gearCenter = GetMenuGearCenter();
        var fullRadius = GetMenuRevealRadius(gearCenter, width, height);

        var clip = MenuScreenRevealClip;
        var startRadiusX = reversingClose ? Math.Max(0, clip.RadiusX) : 0;
        var startRadiusY = reversingClose ? Math.Max(0, clip.RadiusY) : 0;
        var startOpacity = reversingClose ? MenuScreenContent.Opacity : 0;
        var startX = reversingClose ? MenuScreenContentTransform.X : 18;
        var startAngle = reversingClose ? MenuGearIconRotation.Angle : 0;
        clip.BeginAnimation(EllipseGeometry.CenterProperty, null);
        clip.BeginAnimation(EllipseGeometry.RadiusXProperty, null);
        clip.BeginAnimation(EllipseGeometry.RadiusYProperty, null);
        clip.Center = gearCenter;
        clip.RadiusX = startRadiusX;
        clip.RadiusY = startRadiusY;

        MenuScreenContent.BeginAnimation(OpacityProperty, null);
        MenuScreenContent.Opacity = 1;
        MenuScreenContentTransform.BeginAnimation(TranslateTransform.XProperty, null);
        MenuScreenContentTransform.X = 0;
        MenuGearIconRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        MenuGearIconRotation.Angle = 90;

        void CompleteOpen()
        {
            if (generation != _menuMotionGeneration || _menuScreenClosing) return;
            clip.BeginAnimation(EllipseGeometry.CenterProperty, null);
            clip.BeginAnimation(EllipseGeometry.RadiusXProperty, null);
            clip.BeginAnimation(EllipseGeometry.RadiusYProperty, null);
            clip.Center = gearCenter;
            clip.RadiusX = Math.Max(width * 1.6, fullRadius);
            clip.RadiusY = Math.Max(height * 1.6, fullRadius);
            MenuScreenContent.BeginAnimation(OpacityProperty, null);
            MenuScreenContent.Opacity = 1;
            MenuScreenContentTransform.BeginAnimation(TranslateTransform.XProperty, null);
            MenuScreenContentTransform.X = 0;
            MenuGearIconRotation.BeginAnimation(RotateTransform.AngleProperty, null);
            MenuGearIconRotation.Angle = 90;
            MenuScreen.IsHitTestVisible = true;
            MenuGearButton.IsEnabled = true;
            _menuScreenAnimating = false;
            UpdateMenuNavButtonStates();
        }

        if (!SystemParameters.ClientAreaAnimation)
        {
            CompleteOpen();
            return;
        }

        var revealDuration = TimeSpan.FromMilliseconds(260);
        var revealX = new DoubleAnimation(startRadiusX, fullRadius, revealDuration) { EasingFunction = Motion.EaseOut };
        revealX.Completed += (_, _) => CompleteOpen();
        clip.BeginAnimation(EllipseGeometry.RadiusXProperty, revealX, HandoffBehavior.SnapshotAndReplace);
        clip.BeginAnimation(EllipseGeometry.RadiusYProperty,
            new DoubleAnimation(startRadiusY, fullRadius, revealDuration) { EasingFunction = Motion.EaseOut },
            HandoffBehavior.SnapshotAndReplace);

        MenuScreenContent.BeginAnimation(OpacityProperty,
            new DoubleAnimation(startOpacity, 1, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = Motion.EaseOut
            });
        MenuScreenContentTransform.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(startX, 0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = Motion.EaseOut
            });
        MenuGearIconRotation.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(startAngle, 90, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = Motion.EaseOut
            });
        MenuGearHalo.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.24, 0.6, TimeSpan.FromMilliseconds(300))
            {
                AutoReverse = true,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            });
    }

    private void CloseMenuScreen()
    {
        if (!_menuScreenOpen || _menuScreenClosing) return;
        var generation = ++_menuMotionGeneration;
        _menuScreenClosing = true;
        _menuScreenAnimating = true;
        MenuScreen.IsHitTestVisible = false;
        MenuGearButton.IsEnabled = true;
        MenuGearButton.ToolTip = "Abrir centro de menús";

        var width = MenuScreen.ActualWidth;
        var height = MenuScreen.ActualHeight;
        var gearCenter = GetMenuGearCenter();
        var fullRadius = GetMenuRevealRadius(gearCenter, width, height);

        void CompleteClose()
        {
            if (generation != _menuMotionGeneration) return;
            MenuScreenRevealClip.BeginAnimation(EllipseGeometry.CenterProperty, null);
            MenuScreenRevealClip.BeginAnimation(EllipseGeometry.RadiusXProperty, null);
            MenuScreenRevealClip.BeginAnimation(EllipseGeometry.RadiusYProperty, null);
            MenuScreenRevealClip.Center = gearCenter;
            MenuScreenRevealClip.RadiusX = 0;
            MenuScreenRevealClip.RadiusY = 0;
            MenuScreenContent.BeginAnimation(OpacityProperty, null);
            MenuScreenContent.Opacity = 0;
            MenuScreenContentTransform.BeginAnimation(TranslateTransform.XProperty, null);
            MenuScreenContentTransform.X = 16;
            MenuGearIconRotation.BeginAnimation(RotateTransform.AngleProperty, null);
            MenuGearIconRotation.Angle = 0;
            MenuGearHalo.BeginAnimation(OpacityProperty, null);
            MenuGearHalo.Opacity = 0.24;
            MenuScreen.Visibility = Visibility.Collapsed;
            MenuScreen.IsHitTestVisible = false;
            MenuGearButton.IsEnabled = true;
            _menuScreenOpen = false;
            _menuScreenAnimating = false;
            _menuScreenClosing = false;
            UpdateMenuNavButtonStates();
        }

        if (!SystemParameters.ClientAreaAnimation)
        {
            CompleteClose();
            return;
        }

        var startRadiusX = MenuScreenRevealClip.RadiusX;
        var startRadiusY = MenuScreenRevealClip.RadiusY;
        if (double.IsNaN(startRadiusX) || startRadiusX < 1) startRadiusX = fullRadius;
        if (double.IsNaN(startRadiusY) || startRadiusY < 1) startRadiusY = fullRadius;
        var duration = TimeSpan.FromMilliseconds(180);
        var ease = Motion.EaseOut;
        var concealX = new DoubleAnimation(startRadiusX, 0, duration) { EasingFunction = ease };
        concealX.Completed += (_, _) => CompleteClose();
        MenuScreenRevealClip.BeginAnimation(EllipseGeometry.RadiusXProperty, concealX, HandoffBehavior.SnapshotAndReplace);
        MenuScreenRevealClip.BeginAnimation(EllipseGeometry.RadiusYProperty,
            new DoubleAnimation(startRadiusY, 0, duration) { EasingFunction = ease },
            HandoffBehavior.SnapshotAndReplace);
        MenuScreenContent.BeginAnimation(OpacityProperty,
            new DoubleAnimation(MenuScreenContent.Opacity, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
        MenuScreenContentTransform.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(MenuScreenContentTransform.X, 12, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        MenuGearIconRotation.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(MenuGearIconRotation.Angle, 0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = Motion.EaseOut
            });
        MenuGearHalo.BeginAnimation(OpacityProperty,
            new DoubleAnimation(MenuGearHalo.Opacity, 0.24, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
    }

    private void SetMenuSection(DrawerSection section)
    {
        _activeDrawerSection = section;
        var isHome = section == DrawerSection.Home;
        var isSettings = section == DrawerSection.Settings;
        MenuHomePanel.Visibility = isHome ? Visibility.Visible : Visibility.Collapsed;
        SideRail.Visibility = isSettings ? Visibility.Visible : Visibility.Collapsed;
        MenuRail.Visibility = !isHome && !isSettings ? Visibility.Visible : Visibility.Collapsed;
        ThemesMenuPage.Visibility = section == DrawerSection.Themes ? Visibility.Visible : Visibility.Collapsed;
        PlayerMenuPage.Visibility = section == DrawerSection.Player ? Visibility.Visible : Visibility.Collapsed;
        SystemMenuPage.Visibility = section == DrawerSection.System ? Visibility.Visible : Visibility.Collapsed;
        UpdatesMenuPage.Visibility = section == DrawerSection.Updates ? Visibility.Visible : Visibility.Collapsed;
        NotificationsMenuPage.Visibility = section == DrawerSection.Notifications ? Visibility.Visible : Visibility.Collapsed;
        FunctionsMenuPage.Visibility = section == DrawerSection.Functions ? Visibility.Visible : Visibility.Collapsed;
        AarideevAboutMenuPage.Visibility = section == DrawerSection.About ? Visibility.Visible : Visibility.Collapsed;
        DeveloperMenuPage.Visibility = section == DrawerSection.Developer ? Visibility.Visible : Visibility.Collapsed;
        ProjectsMenuPage.Visibility = section == DrawerSection.Projects ? Visibility.Visible : Visibility.Collapsed;
        ToolsMenuPage.Visibility = section == DrawerSection.Tools ? Visibility.Visible : Visibility.Collapsed;

        var (title, eyebrow, subtitle, iconKey, codeIcon) = section switch
        {
            DrawerSection.Home => ("Centro de menús", "SUNOSYNC  /  MENÚS", "Todos los menús de SunoSync.", "IconSparkles", false),
            DrawerSection.Themes => ("Temas", "SUNOSYNC  /  APARIENCIA", "Elige la paleta y la atmósfera de la app.", "IconPalette", false),
            DrawerSection.Player => ("Reproductor", "TU ESCUCHA  /  ATAJOS", "Pista actual, Suno y navegación rápida.", "IconMusicNote", false),
            DrawerSection.System => ("Estado del sistema", "SISTEMA  /  CONEXIONES", "Conexiones, sesión, letras y diagnóstico.", "IconWaveform", false),
            DrawerSection.Updates => ("Actualizaciones", "SUNOSYNC  /  VERSIONES", "Descargas verificadas y novedades.", "IconUpdate", false),
            DrawerSection.Notifications => ("Notificaciones", "SUNO  /  AVISOS", "Solo las canciones nuevas detectadas.", "IconBell", false),
            DrawerSection.Functions => ("Más funciones", "SUNOSYNC  /  ATAJOS", "Accesos útiles y herramientas rápidas.", "IconGrid", false),
            DrawerSection.About => ("Aarideev About", "AARIDEEV  /  PROYECTOS", "Repositorios, versiones y canciones del perfil.", "IconAarideev", false),
            DrawerSection.Developer => ("Ari Dev Tools", "ARI DEVELOPER  /  PRIVADO", "Herramientas exclusivas de desarrollador.", "IconTerminal", true),
            DrawerSection.Projects => ("Proyectos", "MI ESPACIO PRIVADO", "Busca, ordena y fija tus ideas en este equipo.", "IconFolder", false),
            DrawerSection.Tools => ("Caja de herramientas", "MI ESPACIO PRIVADO", "Texto, JSON, hash, códigos QR y plantillas de código.", "IconGrid", false),
            _ => ("Configuración", "PERSONALIZA TU PRESENCIA", "Discord, notificaciones y plantillas.", "IconSettings", false)
        };

        MenuDrawerTitle.Text = title;
        MenuDrawerEyebrow.Text = eyebrow;
        MenuDrawerSubtitle.Text = subtitle;
        MenuDrawerIcon.Visibility = codeIcon ? Visibility.Collapsed : Visibility.Visible;
        MenuDrawerAboutIcon.Visibility = (!codeIcon && section == DrawerSection.About) ? Visibility.Visible : Visibility.Collapsed;
        MenuDrawerCodeIcon.Visibility = codeIcon ? Visibility.Visible : Visibility.Collapsed;
        if (!codeIcon)
        {
            MenuDrawerIcon.Data = (Geometry)FindResource(iconKey);
            MenuDrawerIcon.Visibility = section == DrawerSection.About ? Visibility.Collapsed : Visibility.Visible;
        }
        if (section == DrawerSection.About) _ = LoadAarideevRepositoriesAsync();
        if (section == DrawerSection.Notifications)
        {
            RenderCachedSunoNotifications();
            RenderToastHistory();
        }
        if (section == DrawerSection.Player) RenderSongHistory();
        if (section == DrawerSection.System) RefreshSystemStatusUi();
        if (section == DrawerSection.Developer) RefreshDeveloperStatus();
        if (section == DrawerSection.Projects) RefreshProjectsPage();
        if (section == DrawerSection.Themes)
        {
            MenuThemePicker.Configure(_settings.Theme, IsExclusiveDeveloper);
            RefreshThemeLabels();
        }
        UpdateMenuNavButtonStates();
    }

    private void AnimateMenuPageTransition(DrawerSection from, DrawerSection to)
    {
        ResetMenuContentMotion(MenuHomePanel);
        ResetMenuContentMotion(SideRail);
        ResetMenuContentMotion(MenuRail);

        var content = to switch
        {
            DrawerSection.Home => (FrameworkElement)MenuHomePanel,
            DrawerSection.Settings => SideRail,
            _ => MenuRail
        };
        var direction = MenuSectionOrder(to) >= MenuSectionOrder(from) ? 1 : -1;
        Motion.PlayMenuPage(content, direction * 22);
        UpdateMenuNavButtonStates();
    }

    private static void ResetMenuContentMotion(FrameworkElement content)
    {
        content.BeginAnimation(OpacityProperty, null);
        content.Opacity = 1;
        if (content.RenderTransform is TranslateTransform transform)
        {
            transform.BeginAnimation(TranslateTransform.XProperty, null);
            transform.X = 0;
        }
    }

    private static int MenuSectionOrder(DrawerSection section) => section switch
    {
        DrawerSection.Home => 0,
        DrawerSection.Settings => 1,
        DrawerSection.Themes => 2,
        DrawerSection.Player => 3,
        DrawerSection.System => 4,
        DrawerSection.Updates => 5,
        DrawerSection.Notifications => 6,
        DrawerSection.Functions => 7,
        DrawerSection.About => 8,
        DrawerSection.Developer => 9,
        DrawerSection.Projects => 10,
        DrawerSection.Tools => 11,
        _ => 0
    };

    private void UpdateMenuNavButtonStates()
    {
        if (MenuNavHome is null) return;
        MenuNavHome.IsChecked = _activeDrawerSection == DrawerSection.Home;
        MenuNavSettings.IsChecked = _activeDrawerSection == DrawerSection.Settings;
        MenuNavThemes.IsChecked = _activeDrawerSection == DrawerSection.Themes;
        MenuNavPlayer.IsChecked = _activeDrawerSection == DrawerSection.Player;
        MenuNavSystem.IsChecked = _activeDrawerSection == DrawerSection.System;
        MenuNavUpdates.IsChecked = _activeDrawerSection == DrawerSection.Updates;
        MenuNavNotifications.IsChecked = _activeDrawerSection == DrawerSection.Notifications;
        MenuNavFunctions.IsChecked = _activeDrawerSection == DrawerSection.Functions;
        MenuNavAbout.IsChecked = _activeDrawerSection == DrawerSection.About;
        MenuNavDeveloper.IsChecked = _activeDrawerSection == DrawerSection.Developer;
        MenuNavProjects.IsChecked = _activeDrawerSection == DrawerSection.Projects;
        MenuNavTools.IsChecked = _activeDrawerSection == DrawerSection.Tools;
        if (!_menuScreenAnimating)
            MenuGearButton.ToolTip = _menuScreenOpen ? "Cerrar centro de menús" : "Abrir centro de menús";
    }

    private void OpenSettingsMenu_Click(object sender, RoutedEventArgs e) =>
        OpenMenuScreen(DrawerSection.Themes, toggle: false);

    private void MenuThemePicker_ThemeSelected(object? sender, string theme)
    {
        ApplyThemeChoice(theme);
        RefreshThemeLabels();
    }

    private void RefreshThemeLabels()
    {
        var label = ThemePicker.DisplayName(_settings.Theme);
        if (CurrentThemeText is not null) CurrentThemeText.Text = label;
        if (ThemesCurrentText is not null) ThemesCurrentText.Text = "Tema actual: " + label;
    }

    private static string FormatPlaybackTime(TimeSpan value) =>
        value.TotalHours >= 1
            ? $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}"
            : value.ToString(@"mm\:ss");

    private async Task<UpdateCheckResult> CheckAndDownloadWithRetryAsync(
        Version currentVersion,
        CancellationToken cancellationToken,
        IProgress<UpdateDownloadProgress> progress)
    {
        Exception? lastError = null;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                return await _updateService.CheckAndDownloadAsync(currentVersion, cancellationToken, progress);
            }
            catch (Exception ex) when (attempt < 3 && IsTransientUpdateError(ex) && !cancellationToken.IsCancellationRequested)
            {
                lastError = ex;
                await Task.Delay(TimeSpan.FromMilliseconds(700 * attempt), cancellationToken);
            }
        }

        throw lastError ?? new InvalidOperationException("No se pudo comprobar la actualización.");
    }

    private static bool IsTransientUpdateError(Exception ex) =>
        ex is HttpRequestException or IOException or TaskCanceledException;

    private void OpenChangelogs_Click(object sender, RoutedEventArgs e) => OpenChangelogs();

    private void OpenChangelogs(bool privateDeveloperAccess = false)
    {
        if (!_settings.DeveloperModeEnabled && !(privateDeveloperAccess && IsExclusiveDeveloper)) return;
        var window = new ChangelogWindow { Owner = this };
        window.ShowDialog();
    }

    private void OpenExtensionPage_Click(object sender, RoutedEventArgs e) => OpenExtensionPage();

    private void CopyDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var appVersion = GetCurrentAppVersionText();
            var lastReportAge = _lastExtensionReport.HasValue
                ? $"hace {Math.Max(0, (int)(DateTimeOffset.UtcNow - _lastExtensionReport.Value).TotalSeconds)} s"
                : "nunca";
            var playerState = _track is null ? "sin pista" : _track.IsPlaying ? "reproduciendo" : "en pausa";
            var extensionVersion = string.IsNullOrWhiteSpace(_lastExtensionVersion)
                ? "sin señal"
                : _lastExtensionVersion;
            var versionNotice = GetExtensionVersionNotice(
                _lastExtensionVersion,
                _lastExtensionSource?.Equals("suno", StringComparison.OrdinalIgnoreCase) == true)
                ?? "versiones compatibles";
            var report = string.Join(Environment.NewLine,
                "Diagnóstico de SunoSync",
                $"Aplicación: {appVersion}",
                $"Extensión: {extensionVersion}",
                $"Compatibilidad: {versionNotice}",
                $"Puente local: {(_bridge is null ? "no activo" : "activo en 127.0.0.1:47831")}",
                $"Último reporte del navegador: {lastReportAge}",
                $"Reproductor: {playerState}",
                $"Media Session: {_track?.MediaSessionState ?? "sin datos"}",
                $"Audio/vídeo/reproduciendo: {_track?.AudioElementCount ?? 0}/{_track?.VideoElementCount ?? 0}/{_track?.PlayingMediaCount ?? 0}",
                $"Diagnóstico del reproductor: {_track?.DiagnosticMessage ?? "sin datos"}");
            System.Windows.Clipboard.SetText(report);
            SetAnimatedText(LogText, "Diagnóstico copiado (sin título ni artista).");
        }
        catch (Exception ex)
        {
            SetAnimatedText(LogText, $"No se pudo copiar el diagnóstico: {ex.Message}");
        }
    }

    private void OpenExtensionPage()
    {
        if (!Directory.Exists(ExtensionPath))
        {
            System.Windows.MessageBox.Show("No se encuentra la extensión en AppData. Cierra y vuelve a abrir SunoSync para regenerarla.", "SunoSync by aarideev", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Process.Start(new ProcessStartInfo("explorer.exe", ExtensionPath) { UseShellExecute = true });
        System.Windows.MessageBox.Show("Pasos para conectar el navegador:\n\n1. Abre brave://extensions (Brave), chrome://extensions (Chrome) o edge://extensions (Edge).\n2. Activa Modo de desarrollador.\n3. Pulsa Cargar descomprimida.\n4. Selecciona la carpeta que se acaba de abrir en el Explorador.\n5. Si vienes de una versión anterior a 1.1.7 y la extensión ya estaba instalada, pulsa Recargar una vez para activar las actualizaciones automáticas.\n6. Pulsa el icono de SunoSync en la barra del navegador y luego «Conectar con SunoSync».\n7. Si el navegador pregunta por acceso local / loopback, pulsa «Permitir».\n8. Recarga Suno (Ctrl+R) y vuelve a reproducir la canción.\n\nSolo hace falta hacer esto una vez en cada navegador.", "Conectar extensión con SunoSync", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async Task ExitApplicationAsync(bool installUpdate = false)
    {
        if (_reallyExit) return;
        _reallyExit = true;
        _updateCheckCancellation.Cancel();
        ResetLyrics();
        _updateCheckTimer.Stop();
        _sunoFeedCheckTimer.Stop();
        _developerDaemonTimer.Stop();
        SaveWindowPlacement();
        _uiTimer.Stop();
        _playbackUiTimer.Stop();
        _lyricsTimer.Stop();
        _retryTimer.Stop();
        _bridge?.Dispose();
        try
        {
            await _presence.ConfigureAsync(_settings.DiscordApplicationId, enabled: false, templates: _settings.GetPresenceTemplates());
            await _presence.DisposeAsync();
        }
        catch { }
        if (_miniPlayer is not null)
        {
            _settings.MiniPlayerOpen = true;
            try { SaveSettings(); } catch { }
            _miniPlayer.Close();
            _miniPlayer = null;
        }
        if (_tray is not null) { _tray.Dispose(); _tray = null; }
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
                System.Windows.MessageBox.Show($"No se pudo iniciar la actualización: {ex.Message}", "SunoSync by aarideev", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        Close();
    }
}

public sealed class AppSettings
{
    public string BridgeToken { get; set; } = "";
    public string DiscordApplicationId { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public string PlayingDetailsTemplate { get; set; } = "{cancion}";
    public string PlayingStateTemplate { get; set; } = "{artista}";
    public string PausedDetailsTemplate { get; set; } = "{cancion}";
    public string PausedPresenceText { get; set; } = "En pausa · {artista}";
    public bool DeveloperModeEnabled { get; set; }
    public string LastDeclinedUpdateVersion { get; set; } = "";
    public string Theme { get; set; } = "rose";
    public string SunoApiKeyProtected { get; set; } = "";
    public bool NotifyOnUpdates { get; set; } = true;
    public bool NotifyOnErrors { get; set; } = true;
    public bool NotifyOnTrackChanges { get; set; }
    public bool NotifyOnSunoUploads { get; set; } = true;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }
    public DateTimeOffset? NotificationsMutedUntil { get; set; }
    public string ToastDuration { get; set; } = "normal";
    public bool MiniPlayerOpen { get; set; }
    public double? MiniPlayerLeft { get; set; }
    public double? MiniPlayerTop { get; set; }
    public string PreferredSourceId { get; set; } = "";
    public bool QuietHoursEnabled { get; set; }
    public int QuietHoursStart { get; set; } = 23;
    public int QuietHoursEnd { get; set; } = 8;
    public bool CompactMode { get; set; }
    public bool CoverTintEnabled { get; set; } = true;
    public bool PrivateMode { get; set; }
    public bool DiscordSecondButton { get; set; } = true;
    public bool OnboardingCompleted { get; set; }
    public string MiniPlayerShape { get; set; } = "card";
    public bool FloatingLyricsOpen { get; set; }
    public string FloatingLyricsMode { get; set; } = "island";
    public double? FloatingLyricsLeft { get; set; }
    public double? FloatingLyricsTop { get; set; }
    public List<PrivateProject> Projects { get; set; } = new();

    public PresenceTemplates GetPresenceTemplates() => new()
    {
        PlayingDetails = PlayingDetailsTemplate,
        PlayingState = PlayingStateTemplate,
        PausedDetails = PausedDetailsTemplate,
        PausedState = PausedPresenceText
    };
}
