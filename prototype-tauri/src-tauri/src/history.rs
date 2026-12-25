use crate::settings::local_data_dir;
use crate::track::TrackInfo;
use serde::{Deserialize, Serialize};
use std::{
    fs,
    time::{SystemTime, UNIX_EPOCH},
};

const MAX_HISTORY: usize = 80;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SongHistoryItem {
    #[serde(default)]
    pub title: String,
    #[serde(default)]
    pub artist: String,
    #[serde(default)]
    pub page_url: Option<String>,
    #[serde(default)]
    pub cover_url: Option<String>,
    #[serde(default)]
    pub style: String,
    #[serde(default)]
    pub is_favorite: bool,
    #[serde(default)]
    pub played_at: String,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct HistoryView {
    pub title: String,
    pub artist: String,
    pub page_url: Option<String>,
    pub cover_url: Option<String>,
    pub style: String,
    pub is_favorite: bool,
    pub played_at: String,
}

impl SongHistoryItem {
    pub fn view(&self) -> HistoryView {
        HistoryView {
            title: self.title.clone(),
            artist: self.artist.clone(),
            page_url: self.page_url.clone(),
            cover_url: self.cover_url.clone(),
            style: self.style.clone(),
            is_favorite: self.is_favorite,
            played_at: self.played_at.clone(),
        }
    }
}

fn generic_title(title: &str) -> bool {
    let bare = title
        .split(['|', '·'])
        .next()
        .unwrap_or(title)
        .trim()
        .to_ascii_lowercase();
    matches!(
        bare.as_str(),
        "" | "suno"
            | "suno ai"
            | "create"
            | "home"
            | "discover"
            | "library"
            | "studio"
            | "canción desconocida"
            | "esperando una canción"
    )
}

fn specific_page(page_url: Option<&str>) -> Option<String> {
    let page = page_url?.trim().trim_end_matches('/');
    if page.is_empty()
        || page.eq_ignore_ascii_case("https://suno.com")
        || page.eq_ignore_ascii_case("https://www.suno.com")
    {
        None
    } else {
        Some(page.to_string())
    }
}

fn same_song(item: &SongHistoryItem, title: &str, artist: &str, page_url: Option<&str>) -> bool {
    if item.title != title || item.artist != artist {
        return false;
    }
    match (
        specific_page(item.page_url.as_deref()),
        specific_page(page_url),
    ) {
        (Some(left), Some(right)) => left == right,
        _ => true,
    }
}

fn collapse_history(items: &mut Vec<SongHistoryItem>) {
    let mut kept: Vec<SongHistoryItem> = Vec::new();
    for item in items.drain(..) {
        if let Some(existing) = kept
            .iter_mut()
            .find(|entry| same_song(entry, &item.title, &item.artist, item.page_url.as_deref()))
        {
            existing.is_favorite |= item.is_favorite;
            if specific_page(existing.page_url.as_deref()).is_none() {
                existing.page_url = item.page_url.clone();
            }
            if existing.cover_url.is_none() {
                existing.cover_url = item.cover_url.clone();
            }
            if existing.style.is_empty() {
                existing.style = item.style.clone();
            }
            continue;
        }
        kept.push(item);
    }
    *items = kept;
}

pub fn history_path() -> std::path::PathBuf {
    local_data_dir().join("song-history.json")
}

pub fn load_history() -> Vec<SongHistoryItem> {
    let Ok(text) = fs::read_to_string(history_path()) else {
        return Vec::new();
    };
    let loaded = serde_json::from_str::<Vec<SongHistoryItem>>(&text).unwrap_or_default();
    let loaded_len = loaded.len();
    let mut items = loaded
        .into_iter()
        .filter(|item| !generic_title(&item.title))
        .take(MAX_HISTORY)
        .collect::<Vec<_>>();
    let before = items.len();
    collapse_history(&mut items);
    if items.len() != before || before != loaded_len.min(MAX_HISTORY) {
        save_history(&items);
    }
    items
}

pub fn save_history(items: &[SongHistoryItem]) {
    let path = history_path();
    if let Some(directory) = path.parent() {
        let _ = fs::create_dir_all(directory);
    }
    if let Ok(json) = serde_json::to_string(items) {
        let _ = fs::write(path, json);
    }
}

pub fn remember_song(items: &mut Vec<SongHistoryItem>, track: &TrackInfo) -> bool {
    if !track.has_track || generic_title(&track.title) {
        return false;
    }
    if items
        .first()
        .is_some_and(|item| same_song(item, &track.title, &track.artist, track.page_url.as_deref()))
    {
        return false;
    }
    let favorite = items
        .iter()
        .find(|item| same_song(item, &track.title, &track.artist, track.page_url.as_deref()))
        .map(|item| item.is_favorite)
        .unwrap_or(false);
    items.retain(|item| !same_song(item, &track.title, &track.artist, track.page_url.as_deref()));
    items.insert(
        0,
        SongHistoryItem {
            title: track.title.clone(),
            artist: track.artist.clone(),
            page_url: track.page_url.clone(),
            cover_url: track.cover_url.clone(),
            style: track.style.clone(),
            is_favorite: favorite,
            played_at: rfc3339_now(),
        },
    );
    items.truncate(MAX_HISTORY);
    save_history(items);
    true
}

pub fn toggle_favorite(
    items: &mut [SongHistoryItem],
    title: &str,
    artist: &str,
    page_url: Option<&str>,
) -> bool {
    let Some(item) = items
        .iter_mut()
        .find(|item| same_song(item, title, artist, page_url))
    else {
        return false;
    };
    item.is_favorite = !item.is_favorite;
    true
}

pub fn visible_history(items: &[SongHistoryItem]) -> Vec<HistoryView> {
    let mut views: Vec<_> = items.iter().cloned().collect();
    views.sort_by(|left, right| {
        right
            .is_favorite
            .cmp(&left.is_favorite)
            .then(played_at_unix(&right.played_at).cmp(&played_at_unix(&left.played_at)))
    });
    views.into_iter().map(|item| item.view()).collect()
}

fn played_at_unix(value: &str) -> i64 {
    let value = value.trim();
    if value.len() < 19 {
        return 0;
    }
    let year = value[0..4].parse::<i32>().unwrap_or(1970);
    let month = value[5..7].parse::<u32>().unwrap_or(1);
    let day = value[8..10].parse::<u32>().unwrap_or(1);
    let hour = value[11..13].parse::<i64>().unwrap_or(0);
    let minute = value[14..16].parse::<i64>().unwrap_or(0);
    let second = value[17..19].parse::<i64>().unwrap_or(0);
    let mut unix = days_from_civil(year, month, day) * 86_400 + hour * 3600 + minute * 60 + second;
    if let Some(index) = value[19..].find(['+', '-']) {
        let zone = &value[19 + index..];
        if zone.len() >= 6 {
            let sign = if zone.starts_with('-') { -1 } else { 1 };
            let hours = zone[1..3].parse::<i64>().unwrap_or(0);
            let minutes = zone[4..6].parse::<i64>().unwrap_or(0);
            unix -= sign * (hours * 3600 + minutes * 60);
        }
    }
    unix
}

fn days_from_civil(year: i32, month: u32, day: u32) -> i64 {
    let mut year = year as i64;
    let month = month as i64;
    let day = day as i64;
    year -= i64::from(month <= 2);
    let era = year.div_euclid(400);
    let yoe = year - era * 400;
    let doy = (153 * (month + if month > 2 { -3 } else { 9 }) + 2) / 5 + day - 1;
    let doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
    era * 146_097 + doe - 719_468
}

fn rfc3339_now() -> String {
    let secs = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|duration| duration.as_secs() as i64)
        .unwrap_or(0);
    let days = secs.div_euclid(86_400);
    let tod = secs.rem_euclid(86_400);
    let (year, month, day) = civil_from_days(days);
    let hour = tod / 3600;
    let minute = (tod % 3600) / 60;
    let second = tod % 60;
    format!("{year:04}-{month:02}-{day:02}T{hour:02}:{minute:02}:{second:02}Z")
}

fn civil_from_days(days: i64) -> (i32, u32, u32) {
    let z = days + 719_468;
    let era = z.div_euclid(146_097);
    let doe = (z - era * 146_097) as u64;
    let yoe = (doe - doe / 1460 + doe / 36524 - doe / 146_096) / 365;
    let y = yoe as i64 + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = doy - (153 * mp + 2) / 5 + 1;
    let m = if mp < 10 { mp + 3 } else { mp - 9 };
    let year = if m <= 2 { y + 1 } else { y };
    (year as i32, m as u32, d as u32)
}
