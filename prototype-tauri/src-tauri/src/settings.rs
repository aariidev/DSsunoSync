use serde::{Deserialize, Serialize};
use serde_json::{Map, Value};
use std::{env, fs, path::PathBuf};

pub const DEFAULT_DISCORD_APPLICATION_ID: &str = "1546823738102784070";

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct AppSettings {
    #[serde(default)]
    pub bridge_token: String,
    #[serde(default)]
    pub discord_application_id: String,
    #[serde(default = "default_true")]
    pub enabled: bool,
    #[serde(default = "default_theme")]
    pub theme: String,
    #[serde(default)]
    pub private_mode: bool,
    #[serde(default = "default_true")]
    pub discord_second_button: bool,
    #[serde(default = "default_playing_details")]
    pub playing_details_template: String,
    #[serde(default = "default_playing_state")]
    pub playing_state_template: String,
    #[serde(default = "default_paused_details")]
    pub paused_details_template: String,
    #[serde(default = "default_paused_state")]
    pub paused_presence_text: String,
    #[serde(default = "default_activity_name")]
    pub discord_activity_name: String,
    #[serde(default = "default_true")]
    pub discord_show_cover: bool,
    #[serde(default = "default_true")]
    pub discord_show_timer: bool,
    #[serde(default = "default_true")]
    pub discord_first_button: bool,
    #[serde(default = "default_button_label")]
    pub discord_button_label: String,
    #[serde(default = "default_second_button_label")]
    pub discord_second_button_label: String,
    #[serde(default)]
    pub discord_hover_template: String,
    #[serde(default = "default_private_details")]
    pub private_details_template: String,
    #[serde(default = "default_private_state")]
    pub private_state_template: String,
    #[serde(default)]
    pub mini_player_open: bool,
    #[serde(default)]
    pub mini_player_left: Option<f64>,
    #[serde(default)]
    pub mini_player_top: Option<f64>,
    #[serde(default = "default_mini_shape")]
    pub mini_player_shape: String,
    #[serde(default)]
    pub notify_on_track_changes: bool,
    #[serde(default = "default_true")]
    pub notify_native_tracks: bool,
    #[serde(default = "default_true")]
    pub notify_on_updates: bool,
    #[serde(default = "default_true")]
    pub notify_on_errors: bool,
    #[serde(default)]
    pub start_with_windows: bool,
    #[serde(default)]
    pub compact_mode: bool,
    #[serde(default = "default_true")]
    pub cover_tint_enabled: bool,
    #[serde(default)]
    pub quiet_hours_enabled: bool,
    #[serde(default = "default_quiet_start")]
    pub quiet_hours_start: i32,
    #[serde(default = "default_quiet_end")]
    pub quiet_hours_end: i32,
    #[serde(default)]
    pub notifications_muted_until: Option<String>,
    #[serde(default)]
    pub onboarding_completed: bool,
    #[serde(default)]
    pub floating_lyrics_open: bool,
    #[serde(default = "default_float_mode")]
    pub floating_lyrics_mode: String,
    #[serde(default)]
    pub floating_lyrics_left: Option<f64>,
    #[serde(default)]
    pub floating_lyrics_top: Option<f64>,
    #[serde(default)]
    pub window_left: Option<f64>,
    #[serde(default)]
    pub window_top: Option<f64>,
    #[serde(default)]
    pub window_width: Option<f64>,
    #[serde(default)]
    pub window_height: Option<f64>,
    #[serde(default)]
    pub window_maximized: bool,
    #[serde(default = "default_toast_duration")]
    pub toast_duration: String,
    #[serde(default = "default_true")]
    pub notify_on_suno_uploads: bool,
    #[serde(default)]
    pub preferred_source_id: String,
    #[serde(default)]
    pub last_declined_update_version: String,
}

fn default_true() -> bool {
    true
}
fn default_theme() -> String {
    "rose".into()
}
fn default_playing_details() -> String {
    "{cancion}".into()
}
fn default_playing_state() -> String {
    "{artista}".into()
}
fn default_paused_details() -> String {
    "{cancion}".into()
}
fn default_paused_state() -> String {
    "En pausa · {artista}".into()
}
fn default_activity_name() -> String {
    "Suno".into()
}
fn default_button_label() -> String {
    "Escuchar en Suno".into()
}
fn default_second_button_label() -> String {
    "Ver perfil".into()
}
fn default_private_details() -> String {
    "Escuchando en Suno".into()
}
fn default_private_state() -> String {
    "Modo privado".into()
}
fn default_mini_shape() -> String {
    "card".into()
}
fn default_quiet_start() -> i32 {
    23
}
fn default_quiet_end() -> i32 {
    8
}
fn default_float_mode() -> String {
    "island".into()
}
fn default_toast_duration() -> String {
    "normal".into()
}

