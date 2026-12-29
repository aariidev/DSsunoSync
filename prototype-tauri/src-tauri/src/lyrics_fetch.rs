use crate::lyrics::{
    LyricLine, LyricWord, clip_is_sample, clip_prompt_and_duration, clip_style,
    lines_from_clip_prompt, parse_lrc, parse_plain,
};
use crate::settings::local_data_dir;
use crate::track::valid_identifier;
use serde::{Deserialize, Serialize};
use serde_json::Value;
use std::{
    collections::HashMap,
    fs,
    sync::{Mutex, OnceLock},
    time::Duration,
};

const USER_AGENT: &str = crate::version::USER_AGENT;
const MAX_BODY: usize = 2 * 1024 * 1024;
const MAX_CACHE: usize = 256;
const CACHE_VERSION: u8 = 2;

#[derive(Clone)]
pub struct FallbackLyrics {
    pub lines: Vec<LyricLine>,
    pub status: String,
}

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
struct CachedLine {
    time: f64,
    #[serde(default)]
    end: f64,
    text: String,
    #[serde(default)]
    words: Vec<LyricWord>,
}

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
struct CachedResult {
    lines: Vec<CachedLine>,
    source_label: String,
    is_estimated: bool,
    #[serde(default)]
    cache_version: u8,
}

fn client() -> &'static reqwest::Client {
    static CLIENT: OnceLock<reqwest::Client> = OnceLock::new();
    CLIENT.get_or_init(|| {
        reqwest::Client::builder()
            .user_agent(USER_AGENT)
            .connect_timeout(Duration::from_secs(4))
            .timeout(Duration::from_secs(12))
            .redirect(reqwest::redirect::Policy::limited(3))
            .build()
            .unwrap_or_else(|_| reqwest::Client::new())
    })
}

fn cache_lock() -> &'static Mutex<HashMap<String, CachedResult>> {
    static CACHE: OnceLock<Mutex<HashMap<String, CachedResult>>> = OnceLock::new();
    CACHE.get_or_init(|| Mutex::new(load_disk_cache().unwrap_or_default()))
}

fn cache_writable() -> &'static Mutex<bool> {
    static WRITABLE: OnceLock<Mutex<bool>> = OnceLock::new();
    WRITABLE.get_or_init(|| Mutex::new(load_disk_cache().is_some() || !cache_path().exists()))
}

pub async fn fetch_fallback(
    audio_id: &str,
    title: &str,
    artist: &str,
    duration_seconds: i32,
) -> FallbackLyrics {
    if valid_identifier(audio_id) {
        let key = format!("suno|{audio_id}|{duration_seconds}").to_ascii_lowercase();
        if let Some(cached) = cached_lines(&key) {
            return cached;
        }
        if let Some(found) = fetch_clip_lyrics(audio_id, duration_seconds).await {
            store_cache(&key, &found);
            return found;
        }
    }

    let key = format!(
        "lrclib|{}|{}|{duration_seconds}",
        artist.trim(),
        title.trim()
    )
    .to_ascii_lowercase();
    if let Some(cached) = cached_lines(&key) {
        return cached;
    }
    if let Some(found) = fetch_lrclib(title, artist, duration_seconds).await {
        store_cache(&key, &found);
        return found;
    }

    FallbackLyrics {
        lines: Vec::new(),
        status: String::new(),
    }
}

pub struct ClipInfo {
    pub style: String,
    pub is_sample: bool,
}

pub async fn fetch_clip_info(audio_id: &str) -> ClipInfo {
    if !valid_identifier(audio_id) {
        return ClipInfo {
            style: String::new(),
            is_sample: false,
        };
    }
    let url = format!("https://studio-api.prod.suno.com/api/clip/{audio_id}");
    let Some(body) = get_text(&url, Some(&format!("https://suno.com/song/{audio_id}"))).await
    else {
        return ClipInfo {
            style: String::new(),
            is_sample: false,
        };
    };
    ClipInfo {
        style: clip_style(&body),
        is_sample: clip_is_sample(&body),
    }
}

async fn fetch_clip_lyrics(audio_id: &str, duration_seconds: i32) -> Option<FallbackLyrics> {
    let clip_url = format!("https://studio-api.prod.suno.com/api/clip/{audio_id}");
    if let Some(body) = get_text(
        &clip_url,
        Some(&format!("https://suno.com/song/{audio_id}")),
    )
    .await
        && let Some(found) = lyrics_from_clip_json(&body, duration_seconds)
    {
        return Some(found);
    }

    let page_url = format!("https://suno.com/song/{audio_id}");
    let html = get_text(&page_url, None).await?;
    let json = next_data(&html)?;
    lyrics_from_clip_json(&json, duration_seconds)
}

