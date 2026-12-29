use serde::{Deserialize, Serialize};
use serde_json::Value;

const MAX_LINES: usize = 400;
const MAX_WORDS: usize = 4000;
const LINE_BREAK_GAP: f64 = 0.8;
const MAX_WORDS_PER_LINE: usize = 16;
pub const MUSIC_NOTE: &str = "♪";
const INSTRUMENTAL_GAP: f64 = 0.85;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct LyricWord {
    pub start: f64,
    pub end: f64,
    pub text: String,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LyricLine {
    pub start: f64,
    pub end: f64,
    pub text: String,
    pub words: Vec<LyricWord>,
}

pub fn lyric_cursor(lines: &[LyricLine], position: f64) -> (Option<usize>, bool) {
    if lines.is_empty() || !position.is_finite() {
        return (None, true);
    }
    if position < lines[0].start {
        return (None, true);
    }
    for (index, line) in lines.iter().enumerate() {
        let end = if line.end > line.start {
            line.end
        } else {
            lines
                .get(index + 1)
                .map(|next| next.start)
                .unwrap_or(line.start + 4.0)
        };
        if position >= line.start && position < end {
            return (Some(index), false);
        }
        let next_start = lines.get(index + 1).map(|next| next.start);
        if position >= end && next_start.is_none_or(|start| position < start) {
            let gap = next_start.map(|start| start - end).unwrap_or(f64::INFINITY);
            if gap >= INSTRUMENTAL_GAP {
                return (Some(index), true);
            }
            return (Some(index), false);
        }
    }
    (Some(lines.len() - 1), true)
}

pub fn clip_is_sample(json: &str) -> bool {
    let Ok(value) = serde_json::from_str::<Value>(json) else {
        return false;
    };
    sample_from_value(&value, 0)
}

fn sample_from_value(value: &Value, depth: usize) -> bool {
    if depth > 6 {
        return false;
    }
    if let Some(object) = value.as_object() {
        if object.get("sound_configs").is_some() || object.get("soundConfigs").is_some() {
            return true;
        }
        for name in ["type", "task", "clip_type", "clipType"] {
            if object
                .get(name)
                .and_then(Value::as_str)
                .is_some_and(is_sample_label)
            {
                return true;
            }
        }
        if let Some(badges) = object.get("secondary_badges").and_then(Value::as_array) {
            if badges.iter().any(|badge| {
                badge
                    .get("display_name")
                    .and_then(Value::as_str)
                    .is_some_and(is_sample_label)
            }) {
                return true;
            }
        }
        for key in ["metadata", "clip", "data", "song"] {
            if let Some(child) = object.get(key)
                && sample_from_value(child, depth + 1)
            {
                return true;
            }
        }
    } else if let Some(array) = value.as_array() {
        return array
            .iter()
            .any(|child| sample_from_value(child, depth + 1));
    }
    false
}

fn is_sample_label(value: &str) -> bool {
    matches!(
        value.trim().to_ascii_lowercase().as_str(),
        "sound" | "sounds" | "sample" | "samples" | "sfx"
    )
}

pub fn parse_aligned(json: &str) -> Vec<LyricLine> {
    let Ok(value) = serde_json::from_str::<Value>(json) else {
        return Vec::new();
    };
    parse_value(&value)
}

fn parse_value(root: &Value) -> Vec<LyricLine> {
    let root = root
        .get("payload")
        .or_else(|| root.get("data"))
        .unwrap_or(root);
    let mut lines = parse_lines(root);
    if lines.is_empty() {
        let mut words = parse_words(root, &["aligned_words", "alignedWords"]);
        fill_sparse_word_ends(&mut words, None);
        lines = group_words(words);
    }
    fill_ends(&mut lines);
    lines
}

fn parse_lines(root: &Value) -> Vec<LyricLine> {
    let Some(array) = array_field(root, &["aligned_lyrics", "alignedLyrics"]) else {
        return Vec::new();
    };
    let mut lines = Vec::new();
    for item in array {
        if lines.len() >= MAX_LINES {
            break;
        }
        let Some(start) = read_seconds(item, &["start_s", "startS", "start"]) else {
            continue;
        };
        let end = read_seconds(item, &["end_s", "endS", "end"])
            .filter(|end| *end > start)
            .unwrap_or(start);
        let mut words = parse_words(item, &["words"]);
        fill_sparse_word_ends(&mut words, (end > start).then_some(end));
        let mut text = read_text(item, &["text", "word"]);
        if text.trim().is_empty() && !words.is_empty() {
            text = join_words(&words);
        }
        let text = clean_lyric(&text);
        if text.is_empty() || is_section_header(&text) {
            continue;
        }
        lines.push(LyricLine {
            start,
            end,
            text,
            words,
        });
    }
    lines
}

fn parse_words(root: &Value, names: &[&str]) -> Vec<LyricWord> {
    let Some(array) = array_field(root, names) else {
        return Vec::new();
    };
    let mut words = Vec::new();
    for item in array {
        if words.len() >= MAX_WORDS {
            break;
        }
        if item.get("success").and_then(Value::as_bool) == Some(false) {
            continue;
        }
        let Some(start) = read_seconds(item, &["start_s", "startS", "start"]) else {
            continue;
        };
        let end = read_seconds(item, &["end_s", "endS", "end"])
            .filter(|end| *end > start)
            .unwrap_or(start);
        let text = clean_lyric(&read_text(item, &["word", "text"]));
        if text.is_empty() || text.len() > 80 {
            continue;
        }
        words.push(LyricWord { start, end, text });
    }
    words.sort_by(|a, b| a.start.total_cmp(&b.start).then(a.end.total_cmp(&b.end)));
    words
}

fn fill_sparse_word_ends(words: &mut [LyricWord], line_end: Option<f64>) {
    for index in 0..words.len() {
        let start = words[index].start;
        if words[index].end > start {
            continue;
        }
        let next = words
            .get(index + 1)
            .map(|word| word.start)
            .filter(|next| *next > start);
        let fallback = if index + 1 == words.len() {
            line_end.filter(|end| *end > start).unwrap_or(start + 0.12)
        } else {
            start + 0.12
        };
        words[index].end = next.unwrap_or(fallback);
    }
}

fn group_words(mut words: Vec<LyricWord>) -> Vec<LyricLine> {
    words.sort_by(|a, b| a.start.total_cmp(&b.start).then(a.end.total_cmp(&b.end)));
    let mut lines = Vec::new();
    let mut current: Vec<LyricWord> = Vec::new();
    for word in words {
        if let Some(previous) = current.last() {
            let gap = word.start - previous.end;
            if current.len() >= MAX_WORDS_PER_LINE || gap > LINE_BREAK_GAP {
                flush_line(&mut lines, &mut current);
            }
        }
        let ends = ends_line(&word.text);
        current.push(word);
        if ends {
            flush_line(&mut lines, &mut current);
        }
        if lines.len() >= MAX_LINES {
            break;
        }
    }
    flush_line(&mut lines, &mut current);
    lines
}

fn flush_line(lines: &mut Vec<LyricLine>, current: &mut Vec<LyricWord>) {
    if current.is_empty() {
        return;
    }
    let text = join_words(current);
    if !text.is_empty() && !is_section_header(&text) {
        lines.push(LyricLine {
            start: current[0].start,
            end: current
                .last()
                .map(|word| word.end)
                .unwrap_or(current[0].start),
            text,
            words: current.clone(),
        });
    }
    current.clear();
}

pub(crate) fn fill_ends(lines: &mut [LyricLine]) {
    for index in 0..lines.len() {
        let start = lines[index].start;
        let next_start = lines.get(index + 1).map(|line| line.start);
        let explicit = (lines[index].end > start).then_some(lines[index].end);
        let word_end = lines[index]
            .words
            .last()
            .map(|word| word.end)
            .filter(|end| *end > start);
        lines[index].end = explicit
            .or(word_end)
            .or(next_start)
            .unwrap_or(start + 4.0)
            .max(start + 0.2);
    }
}

fn array_field<'a>(root: &'a Value, names: &[&str]) -> Option<&'a Vec<Value>> {
    names.iter().find_map(|name| root.get(*name)?.as_array())
}

