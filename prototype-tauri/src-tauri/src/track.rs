use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, Default, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct TrackInfo {
    #[serde(default)]
    pub has_track: bool,
    #[serde(default = "unknown_title")]
    pub title: String,
    #[serde(default = "unknown_artist")]
    pub artist: String,
    #[serde(default)]
    pub album: String,
    #[serde(default)]
    pub style: String,
    #[serde(default)]
    pub artist_handle: String,
    #[serde(default)]
    pub cover_url: Option<String>,
    #[serde(default)]
    pub track_id: Option<String>,
    #[serde(default)]
    pub page_url: Option<String>,
    #[serde(default)]
    pub audio_id: Option<String>,
    #[serde(default)]
    pub duration_seconds: i32,
    #[serde(default)]
    pub position_seconds: f64,
    #[serde(default)]
    pub captured_at_unix_ms: i64,
    #[serde(default)]
    pub is_playing: bool,
    #[serde(default)]
    pub source_id: Option<String>,
    #[serde(default)]
    pub source: String,
    #[serde(default)]
    pub extension_version: String,
    #[serde(default)]
    pub is_sample: bool,
    #[serde(default)]
    pub media_session_available: bool,
    #[serde(default)]
    pub media_session_has_metadata: bool,
    #[serde(default = "unknown_media_state")]
    pub media_session_state: String,
    #[serde(default)]
    pub audio_element_count: i32,
    #[serde(default)]
    pub video_element_count: i32,
    #[serde(default)]
    pub playing_media_count: i32,
    #[serde(default)]
    pub diagnostic_message: String,
}

fn unknown_title() -> String {
    "Canción desconocida".into()
}
fn unknown_artist() -> String {
    "Artista desconocido".into()
}
fn unknown_media_state() -> String {
    "unknown".into()
}

impl TrackInfo {
    pub fn sanitized(mut self) -> Self {
        self.title = clean(&self.title, 120, "Canción desconocida");
        self.artist = clean(&self.artist, 100, "Artista desconocido");
        self.album = clean(&self.album, 100, "");
        self.style = clean(&self.style, 100, "");
        self.artist_handle = clean_handle(&self.artist_handle);
        self.cover_url = safe_https(self.cover_url.as_deref(), 2048);
        self.page_url = Some(
            safe_suno_page(self.page_url.as_deref()).unwrap_or_else(|| "https://suno.com".into()),
        );
        self.audio_id = clean_identifier(self.audio_id.as_deref())
            .or_else(|| audio_id_from_page(self.page_url.as_deref()));
        self.track_id = Some(clean(self.track_id.as_deref().unwrap_or(""), 300, ""));
        self.duration_seconds = self.duration_seconds.clamp(0, 86_400);
        if !self.position_seconds.is_finite() {
            self.position_seconds = 0.0;
        }
        self.position_seconds = self.position_seconds.clamp(0.0, 86_400.0);
        if self.duration_seconds > 0 {
            self.position_seconds = self.position_seconds.min(self.duration_seconds as f64);
        }
        if self.captured_at_unix_ms < 0 {
            self.captured_at_unix_ms = 0;
        }
        self.is_playing = self.has_track && self.is_playing;
        self.source_id = clean_source(self.source_id.as_deref());
        self.source = clean(&self.source, 24, "");
        self.extension_version = clean(&self.extension_version, 24, "");
        self.media_session_state = clean(&self.media_session_state, 24, "unknown");
        self.audio_element_count = self.audio_element_count.clamp(0, 64);
        self.video_element_count = self.video_element_count.clamp(0, 64);
        self.playing_media_count = self.playing_media_count.clamp(0, 64);
        self.diagnostic_message = clean(&self.diagnostic_message, 240, "");
        self
    }

    pub fn fingerprint(&self) -> String {
        format!(
            "{}|{}|{}|{}|{}|{}|{}|{}",
            self.track_id.as_deref().unwrap_or(""),
            self.title,
            self.artist,
            self.album,
            self.style,
            self.cover_url.as_deref().unwrap_or(""),
            self.is_sample,
            self.is_playing
        )
    }
}

pub fn valid_identifier(value: &str) -> bool {
    let len = value.len();
    (6..=128).contains(&len)
        && value
            .bytes()
            .all(|byte| byte.is_ascii_alphanumeric() || byte == b'-' || byte == b'_')
}

fn clean(value: &str, max: usize, fallback: &str) -> String {
    let result = value.replace(['\r', '\n'], " ").trim().to_string();
    if result.is_empty() {
        fallback.to_string()
    } else {
        result.chars().take(max).collect()
    }
}

fn clean_handle(value: &str) -> String {
    let result = value.trim().trim_start_matches('@');
    if result.is_empty() || result.len() > 64 {
        return String::new();
    }
    if result
        .chars()
        .all(|ch| ch.is_ascii_alphanumeric() || matches!(ch, '_' | '-' | '.'))
    {
        result.to_string()
    } else {
        String::new()
    }
}

fn audio_id_from_page(page_url: Option<&str>) -> Option<String> {
    let page_url = page_url?;
    let marker = "/song/";
    let start = page_url.find(marker)? + marker.len();
    let id = page_url[start..]
        .split(['/', '?', '#'])
        .next()
        .unwrap_or("")
        .trim();
    clean_identifier(Some(id))
}

fn clean_source(value: Option<&str>) -> Option<String> {
    let result = value.unwrap_or("").trim();
    if result.is_empty() || result.len() > 64 {
        return None;
    }
    if result
        .chars()
        .all(|ch| ch.is_ascii_alphanumeric() || matches!(ch, '_' | '-' | '.'))
    {
        Some(result.to_string())
    } else {
        None
    }
}

fn clean_identifier(value: Option<&str>) -> Option<String> {
    let result = value.unwrap_or("").trim();
    if valid_identifier(result) {
        Some(result.to_string())
    } else {
        None
    }
}

fn safe_https(value: Option<&str>, max: usize) -> Option<String> {
    let value = value?.trim();
    if value.is_empty() || value.len() > max {
        return None;
    }
    let uri = url_parts(value)?;
    if uri.0 == "https"
        && !uri.1.contains('@')
        && !value.contains(['"', '\'', ' ', '<', '>', '\n', '\r'])
    {
        Some(value.to_string())
    } else {
        None
    }
}

fn safe_suno_page(value: Option<&str>) -> Option<String> {
    let value = value?.trim();
    if value.is_empty() || value.len() > 512 {
        return None;
    }
    let (scheme, rest) = url_parts(value)?;
    if scheme != "https" || rest.contains('@') {
        return None;
    }
    let host = rest.split('/').next().unwrap_or("").to_ascii_lowercase();
    if host == "suno.com" || host.ends_with(".suno.com") {
        Some(value.to_string())
    } else {
        None
    }
}

fn url_parts(value: &str) -> Option<(String, String)> {
    let (scheme, rest) = value.split_once("://")?;
    Some((scheme.to_ascii_lowercase(), rest.to_string()))
}