fn lyrics_from_clip_json(json: &str, duration_seconds: i32) -> Option<FallbackLyrics> {
    let (prompt, parsed_duration) = clip_prompt_and_duration(json)?;
    let duration = if duration_seconds > 0 {
        duration_seconds
    } else {
        parsed_duration
    };
    let (lines, estimated) = lines_from_clip_prompt(&prompt, duration);
    if lines.is_empty() {
        return None;
    }
    Some(FallbackLyrics {
        status: if estimated {
            "Letra estimada · Suno".into()
        } else {
            "Letra sincronizada · Suno".into()
        },
        lines,
    })
}

async fn fetch_lrclib(title: &str, artist: &str, duration_seconds: i32) -> Option<FallbackLyrics> {
    let title = title.trim();
    let artist = artist.trim();
    if title.is_empty() {
        return None;
    }

    let mut plain = None;
    if !artist.is_empty() {
        if let Some(found) = lrclib_get(title, artist, duration_seconds, true).await
            && accept_lrclib(found, &mut plain)
        {
            return plain;
        }
        if duration_seconds > 0
            && duration_seconds <= 3600
            && let Some(found) = lrclib_get(title, artist, duration_seconds, false).await
            && accept_lrclib(found, &mut plain)
        {
            return plain;
        }
        if let Some(found) = lrclib_search(title, Some(artist), duration_seconds).await
            && accept_lrclib(found, &mut plain)
        {
            return plain;
        }
    }
    if let Some(found) = lrclib_search(title, None, duration_seconds).await {
        accept_lrclib(found, &mut plain);
    }
    plain
}

/// Devuelve `true` cuando la candidata ya es una letra sincronizada válida.
fn accept_lrclib(found: FallbackLyrics, plain: &mut Option<FallbackLyrics>) -> bool {
    if found.lines.is_empty() {
        return false;
    }
    if !found.status.contains("estimada") {
        *plain = Some(found);
        return true;
    }
    if plain.is_none() {
        *plain = Some(found);
    }
    false
}

async fn lrclib_get(
    title: &str,
    artist: &str,
    duration_seconds: i32,
    include_duration: bool,
) -> Option<FallbackLyrics> {
    let mut url = format!(
        "https://lrclib.net/api/get?track_name={}&artist_name={}",
        urlencoding(title),
        urlencoding(artist)
    );
    if include_duration && duration_seconds > 0 && duration_seconds <= 3600 {
        url.push_str(&format!("&duration={duration_seconds}"));
    }
    let body = get_text(&url, None).await?;
    lyrics_from_lrclib_json(&body, duration_seconds)
}

async fn lrclib_search(
    title: &str,
    artist: Option<&str>,
    duration_seconds: i32,
) -> Option<FallbackLyrics> {
    let mut url = format!(
        "https://lrclib.net/api/search?track_name={}",
        urlencoding(title)
    );
    if let Some(artist) = artist.filter(|artist| !artist.trim().is_empty()) {
        url.push_str(&format!("&artist_name={}", urlencoding(artist)));
    }
    let body = get_text(&url, None).await?;
    let value: Value = serde_json::from_str(&body).ok()?;
    let items = value.as_array()?;
    pick_lrclib_candidate(items, title, artist.unwrap_or(""), duration_seconds)
}

fn pick_lrclib_candidate(
    items: &[Value],
    title: &str,
    artist: &str,
    duration_seconds: i32,
) -> Option<FallbackLyrics> {
    let wanted_title = normalize_match(title);
    let wanted_artist = normalize_match(artist);
    let mut best: Option<(f64, FallbackLyrics)> = None;
    for item in items.iter().take(24) {
        let Some(found) = lyrics_from_lrclib_value(item, duration_seconds) else {
            continue;
        };
        let candidate_title =
            normalize_match(item.get("trackName").and_then(Value::as_str).unwrap_or(""));
        let candidate_artist =
            normalize_match(item.get("artistName").and_then(Value::as_str).unwrap_or(""));
        let mut score = 0.0;
        if !candidate_title.is_empty() && !wanted_title.is_empty() {
            if candidate_title == wanted_title {
                score += 6.0;
            } else if candidate_title.contains(&wanted_title)
                || wanted_title.contains(&candidate_title)
            {
                score += 3.0;
            } else {
                continue;
            }
        }
        if !candidate_artist.is_empty() && !wanted_artist.is_empty() {
            if candidate_artist == wanted_artist {
                score += 4.0;
            } else if candidate_artist.contains(&wanted_artist)
                || wanted_artist.contains(&candidate_artist)
            {
                score += 2.0;
            }
        }
        let item_duration = match item.get("duration") {
            Some(Value::Number(number)) => number.as_f64().unwrap_or(0.0),
            Some(Value::String(text)) => text.trim().parse::<f64>().unwrap_or(0.0),
            _ => 0.0,
        };
        if duration_seconds > 0 && item_duration > 0.0 {
            let difference = (item_duration - duration_seconds as f64).abs();
            if difference <= 2.0 {
                score += 5.0;
            } else if difference <= 6.0 {
                score += 3.0;
            } else if difference <= 15.0 {
                score += 1.0;
            } else {
                score -= 3.0;
            }
        }
        if found.status.contains("estimada") {
            score -= 2.0;
        } else {
            score += 4.0;
        }
        if best
            .as_ref()
            .is_none_or(|(best_score, _)| score > *best_score)
        {
            best = Some((score, found));
        }
    }
    best.filter(|(score, _)| *score > 0.0)
        .map(|(_, found)| found)
}