fn read_seconds(item: &Value, names: &[&str]) -> Option<f64> {
    names.iter().find_map(|name| {
        let seconds = item.get(*name)?.as_f64()?;
        if seconds.is_finite() && (0.0..=86_400.0).contains(&seconds) {
            Some(seconds)
        } else {
            None
        }
    })
}

fn read_text(item: &Value, names: &[&str]) -> String {
    names
        .iter()
        .find_map(|name| item.get(*name)?.as_str().map(str::to_string))
        .unwrap_or_default()
}

fn clean_lyric(text: &str) -> String {
    let cleaned = text
        .replace(['\r', '\n'], " ")
        .split_whitespace()
        .collect::<Vec<_>>()
        .join(" ");
    cleaned.chars().take(240).collect()
}

fn is_section_header(text: &str) -> bool {
    let len = text.chars().count();
    (3..=42).contains(&len) && text.starts_with('[') && text.ends_with(']')
}

fn ends_line(word: &str) -> bool {
    word.ends_with(['.', '!', '?', ';', '…'])
}

fn join_words(words: &[LyricWord]) -> String {
    let mut text = String::new();
    for word in words {
        if text.is_empty() {
            text.push_str(&word.text);
            continue;
        }
        if needs_space(&text, &word.text) {
            text.push(' ');
        }
        text.push_str(&word.text);
    }
    clean_lyric(&text)
}

