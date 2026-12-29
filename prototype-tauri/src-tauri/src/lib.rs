mod bridge;
mod clock;
mod diagnostics;
mod discord;
mod errors;
mod extension;
mod history;
mod install;
mod lyrics;
mod lyrics_cache;
mod lyrics_fetch;
mod native_notify;
mod notices;
mod offsets;
mod projects;
mod qr;
mod settings;
mod startup;
mod stats;
mod suno_feed;
mod timeutil;
mod track;
mod updater;
mod updates;
mod version;

use bridge::{BridgeConfig, BridgeEvent, CommandQueue, push_bridge_command, run_bridge};
use clock::PlaybackClock;
use discord::DiscordClient;
use errors::{load_errors, remember_error};
use history::{
    HistoryView, SongHistoryItem, load_history, remember_song, toggle_favorite, visible_history,
};
use lyrics::{LyricLine, MUSIC_NOTE, lyric_cursor, parse_aligned};
use lyrics_cache::LyricsCache;
use lyrics_fetch::{fetch_clip_info, fetch_fallback};
use notices::{
    ToastHistoryItem, ToastView, load_toasts, quiet_hours_active, remember_toast, toast_views,
};
use offsets::{LyricsOffsetStore, lyrics_key};
use projects::{
    PrivateProject, ProjectDraft, ProjectView, delete_project, duplicate_project, load_projects,
    project_views, toggle_pin, upsert_project, write_projects,
};
use qr::{QrMatrix, qr_matrix};
use serde::{Deserialize, Serialize};
use settings::{
    AppSettings, SettingsStore, load_store, normalize_float_mode, normalize_shape,
    normalize_toast_duration, save_store, token_is_valid, valid_theme,
};
use stats::{ListeningStats, StatsView};
use std::{
    path::PathBuf,
    sync::{Arc, Mutex},
};
use suno_feed::{SunoFeedView, cached_feed, check_feed, mark_all_read};
use tauri::{
    Emitter, LogicalPosition, LogicalSize, Manager, WebviewUrl, WebviewWindowBuilder, WindowEvent,
    menu::{Menu, MenuItem, PredefinedMenuItem},
    tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent},
    window::{ProgressBarState, ProgressBarStatus},
};
use tokio::sync::{mpsc, watch};
use track::TrackInfo;
use updates::{ReleaseNote, RepoCard, UpdateStatus, about_repos, check_updates, recent_notes};

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
struct Snapshot {
    bridge: String,
    discord: String,
    theme: String,
    enabled: bool,
    private_mode: bool,
    discord_second_button: bool,
    discord_application_id: String,
    discord_using_default_id: bool,
    discord_default_application_id: String,
    playing_details_template: String,
    playing_state_template: String,
    paused_details_template: String,
    paused_presence_text: String,
    discord_activity_name: String,
    discord_show_cover: bool,
    discord_show_timer: bool,
    discord_first_button: bool,
    discord_button_label: String,
    discord_second_button_label: String,
    discord_hover_template: String,
    private_details_template: String,
    private_state_template: String,
    mini_player_open: bool,
    mini_player_shape: String,
    floating_lyrics_open: bool,
    floating_lyrics_mode: String,
    notify_on_track_changes: bool,
    notify_native_tracks: bool,
    notify_on_updates: bool,
    notify_on_errors: bool,
    start_with_windows: bool,
    compact_mode: bool,
    cover_tint_enabled: bool,
    quiet_hours_enabled: bool,
    quiet_hours_start: i32,
    quiet_hours_end: i32,
    notices_muted: bool,
    onboarding_completed: bool,
    lyrics_offset_ms: i32,
    toast_duration: String,
    notify_on_suno_uploads: bool,
    preferred_source_id: String,
    sources: Vec<SourceView>,
    last_report: String,
    errors: Vec<String>,
    projects: Vec<ProjectView>,
    has_track: bool,
    title: String,
    artist: String,
    album: String,
    style: String,
    is_sample: bool,
    cover_url: Option<String>,
    page_url: Option<String>,
    playing: bool,
    position: f64,
    duration: f64,
    lyrics_status: String,
    current_lyric: String,
    next_lyric: String,
    lines: Vec<LyricLine>,
    history: Vec<HistoryView>,
    toasts: Vec<ToastView>,
    stats: StatsView,
    session_started: String,
    developer_authorized: bool,
    user_preview: bool,
    extension_version: String,
    extracted_extension_version: String,
    extension_path: String,
    lyrics_word_synced: bool,
    browser_diagnosis: String,
    extension_warning: String,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
struct SourceView {
    id: String,
    label: String,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct SettingsPatch {
    theme: Option<String>,
    enabled: Option<bool>,
    private_mode: Option<bool>,
    discord_second_button: Option<bool>,
    discord_application_id: Option<String>,
    playing_details_template: Option<String>,
    playing_state_template: Option<String>,
    paused_details_template: Option<String>,
    paused_presence_text: Option<String>,
    discord_activity_name: Option<String>,
    discord_show_cover: Option<bool>,
    discord_show_timer: Option<bool>,
    discord_first_button: Option<bool>,
    discord_button_label: Option<String>,
    discord_second_button_label: Option<String>,
    discord_hover_template: Option<String>,
    private_details_template: Option<String>,
    private_state_template: Option<String>,
    mini_player_shape: Option<String>,
    floating_lyrics_mode: Option<String>,
    notify_on_track_changes: Option<bool>,
    notify_native_tracks: Option<bool>,
    notify_on_updates: Option<bool>,
    notify_on_errors: Option<bool>,
    start_with_windows: Option<bool>,
    compact_mode: Option<bool>,
    cover_tint_enabled: Option<bool>,
    quiet_hours_enabled: Option<bool>,
    quiet_hours_start: Option<i32>,
    quiet_hours_end: Option<i32>,
    onboarding_completed: Option<bool>,
    toast_duration: Option<String>,
    notify_on_suno_uploads: Option<bool>,
    preferred_source_id: Option<String>,
}

struct Engine {
    store: SettingsStore,
    track: TrackInfo,
    clock: PlaybackClock,
    lines: Vec<LyricLine>,
    lyrics_audio_id: String,
    lyrics_status: String,
    bridge: String,
    discord: String,
    last_fingerprint: String,
    history: Vec<SongHistoryItem>,
    offsets: LyricsOffsetStore,
    toasts: Vec<ToastHistoryItem>,
    stats: ListeningStats,
    lyrics_cache: LyricsCache,
    session_started: String,
    lyrics_wait_started: Option<std::time::Instant>,
    lyrics_fetch_id: u64,
    lyrics_word_synced: bool,
    lyrics_fallback_pending: bool,
    last_report: String,
    last_report_at: Option<std::time::Instant>,
    errors: Vec<String>,
    projects: Vec<PrivateProject>,
    sources: Vec<(String, TrackInfo, std::time::Instant)>,
    discord_user_id: String,
    user_preview: bool,
    bridge_theme: Arc<Mutex<String>>,
    bridge_commands: CommandQueue,
    live_extension_version: String,
    last_update_notice_version: String,
    last_track_notice_key: String,
    last_track_notice_label: String,
    previous_track_notice_key: String,
    last_track_notice_at: Option<std::time::Instant>,
    pending_track_notice: Option<PendingTrackNotice>,
}

struct PendingTrackNotice {
    due: std::time::Instant,
    key: String,
    label: String,
}

impl Engine {
    fn settings(&self) -> &AppSettings {
        &self.store.values
    }

    fn lyrics_offset_ms(&self) -> i32 {
        if !self.track.has_track {
            return 0;
        }
        self.offsets.get(&lyrics_key(
            self.track.audio_id.as_deref(),
            &self.track.title,
            &self.track.artist,
        ))
    }

    fn lyric_position(&self) -> f64 {
        self.clock.position() + self.lyrics_offset_ms() as f64 / 1000.0
    }

    fn current_lyric(&self) -> String {
        if !self.track.has_track {
            return String::new();
        }
        if self.lines.is_empty() {
            if self.track.is_sample
                || self.lyrics_status.starts_with("Sample")
                || self.lyrics_status.starts_with("Solo instrumental")
                || self.lyrics_status.starts_with("No llegó la letra")
            {
                return MUSIC_NOTE.into();
            }
            return String::new();
        }
        let (index, gap) = lyric_cursor(&self.lines, self.lyric_position());
        if gap {
            return MUSIC_NOTE.into();
        }
        index
            .and_then(|index| self.lines.get(index).map(|line| line.text.clone()))
            .unwrap_or_else(|| MUSIC_NOTE.into())
    }

    fn next_lyric(&self) -> String {
        if self.lines.is_empty() {
            return String::new();
        }
        let (index, gap) = lyric_cursor(&self.lines, self.lyric_position());
        let next = if gap {
            index.map(|value| value + 1).or(Some(0))
        } else {
            index.map(|value| value + 1)
        };
        next.and_then(|index| self.lines.get(index).map(|line| line.text.clone()))
            .unwrap_or_default()
    }

    fn notices_muted(&self) -> bool {
        let settings = self.settings();
        mute_active(&settings.notifications_muted_until)
            || quiet_hours_active(
                settings.quiet_hours_enabled,
                settings.quiet_hours_start,
                settings.quiet_hours_end,
            )
    }

    fn snapshot(&self) -> Snapshot {
        let settings = self.settings();
        Snapshot {
            bridge: self.bridge.clone(),
            discord: self.discord.clone(),
            theme: settings.theme.clone(),
            enabled: settings.enabled,
            private_mode: settings.private_mode,
            discord_second_button: settings.discord_second_button,
            discord_application_id: settings.custom_discord_application_id(),
            discord_using_default_id: settings.custom_discord_application_id().is_empty(),
            discord_default_application_id: settings::DEFAULT_DISCORD_APPLICATION_ID.to_string(),
            playing_details_template: settings.playing_details_template.clone(),
            playing_state_template: settings.playing_state_template.clone(),
            paused_details_template: settings.paused_details_template.clone(),
            paused_presence_text: settings.paused_presence_text.clone(),
            discord_activity_name: settings.discord_activity_name.clone(),
            discord_show_cover: settings.discord_show_cover,
            discord_show_timer: settings.discord_show_timer,
            discord_first_button: settings.discord_first_button,
            discord_button_label: settings.discord_button_label.clone(),
            discord_second_button_label: settings.discord_second_button_label.clone(),
            discord_hover_template: settings.discord_hover_template.clone(),
            private_details_template: settings.private_details_template.clone(),
            private_state_template: settings.private_state_template.clone(),
            mini_player_open: settings.mini_player_open,
            mini_player_shape: normalize_shape(&settings.mini_player_shape),
            floating_lyrics_open: settings.floating_lyrics_open,
            floating_lyrics_mode: normalize_float_mode(&settings.floating_lyrics_mode),
            notify_on_track_changes: settings.notify_on_track_changes,
            notify_native_tracks: settings.notify_native_tracks,
            notify_on_updates: settings.notify_on_updates,
            notify_on_errors: settings.notify_on_errors,
            start_with_windows: settings.start_with_windows,
            compact_mode: settings.compact_mode,
            cover_tint_enabled: settings.cover_tint_enabled,
            quiet_hours_enabled: settings.quiet_hours_enabled,
            quiet_hours_start: settings.quiet_hours_start,
            quiet_hours_end: settings.quiet_hours_end,
            notices_muted: self.notices_muted(),
            onboarding_completed: settings.onboarding_completed,
            lyrics_offset_ms: self.lyrics_offset_ms(),
            toast_duration: normalize_toast_duration(&settings.toast_duration),
            notify_on_suno_uploads: settings.notify_on_suno_uploads,
            preferred_source_id: settings.preferred_source_id.clone(),
            sources: self
                .sources
                .iter()
                .map(|(id, track, _)| SourceView {
                    id: id.clone(),
                    label: if track.has_track {
                        format!("{} · {}", track.title, track.artist)
                    } else {
                        format!("Pestaña {id}")
                    },
                })
                .collect(),
            last_report: if self.last_report.is_empty() {
                "Nunca".into()
            } else {
                self.last_report.clone()
            },
            errors: self.errors.clone(),
            projects: project_views(&self.projects),
            has_track: self.track.has_track,
            title: if self.track.has_track {
                self.track.title.clone()
            } else {
                "Pon una canción y la detecto".into()
            },
            artist: if self.track.has_track {
                self.track.artist.clone()
            } else {
                "Abre Suno en Brave, Chrome o Edge".into()
            },
            album: self.track.album.clone(),
            style: self.track.style.clone(),
            is_sample: self.track.is_sample,
            cover_url: self.track.cover_url.clone(),
            page_url: self.track.page_url.clone(),
            playing: self.track.is_playing,
            position: self.clock.position(),
            duration: self.track.duration_seconds as f64,
            lyrics_status: self.lyrics_status.clone(),
            current_lyric: self.current_lyric(),
            next_lyric: self.next_lyric(),
            lines: self.lines.clone(),
            history: visible_history(&self.history),
            toasts: toast_views(&self.toasts),
            stats: self.stats.snapshot(),
            session_started: self.session_started.clone(),
            developer_authorized: developer_authorized(&self.discord_user_id),
            user_preview: self.user_preview && developer_authorized(&self.discord_user_id),
            extension_version: self.reported_extension_version(),
            extracted_extension_version: extension::manifest_version(),
            extension_path: extension::extension_dir().display().to_string(),
            lyrics_word_synced: self.lyrics_word_synced,
            browser_diagnosis: browser_diagnosis(self),
            extension_warning: extension_version_notice(&self.reported_extension_version(), false)
                .unwrap_or_default(),
        }
    }