fn normalize_match(text: &str) -> String {
    text.to_lowercase()
        .chars()
        .map(|character| {
            if character.is_alphanumeric() {
                character
            } else {
                ' '
            }
        })
        .collect::<String>()
        .split_whitespace()
        .collect::<Vec<_>>()
        .join(" ")
}

fn lyrics_from_lrclib_json(json: &str, duration_seconds: i32) -> Option<FallbackLyrics> {
    let value: Value = serde_json::from_str(json).ok()?;
    lyrics_from_lrclib_value(&value, duration_seconds)
}

fn lyrics_from_lrclib_value(value: &Value, duration_seconds: i32) -> Option<FallbackLyrics> {
    if let Some(synced) = value.get("syncedLyrics").and_then(Value::as_str) {
        let lines = parse_lrc(synced);
        if !lines.is_empty() {
            return Some(FallbackLyrics {
                lines,
                status: "Letra sincronizada · LRCLIB".into(),
            });
        }
    }
    let plain = value.get("plainLyrics").and_then(Value::as_str)?;
    let lines = parse_plain(plain, duration_seconds);
    if lines.is_empty() {
        None
    } else {
        Some(FallbackLyrics {
            lines,
            status: "Letra estimada · LRCLIB".into(),
        })
    }
}

async fn get_text(url: &str, referer: Option<&str>) -> Option<String> {
    if !allowed_url(url) {
        return None;
    }
    let mut request = client().get(url);
    if let Some(referer) = referer {
        request = request.header(reqwest::header::REFERER, referer);
    }
    let response = request.send().await.ok()?;
    if !response.status().is_success() {
        return None;
    }
    if response
        .content_length()
        .is_some_and(|length| length as usize > MAX_BODY)
    {
        return None;
    }
    let bytes = response.bytes().await.ok()?;
    if bytes.len() > MAX_BODY {
        return None;
    }
    String::from_utf8(bytes.to_vec()).ok()
}

fn allowed_url(url: &str) -> bool {
    url.starts_with("https://studio-api.prod.suno.com/")
        || url.starts_with("https://suno.com/")
        || url.starts_with("https://lrclib.net/")
}

fn next_data(html: &str) -> Option<String> {
    let marker = "id=\"__NEXT_DATA__\"";
    let start = html.find(marker)?;
    let after = &html[start..];
    let json_start = after.find('>')? + 1;
    let json_end = after[json_start..].find("</script>")?;
    Some(after[json_start..json_start + json_end].to_string())
}

fn urlencoding(value: &str) -> String {
    let mut out = String::new();
    for byte in value.as_bytes() {
        match byte {
            b'A'..=b'Z' | b'a'..=b'z' | b'0'..=b'9' | b'-' | b'_' | b'.' | b'~' => {
                out.push(*byte as char)
            }
            _ => out.push_str(&format!("%{byte:02X}")),
        }
    }
    out
}

fn cached_lines(key: &str) -> Option<FallbackLyrics> {
    let cache = cache_lock().lock().ok()?;
    let entry = cache.get(key)?;
    let mut lines: Vec<LyricLine> = entry
        .lines
        .iter()
        .filter(|line| !line.text.trim().is_empty())
        .map(|line| LyricLine {
            start: line.time,
            end: line.end.max(line.time),
            text: line.text.clone(),
            words: line.words.clone(),
        })
        .collect();
    if lines.is_empty() {
        return None;
    }
    crate::lyrics::fill_ends(&mut lines);
    Some(FallbackLyrics {
        status: if entry.is_estimated {
            format!("Letra estimada · {}", entry.source_label)
        } else {
            format!("Letra sincronizada · {}", entry.source_label)
        },
        lines,
    })
}