fn needs_space(previous: &str, next: &str) -> bool {
    let Some(last) = previous.chars().last() else {
        return false;
    };
    let Some(first) = next.chars().next() else {
        return false;
    };
    if matches!(
        first,
        ',' | '.' | '!' | '?' | ';' | ':' | '\'' | '’' | ')' | ']' | '…'
    ) {
        return false;
    }
    if matches!(last, '\'' | '’' | '(' | '[' | '¿' | '¡' | '-' | '‑') {
        return false;
    }
    true
}

pub fn parse_plain(plain: &str, duration_seconds: i32) -> Vec<LyricLine> {
    let cleaned: Vec<String> = plain
        .replace('\r', "")
        .lines()
        .map(str::trim)
        .filter(|line| !line.is_empty() && !is_section_header(line))
        .take(250)
        .map(str::to_string)
        .collect();
    if cleaned.is_empty() {
        return Vec::new();
    }
    let usable = if duration_seconds > 10 {
        duration_seconds as f64 - 6.0
    } else {
        cleaned.len() as f64 * 3.8
    };
    let start_offset = if duration_seconds > 20 { 4.0 } else { 0.5 };
    let step = (usable / cleaned.len() as f64).max(1.6);
    let mut lines: Vec<LyricLine> = cleaned
        .into_iter()
        .enumerate()
        .map(|(index, text)| LyricLine {
            start: start_offset + index as f64 * step,
            end: start_offset + index as f64 * step,
            text: clean_lyric(&text),
            words: Vec::new(),
        })
        .filter(|line| !line.text.is_empty())
        .collect();
    fill_ends(&mut lines);
    lines
}

pub fn parse_lrc(lrc: &str) -> Vec<LyricLine> {
    let offset_seconds = lrc_offset(lrc);
    let mut lines = Vec::new();
    for raw in lrc.lines() {
        let stamps = lrc_timestamps(raw);
        if stamps.is_empty() {
            continue;
        }
        let mut remaining = raw.to_string();
        for stamp in &stamps {
            remaining = remaining.replace(&stamp.raw, "");
        }
        let (plain, token_words) = split_lrc_words(&remaining);
        let plain = clean_lyric(&plain);
        let text = if plain.is_empty() {
            if token_words.is_empty() {
                MUSIC_NOTE.into()
            } else {
                let words: Vec<LyricWord> = token_words
                    .iter()
                    .map(|word| LyricWord {
                        start: word.start,
                        end: 0.0,
                        text: word.text.clone(),
                    })
                    .collect();
                join_words(&words)
            }
        } else {
            plain
        };
        let anchor = stamps[0].seconds;
        for stamp in stamps {
            let start = (stamp.seconds - offset_seconds).max(0.0);
            let shift = stamp.seconds - anchor;
            let words = token_words
                .iter()
                .map(|word| LyricWord {
                    start: (word.start + shift - offset_seconds).max(0.0),
                    end: 0.0,
                    text: word.text.clone(),
                })
                .collect();
            lines.push(LyricLine {
                start,
                end: start,
                text: text.clone(),
                words,
            });
        }
        if lines.len() >= MAX_LINES {
            break;
        }
    }
    lines.sort_by(|left, right| left.start.total_cmp(&right.start));
    fill_word_ends(&mut lines);
    fill_ends(&mut lines);
    lines
}