pub fn normalize_toast_duration(value: &str) -> String {
    match value {
        "short" | "long" => value.to_string(),
        _ => "normal".into(),
    }
}

impl AppSettings {
    pub fn effective_discord_application_id(&self) -> String {
        let custom = self.discord_application_id.trim();
        if crate::discord::valid_app_id(custom) {
            custom.to_string()
        } else {
            DEFAULT_DISCORD_APPLICATION_ID.to_string()
        }
    }

    pub fn custom_discord_application_id(&self) -> String {
        let custom = self.discord_application_id.trim();
        if custom.is_empty() || custom == DEFAULT_DISCORD_APPLICATION_ID {
            String::new()
        } else {
            custom.to_string()
        }
    }
}

impl Default for AppSettings {
    fn default() -> Self {
        Self {
            bridge_token: String::new(),
            discord_application_id: String::new(),
            enabled: true,
            theme: default_theme(),
            private_mode: false,
            discord_second_button: true,
            playing_details_template: default_playing_details(),
            playing_state_template: default_playing_state(),
            paused_details_template: default_paused_details(),
            paused_presence_text: default_paused_state(),
            discord_activity_name: default_activity_name(),
            discord_show_cover: true,
            discord_show_timer: true,
            discord_first_button: true,
            discord_button_label: default_button_label(),
            discord_second_button_label: default_second_button_label(),
            discord_hover_template: String::new(),
            private_details_template: default_private_details(),
            private_state_template: default_private_state(),
            mini_player_open: false,
            mini_player_left: None,
            mini_player_top: None,
            mini_player_shape: default_mini_shape(),
            notify_on_track_changes: false,
            notify_native_tracks: true,
            notify_on_updates: true,
            notify_on_errors: true,
            start_with_windows: false,
            compact_mode: false,
            cover_tint_enabled: true,
            quiet_hours_enabled: false,
            quiet_hours_start: default_quiet_start(),
            quiet_hours_end: default_quiet_end(),
            notifications_muted_until: None,
            onboarding_completed: false,
            floating_lyrics_open: false,
            floating_lyrics_mode: default_float_mode(),
            floating_lyrics_left: None,
            floating_lyrics_top: None,
            window_left: None,
            window_top: None,
            window_width: None,
            window_height: None,
            window_maximized: false,
            toast_duration: default_toast_duration(),
            notify_on_suno_uploads: true,
            preferred_source_id: String::new(),
            last_declined_update_version: String::new(),
        }
    }
}

#[derive(Debug, Clone)]
pub struct SettingsStore {
    pub document: Map<String, Value>,
    pub values: AppSettings,
}

pub fn settings_path() -> PathBuf {
    config_root()
        .join("Arideev")
        .join("SunoPresence")
        .join("settings.json")
}

pub fn local_data_dir() -> PathBuf {
    data_root().join("Arideev").join("SunoPresence")
}

fn config_root() -> PathBuf {
    #[cfg(windows)]
    {
        PathBuf::from(env::var_os("APPDATA").unwrap_or_default())
    }
    #[cfg(not(windows))]
    {
        env::var_os("XDG_CONFIG_HOME")
            .map(PathBuf::from)
            .unwrap_or_else(|| home_dir().join(".config"))
    }
}

fn data_root() -> PathBuf {
    #[cfg(windows)]
    {
        PathBuf::from(env::var_os("LOCALAPPDATA").unwrap_or_default())
    }
    #[cfg(not(windows))]
    {
        env::var_os("XDG_DATA_HOME")
            .map(PathBuf::from)
            .unwrap_or_else(|| home_dir().join(".local").join("share"))
    }
}

#[cfg(not(windows))]
fn home_dir() -> PathBuf {
    env::var_os("HOME")
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from("."))
}

pub fn load_store() -> SettingsStore {
    let path = settings_path();
    let backup = path.with_extension("json.bak");
    let document = read_document(&path)
        .or_else(|| read_document(&backup))
        .unwrap_or_default();
    let values = serde_json::from_value(Value::Object(document.clone())).unwrap_or_default();
    SettingsStore { document, values }
}