fn store_cache(key: &str, found: &FallbackLyrics) {
    if found.lines.is_empty() {
        return;
    }
    let Ok(mut cache) = cache_lock().lock() else {
        return;
    };
    if cache.len() >= MAX_CACHE {
        cache.clear();
    }
    cache.insert(
        key.to_string(),
        CachedResult {
            lines: found
                .lines
                .iter()
                .map(|line| CachedLine {
                    time: line.start,
                    end: line.end,
                    text: line.text.clone(),
                    words: line.words.clone(),
                })
                .collect(),
            source_label: found
                .status
                .rsplit(" · ")
                .next()
                .unwrap_or("Suno")
                .to_string(),
            is_estimated: found.status.contains("estimada"),
            cache_version: CACHE_VERSION,
        },
    );
    if cache_writable().lock().map(|flag| *flag).unwrap_or(false) {
        save_disk_cache(&cache);
    }
}

fn cache_path() -> std::path::PathBuf {
    local_data_dir().join("lyrics-cache.json")
}

fn load_disk_cache() -> Option<HashMap<String, CachedResult>> {
    let path = cache_path();
    if !path.exists() {
        return Some(HashMap::new());
    }
    let text = fs::read_to_string(path).ok()?;
    serde_json::from_str(&text).ok()
}

fn save_disk_cache(cache: &HashMap<String, CachedResult>) {
    let path = cache_path();
    if let Some(parent) = path.parent() {
        let _ = fs::create_dir_all(parent);
    }
    let temporary = path.with_extension("json.tmp");
    if let Ok(text) = serde_json::to_string(cache)
        && fs::write(&temporary, text).is_ok()
    {
        let _ = fs::remove_file(&path);
        let _ = fs::rename(&temporary, &path);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn lrclib_candidate_prefers_duration_and_synced() {
        let items = vec![
            serde_json::json!({
                "trackName": "Canción",
                "artistName": "Ari",
                "duration": 260,
                "syncedLyrics": "[00:01.00]Otra"
            }),
            serde_json::json!({
                "trackName": "Cancion",
                "artistName": "Suno Handle",
                "duration": 123,
                "syncedLyrics": "[00:01.00]Correcta"
            }),
        ];
        let found = pick_lrclib_candidate(&items, "Cancion", "Suno Handle", 120).unwrap();
        assert_eq!(found.lines[0].text, "Correcta");
        assert!(!found.status.contains("estimada"));
    }

    #[test]
    fn lrclib_candidate_skips_unrelated_title() {
        let items = vec![serde_json::json!({
            "trackName": "Otra canción",
            "artistName": "Ari",
            "duration": 120,
            "syncedLyrics": "[00:01.00]No"
        })];
        assert!(pick_lrclib_candidate(&items, "Cancion", "Ari", 120).is_none());
    }

    #[test]
    fn lrclib_candidate_prefers_plain_over_nothing() {
        let items = vec![serde_json::json!({
            "trackName": "Cancion",
            "artistName": "Ari",
            "duration": 120,
            "plainLyrics": "Una\nDos"
        })];
        let found = pick_lrclib_candidate(&items, "Cancion", "Ari", 120).unwrap();
        assert!(found.status.contains("estimada"));
        assert_eq!(found.lines.len(), 2);
    }

    #[test]
    fn cached_result_reads_legacy_entries_without_words() {
        let legacy: CachedResult = serde_json::from_str(
            r#"{"Lines":[{"Time":1.0,"Text":"Hola"}],"SourceLabel":"LRCLIB","IsEstimated":false}"#,
        )
        .unwrap();
        assert_eq!(legacy.lines.len(), 1);
        assert_eq!(legacy.cache_version, 0);
        assert!(legacy.lines[0].words.is_empty());
        assert_eq!(legacy.lines[0].end, 0.0);
    }

    #[test]
    fn cached_result_roundtrips_words_and_end() {
        let found = FallbackLyrics {
            lines: crate::lyrics::parse_lrc("[00:01.00]<00:01.00>Hola <00:01.50>mundo"),
            status: "Letra sincronizada · LRCLIB".into(),
        };
        let entry = CachedResult {
            lines: found
                .lines
                .iter()
                .map(|line| CachedLine {
                    time: line.start,
                    end: line.end,
                    text: line.text.clone(),
                    words: line.words.clone(),
                })
                .collect(),
            source_label: "LRCLIB".into(),
            is_estimated: false,
            cache_version: CACHE_VERSION,
        };
        let json = serde_json::to_string(&entry).unwrap();
        let back: CachedResult = serde_json::from_str(&json).unwrap();
        assert_eq!(back.lines[0].words.len(), 2);
        assert!((back.lines[0].end - 2.3).abs() < 0.001);
    }
}