    fn reported_extension_version(&self) -> String {
        if !self.live_extension_version.trim().is_empty() {
            self.live_extension_version.clone()
        } else {
            extension::manifest_version()
        }
    }
}

fn mute_active(until: &Option<String>) -> bool {
    let Some(until) = until.as_deref() else {
        return false;
    };
    until > timeutil::rfc3339_localish().as_str()
}

fn engine_state(app: &tauri::AppHandle) -> tauri::State<'_, Arc<Mutex<Engine>>> {
    app.state::<Arc<Mutex<Engine>>>()
}

fn persist(engine: &mut Engine) -> Result<(), String> {
    save_store(&mut engine.store)
}

fn safe_suno_url(url: &str) -> Result<String, String> {
    let url = url.trim();
    if url == "https://suno.com"
        || url.starts_with("https://suno.com/")
        || url.starts_with("https://www.suno.com/")
    {
        Ok(url.to_string())
    } else {
        Err("Solo se abre una página de Suno.".into())
    }
}

fn open_url(url: &str) -> Result<(), String> {
    let url = safe_suno_url(url)?;
    launch_url(&url)
}

fn launch_url(url: &str) -> Result<(), String> {
    #[cfg(windows)]
    {
        install::hidden_command("cmd")
            .args(["/C", "start", "", url])
            .spawn()
            .map_err(|error| error.to_string())?;
    }
    #[cfg(not(windows))]
    {
        install::hidden_command("xdg-open")
            .arg(url)
            .spawn()
            .map_err(|error| error.to_string())?;
    }
    Ok(())
}

// Windows coloca las ventanas minimizadas en (-32000, -32000). Si ese
// valor llega a guardarse como posicion, la proxima vez la ventana se
// restaura fuera de pantalla y parece que la app no abre.
const MINIMIZED_WINDOW_COORD: f64 = -30000.0;
const MIN_VISIBLE_WINDOW_EDGE: f64 = 120.0;

fn physical_screens(window: &tauri::WebviewWindow) -> Vec<(f64, f64, f64, f64)> {
    window
        .available_monitors()
        .map(|monitors| {
            monitors
                .into_iter()
                .map(|monitor| {
                    (
                        monitor.position().x as f64,
                        monitor.position().y as f64,
                        monitor.size().width as f64,
                        monitor.size().height as f64,
                    )
                })
                .collect()
        })
        .unwrap_or_default()
}

fn rect_visible_on_screens(
    x: f64,
    y: f64,
    width: f64,
    height: f64,
    screens: &[(f64, f64, f64, f64)],
) -> bool {
    if !x.is_finite()
        || !y.is_finite()
        || !width.is_finite()
        || !height.is_finite()
        || width <= 0.0
        || height <= 0.0
        || x <= MINIMIZED_WINDOW_COORD
        || y <= MINIMIZED_WINDOW_COORD
    {
        return false;
    }
    if screens.is_empty() {
        return x.abs() < 100_000.0 && y.abs() < 100_000.0;
    }
    let min_width = MIN_VISIBLE_WINDOW_EDGE.min(width);
    let min_height = MIN_VISIBLE_WINDOW_EDGE.min(height);
    screens
        .iter()
        .any(|&(screen_x, screen_y, screen_width, screen_height)| {
            let overlap_width = (x + width).min(screen_x + screen_width) - x.max(screen_x);
            let overlap_height = (y + height).min(screen_y + screen_height) - y.max(screen_y);
            overlap_width >= min_width && overlap_height >= min_height
        })
}

fn window_has_visible_area(window: &tauri::WebviewWindow) -> bool {
    let (Ok(position), Ok(size)) = (window.outer_position(), window.outer_size()) else {
        return true;
    };
    rect_visible_on_screens(
        position.x as f64,
        position.y as f64,
        size.width as f64,
        size.height as f64,
        &physical_screens(window),
    )
}

fn show_main_window(app: &tauri::AppHandle) {
    if let Some(window) = app.get_webview_window("main") {
        let _ = window.unminimize();
        if !window.is_minimized().unwrap_or(false) && !window_has_visible_area(&window) {
            let _ = window.center();
        }
        let _ = window.show();
        let _ = window.set_focus();
    }
}

fn notify_still_running(app: &tauri::AppHandle) {
    use tauri_plugin_notification::NotificationExt;
    if let Err(error) = app
        .notification()
        .builder()
        .title("SunoSync sigue en segundo plano")
        .body("La ventana se cerró, pero SunoSync sigue activo en la bandeja.")
        .show()
    {
        let engine = engine_state(app).inner().clone();
        let mut state = engine.lock().expect("engine");
        remember_error(
            &mut state.errors,
            &format!("No se pudo avisar que SunoSync sigue en segundo plano: {error}"),
        );
    }
}

#[cfg(windows)]
fn register_notification_identity() {
    use std::os::windows::ffi::OsStrExt;
    #[link(name = "shell32")]
    unsafe extern "system" {
        fn SetCurrentProcessExplicitAppUserModelID(app_id: *const u16) -> i32;
    }
    let app_id: Vec<u16> = std::ffi::OsStr::new("com.aarideev.sunosync")
        .encode_wide()
        .chain(std::iter::once(0))
        .collect();
    // SAFETY: app_id is a NUL-terminated UTF-16 string that lives for the call.
    let _ = unsafe { SetCurrentProcessExplicitAppUserModelID(app_id.as_ptr()) };
    register_notification_aumid();
}

#[cfg(windows)]
fn register_notification_aumid() {
    use std::os::windows::ffi::OsStrExt;
    type Hkey = isize;
    const HKEY_CURRENT_USER: Hkey = 0x8000_0001u32 as i32 as isize;
    const KEY_WRITE: u32 = 0x20006;
    const REG_SZ: u32 = 1;
    const REG_OPTION_NON_VOLATILE: u32 = 0;
    #[link(name = "advapi32")]
    unsafe extern "system" {
        fn RegCreateKeyExW(
            key: Hkey,
            sub: *const u16,
            reserved: u32,
            class: *const u16,
            options: u32,
            sam: u32,
            security: *const u8,
            result: *mut Hkey,
            disposition: *mut u32,
        ) -> i32;
        fn RegSetValueExW(
            key: Hkey,
            name: *const u16,
            reserved: u32,
            kind: u32,
            data: *const u8,
            len: u32,
        ) -> i32;
        fn RegCloseKey(key: Hkey) -> i32;
    }
    fn wide(value: &str) -> Vec<u16> {
        std::ffi::OsStr::new(value)
            .encode_wide()
            .chain(std::iter::once(0))
            .collect()
    }
    let sub = wide(r"Software\Classes\AppUserModelId\com.aarideev.sunosync");
    let mut key: Hkey = 0;
    // SAFETY: sub is NUL-terminated and key is a valid out pointer.
    let status = unsafe {
        RegCreateKeyExW(
            HKEY_CURRENT_USER,
            sub.as_ptr(),
            0,
            std::ptr::null(),
            REG_OPTION_NON_VOLATILE,
            KEY_WRITE,
            std::ptr::null(),
            &mut key,
            std::ptr::null_mut(),
        )
    };
    if status != 0 {
        return;
    }
    let exe = std::env::current_exe()
        .ok()
        .map(|path| path.display().to_string())
        .unwrap_or_default();
    for (name, value) in [("DisplayName", "SunoSync"), ("IconUri", exe.as_str())] {
        let name = wide(name);
        let data = wide(value);
        // SAFETY: key was created above and data is a NUL-terminated UTF-16 string.
        let _ = unsafe {
            RegSetValueExW(
                key,
                name.as_ptr(),
                0,
                REG_SZ,
                data.as_ptr().cast(),
                (data.len() * 2) as u32,
            )
        };
    }
    // SAFETY: key was opened above and is closed once.
    let _ = unsafe { RegCloseKey(key) };
}

#[cfg(not(windows))]
fn register_notification_identity() {}

fn hide_main_to_background(app: &tauri::AppHandle, window: &tauri::WebviewWindow) {
    let engine = engine_state(app).inner().clone();
    remember_window_position(app, &engine, "main");
    let mut state = engine.lock().expect("engine");
    let _ = persist(&mut state);
    drop(state);
    let _ = window.hide();
    notify_still_running(app);
}

fn apply_mini_shape(app: &tauri::AppHandle, shape: &str) {
    let Some(window) = app.get_webview_window("mini") else {
        return;
    };
    let (width, height) = match shape {
        "bar" => (420.0, 124.0),
        "cover" => (168.0, 168.0),
        _ => (360.0, 188.0),
    };
    let _ = window.set_size(LogicalSize::new(width, height));
}

fn apply_float_mode(app: &tauri::AppHandle, mode: &str) {
    let Some(window) = app.get_webview_window("float") else {
        return;
    };
    let (width, height) = match mode {
        "bar" => (640.0, 64.0),
        "card" => (380.0, 128.0),
        _ => (520.0, 92.0),
    };
    let _ = window.set_size(LogicalSize::new(width, height));
}

fn remember_window_position(app: &tauri::AppHandle, engine: &Arc<Mutex<Engine>>, label: &str) {
    let Some(window) = app.get_webview_window(label) else {
        return;
    };
    if window.is_minimized().unwrap_or(false) {
        return;
    }
    let Ok(position) = window.outer_position() else {
        return;
    };
    let Ok(scale) = window.scale_factor() else {
        return;
    };
    if !scale.is_finite() || scale <= 0.0 {
        return;
    }
    let physical_left = position.x as f64;
    let physical_top = position.y as f64;
    if physical_left <= MINIMIZED_WINDOW_COORD || physical_top <= MINIMIZED_WINDOW_COORD {
        return;
    }
    let left = physical_left / scale;
    let top = physical_top / scale;
    if !left.is_finite() || !top.is_finite() {
        return;
    }
    let left = Some(left);
    let top = Some(top);
    let mut state = engine.lock().expect("engine");
    match label {
        "mini" => {
            state.store.values.mini_player_left = left;
            state.store.values.mini_player_top = top;
        }
        "float" => {
            state.store.values.floating_lyrics_left = left;
            state.store.values.floating_lyrics_top = top;
        }
        "main" => {
            let maximized = window.is_maximized().unwrap_or(false);
            state.store.values.window_maximized = maximized;
            if maximized {
                return;
            }
            state.store.values.window_left = left;
            state.store.values.window_top = top;
            if let Ok(size) = window.outer_size() {
                state.store.values.window_width = Some(size.width as f64 / scale);
                state.store.values.window_height = Some(size.height as f64 / scale);
            }
        }
        _ => {}
    }
}

fn show_mini_player(app: &tauri::AppHandle, engine: &Arc<Mutex<Engine>>) {
    let (shape, left, top) = {
        let mut state = engine.lock().expect("engine");
        state.store.values.mini_player_open = true;
        let _ = persist(&mut state);
        (
            normalize_shape(&state.store.values.mini_player_shape),
            state.store.values.mini_player_left,
            state.store.values.mini_player_top,
        )
    };
    apply_mini_shape(app, &shape);
    if let Some(window) = app.get_webview_window("mini") {
        if let (Some(left), Some(top)) = (left, top) {
            let _ = window.set_position(LogicalPosition::new(left, top));
        }
        let _ = window.show();
        let _ = window.set_always_on_top(true);
    }
    let _ = app.emit("playback", engine.lock().expect("engine").snapshot());
}

fn hide_mini_player(app: &tauri::AppHandle, engine: &Arc<Mutex<Engine>>, persist_closed: bool) {
    remember_window_position(app, engine, "mini");
    if let Some(window) = app.get_webview_window("mini") {
        let _ = window.hide();
    }
    if persist_closed {
        let mut state = engine.lock().expect("engine");
        state.store.values.mini_player_open = false;
        let _ = persist(&mut state);
    }
}

#[cfg(desktop)]
fn register_global_hotkeys(app: &tauri::AppHandle) -> Result<(), Box<dyn std::error::Error>> {
    use tauri_plugin_global_shortcut::{
        Code, GlobalShortcutExt, Modifiers, Shortcut, ShortcutState,
    };

    let mini = Shortcut::new(Some(Modifiers::CONTROL | Modifiers::SHIFT), Code::KeyM);
    let float = Shortcut::new(Some(Modifiers::CONTROL | Modifiers::SHIFT), Code::KeyG);
    let full = Shortcut::new(Some(Modifiers::CONTROL | Modifiers::SHIFT), Code::KeyF);
    let handle = app.clone();
    app.plugin(
        tauri_plugin_global_shortcut::Builder::new()
            .with_handler(move |_app, pressed, event| {
                if event.state() != ShortcutState::Pressed {
                    return;
                }
                if pressed == &mini {
                    toggle_mini_player(&handle);
                } else if pressed == &float {
                    toggle_floating_lyrics(&handle);
                } else if pressed == &full {
                    toggle_fullscreen_lyrics(&handle);
                }
            })
            .build(),
    )?;
    for (shortcut, label) in [
        (mini, "Ctrl+Shift+M"),
        (float, "Ctrl+Shift+G"),
        (full, "Ctrl+Shift+F"),
    ] {
        if let Err(error) = app.global_shortcut().register(shortcut) {
            eprintln!("No se pudo registrar {label}: {error}");
        }
    }
    Ok(())
}

fn toggle_fullscreen_lyrics(app: &tauri::AppHandle) {
    show_main_window(app);
    let _ = app.emit("toggle-fullscreen", ());
}

fn toggle_mini_player(app: &tauri::AppHandle) {
    let engine = engine_state(app).inner().clone();
    let open = engine.lock().expect("engine").store.values.mini_player_open;
    if open {
        hide_mini_player(app, &engine, true);
    } else {
        show_mini_player(app, &engine);
    }
}

fn show_floating_lyrics(app: &tauri::AppHandle, engine: &Arc<Mutex<Engine>>) {
    let (mode, left, top) = {
        let mut state = engine.lock().expect("engine");
        state.store.values.floating_lyrics_open = true;
        let _ = persist(&mut state);
        (
            normalize_float_mode(&state.store.values.floating_lyrics_mode),
            state.store.values.floating_lyrics_left,
            state.store.values.floating_lyrics_top,
        )
    };
    apply_float_mode(app, &mode);
    if let Some(window) = app.get_webview_window("float") {
        if let (Some(left), Some(top)) = (left, top) {
            let _ = window.set_position(LogicalPosition::new(left, top));
        }
        let _ = window.show();
        let _ = window.set_always_on_top(true);
    }
    let _ = app.emit("playback", engine.lock().expect("engine").snapshot());
}

fn hide_floating_lyrics(app: &tauri::AppHandle, engine: &Arc<Mutex<Engine>>, persist_closed: bool) {
    remember_window_position(app, engine, "float");
    if let Some(window) = app.get_webview_window("float") {
        let _ = window.hide();
    }
    if persist_closed {
        let mut state = engine.lock().expect("engine");
        state.store.values.floating_lyrics_open = false;
        let _ = persist(&mut state);
    }
}

fn toggle_floating_lyrics(app: &tauri::AppHandle) {
    let engine = engine_state(app).inner().clone();
    let open = engine
        .lock()
        .expect("engine")
        .store
        .values
        .floating_lyrics_open;
    if open {
        hide_floating_lyrics(app, &engine, true);
    } else {
        show_floating_lyrics(app, &engine);
    }
}

fn tray_tooltip(engine: &Engine) -> String {
    if !engine.track.has_track {
        return "SunoSync by aarideev".into();
    }
    let title = if engine.settings().private_mode {
        "Canción de Suno".to_string()
    } else {
        engine.track.title.clone()
    };
    let artist = if engine.settings().private_mode {
        "SunoSync".to_string()
    } else {
        engine.track.artist.clone()
    };
    let state = if engine.track.is_playing {
        "Reproduciendo"
    } else {
        "En pausa"
    };
    let position = engine.clock.position().max(0.0) as i32;
    let elapsed = format!("{:02}:{:02}", position / 60, position % 60);
    if engine.track.duration_seconds > 0 {
        let duration = engine.track.duration_seconds;
        format!(
            "{state} · {title} · {artist} · {elapsed}/{:02}:{:02}",
            duration / 60,
            duration % 60
        )
    } else {
        format!("{state} · {title} · {artist} · {elapsed}")
    }
}

fn notice_media(
    engine: &Arc<Mutex<Engine>>,
    kind: &str,
    body: &str,
) -> (Option<String>, Option<String>) {
    match kind {
        "track" => {
            let state = engine.lock().expect("engine");
            (state.track.cover_url.clone(), state.track.page_url.clone())
        }
        "upload" => {
            let feed = cached_feed();
            if let Some(item) = feed.items.iter().find(|item| item.title == body) {
                (item.image_url.clone(), Some(item.song_url.clone()))
            } else {
                (None, Some("https://suno.com/@aarideev".into()))
            }
        }
        _ => (None, None),
    }
}

const TRACK_NOTICE_SETTLE: std::time::Duration = std::time::Duration::from_millis(800);
const TRACK_NOTICE_BOUNCE: std::time::Duration = std::time::Duration::from_millis(1400);

fn track_notice_key(track: &TrackInfo) -> String {
    match track
        .audio_id
        .as_deref()
        .map(str::trim)
        .filter(|id| !id.is_empty())
    {
        Some(id) => format!("id:{id}"),
        None => format!(
            "song:{}|{}",
            track.title.to_lowercase(),
            track.artist.to_lowercase()
        ),
    }
}

fn track_notice_label(track: &TrackInfo) -> String {
    format!(
        "{}|{}",
        track.title.to_lowercase(),
        track.artist.to_lowercase()
    )
}

fn schedule_track_notice(state: &mut Engine, changed_song: bool) {
    if !state.track.has_track {
        state.pending_track_notice = None;
        return;
    }
    if !state.settings().notify_on_track_changes {
        state.pending_track_notice = None;
        return;
    }
    let key = track_notice_key(&state.track);
    let label = track_notice_label(&state.track);
    if !state.last_track_notice_key.is_empty() && key == state.last_track_notice_key {
        state.pending_track_notice = None;
        state.last_track_notice_label = label;
        return;
    }
    if !state.last_track_notice_label.is_empty() && label == state.last_track_notice_label {
        state.pending_track_notice = None;
        state.last_track_notice_key = key;
        return;
    }
    if !changed_song
        && state.pending_track_notice.is_none()
        && (state.last_track_notice_key.is_empty() || key == state.last_track_notice_key)
    {
        return;
    }
    let same_pending = state
        .pending_track_notice
        .as_ref()
        .is_some_and(|pending| pending.label == label);
    let due = if same_pending {
        state
            .pending_track_notice
            .as_ref()
            .map(|pending| pending.due)
            .unwrap_or_else(|| std::time::Instant::now() + TRACK_NOTICE_SETTLE)
    } else {
        std::time::Instant::now() + TRACK_NOTICE_SETTLE
    };
    state.pending_track_notice = Some(PendingTrackNotice { due, key, label });
}

fn take_due_track_notice(state: &mut Engine) -> Option<(String, String, String)> {
    let pending = state.pending_track_notice.as_ref()?;
    if std::time::Instant::now() < pending.due {
        return None;
    }
    let pending = state.pending_track_notice.take()?;
    if !state.track.has_track || !state.settings().notify_on_track_changes {
        return None;
    }
    let key = track_notice_key(&state.track);
    let label = track_notice_label(&state.track);
    if label != pending.label && key != pending.key {
        state.pending_track_notice = Some(PendingTrackNotice {
            due: std::time::Instant::now() + TRACK_NOTICE_SETTLE,
            key,
            label,
        });
        return None;
    }
    if !state.last_track_notice_label.is_empty() && label == state.last_track_notice_label {
        state.last_track_notice_key = key;
        return None;
    }
    if !state.previous_track_notice_key.is_empty()
        && key == state.previous_track_notice_key
        && state
            .last_track_notice_at
            .is_some_and(|seen| seen.elapsed() < TRACK_NOTICE_BOUNCE)
    {
        return None;
    }
    state.previous_track_notice_key = std::mem::take(&mut state.last_track_notice_key);
    state.last_track_notice_key = key;
    state.last_track_notice_label = label;
    state.last_track_notice_at = Some(std::time::Instant::now());
    let body = if state.settings().private_mode {
        "Canción de Suno".to_string()
    } else {
        format!("{} · {}", state.track.title, state.track.artist)
    };
    Some(("track".into(), "Nueva canción".into(), body))
}

fn record_notice(
    app: &tauri::AppHandle,
    engine: &Arc<Mutex<Engine>>,
    kind: &str,
    title: &str,
    body: &str,
) {
    let (muted, native_tracks, private_mode) = {
        let mut state = engine.lock().expect("engine");
        remember_toast(&mut state.toasts, kind, title, body);
        (
            state.notices_muted(),
            state.settings().notify_native_tracks,
            state.settings().private_mode,
        )
    };
    if !muted {
        let (cover_url, action_url) = notice_media(engine, kind, body);
        let version = if kind == "update" {
            app.try_state::<PendingUpdate>()
                .and_then(|pending| pending.version.lock().ok().and_then(|value| value.clone()))
        } else {
            None
        };
        let _ = app.emit(
            "notice",
            serde_json::json!({
                "kind": kind,
                "title": title,
                "body": body,
                "coverUrl": cover_url,
                "actionUrl": action_url,
                "version": version
            }),
        );
        if kind == "track" && native_tracks {
            let os_cover = if private_mode { None } else { cover_url };
            let os_url = if private_mode {
                Some("https://suno.com".to_string())
            } else {
                action_url
            };
            native_notify::show_track_notification(
                title.to_string(),
                body.to_string(),
                os_cover,
                os_url,
            );
        }
    }
}

#[tauri::command]
fn get_snapshot(engine: tauri::State<Arc<Mutex<Engine>>>) -> Snapshot {
    engine.lock().expect("engine").snapshot()
}

#[tauri::command]
fn open_song(engine: tauri::State<Arc<Mutex<Engine>>>) -> Result<(), String> {
    let url = engine
        .lock()
        .expect("engine")
        .track
        .page_url
        .clone()
        .unwrap_or_else(|| "https://suno.com".into());
    open_url(&url)
}

#[tauri::command]
fn open_history_song(page_url: String) -> Result<(), String> {
    open_url(&page_url)
}

#[tauri::command]
fn open_external(url: String) -> Result<(), String> {
    let url = url.trim();
    let allowed = url.starts_with("https://github.com/")
        || url.starts_with("https://discord.com/")
        || url.starts_with("https://suno.com")
        || url == "https://suno.com";
    if !allowed {
        return Err("Esa dirección no está permitida.".into());
    }
    launch_url(url)
}

#[tauri::command]
fn save_settings(
    app: tauri::AppHandle,
    engine: tauri::State<Arc<Mutex<Engine>>>,
    patch: SettingsPatch,
) -> Result<Snapshot, String> {
    {
        let mut state = engine.lock().expect("engine");
        if let Some(theme) = patch.theme {
            if !valid_theme(&theme) {
                return Err("Ese tema no está disponible.".into());
            }
            if theme == "corsair-rgb" && !developer_authorized(&state.discord_user_id) {
                return Err(
                    "Lucecitas to guapas solo está disponible en la sesión de desarrollador."
                        .into(),
                );
            }
            state.store.values.theme = theme.clone();
            if let Ok(mut live) = state.bridge_theme.lock() {
                *live = theme;
            }
        }
        if let Some(enabled) = patch.enabled {
            state.store.values.enabled = enabled;
        }
        if let Some(private_mode) = patch.private_mode {
            state.store.values.private_mode = private_mode;
        }
        if let Some(second) = patch.discord_second_button {
            state.store.values.discord_second_button = second;
        }
        if let Some(app_id) = patch.discord_application_id {
            let trimmed = app_id.trim().to_string();
            if !trimmed.is_empty() && !discord::valid_app_id(&trimmed) {
                return Err(
                    "El Application ID de Discord debe tener entre 17 y 20 dígitos.".into(),
                );
            }
            state.store.values.discord_application_id =
                if trimmed == settings::DEFAULT_DISCORD_APPLICATION_ID {
                    String::new()
                } else {
                    trimmed
                };
        }
        if let Some(value) = patch.playing_details_template {
            state.store.values.playing_details_template = clip_template(&value);
        }
        if let Some(value) = patch.playing_state_template {
            state.store.values.playing_state_template = clip_template(&value);
        }
        if let Some(value) = patch.paused_details_template {
            state.store.values.paused_details_template = clip_template(&value);
        }
        if let Some(value) = patch.paused_presence_text {
            state.store.values.paused_presence_text = clip_template(&value);
        }
        if let Some(value) = patch.discord_activity_name {
            state.store.values.discord_activity_name = clip_label(&value, 128, "Suno");
        }
        if let Some(value) = patch.discord_show_cover {
            state.store.values.discord_show_cover = value;
        }
        if let Some(value) = patch.discord_show_timer {
            state.store.values.discord_show_timer = value;
        }
        if let Some(value) = patch.discord_first_button {
            state.store.values.discord_first_button = value;
        }
        if let Some(value) = patch.discord_button_label {
            state.store.values.discord_button_label = clip_label(&value, 32, "Escuchar en Suno");
        }
        if let Some(value) = patch.discord_second_button_label {
            state.store.values.discord_second_button_label = clip_label(&value, 32, "Ver perfil");
        }
        if let Some(value) = patch.discord_hover_template {
            state.store.values.discord_hover_template = clip_template(&value);
        }
        if let Some(value) = patch.private_details_template {
            state.store.values.private_details_template = clip_template(&value);
        }
        if let Some(value) = patch.private_state_template {
            state.store.values.private_state_template = clip_template(&value);
        }
        if let Some(shape) = patch.mini_player_shape {
            state.store.values.mini_player_shape = normalize_shape(&shape);
        }
        if let Some(mode) = patch.floating_lyrics_mode {
            state.store.values.floating_lyrics_mode = normalize_float_mode(&mode);
        }
        if let Some(notify) = patch.notify_on_track_changes {
            state.store.values.notify_on_track_changes = notify;
        }
        if let Some(notify) = patch.notify_native_tracks {
            state.store.values.notify_native_tracks = notify;
        }
        if let Some(notify) = patch.notify_on_updates {
            state.store.values.notify_on_updates = notify;
        }
        if let Some(notify) = patch.notify_on_errors {
            state.store.values.notify_on_errors = notify;
        }
        if let Some(start) = patch.start_with_windows {
            state.store.values.start_with_windows = start;
            startup::apply_start_with_windows(start)?;
        }
        if let Some(compact) = patch.compact_mode {
            state.store.values.compact_mode = compact;
        }
        if let Some(tint) = patch.cover_tint_enabled {
            state.store.values.cover_tint_enabled = tint;
        }
        if let Some(enabled) = patch.quiet_hours_enabled {
            state.store.values.quiet_hours_enabled = enabled;
        }
        if let Some(hour) = patch.quiet_hours_start {
            state.store.values.quiet_hours_start = hour.clamp(0, 23);
        }
        if let Some(hour) = patch.quiet_hours_end {
            state.store.values.quiet_hours_end = hour.clamp(0, 23);
        }
        if let Some(done) = patch.onboarding_completed {
            state.store.values.onboarding_completed = done;
        }
        if let Some(duration) = patch.toast_duration {
            state.store.values.toast_duration = normalize_toast_duration(&duration);
        }
        if let Some(notify) = patch.notify_on_suno_uploads {
            state.store.values.notify_on_suno_uploads = notify;
        }
        if let Some(source) = patch.preferred_source_id {
            state.store.values.preferred_source_id = source.chars().take(64).collect();
            apply_preferred_source(&mut state);
        }
        persist(&mut state)?;
        state.last_fingerprint.clear();
    }
    let snapshot = engine.lock().expect("engine").snapshot();
    apply_mini_shape(&app, &snapshot.mini_player_shape);
    apply_float_mode(&app, &snapshot.floating_lyrics_mode);
    let _ = app.emit("playback", &snapshot);
    Ok(snapshot)
}

#[tauri::command]
fn toggle_mini(app: tauri::AppHandle) {
    toggle_mini_player(&app);
}

#[tauri::command]
fn close_mini(app: tauri::AppHandle, engine: tauri::State<Arc<Mutex<Engine>>>) {
    hide_mini_player(&app, engine.inner(), true);
    let _ = app.emit("playback", engine.lock().expect("engine").snapshot());
}

#[tauri::command]
fn toggle_float(app: tauri::AppHandle) {
    toggle_floating_lyrics(&app);
}

#[tauri::command]
fn close_float(app: tauri::AppHandle, engine: tauri::State<Arc<Mutex<Engine>>>) {
    hide_floating_lyrics(&app, engine.inner(), true);
    let _ = app.emit("playback", engine.lock().expect("engine").snapshot());
}

#[tauri::command]
fn cycle_float_mode(
    app: tauri::AppHandle,
    engine: tauri::State<Arc<Mutex<Engine>>>,
) -> Result<Snapshot, String> {
    {
        let mut state = engine.lock().expect("engine");
        state.store.values.floating_lyrics_mode =
            match normalize_float_mode(&state.store.values.floating_lyrics_mode).as_str() {
                "island" => "bar".into(),
                "bar" => "card".into(),
                _ => "island".into(),
            };
        persist(&mut state)?;
    }
    let snapshot = engine.lock().expect("engine").snapshot();
    apply_float_mode(&app, &snapshot.floating_lyrics_mode);
    let _ = app.emit("playback", &snapshot);
    Ok(snapshot)
}

#[tauri::command]
fn show_main(app: tauri::AppHandle) {
    show_main_window(&app);
}

#[tauri::command]
fn cycle_mini_shape(
    app: tauri::AppHandle,
    engine: tauri::State<Arc<Mutex<Engine>>>,
) -> Result<Snapshot, String> {
    {
        let mut state = engine.lock().expect("engine");
        state.store.values.mini_player_shape =
            match normalize_shape(&state.store.values.mini_player_shape).as_str() {
                "card" => "bar".into(),
                "bar" => "cover".into(),
                _ => "card".into(),
            };
        persist(&mut state)?;
    }
    let snapshot = engine.lock().expect("engine").snapshot();
    apply_mini_shape(&app, &snapshot.mini_player_shape);
    let _ = app.emit("playback", &snapshot);
    Ok(snapshot)
}

#[tauri::command]
fn nudge_lyrics(engine: tauri::State<Arc<Mutex<Engine>>>, delta_ms: i32) -> Snapshot {
    let mut state = engine.lock().expect("engine");
    if state.track.has_track {
        let key = lyrics_key(
            state.track.audio_id.as_deref(),
            &state.track.title,
            &state.track.artist,
        );
        state.offsets.nudge(&key, delta_ms);
    }
    state.snapshot()
}

#[tauri::command]
fn toggle_history_favorite(
    engine: tauri::State<Arc<Mutex<Engine>>>,
    title: String,
    artist: String,
    page_url: Option<String>,
) -> Snapshot {
    let mut state = engine.lock().expect("engine");
    if toggle_favorite(&mut state.history, &title, &artist, page_url.as_deref()) {
        history::save_history(&state.history);
    }
    state.snapshot()
}

#[tauri::command]
fn mute_notices(
    engine: tauri::State<Arc<Mutex<Engine>>>,
    minutes: i64,
) -> Result<Snapshot, String> {
    let mut state = engine.lock().expect("engine");
    if minutes <= 0 {
        state.store.values.notifications_muted_until = None;
    } else {
        state.store.values.notifications_muted_until = Some(timeutil::local_plus_minutes(minutes));
    }
    persist(&mut state)?;
    Ok(state.snapshot())
}

#[tauri::command]
fn export_history(engine: tauri::State<Arc<Mutex<Engine>>>) -> Result<String, String> {
    let state = engine.lock().expect("engine");
    let mut csv = String::from("titulo,artista,estilo,fecha,enlace,fijada\n");
    for song in &state.history {
        csv.push_str(&format!(
            "\"{}\",\"{}\",\"{}\",\"{}\",\"{}\",{}\n",
            song.title.replace('"', "\"\""),
            song.artist.replace('"', "\"\""),
            song.style.replace('"', "\"\""),
            song.played_at.replace('"', "\"\""),
            song.page_url.as_deref().unwrap_or("").replace('"', "\"\""),
            if song.is_favorite { "si" } else { "no" }
        ));
    }
    let downloads = std::env::var_os("USERPROFILE")
        .map(std::path::PathBuf::from)
        .unwrap_or_else(|| std::path::PathBuf::from("."))
        .join("Downloads");
    let _ = std::fs::create_dir_all(&downloads);
    let path = downloads.join("sunosync-historial.csv");
    std::fs::write(&path, csv).map_err(|error| error.to_string())?;
    Ok(path.display().to_string())
}

#[tauri::command]
async fn check_for_updates() -> UpdateStatus {
    check_updates().await
}

#[tauri::command]
async fn load_release_notes() -> Vec<ReleaseNote> {
    recent_notes().await
}

#[tauri::command]
async fn load_about_repos() -> Vec<RepoCard> {
    about_repos().await
}

#[tauri::command]
fn save_project(
    engine: tauri::State<Arc<Mutex<Engine>>>,
    draft: ProjectDraft,
) -> Result<Snapshot, String> {
    require_developer(engine.inner())?;
    let mut state = engine.lock().expect("engine");
    upsert_project(&mut state.projects, draft)?;
    persist_projects(&mut state)?;
    Ok(state.snapshot())
}

#[tauri::command]
fn delete_saved_project(
    engine: tauri::State<Arc<Mutex<Engine>>>,
    id: String,
) -> Result<Snapshot, String> {
    require_developer(engine.inner())?;
    let mut state = engine.lock().expect("engine");
    delete_project(&mut state.projects, &id);
    persist_projects(&mut state)?;
    Ok(state.snapshot())
}

#[tauri::command]
fn toggle_project_pin(
    engine: tauri::State<Arc<Mutex<Engine>>>,
    id: String,
) -> Result<Snapshot, String> {
    require_developer(engine.inner())?;
    let mut state = engine.lock().expect("engine");
    toggle_pin(&mut state.projects, &id);
    persist_projects(&mut state)?;
    Ok(state.snapshot())
}

#[tauri::command]
fn duplicate_saved_project(
    engine: tauri::State<Arc<Mutex<Engine>>>,
    id: String,
) -> Result<Snapshot, String> {
    require_developer(engine.inner())?;
    let mut state = engine.lock().expect("engine");
    duplicate_project(&mut state.projects, &id);
    persist_projects(&mut state)?;
    Ok(state.snapshot())
}

#[tauri::command]
fn make_qr(payload: String) -> Result<QrMatrix, String> {
    qr_matrix(&payload)
}

#[tauri::command]
fn load_suno_feed() -> SunoFeedView {
    cached_feed()
}

#[tauri::command]
async fn check_suno_feed(
    app: tauri::AppHandle,
    engine: tauri::State<'_, Arc<Mutex<Engine>>>,
) -> Result<SunoFeedView, String> {
    Ok(run_suno_feed_check(&app, engine.inner()).await)
}

#[tauri::command]
fn mark_suno_feed_read() -> SunoFeedView {
    mark_all_read()
}

#[tauri::command]
fn restart_bridge(
    app: tauri::AppHandle,
    engine: tauri::State<Arc<Mutex<Engine>>>,
) -> Result<(), String> {
    let token = engine
        .lock()
        .expect("engine")
        .settings()
        .bridge_token
        .clone();
    let _ = extension::extract_extension(&token);
    let restart = app.state::<watch::Sender<u64>>();
    let next = restart.borrow().wrapping_add(1);
    restart.send(next).map_err(|error| error.to_string())
}

#[tauri::command]
fn open_extension_folder(engine: tauri::State<Arc<Mutex<Engine>>>) -> Result<(), String> {
    let token = engine
        .lock()
        .expect("engine")
        .settings()
        .bridge_token
        .clone();
    extension::extract_extension(&token)?;
    open_folder(extension::extension_dir())
}

#[cfg(windows)]
fn windows_browser_exe(name: &str) -> Option<std::path::PathBuf> {
    let relative: &[&str] = match name {
        "chrome" => &[r"Google\Chrome\Application\chrome.exe"],
        "msedge" => &[r"Microsoft\Edge\Application\msedge.exe"],
        "brave" => &[r"BraveSoftware\Brave-Browser\Application\brave.exe"],
        _ => &[],
    };
    let mut candidates = Vec::new();
    for key in ["PROGRAMFILES", "PROGRAMFILES(X86)", "LOCALAPPDATA"] {
        if let Some(root) = std::env::var_os(key) {
            let root = std::path::PathBuf::from(root);
            for path in relative {
                candidates.push(root.join(path));
            }
        }
    }
    candidates.into_iter().find(|path| path.is_file())
}

#[cfg(windows)]
fn launch_windows_browser(exe: &str, url: &str) -> bool {
    windows_browser_exe(exe)
        .is_some_and(|path| install::hidden_command(path).arg(url).spawn().is_ok())
}

#[tauri::command]
fn open_browser_extensions(browser: Option<String>) -> Result<(), String> {
    let target = browser
        .as_deref()
        .map(str::trim)
        .unwrap_or("")
        .to_ascii_lowercase();
    #[cfg(windows)]
    {
        let candidates: Vec<(&str, &str)> = match target.as_str() {
            "brave" => vec![("brave", "brave://extensions")],
            "chrome" => vec![("chrome", "chrome://extensions")],
            "edge" => vec![("msedge", "edge://extensions")],
            _ => vec![
                ("brave", "brave://extensions"),
                ("chrome", "chrome://extensions"),
                ("msedge", "edge://extensions"),
            ],
        };
        for (exe, url) in candidates {
            if launch_windows_browser(exe, url) {
                return Ok(());
            }
        }
    }
    #[cfg(not(windows))]
    {
        let candidates: Vec<(&str, &str)> = match target.as_str() {
            "brave" => vec![
                ("brave-browser", "brave://extensions"),
                ("brave", "brave://extensions"),
            ],
            "chrome" => vec![
                ("google-chrome", "chrome://extensions"),
                ("google-chrome-stable", "chrome://extensions"),
                ("chromium", "chrome://extensions"),
                ("chromium-browser", "chrome://extensions"),
            ],
            "edge" => vec![("microsoft-edge", "edge://extensions")],
            _ => vec![
                ("brave-browser", "brave://extensions"),
                ("brave", "brave://extensions"),
                ("google-chrome", "chrome://extensions"),
                ("google-chrome-stable", "chrome://extensions"),
                ("microsoft-edge", "edge://extensions"),
                ("chromium", "chrome://extensions"),
                ("chromium-browser", "chrome://extensions"),
            ],
        };
        for (program, url) in candidates {
            if install::hidden_command(program).arg(url).spawn().is_ok() {
                return Ok(());
            }
        }
    }
    Err("No se pudo abrir la página de extensiones.".into())
}

#[tauri::command]
fn open_project_link(engine: tauri::State<Arc<Mutex<Engine>>>, url: String) -> Result<(), String> {
    require_developer(engine.inner())?;
    let url = url.trim();
    if url.starts_with("https://") && !url.contains('@') && url.len() <= 512 {
        launch_url(url)
    } else {
        Err("Ese enlace no se puede abrir.".into())
    }
}

#[tauri::command]
async fn test_discord(engine: tauri::State<'_, Arc<Mutex<Engine>>>) -> Result<String, String> {
    let app_id = engine
        .lock()
        .expect("engine")
        .settings()
        .effective_discord_application_id();
    let mut client = DiscordClient::new();
    client.test_connection(&app_id).await
}

#[tauri::command]
async fn clear_presence(engine: tauri::State<'_, Arc<Mutex<Engine>>>) -> Result<String, String> {
    let app_id = engine
        .lock()
        .expect("engine")
        .settings()
        .effective_discord_application_id();
    let mut client = DiscordClient::new();
    client.test_connection(&app_id).await?;
    client.clear_now().await
}

async fn run_connection_diagnosis(engine: &Arc<Mutex<Engine>>) -> diagnostics::ConnectionReport {
    let (
        effective_app_id,
        using_default_id,
        extracted_extension_version,
        live_extension_version,
        last_report_age_secs,
        has_track,
        is_playing,
        diagnosis_text,
    ) = {
        let state = engine.lock().expect("engine");
        (
            state.settings().effective_discord_application_id(),
            state.settings().custom_discord_application_id().is_empty(),
            extension::manifest_version(),
            state.live_extension_version.clone(),
            state.last_report_at.map(|seen| seen.elapsed().as_secs()),
            state.track.has_track,
            state.track.is_playing,
            browser_diagnosis(&state),
        )
    };
    let (discord_probe, local_port_probe) = tokio::join!(
        diagnostics::probe_discord(&effective_app_id),
        diagnostics::probe_local_health()
    );
    diagnostics::build_connection_report(diagnostics::ReportInputs {
        effective_app_id,
        using_default_id,
        discord_probe,
        local_port_probe,
        extracted_extension_version,
        live_extension_version,
        last_report_age_secs,
        has_track,
        is_playing,
        browser_diagnosis: diagnosis_text,
    })
}

#[tauri::command]
async fn diagnose_connection(
    engine: tauri::State<'_, Arc<Mutex<Engine>>>,
) -> Result<diagnostics::ConnectionReport, String> {
    Ok(run_connection_diagnosis(engine.inner()).await)
}

#[tauri::command]
async fn repair_connection(
    app: tauri::AppHandle,
    engine: tauri::State<'_, Arc<Mutex<Engine>>>,
) -> Result<diagnostics::ConnectionReport, String> {
    let token = {
        let mut state = engine.lock().expect("engine");
        if let Ok(true) = extension::ensure_bridge_token(&mut state.store.values.bridge_token) {
            let _ = persist(&mut state);
        }
        state.last_fingerprint.clear();
        state.settings().bridge_token.clone()
    };
    if let Err(error) = extension::extract_extension(&token) {
        let mut state = engine.lock().expect("engine");
        remember_error(&mut state.errors, &error);
    }
    if diagnostics::probe_local_health().await.is_err() {
        if let Some(restart) = app.try_state::<watch::Sender<u64>>() {
            let next = restart.borrow().wrapping_add(1);
            let _ = restart.send(next);
        }
        tokio::time::sleep(std::time::Duration::from_millis(550)).await;
    }
    Ok(run_connection_diagnosis(engine.inner()).await)
}

#[tauri::command]
fn launch_discord() -> Result<(), String> {
    diagnostics::launch_discord_app()
}

#[tauri::command]
fn reload_extension(engine: tauri::State<Arc<Mutex<Engine>>>) -> Result<String, String> {
    let (token, queue, seen_recently) = {
        let state = engine.lock().expect("engine");
        let recent = state
            .last_report_at
            .is_some_and(|seen| seen.elapsed() <= std::time::Duration::from_secs(20));
        (
            state.settings().bridge_token.clone(),
            state.bridge_commands.clone(),
            recent,
        )
    };
    extension::extract_extension(&token)?;
    push_bridge_command(&queue, "reload");
    if seen_recently {
        Ok("Orden de recarga enviada. La extensión se reiniciará en unos instantes.".into())
    } else {
        Ok("Extensión actualizada. Recárgala en el navegador desde «Extensiones» si aún no conecta.".into())
    }
}

#[tauri::command]
fn send_media_command(
    engine: tauri::State<Arc<Mutex<Engine>>>,
    command: String,
) -> Result<String, String> {
    queue_media_command(engine.inner(), &command)
}

fn queue_media_command(engine: &Arc<Mutex<Engine>>, command: &str) -> Result<String, String> {
    if !matches!(command, "toggle-play" | "next" | "prev") {
        return Err("Orden multimedia no válida.".into());
    }
    let (queue, seen_recently) = {
        let state = engine.lock().expect("engine");
        let recent = state
            .last_report_at
            .is_some_and(|seen| seen.elapsed() <= std::time::Duration::from_secs(20));
        (state.bridge_commands.clone(), recent)
    };
    if !seen_recently {
        return Err("La extensión no está conectada en este momento.".into());
    }
    push_bridge_command(&queue, command);
    Ok("Orden enviada a Suno.".into())
}

fn persist_projects(state: &mut Engine) -> Result<(), String> {
    write_projects(&mut state.store, &state.projects);
    persist(state)
}

fn apply_preferred_source(state: &mut Engine) {
    let preferred = state.store.values.preferred_source_id.clone();
    if preferred.is_empty() {
        return;
    }
    if let Some((_, track, seen_at)) = state.sources.iter().find(|(id, _, _)| id == &preferred) {
        if seen_at.elapsed() <= std::time::Duration::from_secs(8) {
            state.track = track.clone();
        }
    }
}

fn remember_source(state: &mut Engine, track: &TrackInfo) {
    let id = track.source_id.clone().unwrap_or_else(|| "unknown".into());
    let now = std::time::Instant::now();
    state.sources.retain(|(_, _, seen_at)| {
        now.duration_since(*seen_at) <= std::time::Duration::from_secs(8)
    });
    if let Some(existing) = state
        .sources
        .iter_mut()
        .find(|(source, _, _)| source == &id)
    {
        existing.1 = track.clone();
        existing.2 = now;
    } else {
        state.sources.push((id, track.clone(), now));
        if state.sources.len() > 8 {
            state.sources.remove(0);
        }
    }
}

fn update_taskbar(app: &tauri::AppHandle, snapshot: &Snapshot) {
    let Some(window) = app.get_webview_window("main") else {
        return;
    };
    let status = if !snapshot.has_track {
        ProgressBarStatus::None
    } else if snapshot.playing {
        ProgressBarStatus::Normal
    } else {
        ProgressBarStatus::Paused
    };
    let progress = if snapshot.duration > 0.0 {
        ((snapshot.position / snapshot.duration) * 100.0).clamp(0.0, 100.0) as u64
    } else {
        0
    };
    let _ = window.set_progress_bar(ProgressBarState {
        status: Some(status),
        progress: Some(progress),
    });
}

fn clip_template(value: &str) -> String {
    value.replace(['\r', '\n'], " ").chars().take(128).collect()
}

fn clip_label(value: &str, max: usize, fallback: &str) -> String {
    let clipped: String = value.replace(['\r', '\n'], " ").chars().take(max).collect();
    let trimmed = clipped.trim();
    if trimmed.is_empty() {
        fallback.into()
    } else {
        trimmed.into()
    }
}

fn developer_authorized(user_id: &str) -> bool {
    let expected = std::env::var("SUNOSYNC_DEVELOPER_DISCORD_USER_ID").unwrap_or_default();
    let expected = expected.trim();
    expected.len() >= 17
        && expected.len() <= 20
        && expected.bytes().all(|byte| byte.is_ascii_digit())
        && user_id == expected
}

fn require_developer(engine: &Arc<Mutex<Engine>>) -> Result<(), String> {
    let state = engine.lock().expect("engine");
    if developer_authorized(&state.discord_user_id) {
        Ok(())
    } else {
        Err("Esta sesión de desarrollador no está autorizada.".into())
    }
}

fn extension_manifest_path() -> PathBuf {
    extension::extension_dir().join("manifest.json")
}

fn parse_version(value: &str) -> Option<crate::version::Version> {
    crate::version::parse_version(value)
}

fn extension_version_notice(extension_version: &str, require_version: bool) -> Option<String> {
    if extension_version.trim().is_empty() || extension_version == "no extraída" {
        return require_version.then(|| {
            "No se recibe la versión de la extensión. Instálala desde la tienda del navegador o recárgala en la página de extensiones.".into()
        });
    }
    let Some(extension) = parse_version(extension_version) else {
        return Some(
            "No se pudo leer la versión de la extensión. Recárgala o reinstálala desde la tienda del navegador.".into(),
        );
    };
    let app = parse_version(extension::APP_VERSION).unwrap_or((1, 5, 7, 0));
    if extension == app {
        return None;
    }
    let extension_label = crate::version::format_version(extension);
    if extension < app {
        Some(format!(
            "La extensión v{extension_label} está desactualizada. Actualízala desde la tienda del navegador o, si la cargaste descomprimida, recárgala en brave://extensions, chrome://extensions o edge://extensions."
        ))
    } else {
        Some(format!(
            "La app v{} es anterior a la extensión v{extension_label}. Actualiza SunoSync para que coincidan.",
            extension::APP_VERSION
        ))
    }
}

fn spawn_lyrics_fallback(
    engine: Arc<Mutex<Engine>>,
    fetch_id: u64,
    track: TrackInfo,
    need_lyrics: bool,
    need_style: bool,
) {
    tauri::async_runtime::spawn(async move {
        let audio_id = track.audio_id.clone().unwrap_or_default();
        let clip = if need_style || !track.is_sample {
            fetch_clip_info(&audio_id).await
        } else {
            lyrics_fetch::ClipInfo {
                style: String::new(),
                is_sample: track.is_sample,
            }
        };
        let lyrics = if need_lyrics && !clip.is_sample {
            Some(
                fetch_fallback(
                    &audio_id,
                    &track.title,
                    &track.artist,
                    track.duration_seconds,
                )
                .await,
            )
        } else {
            None
        };
        let mut state = engine.lock().expect("engine");
        if state.lyrics_fetch_id != fetch_id {
            return;
        }
        if clip.is_sample {
            state.track.is_sample = true;
            if state.track.style.trim().is_empty()
                || state.track.style.eq_ignore_ascii_case("sample")
            {
                state.track.style = "Sample".into();
            }
            if state.lines.is_empty() {
                state.lyrics_status = "Sample".into();
                state.lyrics_wait_started = None;
                state.lyrics_fallback_pending = false;
            }
        } else if need_style && state.track.style.trim().is_empty() && !clip.style.is_empty() {
            state.track.style = clip.style;
        }
        if let Some(found) = lyrics {
            state.lyrics_fallback_pending = false;
            if !state.lyrics_word_synced && state.lines.is_empty() && !found.lines.is_empty() {
                state.lines = found.lines;
                state.lyrics_status = found.status;
                state.lyrics_wait_started = None;
            } else if state.lines.is_empty() && !state.track.is_sample {
                state.lyrics_status = "Solo instrumental".into();
            }
        }
    });
}

fn browser_diagnosis(engine: &Engine) -> String {
    if engine.last_report.is_empty() {
        return "Abre Suno, instala o conecta la extensión con la Guía de extensión y recarga la pestaña con Ctrl+R."
            .into();
    }
    let track = &engine.track;
    let diagnostic = track.diagnostic_message.trim();
    if diagnostic
        .to_ascii_lowercase()
        .starts_with("error en el detector")
        || diagnostic
            .to_ascii_lowercase()
            .starts_with("error en detector")
    {
        let detail = if diagnostic.chars().count() > 210 {
            format!("{}…", diagnostic.chars().take(210).collect::<String>())
        } else {
            diagnostic.to_string()
        };
        return format!(
            "El detector de Suno encontró un problema. Recarga la pestaña; detalle: {detail}"
        );
    }
    if let Some(notice) = extension_version_notice(
        &engine.reported_extension_version(),
        track.source.eq_ignore_ascii_case("suno"),
    ) {
        return notice;
    }
    if track.has_track {
        return if track.is_playing {
            format!(
                "Detectada «{}» de {} y lista para compartir en Discord.",
                track.title, track.artist
            )
        } else {
            format!(
                "Encontrada «{}», pero está en pausa. Reanúdala para actualizar Discord.",
                track.title
            )
        };
    }
    let state = track.media_session_state.to_ascii_lowercase();
    if !track.media_session_available
        && track.audio_element_count == 0
        && track.video_element_count == 0
    {
        return "La extensión responde, pero aún no ve el reproductor. Abre Suno, recarga con Ctrl+R y pulsa reproducir.".into();
    }
    if track.media_session_state.eq_ignore_ascii_case("paused")
        || (track.audio_element_count > 0 && track.playing_media_count == 0)
    {
        return "Se detectó audio pero parece pausado. Reanuda la canción y comprueba que la pestaña no esté silenciada.".into();
    }
    if track.video_element_count > 0 && track.audio_element_count == 0 {
        return "Se detectó contenido en Suno, pero no una pista de audio. Abre una canción y espera a que empiece a sonar.".into();
    }
    if track.media_session_has_metadata {
        return "Suno comparte los datos de la canción, pero la reproducción aún no arrancó. Pulsa Play y espera unos segundos.".into();
    }
    if !track.media_session_available || state == "unknown" || state == "no disponible" {
        return "El navegador no comparte el estado de reproducción. Usa Brave, Chrome o Edge, recarga Suno y reconecta la extensión.".into();
    }
    "La extensión está conectada y espera una canción reproducible. Abre Suno y pulsa Play.".into()
}

fn open_folder(path: PathBuf) -> Result<(), String> {
    std::fs::create_dir_all(&path).map_err(|error| error.to_string())?;
    open_path(&path)
}

fn open_path(path: &std::path::Path) -> Result<(), String> {
    #[cfg(windows)]
    {
        std::process::Command::new("explorer.exe")
            .arg(path)
            .spawn()
            .map_err(|error| error.to_string())?;
    }
    #[cfg(not(windows))]
    {
        std::process::Command::new("xdg-open")
            .arg(path)
            .spawn()
            .map_err(|error| error.to_string())?;
    }
    Ok(())
}

#[tauri::command]
fn open_local_config(engine: tauri::State<Arc<Mutex<Engine>>>) -> Result<(), String> {
    require_developer(engine.inner())?;
    let path = settings::settings_path()
        .parent()
        .map(PathBuf::from)
        .ok_or_else(|| "No se encontró la carpeta de configuración.".to_string())?;
    open_folder(path)
}

#[tauri::command]
fn open_updates_cache(engine: tauri::State<Arc<Mutex<Engine>>>) -> Result<(), String> {
    require_developer(engine.inner())?;
    open_folder(settings::local_data_dir().join("updates"))
}

#[tauri::command]
fn set_user_preview(
    app: tauri::AppHandle,
    engine: tauri::State<Arc<Mutex<Engine>>>,
    enabled: bool,
) -> Result<Snapshot, String> {
    require_developer(engine.inner())?;
    let snapshot = {
        let mut state = engine.lock().expect("engine");
        state.user_preview = enabled;
        state.snapshot()
    };
    let _ = app.emit("playback", &snapshot);
    Ok(snapshot)
}

#[tauri::command]
fn reextract_extension(engine: tauri::State<Arc<Mutex<Engine>>>) -> Result<String, String> {
    require_developer(engine.inner())?;
    let token = engine
        .lock()
        .expect("engine")
        .settings()
        .bridge_token
        .clone();
    extension::extract_extension(&token)?;
    Ok(extension::manifest_version())
}

#[tauri::command]
fn refetch_lyrics(
    app: tauri::AppHandle,
    engine: tauri::State<Arc<Mutex<Engine>>>,
) -> Result<Snapshot, String> {
    require_developer(engine.inner())?;
    let (fetch_id, track, snapshot) = {
        let mut state = engine.lock().expect("engine");
        if !state.track.has_track {
            return Err("Pon una canción para volver a pedir la letra.".into());
        }
        if let Some(audio_id) = state.track.audio_id.clone() {
            state.lyrics_cache.remove(&audio_id);
        }
        state.lines.clear();
        state.lyrics_audio_id.clear();
        state.lyrics_word_synced = false;
        state.lyrics_status = if state.track.is_sample {
            "Sample".into()
        } else {
            "Buscando letra en vivo…".into()
        };
        state.lyrics_wait_started = Some(std::time::Instant::now());
        state.lyrics_fetch_id = state.lyrics_fetch_id.wrapping_add(1);
        state.lyrics_fallback_pending = !state.track.is_sample;
        let snapshot = state.snapshot();
        (state.lyrics_fetch_id, state.track.clone(), snapshot)
    };
    if !track.is_sample {
        spawn_lyrics_fallback(
            engine.inner().clone(),
            fetch_id,
            track.clone(),
            true,
            track.style.trim().is_empty(),
        );
    }
    let _ = app.emit("playback", &snapshot);
    Ok(snapshot)
}

#[tauri::command]
fn open_extension_manifest(engine: tauri::State<Arc<Mutex<Engine>>>) -> Result<(), String> {
    require_developer(engine.inner())?;
    let path = extension_manifest_path();
    if !path.is_file() {
        return Err("El manifiesto de la extensión aún no está extraído.".into());
    }
    open_path(&path)
}

#[tauri::command]
fn preview_notice(
    app: tauri::AppHandle,
    engine: tauri::State<Arc<Mutex<Engine>>>,
    kind: String,
) -> Result<(), String> {
    require_developer(engine.inner())?;
    let (title, body) = match kind.as_str() {
        "upload" => (
            "Nueva canción de @aarideev",
            "Midnight Neon Pulse (Preview)",
        ),
        "update" => (
            "Actualización disponible",
            concat!("SunoSync ", env!("CARGO_PKG_VERSION")),
        ),
        "track" => ("Nueva canción", "Midnight Neon Pulse · aarideev"),
        "discord" => ("Discord", "Rich Presence de prueba"),
        "error" => ("Error de prueba", "Aviso de diagnóstico"),
        _ => ("SunoSync", "Aviso general de prueba"),
    };
    record_notice(&app, engine.inner(), &kind, title, body);
    Ok(())
}

fn start_engine(app: tauri::AppHandle, engine: Arc<Mutex<Engine>>) {
    {
        let mut state = engine.lock().expect("engine");
        match extension::ensure_bridge_token(&mut state.store.values.bridge_token) {
            Ok(true) => {
                if let Err(error) = persist(&mut state) {
                    remember_error(&mut state.errors, &error);
                }
            }
            Ok(false) => {}
            Err(error) => remember_error(&mut state.errors, &error),
        }
        if let Err(error) = extension::extract_extension(&state.store.values.bridge_token) {
            remember_error(&mut state.errors, &error);
        }
    }
    let settings = engine.lock().expect("engine").settings().clone();
    let (tx, mut rx) = mpsc::unbounded_channel();

    if token_is_valid(&settings.bridge_token) {
        let (theme, commands) = {
            let state = engine.lock().expect("engine");
            (state.bridge_theme.clone(), state.bridge_commands.clone())
        };
        let config = BridgeConfig {
            token: settings.bridge_token.clone(),
            theme,
            commands,
        };
        let restart = app.state::<watch::Sender<u64>>().subscribe();
        tauri::async_runtime::spawn(run_bridge(config, tx.clone(), restart));
    } else {
        engine.lock().expect("engine").bridge =
            "No se pudo crear el token del puente local.".into();
    }

    start_periodic_checks(app.clone(), engine.clone());

    tauri::async_runtime::spawn(async move {
        let mut discord = DiscordClient::new();
        let mut ticks = tokio::time::interval(std::time::Duration::from_millis(120));
        let mut last_presence = std::time::Instant::now() - std::time::Duration::from_secs(10);
        loop {
            tokio::select! {
                event = rx.recv() => {
                    let Some(event) = event else { break };
                    let mut fallback_job = None;
                    let notice = {
                        let mut state = engine.lock().expect("engine");
                        match event {
                            BridgeEvent::Status(message) => {
                                if message.contains("Cierra la otra copia")
                                    || message.contains("Cierra SunoSync")
                                    || message.contains("no se pudo")
                                {
                                    remember_error(&mut state.errors, &message);
                                }
                                state.bridge = message;
                                None
                            }
                            BridgeEvent::Track(track) => {
                                state.last_report = timeutil::rfc3339_localish();
                                state.last_report_at = Some(std::time::Instant::now());
                                if !track.extension_version.trim().is_empty() {
                                    state.live_extension_version = track.extension_version.clone();
                                }
                                remember_source(&mut state, &track);
                                let preferred = state.store.values.preferred_source_id.clone();
                                let mut track = if !preferred.is_empty() {
                                    state
                                        .sources
                                        .iter()
                                        .find(|(id, _, seen_at)| {
                                            id == &preferred
                                                && seen_at.elapsed()
                                                    <= std::time::Duration::from_secs(8)
                                        })
                                        .map(|(_, item, _)| item.clone())
                                        .unwrap_or(track)
                                } else {
                                    track
                                };
                                if track.audio_id.is_none()
                                    && state.track.has_track
                                    && track.title == state.track.title
                                    && track.artist == state.track.artist
                                {
                                    track.audio_id = state.track.audio_id.clone();
                                }
                                let same_song = track.has_track
                                    && state.track.has_track
                                    && if track.audio_id.is_some() && state.track.audio_id.is_some() {
                                        track.audio_id == state.track.audio_id
                                    } else {
                                        track.title == state.track.title && track.artist == state.track.artist
                                    };
                                let changed_song = track.has_track && !same_song;
                                if same_song && track.style.trim().is_empty() && !state.track.style.trim().is_empty() {
                                    track.style = state.track.style.clone();
                                }
                                if same_song
                                    && !track.is_sample
                                    && state.track.is_sample
                                    && track.audio_id == state.track.audio_id
                                    && state.lines.is_empty()
                                {
                                    track.is_sample = true;
                                }
                                if track.is_sample && track.style.trim().is_empty() {
                                    track.style = "Sample".into();
                                }
                                if !track.has_track {
                                    state.clock.reset();
                                    state.lines.clear();
                                    state.lyrics_status = "La letra aparecerá aquí".into();
                                    state.lyrics_word_synced = false;
                                    state.lyrics_fallback_pending = false;
                                    state.stats.close_open();
                                } else {
                                    state.clock.update(
                                        track.position_seconds,
                                        track.is_playing,
                                        track.duration_seconds as f64,
                                        track.captured_at_unix_ms,
                                    );
                                }
                                let notice: Option<(&str, String, String)> = None;
                                if !(same_song && !state.lines.is_empty()) && changed_song {
                                    state.stats.begin(&track);
                                    state.lines.clear();
                                    state.lyrics_audio_id.clear();
                                    state.lyrics_word_synced = false;
                                    state.lyrics_fetch_id = state.lyrics_fetch_id.wrapping_add(1);
                                    if let Some(audio_id) = track.audio_id.as_deref() {
                                        if let Some(lines) = state.lyrics_cache.get(audio_id) {
                                            state.lines = lines;
                                            state.lyrics_audio_id = audio_id.to_string();
                                            state.lyrics_word_synced = true;
                                            state.lyrics_status = "Letra sincronizada palabra a palabra · Suno".into();
                                        } else {
                                            state.lyrics_status = "Buscando letra en vivo…".into();
                                            state.lyrics_wait_started = Some(std::time::Instant::now());
                                        }
                                    } else {
                                        state.lyrics_status = "Buscando letra en vivo…".into();
                                        state.lyrics_wait_started = Some(std::time::Instant::now());
                                    }
                                    let need_lyrics = state.lines.is_empty() && !track.is_sample;
                                    let need_style = track.style.trim().is_empty() || !track.is_sample;
                                    if track.is_sample && state.lines.is_empty() {
                                        state.lyrics_status = "Sample".into();
                                        state.lyrics_wait_started = None;
                                        state.lyrics_fallback_pending = false;
                                    }
                                    if need_lyrics || need_style {
                                        state.lyrics_fallback_pending = need_lyrics;
                                        fallback_job = Some((
                                            state.lyrics_fetch_id,
                                            track.clone(),
                                            need_lyrics,
                                            need_style,
                                        ));
                                    }
                                    remember_song(&mut state.history, &track);
                                } else if same_song
                                    && track.has_track
                                    && state.lines.is_empty()
                                    && !track.is_sample
                                    && !state.lyrics_fallback_pending
                                    && state.lyrics_wait_started.is_some_and(|started| {
                                        started.elapsed() >= std::time::Duration::from_secs(12)
                                    })
                                {
                                    state.lyrics_status = "Buscando letra en vivo…".into();
                                    state.lyrics_wait_started = Some(std::time::Instant::now());
                                    state.lyrics_fetch_id = state.lyrics_fetch_id.wrapping_add(1);
                                    state.lyrics_fallback_pending = true;
                                    fallback_job = Some((
                                        state.lyrics_fetch_id,
                                        track.clone(),
                                        true,
                                        track.style.trim().is_empty(),
                                    ));
                                }
                                state.track = track;
                                schedule_track_notice(&mut state, changed_song);
                                notice
                            }
                            BridgeEvent::Lyrics { audio_id, payload } => {
                                let current_id = state.track.audio_id.clone().unwrap_or_default();
                                if current_id.is_empty() || current_id != audio_id {
                                    None
                                } else if payload.contains("\"status\":\"login\"") {
                                    state.lyrics_status = "Inicia sesión en Suno para ver la letra en vivo".into();
                                    None
                                } else if payload.contains("\"status\":\"missing\"") {
                                    if state.lines.is_empty() && !state.lyrics_fallback_pending {
                                        state.lyrics_status = "No llegó la letra. Recarga la extensión y la pestaña de Suno.".into();
                                    }
                                    None
                                } else {
                                    let lines = parse_aligned(&payload);
                                    if lines.is_empty() {
                                        if state.lines.is_empty() {
                                            state.lyrics_status = "Suno no devolvió tiempos de letra".into();
                                        }
                                    } else {
                                        state.lyrics_cache.set(&audio_id, lines.clone());
                                        state.lyrics_status = "Letra sincronizada palabra a palabra · Suno".into();
                                        state.lines = lines;
                                        state.lyrics_audio_id = audio_id;
                                        state.lyrics_word_synced = true;
                                        state.lyrics_fallback_pending = false;
                                        state.lyrics_wait_started = None;
                                    }
                                    None
                                }
                            }
                        }
                    };
                    if let Some((kind, title, body)) = notice {
                        record_notice(&app, &engine, kind, &title, &body);
                    }
                    if let Some((fetch_id, track, need_lyrics, need_style)) = fallback_job {
                        spawn_lyrics_fallback(
                            engine.clone(),
                            fetch_id,
                            track,
                            need_lyrics,
                            need_style,
                        );
                    }
                }
                _ = ticks.tick() => {
                    {
                        let mut state = engine.lock().expect("engine");
                        let playing = state.track.is_playing;
                        let position = state.clock.position();
                        state.stats.tick(playing, position);
                        if state.lines.is_empty()
                            && state.lyrics_status.starts_with("Buscando letra")
                            && !state.lyrics_fallback_pending
                            && state
                                .lyrics_wait_started
                                .is_some_and(|started| started.elapsed() >= std::time::Duration::from_secs(10))
                        {
                            state.lyrics_status = if state.track.is_sample {
                                "Sample".into()
                            } else {
                                "Solo instrumental".into()
                            };
                        }
                    }
                    let due_notice = {
                        let mut state = engine.lock().expect("engine");
                        take_due_track_notice(&mut state)
                    };
                    if let Some((kind, title, body)) = due_notice {
                        record_notice(&app, &engine, &kind, &title, &body);
                    }
                    let snapshot = engine.lock().expect("engine").snapshot();
                    let _ = app.emit("playback", &snapshot);
                    update_taskbar(&app, &snapshot);
                    if let Some(tray) = app.tray_by_id("tray") {
                        let tooltip = tray_tooltip(&engine.lock().expect("engine"));
                        let _ = tray.set_tooltip(Some(tooltip));
                    }
                    if let Some(tray_state) = app.try_state::<TrayMediaItems>() {
                        let label = if snapshot.has_track && snapshot.playing {
                            "Pausar"
                        } else {
                            "Reanudar"
                        };
                        let _ = tray_state.play_pause.set_text(label);
                    }

                    let (settings, track, position, fingerprint, lyric) = {
                        let state = engine.lock().expect("engine");
                        (
                            state.settings().clone(),
                            state.track.clone(),
                            state.clock.position(),
                            state.track.fingerprint(),
                            state.current_lyric(),
                        )
                    };
                    let due = last_presence.elapsed() >= std::time::Duration::from_secs(4);
                    let changed = fingerprint != engine.lock().expect("engine").last_fingerprint;
                    if due || changed {
                        last_presence = std::time::Instant::now();
                        let status = match discord.publish(&settings, &track, position, &lyric).await {
                            Ok(message) => message,
                            Err(message) => {
                                let mut state = engine.lock().expect("engine");
                                remember_error(&mut state.errors, &message);
                                let notify = state.settings().notify_on_errors
                                    && state.discord != message;
                                drop(state);
                                if notify {
                                    record_notice(&app, &engine, "error", "Discord", &message);
                                }
                                message
                            }
                        };
                        let mut state = engine.lock().expect("engine");
                        state.discord = status;
                        state.discord_user_id = discord.user_id().to_string();
                        if !developer_authorized(&state.discord_user_id) {
                            state.user_preview = false;
                        }
                        state.last_fingerprint = fingerprint;
                    }
                }
            }
        }
    });
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    if install::finish_pending_uninstall() {
        return;
    }
    let store = load_store();
    let projects = load_projects(&store);
    let engine = Arc::new(Mutex::new(Engine {
        store,
        track: TrackInfo::default(),
        clock: PlaybackClock::default(),
        lines: Vec::new(),
        lyrics_audio_id: String::new(),
        lyrics_status: "La letra aparecerá aquí".into(),
        bridge: "Iniciando conector…".into(),
        discord: "Discord en espera".into(),
        last_fingerprint: String::new(),
        history: load_history(),
        offsets: LyricsOffsetStore::load(),
        toasts: load_toasts(),
        stats: ListeningStats::load(),
        lyrics_cache: LyricsCache::default(),
        session_started: timeutil::rfc3339_localish(),
        lyrics_wait_started: None,
        lyrics_fetch_id: 0,
        lyrics_word_synced: false,
        lyrics_fallback_pending: false,
        last_report: String::new(),
        last_report_at: None,
        errors: load_errors(),
        projects,
        sources: Vec::new(),
        discord_user_id: String::new(),
        user_preview: false,
        bridge_theme: Arc::new(Mutex::new(String::new())),
        bridge_commands: Arc::new(Mutex::new(std::collections::VecDeque::new())),
        live_extension_version: String::new(),
        last_update_notice_version: String::new(),
        last_track_notice_key: String::new(),
        last_track_notice_label: String::new(),
        previous_track_notice_key: String::new(),
        last_track_notice_at: None,
        pending_track_notice: None,
    }));
    {
        let state = engine.lock().expect("engine");
        let theme = state.store.values.theme.clone();
        if let Ok(mut live) = state.bridge_theme.lock() {
            *live = theme;
        }
    }

    tauri::Builder::default()
        .plugin(tauri_plugin_notification::init())
        .plugin(tauri_plugin_single_instance::init(|app, args, _cwd| {
            let incoming_setup = args.first().is_some_and(|path| {
                std::path::Path::new(path)
                    .file_name()
                    .and_then(|name| name.to_str())
                    .is_some_and(|name| name.to_ascii_lowercase().contains("setup"))
            });
            if let Some(mode) = install::mode_from_args(&args).or(incoming_setup.then_some("setup"))
            {
                let current = std::env::current_exe().ok();
                let incoming = args.first().map(std::path::PathBuf::from);
                if incoming
                    .as_ref()
                    .zip(current.as_ref())
                    .is_some_and(|(left, right)| left != right)
                {
                    let _ = install::relaunch_after_exit(&args);
                    app.exit(0);
                    return;
                }
                if let Some(session) = app.try_state::<SetupSession>() {
                    if let Ok(mut current_mode) = session.mode.lock() {
                        *current_mode = mode.to_string();
                    }
                }
                hide_player_windows(app);
                let _ = show_setup_window(app);
                let _ = app.emit("setup-mode", mode);
            } else {
                show_main_window(app);
            }
        }))
        .manage(engine.clone())
        .manage(watch::channel(0u64).0)
        .manage(SetupSession::new())
        .invoke_handler(tauri::generate_handler![
            get_snapshot,
            open_song,
            open_history_song,
            open_external,
            save_settings,
            toggle_mini,
            close_mini,
            toggle_float,
            close_float,
            cycle_float_mode,
            show_main,
            cycle_mini_shape,
            nudge_lyrics,
            toggle_history_favorite,
            mute_notices,
            export_history,
            check_for_updates,
            load_release_notes,
            load_about_repos,
            save_project,
            delete_saved_project,
            toggle_project_pin,
            duplicate_saved_project,
            make_qr,
            load_suno_feed,
            check_suno_feed,
            mark_suno_feed_read,
            restart_bridge,
            open_extension_folder,
            open_browser_extensions,
            open_project_link,
            test_discord,
            clear_presence,
            diagnose_connection,
            repair_connection,
            launch_discord,
            reload_extension,
            send_media_command,
            open_local_config,
            open_updates_cache,
            open_extension_manifest,
            set_user_preview,
            reextract_extension,
            refetch_lyrics,
            preview_notice,
            setup_info,
            start_install,
            start_uninstall,
            launch_installed,
            close_setup,
            open_setup,
            open_uninstall,
            download_update,
            install_downloaded_update,
            postpone_update
        ])
        .manage(PendingUpdate::default())
        .manage(CheckGate::default())
        .setup(move |app| {
            register_notification_identity();
            if install::launch_mode() != "app" {
                hide_player_windows(app.handle());
                show_setup_window(app.handle())?;
                return Ok(());
            }
            if install::starts_in_background() {
                hide_player_windows(app.handle());
            }
            let settings = engine.lock().expect("engine").settings().clone();
            let _ = startup::clear_legacy_startup();
            if let (Ok(current), installed) = (std::env::current_exe(), install::installed_exe()) {
                if current == installed {
                    let _ = startup::apply_start_with_windows(settings.start_with_windows);
                }
            }
            let play_pause =
                MenuItem::with_id(app, "play-pause", "Pausar / Reanudar", true, None::<&str>)?;
            let next_track =
                MenuItem::with_id(app, "next-track", "Siguiente canción", true, None::<&str>)?;
            let prev_track =
                MenuItem::with_id(app, "prev-track", "Canción anterior", true, None::<&str>)?;
            let sep_media = PredefinedMenuItem::separator(app)?;
            let show = MenuItem::with_id(app, "show", "Abrir SunoSync", true, None::<&str>)?;
            let mini = MenuItem::with_id(app, "mini", "Mini reproductor", true, None::<&str>)?;
            let float = MenuItem::with_id(app, "float", "Letras flotantes", true, None::<&str>)?;
            let open_song_item =
                MenuItem::with_id(app, "open-song", "Abrir canción actual", true, None::<&str>)?;
            let copy = MenuItem::with_id(app, "copy", "Copiar canción", true, None::<&str>)?;
            let mute =
                MenuItem::with_id(app, "mute", "Silenciar avisos 30 min", true, None::<&str>)?;
            let hide = MenuItem::with_id(app, "hide", "Ocultar ventana", true, None::<&str>)?;
            let quit = MenuItem::with_id(app, "quit", "Salir", true, None::<&str>)?;
            let menu = Menu::with_items(
                app,
                &[
                    &play_pause,
                    &next_track,
                    &prev_track,
                    &sep_media,
                    &show,
                    &mini,
                    &float,
                    &open_song_item,
                    &copy,
                    &mute,
                    &hide,
                    &quit,
                ],
            )?;
            app.manage(TrayMediaItems {
                play_pause: play_pause.clone(),
            });

            let mut tray = TrayIconBuilder::with_id("tray")
                .menu(&menu)
                .tooltip("SunoSync by aarideev")
                .show_menu_on_left_click(false)
                .on_menu_event(|app, event| match event.id.as_ref() {
                    "play-pause" => {
                        let engine = engine_state(app).inner().clone();
                        let _ = queue_media_command(&engine, "toggle-play");
                    }
                    "next-track" => {
                        let engine = engine_state(app).inner().clone();
                        let _ = queue_media_command(&engine, "next");
                    }
                    "prev-track" => {
                        let engine = engine_state(app).inner().clone();
                        let _ = queue_media_command(&engine, "prev");
                    }
                    "show" => show_main_window(app),
                    "mini" => toggle_mini_player(app),
                    "float" => toggle_floating_lyrics(app),
                    "open-song" => {
                        let engine = engine_state(app);
                        let url = engine
                            .lock()
                            .expect("engine")
                            .track
                            .page_url
                            .clone()
                            .unwrap_or_else(|| "https://suno.com".into());
                        let _ = open_url(&url);
                    }
                    "copy" => {
                        let _ = app.emit("copy-track", ());
                    }
                    "mute" => {
                        let engine = engine_state(app).inner().clone();
                        let _ = mute_notices_inner(&engine, 30);
                        let _ = app.emit("playback", engine.lock().expect("engine").snapshot());
                    }
                    "hide" => {
                        if let Some(window) = app.get_webview_window("main") {
                            hide_main_to_background(app, &window);
                        }
                    }
                    "quit" => {
                        let engine = engine_state(app).inner().clone();
                        remember_window_position(app, &engine, "main");
                        remember_window_position(app, &engine, "mini");
                        remember_window_position(app, &engine, "float");
                        engine.lock().expect("engine").stats.close_open();
                        let mut state = engine.lock().expect("engine");
                        let _ = persist(&mut state);
                        app.exit(0);
                    }
                    _ => {}
                })
                .on_tray_icon_event(|tray, event| {
                    if let TrayIconEvent::Click {
                        button: MouseButton::Left,
                        button_state: MouseButtonState::Up,
                        ..
                    } = event
                    {
                        show_main_window(tray.app_handle());
                    }
                });

            if let Some(icon) = app.default_window_icon() {
                tray = tray.icon(icon.clone());
            }
            tray.build(app)?;

            if let Some(main) = app.get_webview_window("main") {
                let settings = engine.lock().expect("engine").settings().clone();
                let saved_width = settings
                    .window_width
                    .filter(|value| value.is_finite() && *value >= 1000.0);
                let saved_height = settings
                    .window_height
                    .filter(|value| value.is_finite() && *value >= 760.0);
                if let (Some(width), Some(height)) = (saved_width, saved_height) {
                    let _ = main.set_size(LogicalSize::new(width, height));
                }
                let mut position_restored = false;
                if let (Some(left), Some(top)) = (settings.window_left, settings.window_top) {
                    let scale = main.scale_factor().unwrap_or(1.0);
                    let width = saved_width.unwrap_or(1240.0) * scale;
                    let height = saved_height.unwrap_or(880.0) * scale;
                    if rect_visible_on_screens(
                        left * scale,
                        top * scale,
                        width,
                        height,
                        &physical_screens(&main),
                    ) {
                        let _ = main.set_position(LogicalPosition::new(left, top));
                        position_restored = true;
                    }
                }
                if !position_restored
                    && (settings.window_left.is_some() || settings.window_top.is_some())
                {
                    let mut state = engine.lock().expect("engine");
                    state.store.values.window_left = None;
                    state.store.values.window_top = None;
                    let _ = persist(&mut state);
                }
                if settings.window_maximized {
                    let _ = main.maximize();
                }
                let engine_for_main = engine.clone();
                let handle = app.handle().clone();
                main.on_window_event(move |event| {
                    if matches!(event, WindowEvent::Moved(_) | WindowEvent::Resized(_)) {
                        remember_window_position(&handle, &engine_for_main, "main");
                    }
                });
            }

            if let Some(mini) = app.get_webview_window("mini") {
                let engine = engine.clone();
                let handle = app.handle().clone();
                mini.on_window_event(move |event| match event {
                    WindowEvent::CloseRequested { api, .. } => {
                        api.prevent_close();
                        hide_mini_player(&handle, &engine, true);
                    }
                    WindowEvent::Moved(_) => {
                        remember_window_position(&handle, &engine, "mini");
                    }
                    _ => {}
                });
            }

            if let Some(float) = app.get_webview_window("float") {
                let engine = engine.clone();
                let handle = app.handle().clone();
                float.on_window_event(move |event| match event {
                    WindowEvent::CloseRequested { api, .. } => {
                        api.prevent_close();
                        hide_floating_lyrics(&handle, &engine, true);
                    }
                    WindowEvent::Moved(_) => {
                        remember_window_position(&handle, &engine, "float");
                    }
                    _ => {}
                });
            }

            if engine.lock().expect("engine").store.values.mini_player_open {
                show_mini_player(app.handle(), &engine);
            } else if let Some(mini) = app.get_webview_window("mini") {
                let _ = mini.hide();
            }

            if engine
                .lock()
                .expect("engine")
                .store
                .values
                .floating_lyrics_open
            {
                show_floating_lyrics(app.handle(), &engine);
            } else if let Some(float) = app.get_webview_window("float") {
                let _ = float.hide();
            }

            start_engine(app.handle().clone(), engine.clone());
            #[cfg(desktop)]
            register_global_hotkeys(app.handle())?;
            Ok(())
        })
        .on_window_event(|window, event| {
            if window.label() == "main" {
                if let WindowEvent::CloseRequested { api, .. } = event {
                    api.prevent_close();
                    let app = window.app_handle().clone();
                    if let Some(main) = app.get_webview_window("main") {
                        hide_main_to_background(&app, &main);
                    }
                }
            }
        })
        .run(tauri::generate_context!())
        .expect("error while running SunoSync");
}

#[derive(Default)]
struct PendingUpdate {
    path: Mutex<Option<String>>,
    version: Mutex<Option<String>>,
}

#[derive(Default)]
struct CheckGate(Mutex<bool>);

struct TrayMediaItems {
    play_pause: MenuItem<tauri::Wry>,
}

fn remember_pending_update(pending: &PendingUpdate, package: &updater::UpdatePackage) {
    if package.ready {
        *pending.path.lock().expect("update") = Some(package.installer_path.clone());
        *pending.version.lock().expect("update") = Some(package.version.clone());
    } else {
        *pending.path.lock().expect("update") = None;
        *pending.version.lock().expect("update") = None;
    }
}

async fn wait_for_gate(gate: &CheckGate) {
    loop {
        {
            let mut busy = gate.0.lock().expect("gate");
            if !*busy {
                *busy = true;
                return;
            }
        }
        tokio::time::sleep(std::time::Duration::from_millis(120)).await;
    }
}

fn try_gate(gate: &CheckGate) -> bool {
    let mut busy = gate.0.lock().expect("gate");
    if *busy {
        false
    } else {
        *busy = true;
        true
    }
}

fn release_gate(gate: &CheckGate) {
    *gate.0.lock().expect("gate") = false;
}

async fn run_suno_feed_check(app: &tauri::AppHandle, engine: &Arc<Mutex<Engine>>) -> SunoFeedView {
    let view = check_feed().await;
    let notify = {
        let state = engine.lock().expect("engine");
        state.settings().notify_on_suno_uploads && !view.new_titles.is_empty()
    };
    if notify {
        for title in view.new_titles.iter().take(3) {
            record_notice(app, engine, "upload", "Nueva canción de @aarideev", title);
        }
    }
    let _ = app.emit("suno-feed", &view);
    view
}

fn start_periodic_checks(app: tauri::AppHandle, engine: Arc<Mutex<Engine>>) {
    tauri::async_runtime::spawn(async move {
        tokio::time::sleep(std::time::Duration::from_secs(8)).await;
        loop {
            run_automatic_update_check(&app, &engine).await;
            run_suno_feed_check(&app, &engine).await;
            tokio::time::sleep(std::time::Duration::from_secs(5 * 60)).await;
        }
    });
}

async fn run_automatic_update_check(app: &tauri::AppHandle, engine: &Arc<Mutex<Engine>>) {
    let Some(gate) = app.try_state::<CheckGate>() else {
        return;
    };
    if !try_gate(&gate) {
        return;
    }
    let package = updater::download_latest(|_| {}).await;
    release_gate(&gate);
    let Ok(package) = package else {
        return;
    };
    if let Some(pending) = app.try_state::<PendingUpdate>() {
        remember_pending_update(&pending, &package);
    }
    let _ = app.emit("update-status", &package);
    if !package.ready {
        return;
    }
    let should_notify = {
        let mut state = engine.lock().expect("engine");
        let declined = state
            .store
            .values
            .last_declined_update_version
            .eq_ignore_ascii_case(&package.version);
        let already = state
            .last_update_notice_version
            .eq_ignore_ascii_case(&package.version);
        let notify = state.settings().notify_on_updates && !declined && !already;
        if notify {
            state.last_update_notice_version = package.version.clone();
        }
        notify
    };
    if should_notify {
        record_notice(
            app,
            engine,
            "update",
            &format!("Lista para instalar v{}", package.version),
            "La actualización ya está descargada y verificada.",
        );
    }
}

struct SetupSession {
    mode: Mutex<String>,
    launched_as_setup: bool,
    finished_uninstall: Mutex<bool>,
}

impl SetupSession {
    fn new() -> Self {
        Self {
            mode: Mutex::new(install::launch_mode().to_string()),
            launched_as_setup: install::launch_mode() != "app",
            finished_uninstall: Mutex::new(false),
        }
    }