pub fn save_store(store: &mut SettingsStore) -> Result<(), String> {
    merge_known_fields(store);
    let path = settings_path();
    if let Some(directory) = path.parent() {
        fs::create_dir_all(directory).map_err(|error| error.to_string())?;
    }
    let json = serde_json::to_string_pretty(&Value::Object(store.document.clone()))
        .map_err(|error| error.to_string())?;
    let temporary = path.with_extension("json.tmp");
    let backup = path.with_extension("json.bak");
    fs::write(&temporary, json).map_err(|error| error.to_string())?;
    if path.exists() {
        let _ = fs::remove_file(&backup);
        fs::rename(&path, &backup).map_err(|error| error.to_string())?;
    }
    fs::rename(&temporary, &path).map_err(|error| error.to_string())?;
    Ok(())
}

pub fn token_is_valid(token: &str) -> bool {
    token.len() == 64 && token.bytes().all(|byte| byte.is_ascii_hexdigit())
}

pub fn valid_theme(theme: &str) -> bool {
    matches!(
        theme,
        "rose"
            | "lavender"
            | "ocean"
            | "sunset"
            | "forest"
            | "midnight"
            | "aurora"
            | "cyber"
            | "ember"
            | "neon"
            | "synthwave"
            | "frost"
            | "gold"
            | "wine"
            | "mint"
            | "moon"
            | "copper"
            | "corsair-rgb"
    )
}

pub fn normalize_shape(shape: &str) -> String {
    match shape {
        "bar" | "cover" => shape.to_string(),
        _ => "card".into(),
    }
}

pub fn normalize_float_mode(mode: &str) -> String {
    match mode {
        "bar" | "card" => mode.to_string(),
        _ => "island".into(),
    }
}

fn read_document(path: &PathBuf) -> Option<Map<String, Value>> {
    let text = fs::read_to_string(path).ok()?;
    match serde_json::from_str::<Value>(&text).ok()? {
        Value::Object(map) => Some(map),
        _ => None,
    }
}