struct LrcWordToken {
    start: f64,
    text: String,
}

fn split_lrc_words(text: &str) -> (String, Vec<LrcWordToken>) {
    let mut plain = String::new();
    let mut tokens: Vec<LrcWordToken> = Vec::new();
    let mut cursor = 0usize;
    let mut search = 0usize;
    while let Some(open_rel) = text[search..].find('<') {
        let open = search + open_rel;
        let Some(close_rel) = text[open + 1..].find('>') else {
            break;
        };
        let close = open + 1 + close_rel;
        let inner = &text[open + 1..close];
        let Some(start) = parse_lrc_stamp(inner.trim()) else {
            search = open + 1;
            continue;
        };
        let segment = &text[cursor..open];
        if !segment.is_empty() {
            plain.push_str(segment);
            if let Some(last) = tokens.last_mut() {
                last.text.push_str(segment);
            }
        }
        tokens.push(LrcWordToken {
            start,
            text: String::new(),
        });
        cursor = close + 1;
        search = cursor;
    }
    let tail = &text[cursor..];
    if !tail.is_empty() {
        plain.push_str(tail);
        if let Some(last) = tokens.last_mut() {
            last.text.push_str(tail);
        }
    }
    let tokens = tokens
        .into_iter()
        .map(|token| LrcWordToken {
            start: token.start,
            text: clean_lyric(&token.text),
        })
        .filter(|token| !token.text.is_empty())
        .collect();
    (plain, tokens)
}

fn fill_word_ends(lines: &mut [LyricLine]) {
    for index in 0..lines.len() {
        let next_line_start = lines.get(index + 1).map(|line| line.start);
        let word_count = lines[index].words.len();
        for word_index in 0..word_count {
            let start = lines[index].words[word_index].start;
            let next_word_start = lines[index]
                .words
                .get(word_index + 1)
                .map(|word| word.start);
            let end = next_word_start
                .or(next_line_start)
                .filter(|end| *end > start)
                .unwrap_or(start + 0.8);
            lines[index].words[word_index].end = end.max(start + 0.05);
        }
    }
}

struct LrcStamp {
    raw: String,
    seconds: f64,
}

fn lrc_offset(lrc: &str) -> f64 {
    let lower = lrc.to_ascii_lowercase();
    let Some(start) = lower.find("[offset:") else {
        return 0.0;
    };
    let rest = &lrc[start + 8..];
    let Some(end) = rest.find(']') else {
        return 0.0;
    };
    rest[..end]
        .trim()
        .parse::<i32>()
        .ok()
        .map(|value| value as f64 / 1000.0)
        .unwrap_or(0.0)
}

fn lrc_timestamps(line: &str) -> Vec<LrcStamp> {
    let mut stamps = Vec::new();
    let bytes = line.as_bytes();
    let mut index = 0;
    while index < bytes.len() {
        if bytes[index] != b'[' {
            index += 1;
            continue;
        }
        let Some(close) = line[index + 1..].find(']') else {
            break;
        };
        let raw = &line[index..=index + 1 + close];
        if let Some(seconds) = parse_lrc_stamp(&raw[1..raw.len() - 1]) {
            stamps.push(LrcStamp {
                raw: raw.to_string(),
                seconds,
            });
        }
        index += raw.len();
    }
    stamps
}