    fn mode(&self) -> String {
        self.mode
            .lock()
            .map(|mode| mode.clone())
            .unwrap_or_else(|_| "setup".into())
    }
}

fn hide_player_windows(app: &tauri::AppHandle) {
    if let Some(main) = app.get_webview_window("main") {
        let _ = main.hide();
    }
    if let Some(mini) = app.get_webview_window("mini") {
        let _ = mini.hide();
    }
    if let Some(float) = app.get_webview_window("float") {
        let _ = float.hide();
    }
}

fn current_setup_mode(app: &tauri::AppHandle) -> String {
    app.try_state::<SetupSession>()
        .map(|session| session.mode())
        .unwrap_or_else(|| install::launch_mode().to_string())
}

fn show_setup_window(app: &tauri::AppHandle) -> tauri::Result<()> {
    let mode = current_setup_mode(app);
    if let Some(window) = app.get_webview_window("setup") {
        let _ = window.set_title(install::window_title(&mode));
        let _ = window.show();
        let _ = window.set_focus();
        return Ok(());
    }
    WebviewWindowBuilder::new(app, "setup", WebviewUrl::App("setup.html".into()))
        .title(install::window_title(&mode))
        .inner_size(860.0, 560.0)
        .resizable(false)
        .decorations(false)
        .center()
        .build()?;
    Ok(())
}

#[tauri::command]
fn setup_info(session: tauri::State<SetupSession>) -> install::SetupInfo {
    let mut info = install::setup_info();
    info.mode = session.mode();
    info
}

#[tauri::command]
async fn start_install(app: tauri::AppHandle, desktop_shortcut: bool) -> Result<(), String> {
    tauri::async_runtime::spawn_blocking(move || {
        install::install(desktop_shortcut, |progress| {
            let _ = app.emit("setup-progress", progress);
        })
    })
    .await
    .map_err(|error| error.to_string())?
}

#[tauri::command]
async fn start_uninstall(app: tauri::AppHandle, remove_setup_logs: bool) -> Result<(), String> {
    tauri::async_runtime::spawn_blocking({
        let app = app.clone();
        move || {
            install::uninstall(remove_setup_logs, |progress| {
                let _ = app.emit("setup-progress", progress);
            })
        }
    })
    .await
    .map_err(|error| error.to_string())??;
    if let Some(session) = app.try_state::<SetupSession>() {
        if let Ok(mut done) = session.finished_uninstall.lock() {
            *done = true;
        }
    }
    Ok(())
}

#[tauri::command]
fn launch_installed() -> Result<(), String> {
    install::launch_installed()
}

#[tauri::command]
fn close_setup(app: tauri::AppHandle) {
    let session = app.try_state::<SetupSession>();
    let launched_as_setup = session
        .as_ref()
        .map(|session| session.launched_as_setup)
        .unwrap_or_else(|| install::launch_mode() != "app");
    let finished_uninstall = session
        .as_ref()
        .and_then(|session| session.finished_uninstall.lock().ok().map(|done| *done))
        .unwrap_or(false);
    if launched_as_setup || finished_uninstall {
        app.exit(0);
        return;
    }
    if let Some(window) = app.get_webview_window("setup") {
        let _ = window.close();
    }
    show_main_window(&app);
}

#[tauri::command]
fn open_setup() -> Result<(), String> {
    install::launch_setup()
}

#[tauri::command]
fn open_uninstall() -> Result<(), String> {
    install::launch_uninstall()
}

#[tauri::command]
async fn download_update(
    app: tauri::AppHandle,
    pending: tauri::State<'_, PendingUpdate>,
    gate: tauri::State<'_, CheckGate>,
) -> Result<updater::UpdatePackage, String> {
    wait_for_gate(&gate).await;
    let package = updater::download_latest(|progress| {
        let _ = app.emit("update-progress", progress);
    })
    .await;
    release_gate(&gate);
    let package = package?;
    remember_pending_update(&pending, &package);
    Ok(package)
}

#[tauri::command]
fn install_downloaded_update(
    app: tauri::AppHandle,
    engine: tauri::State<Arc<Mutex<Engine>>>,
    pending: tauri::State<PendingUpdate>,
) -> Result<(), String> {
    let path = pending
        .path
        .lock()
        .expect("update")
        .clone()
        .ok_or_else(|| "Todavía no hay una actualización verificada.".to_string())?;
    {
        let mut state = engine.lock().expect("engine");
        state.store.values.last_declined_update_version.clear();
        persist(&mut state)?;
    }
    install::launch_update_installer_after_exit(std::path::Path::new(&path))?;
    app.exit(0);
    Ok(())
}

#[tauri::command]
fn postpone_update(
    engine: tauri::State<Arc<Mutex<Engine>>>,
    pending: tauri::State<PendingUpdate>,
    version: Option<String>,
) -> Result<String, String> {
    let version = version
        .filter(|value| !value.trim().is_empty())
        .or_else(|| pending.version.lock().expect("update").clone())
        .ok_or_else(|| "No hay una versión pendiente que posponer.".to_string())?;
    let mut state = engine.lock().expect("engine");
    state.store.values.last_declined_update_version = version.clone();
    persist(&mut state)?;
    Ok(format!("Actualización v{version} pospuesta."))
}

fn mute_notices_inner(engine: &Arc<Mutex<Engine>>, minutes: i64) -> Result<(), String> {
    let mut state = engine.lock().expect("engine");
    state.store.values.notifications_muted_until = Some(timeutil::local_plus_minutes(minutes));
    persist(&mut state)
}

#[cfg(test)]
mod tests {
    use super::*;

