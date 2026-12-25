use crate::settings::local_data_dir;
use crate::timeutil::{local_date_key, local_parts, rfc3339_localish};
use crate::track::TrackInfo;
use serde::{Deserialize, Serialize};
use std::{collections::HashMap, fs};

const MAX_EVENTS: usize = 400;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ListenEvent {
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
    pub started_at: String,
    #[serde(default)]
    pub listened_seconds: i32,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct TopSongView {
    pub title: String,
    pub artist: String,
    pub page_url: Option<String>,
    pub cover_url: Option<String>,
    pub plays: i32,
    pub seconds: i32,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct StatsView {
    pub today_seconds: i32,
    pub week_seconds: i32,
    pub play_count: i32,
    pub top_songs: Vec<TopSongView>,
    pub recent_days: Vec<DayActivityView>,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct DayActivityView {
    pub label: String,
    pub seconds: i32,
    pub bar_height: i32,
}

pub struct ListeningStats {
    events: Vec<ListenEvent>,
    open: Option<ListenEvent>,
    last_tick: Option<std::time::Instant>,
    carry_ms: u32,
}

impl ListeningStats {
    pub fn load() -> Self {
        let path = local_data_dir().join("listening-stats.json");
        let events = fs::read_to_string(path)
            .ok()
            .and_then(|text| serde_json::from_str::<Vec<ListenEvent>>(&text).ok())
            .unwrap_or_default()
            .into_iter()
            .take(MAX_EVENTS)
            .collect();
        Self {
            events,
            open: None,
            last_tick: None,
            carry_ms: 0,
        }
    }

    pub fn begin(&mut self, track: &TrackInfo) {
        self.close_open();
        self.last_tick = None;
        self.carry_ms = 0;
        if !track.has_track {
            return;
        }
        self.open = Some(ListenEvent {
            title: track.title.clone(),
            artist: track.artist.clone(),
            page_url: track.page_url.clone(),
            cover_url: track.cover_url.clone(),
            style: track.style.clone(),
            started_at: rfc3339_localish(),
            listened_seconds: 0,
        });
    }

    pub fn tick(&mut self, playing: bool, _elapsed_seconds: f64) {
        let now = std::time::Instant::now();
        if playing {
            if let (Some(open), Some(previous)) = (self.open.as_mut(), self.last_tick) {
                let delta = now.saturating_duration_since(previous).as_millis() as u32;
                if delta > 0 && delta < 8_000 {
                    self.carry_ms = self.carry_ms.saturating_add(delta);
                    open.listened_seconds += (self.carry_ms / 1000) as i32;
                    self.carry_ms %= 1000;
                }
            }
            self.last_tick = Some(now);
        } else {
            self.last_tick = None;
        }
    }

    pub fn close_open(&mut self) {
        let Some(open) = self.open.take() else {
            return;
        };
        if open.listened_seconds >= 20 {
            self.events.insert(0, open);
            self.events.truncate(MAX_EVENTS);
            self.save();
        }
    }

    pub fn snapshot(&self) -> StatsView {
        let today = local_date_key();
        let open_seconds = self
            .open
            .as_ref()
            .map(|item| item.listened_seconds)
            .unwrap_or(0);
        let today_seconds = self
            .events
            .iter()
            .filter(|item| item.started_at.starts_with(&today))
            .map(|item| item.listened_seconds)
            .sum::<i32>()
            + open_seconds;
        let week_seconds = self
            .events
            .iter()
            .filter(|item| within_last_days(&item.started_at, 7))
            .map(|item| item.listened_seconds)
            .sum::<i32>()
            + open_seconds;
        let mut grouped: HashMap<String, TopSongView> = HashMap::new();
        for item in &self.events {
            let key = format!("{}|{}", item.title, item.artist);
            let entry = grouped.entry(key).or_insert(TopSongView {
                title: item.title.clone(),
                artist: item.artist.clone(),
                page_url: item.page_url.clone(),
                cover_url: item.cover_url.clone(),
                plays: 0,
                seconds: 0,
            });
            entry.plays += 1;
            entry.seconds += item.listened_seconds;
        }
        let mut top_songs: Vec<_> = grouped.into_values().collect();
        top_songs.sort_by(|left, right| {
            right
                .seconds
                .cmp(&left.seconds)
                .then(right.plays.cmp(&left.plays))
        });
        top_songs.truncate(5);
        StatsView {
            today_seconds,
            week_seconds,
            play_count: self.events.len() as i32,
            top_songs,
            recent_days: self.recent_days(open_seconds),
        }
    }

    fn recent_days(&self, open_seconds: i32) -> Vec<DayActivityView> {
        let (year, month, day, _, _) = crate::timeutil::local_parts();
        let today = days_from_civil(year, month, day);
        (0..7)
            .map(|offset| {
                let stamp = today - (6 - offset);
                let (day_year, day_month, day_number) = civil_from_days(stamp);
                let key = format!("{day_year:04}-{day_month:02}-{day_number:02}");
                let mut seconds = self
                    .events
                    .iter()
                    .filter(|item| item.started_at.starts_with(&key))
                    .map(|item| item.listened_seconds)
                    .sum::<i32>();
                if offset == 6 {
                    seconds += open_seconds;
                }
                DayActivityView {
                    label: format!("{day_number:02}"),
                    seconds,
                    bar_height: (8 + seconds / 18).clamp(8, 42),
                }
            })
            .collect()
    }

    fn save(&self) {
        let path = local_data_dir().join("listening-stats.json");
        if let Some(directory) = path.parent() {
            let _ = fs::create_dir_all(directory);
        }
        if let Ok(json) = serde_json::to_string(&self.events) {
            let _ = fs::write(path, json);
        }
    }
}

fn within_last_days(started_at: &str, days: i32) -> bool {
    let Some(date) = started_at.get(..10) else {
        return false;
    };
    let (year, month, day, _, _) = local_parts();
    let today = days_from_civil(year, month, day);
    let Some(started) = parse_date(date) else {
        return started_at.contains(&local_date_key());
    };
    let delta = today - started;
    delta >= 0 && delta < i64::from(days)
}

fn parse_date(value: &str) -> Option<i64> {
    let year = value.get(0..4)?.parse().ok()?;
    let month = value.get(5..7)?.parse().ok()?;
    let day = value.get(8..10)?.parse().ok()?;
    Some(days_from_civil(year, month, day))
}

fn civil_from_days(days: i64) -> (i32, u32, u32) {
    let z = days + 719_468;
    let era = z.div_euclid(146_097);
    let doe = z - era * 146_097;
    let yoe = (doe - doe / 1460 + doe / 36524 - doe / 146_096) / 365;
    let year = yoe + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let day = (doy - (153 * mp + 2) / 5 + 1) as u32;
    let month = (mp + if mp < 10 { 3 } else { -9 }) as u32;
    let year = year + i64::from(month <= 2);
    (year as i32, month, day)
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
