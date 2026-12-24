use crate::settings::local_data_dir;
use crate::timeutil::rfc3339_localish;
use serde::{Deserialize, Serialize};
use std::fs;

const MAX_TOASTS: usize = 20;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ToastHistoryItem {
    #[serde(default = "default_kind")]
    pub kind: String,
    #[serde(default)]
    pub title: String,
    #[serde(default)]
    pub body: String,
    #[serde(default)]
    pub at: String,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ToastView {
    pub kind: String,
    pub title: String,
    pub body: String,
    pub at: String,
}

fn default_kind() -> String {
    "info".into()
}

pub fn load_toasts() -> Vec<ToastHistoryItem> {
    let path = local_data_dir().join("toast-history.json");
    let Ok(text) = fs::read_to_string(path) else {
        return Vec::new();
    };
    serde_json::from_str::<Vec<ToastHistoryItem>>(&text)
        .unwrap_or_default()
        .into_iter()
        .take(MAX_TOASTS)
        .collect()
}

pub fn save_toasts(items: &[ToastHistoryItem]) {
    let path = local_data_dir().join("toast-history.json");
    if let Some(directory) = path.parent() {
        let _ = fs::create_dir_all(directory);
    }
    if let Ok(json) = serde_json::to_string(items) {
        let _ = fs::write(path, json);
    }
}

pub fn remember_toast(items: &mut Vec<ToastHistoryItem>, kind: &str, title: &str, body: &str) {
    items.insert(
        0,
        ToastHistoryItem {
            kind: kind.into(),
            title: title.into(),
            body: body.into(),
            at: rfc3339_localish(),
        },
    );
    items.truncate(MAX_TOASTS);
    save_toasts(items);
}

pub fn toast_views(items: &[ToastHistoryItem]) -> Vec<ToastView> {
    items
        .iter()
        .map(|item| ToastView {
            kind: item.kind.clone(),
            title: item.title.clone(),
            body: item.body.clone(),
            at: item.at.clone(),
        })
        .collect()
}

pub fn quiet_hours_active(enabled: bool, start: i32, end: i32) -> bool {
    if !enabled {
        return false;
    }
    let hour = crate::timeutil::local_hour() as i32;
    let start = start.clamp(0, 23);
    let end = end.clamp(0, 23);
    start == end
        || if start < end {
            hour >= start && hour < end
        } else {
            hour >= start || hour < end
        }
}