    const SCREEN: (f64, f64, f64, f64) = (0.0, 0.0, 1920.0, 1080.0);

    #[test]
    fn rejects_minimized_offscreen_coordinates() {
        assert!(!rect_visible_on_screens(
            -32000.0,
            0.0,
            1304.0,
            1036.0,
            &[SCREEN]
        ));
        assert!(!rect_visible_on_screens(
            100.0,
            -32000.0,
            1304.0,
            1036.0,
            &[SCREEN]
        ));
    }

    #[test]
    fn rejects_windows_entirely_outside_available_screens() {
        assert!(!rect_visible_on_screens(
            2000.0,
            100.0,
            1304.0,
            1036.0,
            &[SCREEN]
        ));
        assert!(!rect_visible_on_screens(
            100.0,
            1200.0,
            1304.0,
            1036.0,
            &[SCREEN]
        ));
        assert!(!rect_visible_on_screens(
            f64::NAN,
            100.0,
            1304.0,
            1036.0,
            &[SCREEN]
        ));
    }

    #[test]
    fn accepts_positions_with_enough_visible_area() {
        assert!(rect_visible_on_screens(
            100.0,
            100.0,
            1304.0,
            1036.0,
            &[SCREEN]
        ));
        assert!(rect_visible_on_screens(
            1800.0,
            100.0,
            1304.0,
            1036.0,
            &[SCREEN]
        ));
        assert!(!rect_visible_on_screens(
            1801.0,
            100.0,
            1304.0,
            1036.0,
            &[SCREEN]
        ));
    }

    #[test]
    fn accepts_a_window_on_a_secondary_monitor_to_the_left() {
        let left_screen = (-1920.0, 0.0, 1920.0, 1080.0);
        assert!(rect_visible_on_screens(
            -1500.0,
            100.0,
            1304.0,
            1036.0,
            &[SCREEN, left_screen]
        ));
    }
}
