use crate::settings::local_data_dir;
use std::fs;

const MAX_ERRORS: usize = 8;

pub fn load_errors() -> Vec<String> {
    let path = local_data_dir().join("error-log.json");
    let Ok(text) = fs::read_to_string(path) else {
        return Vec::new();
    };
    serde_json::from_str::<Vec<String>>(&text)
        .unwrap_or_default()
        .into_iter()
        .take(MAX_ERRORS)
        .collect()
}

pub fn remember_error(items: &mut Vec<String>, message: &str) {
    let cleaned = message.replace(['\r', '\n'], " ").trim().to_string();
    if cleaned.is_empty() {
        return;
    }
    if items.first().is_some_and(|last| {
        last.split_once("  ")
            .is_some_and(|(_, text)| text == cleaned)
    }) {
        return;
    }
    let (hour, minute, second) = crate::timeutil::local_hms();
    items.insert(0, format!("{hour:02}:{minute:02}:{second:02}  {cleaned}"));
    items.truncate(MAX_ERRORS);
    save_errors(items);
}

fn save_errors(items: &[String]) {
    let path = local_data_dir().join("error-log.json");
    if let Some(directory) = path.parent() {
        let _ = fs::create_dir_all(directory);
    }
    if let Ok(json) = serde_json::to_string(items) {
        let _ = fs::write(path, json);
    }
}
