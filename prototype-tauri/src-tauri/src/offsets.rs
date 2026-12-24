use crate::settings::local_data_dir;
use std::{collections::HashMap, fs};

#[derive(Default)]
pub struct LyricsOffsetStore {
    offsets: HashMap<String, i32>,
}

impl LyricsOffsetStore {
    pub fn load() -> Self {
        let path = local_data_dir().join("lyrics-offsets.json");
        let Ok(text) = fs::read_to_string(path) else {
            return Self::default();
        };
        let parsed = serde_json::from_str::<HashMap<String, i32>>(&text).unwrap_or_default();
        let offsets = parsed
            .into_iter()
            .map(|(key, value)| (key, value.clamp(-6000, 6000)))
            .filter(|(_, value)| *value != 0)
            .collect();
        Self { offsets }
    }

    pub fn get(&self, key: &str) -> i32 {
        if key.is_empty() {
            0
        } else {
            self.offsets.get(key).copied().unwrap_or(0)
        }
    }

    pub fn nudge(&mut self, key: &str, delta_ms: i32) -> i32 {
        if key.is_empty() {
            return 0;
        }
        let next = (self.get(key) + delta_ms).clamp(-6000, 6000);
        if next == 0 {
            self.offsets.remove(key);
        } else {
            self.offsets.insert(key.to_string(), next);
        }
        self.save();
        next
    }

    fn save(&self) {
        let path = local_data_dir().join("lyrics-offsets.json");
        if let Some(directory) = path.parent() {
            let _ = fs::create_dir_all(directory);
        }
        if let Ok(json) = serde_json::to_string(&self.offsets) {
            let _ = fs::write(path, json);
        }
    }
}

pub fn lyrics_key(audio_id: Option<&str>, title: &str, artist: &str) -> String {
    format!("{}|{title}|{artist}", audio_id.unwrap_or(""))
}
