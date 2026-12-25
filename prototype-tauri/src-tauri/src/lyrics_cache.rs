use crate::lyrics::LyricLine;
use std::collections::HashMap;

#[derive(Default)]
pub struct LyricsCache {
    items: HashMap<String, Vec<LyricLine>>,
}

impl LyricsCache {
    pub fn set(&mut self, audio_id: &str, lines: Vec<LyricLine>) {
        if audio_id.is_empty() || lines.is_empty() {
            return;
        }
        if self.items.len() >= 32 {
            self.items.clear();
        }
        self.items.insert(audio_id.to_string(), lines);
    }

    pub fn get(&self, audio_id: &str) -> Option<Vec<LyricLine>> {
        self.items.get(audio_id).cloned()
    }

    pub fn remove(&mut self, audio_id: &str) {
        self.items.remove(audio_id);
    }
}