fn parse_lrc_stamp(value: &str) -> Option<f64> {
    let (minutes, rest) = value.split_once(':')?;
    let minutes = minutes.parse::<u32>().ok()?;
    let (seconds, fraction) = match rest.split_once(['.', ':']) {
        Some((seconds, fraction)) => (seconds, fraction),
        None => (rest, ""),
    };
    let seconds = seconds.parse::<u32>().ok()?;
    if seconds > 59 {
        return None;
    }
    let fraction = if fraction.is_empty() {
        0.0
    } else if fraction.chars().all(|ch| ch.is_ascii_digit()) {
        fraction.parse::<f64>().ok()? / 10f64.powi(fraction.len() as i32)
    } else {
        return None;
    };
    Some(minutes as f64 * 60.0 + seconds as f64 + fraction)
}

pub fn clip_prompt_and_duration(json: &str) -> Option<(String, i32)> {
    let value = serde_json::from_str::<Value>(json).ok()?;
    find_clip_prompt(&value, 0)
}

fn find_clip_prompt(value: &Value, depth: usize) -> Option<(String, i32)> {
    if depth > 8 {
        return None;
    }
    if let Some(object) = value.as_object() {
        if let Some(metadata) = object.get("metadata").and_then(Value::as_object) {
            let prompt = metadata
                .get("prompt")
                .and_then(Value::as_str)
                .unwrap_or("")
                .trim()
                .to_string();
            let duration = metadata
                .get("duration")
                .and_then(Value::as_f64)
                .filter(|value| value.is_finite())
                .map(|value| value.round().clamp(0.0, 86_400.0) as i32)
                .unwrap_or(0);
            if !prompt.is_empty() {
                return Some((prompt, duration));
            }
        }
        for child in object.values() {
            if (child.is_object() || child.is_array())
                && let Some(found) = find_clip_prompt(child, depth + 1)
            {
                return Some(found);
            }
        }
    } else if let Some(array) = value.as_array() {
        for child in array {
            if let Some(found) = find_clip_prompt(child, depth + 1) {
                return Some(found);
            }
        }
    }
    None
}

pub fn clip_style(json: &str) -> String {
    let Ok(value) = serde_json::from_str::<Value>(json) else {
        return String::new();
    };
    find_style(&value, 0)
}

fn find_style(value: &Value, depth: usize) -> String {
    if depth > 6 {
        return String::new();
    }
    if let Some(object) = value.as_object() {
        for name in ["display_tags", "tags", "gpt_description_prompt"] {
            if let Some(text) = style_text(object.get(name)) {
                return text;
            }
        }
        if let Some(metadata) = object.get("metadata") {
            let nested = find_style(metadata, depth + 1);
            if !nested.is_empty() {
                return nested;
            }
        }
        for child in object.values() {
            if child.is_object() || child.is_array() {
                let nested = find_style(child, depth + 1);
                if !nested.is_empty() {
                    return nested;
                }
            }
        }
    } else if let Some(array) = value.as_array() {
        for child in array {
            let nested = find_style(child, depth + 1);
            if !nested.is_empty() {
                return nested;
            }
        }
    }
    String::new()
}

fn style_text(value: Option<&Value>) -> Option<String> {
    let value = value?;
    let text = match value {
        Value::String(text) => text.clone(),
        Value::Array(items) => items
            .iter()
            .filter_map(Value::as_str)
            .filter(|text| !text.trim().is_empty())
            .collect::<Vec<_>>()
            .join(", "),
        _ => return None,
    };
    let clean = text.replace(['\r', '\n'], " ").trim().to_string();
    if clean.is_empty() {
        None
    } else {
        Some(clean.chars().take(100).collect())
    }
}

