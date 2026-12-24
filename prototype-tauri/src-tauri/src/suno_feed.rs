use crate::settings::local_data_dir;
use serde::{Deserialize, Serialize};
use serde_json::Value;
use std::fs;

const PROFILE_API: &str = "https://studio-api.prod.suno.com/api/profiles/aarideev?page=1&playlists_sort_by=created_at&clips_sort_by=created_at";
const PROFILE_PAGE: &str = "https://suno.com/@aarideev";
const USER_AGENT: &str = "SunoSync/1.5.0 (https://github.com/aariidev/DSsunoSync)";
const MAX_TRACKS: usize = 20;
const MAX_SEEN: usize = 400;

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct SunoFeedItem {
    pub id: String,
    pub title: String,
    pub artist_line: String,
    pub image_url: Option<String>,
    pub tags: String,
    pub meta_line: String,
    pub date_text: String,
    pub song_url: String,
    pub is_unread: bool,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct SunoFeedView {
    pub items: Vec<SunoFeedItem>,
    pub unread_count: usize,
    pub last_checked: String,
    pub source_label: String,
    pub message: String,
    pub new_titles: Vec<String>,
}

#[derive(Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
struct FeedState {
    #[serde(default)]
    initialized: bool,
    #[serde(default)]
    last_checked_at: Option<String>,
    #[serde(default)]
    seen_track_ids: Vec<String>,
    #[serde(default)]
    unread_track_ids: Vec<String>,
    #[serde(default)]
    cached_tracks: Vec<StoredTrack>,
}

#[derive(Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
struct StoredTrack {
    #[serde(default)]
    id: String,
    #[serde(default)]
    title: String,
    #[serde(default)]
    handle: String,
    #[serde(default)]
    display_name: String,
    #[serde(default)]
    image_url: Option<String>,
    #[serde(default)]
    tags: String,
    #[serde(default)]
    duration_seconds: i32,
    #[serde(default)]
    play_count: i32,
    #[serde(default)]
    upvote_count: i32,
    #[serde(default)]
    created_at: Option<String>,
    #[serde(default)]
    song_url: String,
}

pub fn cached_feed() -> SunoFeedView {
    view_from_state(&load_state(), "Caché local", "")
}

pub fn mark_all_read() -> SunoFeedView {
    let mut state = load_state();
    state.unread_track_ids.clear();
    save_state(&state);
    view_from_state(
        &state,
        "Caché local",
        "Avisos de @aarideev marcados como leídos.",
    )
}

pub async fn check_feed() -> SunoFeedView {
    match fetch_tracks().await {
        Ok((tracks, source)) => {
            let mut state = load_state();
            let initial = !state.initialized;
            let mut new_titles = Vec::new();
            for track in &tracks {
                let seen = state
                    .seen_track_ids
                    .iter()
                    .any(|id| id.eq_ignore_ascii_case(&track.id));
                if !seen {
                    state.seen_track_ids.insert(0, track.id.clone());
                    if !initial {
                        if !state
                            .unread_track_ids
                            .iter()
                            .any(|id| id.eq_ignore_ascii_case(&track.id))
                        {
                            state.unread_track_ids.insert(0, track.id.clone());
                        }
                        new_titles.push(track.title.clone());
                    }
                }
            }
            state.initialized = true;
            state.last_checked_at = Some(crate::timeutil::rfc3339_localish());
            state.seen_track_ids.truncate(MAX_SEEN);
            state.unread_track_ids.truncate(MAX_TRACKS * 2);
            state.cached_tracks = tracks.into_iter().take(MAX_TRACKS).collect();
            save_state(&state);
            let message = if initial {
                "Primera lectura del perfil de @aarideev. Las canciones nuevas aparecerán a partir de ahora.".into()
            } else if new_titles.is_empty() {
                "No hay canciones nuevas de @aarideev.".into()
            } else {
                format!("{} canción(es) nueva(s) de @aarideev.", new_titles.len())
            };
            let mut view = view_from_state(&state, &source, &message);
            view.new_titles = new_titles;
            view
        }
        Err(message) => {
            let mut view = cached_feed();
            view.message = message;
            view
        }
    }
}

async fn fetch_tracks() -> Result<(Vec<StoredTrack>, String), String> {
    let client = reqwest::Client::builder()
        .user_agent(USER_AGENT)
        .timeout(std::time::Duration::from_secs(12))
        .build()
        .map_err(|error| error.to_string())?;

    if let Ok(response) = client.get(PROFILE_API).send().await {
        if response.status().is_success() {
            if let Ok(body) = response.text().await {
                let tracks = parse_profile_json(&body);
                if !tracks.is_empty() {
                    return Ok((tracks, "API pública de Suno".into()));
                }
            }
        }
    }

    let response = client
        .get(PROFILE_PAGE)
        .send()
        .await
        .map_err(|error| format!("No se pudo conectar con @aarideev: {error}"))?;
    if !response.status().is_success() {
        return Err("Suno limitó o bloqueó temporalmente la lectura del perfil.".into());
    }
    let html = response
        .text()
        .await
        .map_err(|error| format!("No se pudo leer el perfil de @aarideev: {error}"))?;
    if let Some(json) = next_data(&html) {
        let tracks = parse_profile_json(&json);
        if !tracks.is_empty() {
            return Ok((tracks, "Perfil web de Suno".into()));
        }
    }
    Err("No se encontraron canciones públicas legibles en @aarideev.".into())
}

fn parse_profile_json(json: &str) -> Vec<StoredTrack> {
    let Ok(root) = serde_json::from_str::<Value>(json) else {
        return Vec::new();
    };
    let display = nested_string(&root, "display_name").unwrap_or_else(|| "aarideev".into());
    let handle = nested_string(&root, "handle").unwrap_or_else(|| "aarideev".into());
    let mut tracks = Vec::new();
    collect_clips(&root, &display, &handle, &mut tracks, 0);
    tracks.sort_by(|left, right| right.created_at.cmp(&left.created_at));
    tracks.truncate(MAX_TRACKS);
    tracks
}

fn collect_clips(
    value: &Value,
    display: &str,
    handle: &str,
    output: &mut Vec<StoredTrack>,
    depth: usize,
) {
    if depth > 8 || output.len() >= MAX_TRACKS * 2 {
        return;
    }
    match value {
        Value::Object(map) => {
            let display = map
                .get("display_name")
                .and_then(Value::as_str)
                .filter(|value| !value.is_empty())
                .unwrap_or(display);
            let handle = map
                .get("handle")
                .and_then(Value::as_str)
                .filter(|value| !value.is_empty())
                .unwrap_or(handle);
            if let Some(Value::Array(clips)) = map.get("clips") {
                for clip in clips {
                    if let Some(track) = parse_clip(clip, display, handle) {
                        if !output
                            .iter()
                            .any(|item| item.id.eq_ignore_ascii_case(&track.id))
                        {
                            output.push(track);
                        }
                    }
                }
            }
            for (key, child) in map {
                if key == "clips" {
                    continue;
                }
                if child.is_object() || child.is_array() {
                    collect_clips(child, display, handle, output, depth + 1);
                }
            }
        }
        Value::Array(items) => {
            for item in items {
                collect_clips(item, display, handle, output, depth + 1);
            }
        }
        _ => {}
    }
}

fn parse_clip(value: &Value, display: &str, handle: &str) -> Option<StoredTrack> {
    let object = value.as_object()?;
    if object.get("is_public") == Some(&Value::Bool(false)) {
        return None;
    }
    let id = object.get("id")?.as_str()?.trim();
    if id.is_empty()
        || id.len() > 80
        || !id
            .bytes()
            .all(|byte| byte.is_ascii_alphanumeric() || byte == b'-' || byte == b'_')
    {
        return None;
    }
    let title = object
        .get("title")
        .and_then(Value::as_str)
        .unwrap_or("Canción sin título")
        .replace(['\r', '\n'], " ");
    let title = title.trim().chars().take(120).collect::<String>();
    let handle = object
        .get("handle")
        .and_then(Value::as_str)
        .filter(|value| !value.is_empty())
        .unwrap_or(handle)
        .to_string();
    let display_name = object
        .get("display_name")
        .and_then(Value::as_str)
        .filter(|value| !value.is_empty())
        .unwrap_or(display)
        .to_string();
    let image_url = object
        .get("image_large_url")
        .and_then(Value::as_str)
        .or_else(|| object.get("image_url").and_then(Value::as_str))
        .and_then(safe_https);
    let metadata = object.get("metadata");
    let tags = metadata
        .and_then(|value| value.get("tags"))
        .and_then(Value::as_str)
        .unwrap_or("")
        .replace(['\r', '\n'], " ");
    let tags = if tags.chars().count() > 72 {
        format!("{}…", tags.chars().take(69).collect::<String>())
    } else {
        tags
    };
    let duration_seconds = metadata
        .and_then(|value| value.get("duration"))
        .and_then(Value::as_f64)
        .map(|value| value.round() as i32)
        .unwrap_or(0)
        .clamp(0, 86_400);
    Some(StoredTrack {
        id: id.to_string(),
        title: if title.is_empty() {
            "Canción sin título".into()
        } else {
            title
        },
        handle,
        display_name,
        image_url,
        tags,
        duration_seconds,
        play_count: object
            .get("play_count")
            .and_then(Value::as_i64)
            .unwrap_or(0) as i32,
        upvote_count: object
            .get("upvote_count")
            .and_then(Value::as_i64)
            .unwrap_or(0) as i32,
        created_at: object
            .get("created_at")
            .and_then(Value::as_str)
            .map(str::to_string),
        song_url: format!("https://suno.com/song/{id}"),
    })
}

fn view_from_state(state: &FeedState, source: &str, message: &str) -> SunoFeedView {
    let unread = &state.unread_track_ids;
    SunoFeedView {
        items: state
            .cached_tracks
            .iter()
            .map(|track| {
                to_item(
                    track,
                    unread.iter().any(|id| id.eq_ignore_ascii_case(&track.id)),
                )
            })
            .collect(),
        unread_count: unread.len(),
        last_checked: state
            .last_checked_at
            .clone()
            .unwrap_or_else(|| "Nunca".into()),
        source_label: source.into(),
        message: message.into(),
        new_titles: Vec::new(),
    }
}

fn to_item(track: &StoredTrack, is_unread: bool) -> SunoFeedItem {
    let mut meta = Vec::new();
    if track.duration_seconds > 0 {
        meta.push(format!(
            "{}:{:02}",
            track.duration_seconds / 60,
            track.duration_seconds % 60
        ));
    }
    if track.play_count > 0 {
        meta.push(format!("{} repr.", track.play_count));
    }
    if track.upvote_count > 0 {
        meta.push(format!("♥ {}", track.upvote_count));
    }
    SunoFeedItem {
        id: track.id.clone(),
        title: if track.title.is_empty() {
            "Canción en Suno".into()
        } else {
            track.title.clone()
        },
        artist_line: if track.display_name.is_empty() {
            format!(
                "@{}",
                if track.handle.is_empty() {
                    "aarideev"
                } else {
                    &track.handle
                }
            )
        } else {
            format!(
                "{}  ·  @{}",
                track.display_name,
                if track.handle.is_empty() {
                    "aarideev"
                } else {
                    &track.handle
                }
            )
        },
        image_url: track.image_url.clone(),
        tags: track.tags.clone(),
        meta_line: if meta.is_empty() {
            "Suno".into()
        } else {
            meta.join("  ·  ")
        },
        date_text: format_feed_date(track.created_at.as_deref()),
        song_url: if track.song_url.starts_with("https://suno.com/") {
            track.song_url.clone()
        } else {
            format!("https://suno.com/song/{}", track.id)
        },
        is_unread,
    }
}

fn format_feed_date(value: Option<&str>) -> String {
    let Some(value) = value.map(str::trim).filter(|text| !text.is_empty()) else {
        return "Publicada en Suno".into();
    };
    if value.len() >= 16
        && value.as_bytes().get(4) == Some(&b'-')
        && value.as_bytes().get(10) == Some(&b'T')
    {
        return format!(
            "{}/{}/{} · {}:{}",
            &value[8..10],
            &value[5..7],
            &value[0..4],
            &value[11..13],
            &value[14..16]
        );
    }
    value.to_string()
}

fn load_state() -> FeedState {
    let path = local_data_dir().join("suno-notifications.json");
    fs::read_to_string(path)
        .ok()
        .and_then(|text| serde_json::from_str(&text).ok())
        .unwrap_or_default()
}

fn save_state(state: &FeedState) {
    let path = local_data_dir().join("suno-notifications.json");
    if let Some(directory) = path.parent() {
        let _ = fs::create_dir_all(directory);
    }
    if let Ok(json) = serde_json::to_string_pretty(state) {
        let _ = fs::write(path, json);
    }
}

fn next_data(html: &str) -> Option<String> {
    let marker = "id=\"__NEXT_DATA__\"";
    let alt = "id='__NEXT_DATA__'";
    let start = html.find(marker).or_else(|| html.find(alt))?;
    let after = html[start..].find('>')? + start + 1;
    let end = html[after..].find("</script>")? + after;
    Some(html[after..end].to_string())
}

fn nested_string(value: &Value, key: &str) -> Option<String> {
    match value {
        Value::Object(map) => {
            if let Some(found) = map
                .get(key)
                .and_then(Value::as_str)
                .filter(|value| !value.is_empty())
            {
                return Some(found.to_string());
            }
            map.values().find_map(|child| nested_string(child, key))
        }
        Value::Array(items) => items.iter().find_map(|child| nested_string(child, key)),
        _ => None,
    }
}

fn safe_https(value: &str) -> Option<String> {
    let value = value.trim();
    if value.starts_with("https://") && !value.contains('@') && value.len() <= 2048 {
        Some(value.to_string())
    } else {
        None
    }
}