fn merge_known_fields(store: &mut SettingsStore) {
    let values = &store.values;
    insert(
        &mut store.document,
        "BridgeToken",
        json_string(&values.bridge_token),
    );
    insert(
        &mut store.document,
        "DiscordApplicationId",
        json_string(&values.discord_application_id),
    );
    insert(&mut store.document, "Enabled", Value::Bool(values.enabled));
    insert(&mut store.document, "Theme", json_string(&values.theme));
    insert(
        &mut store.document,
        "PrivateMode",
        Value::Bool(values.private_mode),
    );
    insert(
        &mut store.document,
        "DiscordSecondButton",
        Value::Bool(values.discord_second_button),
    );
    insert(
        &mut store.document,
        "PlayingDetailsTemplate",
        json_string(&values.playing_details_template),
    );
    insert(
        &mut store.document,
        "PlayingStateTemplate",
        json_string(&values.playing_state_template),
    );
    insert(
        &mut store.document,
        "PausedDetailsTemplate",
        json_string(&values.paused_details_template),
    );
    insert(
        &mut store.document,
        "PausedPresenceText",
        json_string(&values.paused_presence_text),
    );
    insert(
        &mut store.document,
        "DiscordActivityName",
        json_string(&values.discord_activity_name),
    );
    insert(
        &mut store.document,
        "DiscordShowCover",
        Value::Bool(values.discord_show_cover),
    );
    insert(
        &mut store.document,
        "DiscordShowTimer",
        Value::Bool(values.discord_show_timer),
    );
    insert(
        &mut store.document,
        "DiscordFirstButton",
        Value::Bool(values.discord_first_button),
    );
    insert(
        &mut store.document,
        "DiscordButtonLabel",
        json_string(&values.discord_button_label),
    );
    insert(
        &mut store.document,
        "DiscordSecondButtonLabel",
        json_string(&values.discord_second_button_label),
    );
    insert(
        &mut store.document,
        "DiscordHoverTemplate",
        json_string(&values.discord_hover_template),
    );
    insert(
        &mut store.document,
        "PrivateDetailsTemplate",
        json_string(&values.private_details_template),
    );
    insert(
        &mut store.document,
        "PrivateStateTemplate",
        json_string(&values.private_state_template),
    );
    insert(
        &mut store.document,
        "MiniPlayerOpen",
        Value::Bool(values.mini_player_open),
    );
    insert_optional_f64(
        &mut store.document,
        "MiniPlayerLeft",
        values.mini_player_left,
    );
    insert_optional_f64(&mut store.document, "MiniPlayerTop", values.mini_player_top);
    insert(
        &mut store.document,
        "MiniPlayerShape",
        json_string(&normalize_shape(&values.mini_player_shape)),
    );
    insert(
        &mut store.document,
        "NotifyOnTrackChanges",
        Value::Bool(values.notify_on_track_changes),
    );
    insert(
        &mut store.document,
        "NotifyNativeTracks",
        Value::Bool(values.notify_native_tracks),
    );
    insert(
        &mut store.document,
        "NotifyOnUpdates",
        Value::Bool(values.notify_on_updates),
    );
    insert(
        &mut store.document,
        "NotifyOnErrors",
        Value::Bool(values.notify_on_errors),
    );
    insert(
        &mut store.document,
        "StartWithWindows",
        Value::Bool(values.start_with_windows),
    );
    insert(
        &mut store.document,
        "CompactMode",
        Value::Bool(values.compact_mode),
    );
    insert(
        &mut store.document,
        "CoverTintEnabled",
        Value::Bool(values.cover_tint_enabled),
    );
    insert(
        &mut store.document,
        "QuietHoursEnabled",
        Value::Bool(values.quiet_hours_enabled),
    );
    insert(
        &mut store.document,
        "QuietHoursStart",
        Value::Number(values.quiet_hours_start.clamp(0, 23).into()),
    );
    insert(
        &mut store.document,
        "QuietHoursEnd",
        Value::Number(values.quiet_hours_end.clamp(0, 23).into()),
    );
    match &values.notifications_muted_until {
        Some(value) => insert(
            &mut store.document,
            "NotificationsMutedUntil",
            json_string(value),
        ),
        None => insert(&mut store.document, "NotificationsMutedUntil", Value::Null),
    }
    insert(
        &mut store.document,
        "OnboardingCompleted",
        Value::Bool(values.onboarding_completed),
    );
    insert(
        &mut store.document,
        "FloatingLyricsOpen",
        Value::Bool(values.floating_lyrics_open),
    );
    insert(
        &mut store.document,
        "FloatingLyricsMode",
        json_string(&normalize_float_mode(&values.floating_lyrics_mode)),
    );
    insert_optional_f64(
        &mut store.document,
        "FloatingLyricsLeft",
        values.floating_lyrics_left,
    );
    insert_optional_f64(
        &mut store.document,
        "FloatingLyricsTop",
        values.floating_lyrics_top,
    );
    insert_optional_f64(&mut store.document, "WindowLeft", values.window_left);
    insert_optional_f64(&mut store.document, "WindowTop", values.window_top);
    insert_optional_f64(&mut store.document, "WindowWidth", values.window_width);
    insert_optional_f64(&mut store.document, "WindowHeight", values.window_height);
    insert(
        &mut store.document,
        "WindowMaximized",
        Value::Bool(values.window_maximized),
    );
    insert(
        &mut store.document,
        "ToastDuration",
        json_string(&normalize_toast_duration(&values.toast_duration)),
    );
    insert(
        &mut store.document,
        "NotifyOnSunoUploads",
        Value::Bool(values.notify_on_suno_uploads),
    );
    insert(
        &mut store.document,
        "PreferredSourceId",
        json_string(&values.preferred_source_id),
    );
    insert(
        &mut store.document,
        "LastDeclinedUpdateVersion",
        json_string(&values.last_declined_update_version),
    );
}

fn insert(document: &mut Map<String, Value>, key: &str, value: Value) {
    document.insert(key.into(), value);
}

fn json_string(value: &str) -> Value {
    Value::String(value.to_string())
}

fn insert_optional_f64(document: &mut Map<String, Value>, key: &str, value: Option<f64>) {
    match value {
        Some(number) if number.is_finite() => {
            document.insert(key.into(), json_number(number));
        }
        _ => {
            document.insert(key.into(), Value::Null);
        }
    }
}

fn json_number(value: f64) -> Value {
    serde_json::Number::from_f64(value)
        .map(Value::Number)
        .unwrap_or(Value::Null)
}