pub fn lines_from_clip_prompt(prompt: &str, duration_seconds: i32) -> (Vec<LyricLine>, bool) {
    let synced = parse_lrc(prompt);
    if !synced.is_empty() {
        return (synced, false);
    }
    (parse_plain(prompt, duration_seconds), true)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn join_words_keeps_punctuation_attached() {
        let words = vec![
            LyricWord {
                start: 0.0,
                end: 0.2,
                text: "nena".into(),
            },
            LyricWord {
                start: 0.2,
                end: 0.3,
                text: ",".into(),
            },
        ];
        assert_eq!(join_words(&words), "nena,");
    }

    #[test]
    fn plain_lyrics_skip_section_headers() {
        let lines = parse_plain("[Verso]\nHola mundo\n\nAdios", 40);
        assert_eq!(lines.len(), 2);
        assert_eq!(lines[0].text, "Hola mundo");
    }

    #[test]
    fn lrc_reads_timestamps() {
        let lines = parse_lrc("[00:04.00]Primera\n[00:08.50]Segunda");
        assert_eq!(lines.len(), 2);
        assert!((lines[1].start - 8.5).abs() < 0.001);
    }

    #[test]
    fn lyric_cursor_marks_instrumental_gaps() {
        let lines = vec![
            LyricLine {
                start: 4.0,
                end: 6.0,
                text: "Hola".into(),
                words: Vec::new(),
            },
            LyricLine {
                start: 12.0,
                end: 14.0,
                text: "Adios".into(),
                words: Vec::new(),
            },
        ];
        assert_eq!(lyric_cursor(&lines, 1.0), (None, true));
        assert_eq!(lyric_cursor(&lines, 5.0), (Some(0), false));
        assert_eq!(lyric_cursor(&lines, 8.0), (Some(0), true));
        assert_eq!(lyric_cursor(&lines, 13.0), (Some(1), false));
        assert_eq!(lyric_cursor(&lines, 16.0), (Some(1), true));
    }

    #[test]
    fn clip_sample_reads_sound_task() {
        assert!(clip_is_sample(
            r#"{"metadata":{"type":"gen","task":"sound","sound_configs":{"user_loop":false}}}"#
        ));
        assert!(!clip_is_sample(
            r#"{"metadata":{"type":"gen","task":"cover"}}"#
        ));
    }

    #[test]
    fn lrc_reads_enhanced_word_timestamps() {
        let lines = parse_lrc("[00:04.00]<00:04.00>Hola <00:04.60>mundo\n[00:07.00]Adiós");
        assert_eq!(lines.len(), 2);
        assert_eq!(lines[0].text, "Hola mundo");
        assert_eq!(lines[0].words.len(), 2);
        assert!((lines[0].words[0].start - 4.0).abs() < 0.001);
        assert!((lines[0].words[0].end - 4.6).abs() < 0.001);
        assert!((lines[0].words[1].start - 4.6).abs() < 0.001);
        assert!((lines[0].words[1].end - 7.0).abs() < 0.001);
        assert!(lines[1].words.is_empty());
        assert!(lines.iter().any(|line| !line.words.is_empty()));
    }

    #[test]
    fn lrc_offset_moves_words_too() {
        let lines = parse_lrc("[offset:500]\n[00:02.00]<00:02.00>Uno <00:02.50>dos");
        assert_eq!(lines.len(), 1);
        assert!((lines[0].start - 1.5).abs() < 0.001);
        assert!((lines[0].words[0].start - 1.5).abs() < 0.001);
        assert!((lines[0].words[1].start - 2.0).abs() < 0.001);
    }

    #[test]
    fn aligned_lines_keep_explicit_end_and_fill_word_ends() {
        let json = r#"{
            "aligned_lyrics": [
                {
                    "start_s": 1.0,
                    "end_s": 2.5,
                    "text": "Uno dos",
                    "words": [
                        {"word": "Uno", "start_s": 1.0},
                        {"word": "dos", "start_s": 1.6}
                    ]
                },
                {"start_s": 5.0, "end_s": 6.0, "text": "Tres"}
            ]
        }"#;
        let lines = parse_aligned(json);
        assert_eq!(lines.len(), 2);
        assert!((lines[0].end - 2.5).abs() < 0.001);
        assert!((lines[0].words[0].end - 1.6).abs() < 0.001);
        assert!((lines[0].words[1].end - 2.5).abs() < 0.001);
        assert!((lines[1].end - 6.0).abs() < 0.001);
    }
}
