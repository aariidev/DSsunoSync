use crate::settings::local_data_dir;
use sha2::{Digest, Sha256};
use std::{
    fs,
    path::{Path, PathBuf},
    time::Duration,
};

const MAX_COVER_BYTES: usize = 2 * 1024 * 1024;
const MAX_CACHED_COVERS: usize = 24;

pub fn detect_image_ext(bytes: &[u8]) -> Option<&'static str> {
    if bytes.starts_with(&[0x89, b'P', b'N', b'G', 0x0D, 0x0A, 0x1A, 0x0A]) {
        Some("png")
    } else if bytes.starts_with(&[0xFF, 0xD8, 0xFF]) {
        Some("jpg")
    } else if bytes.len() >= 12 && &bytes[0..4] == b"RIFF" && &bytes[8..12] == b"WEBP" {
        Some("webp")
    } else {
        None
    }
}

pub fn covers_cache_dir() -> PathBuf {
    local_data_dir().join("cache").join("covers")
}

pub async fn fetch_cover_path(cover_url: &str) -> Option<PathBuf> {
    let url = cover_url.trim();
    if !url.starts_with("https://") || url.len() > 2048 || url.contains('@') {
        return None;
    }

    let dir = covers_cache_dir();
    let _ = fs::create_dir_all(&dir);

    let hash = format!("{:x}", Sha256::digest(url.as_bytes()));
    let prefix = &hash[..24];
    for ext in ["jpg", "png", "webp"] {
        let candidate = dir.join(format!("{prefix}.{ext}"));
        if candidate.is_file() {
            return Some(candidate);
        }
    }

    let client = reqwest::Client::builder()
        .timeout(Duration::from_secs(4))
        .build()
        .ok()?;
    let response = client.get(url).send().await.ok()?;
    if !response.status().is_success() {
        return None;
    }
    if response
        .content_length()
        .is_some_and(|len| len as usize > MAX_COVER_BYTES)
    {
        return None;
    }
    let bytes = response.bytes().await.ok()?;
    if bytes.is_empty() || bytes.len() > MAX_COVER_BYTES {
        return None;
    }
    let ext = detect_image_ext(&bytes)?;
    let path = dir.join(format!("{prefix}.{ext}"));
    fs::write(&path, &bytes).ok()?;
    prune_cover_cache(&dir);
    Some(path)
}

fn prune_cover_cache(dir: &Path) {
    let Ok(entries) = fs::read_dir(dir) else {
        return;
    };
    let mut files: Vec<(std::time::SystemTime, PathBuf)> = entries
        .flatten()
        .filter_map(|entry| {
            let path = entry.path();
            if !path.is_file() {
                return None;
            }
            let modified = entry.metadata().ok()?.modified().ok()?;
            Some((modified, path))
        })
        .collect();
    if files.len() <= MAX_CACHED_COVERS {
        return;
    }
    files.sort_by_key(|(modified, _)| *modified);
    let remove_count = files.len() - MAX_CACHED_COVERS;
    for (_, path) in files.into_iter().take(remove_count) {
        let _ = fs::remove_file(path);
    }
}

pub fn show_track_notification(
    heading: String,
    body: String,
    cover_url: Option<String>,
    action_url: Option<String>,
) {
    tauri::async_runtime::spawn(async move {
        let cover_path = match cover_url {
            Some(url) => fetch_cover_path(&url).await,
            None => None,
        };
        let safe_url = action_url.and_then(|url| {
            let trimmed = url.trim().to_string();
            if trimmed == "https://suno.com"
                || trimmed.starts_with("https://suno.com/")
                || trimmed.starts_with("https://www.suno.com/")
            {
                Some(trimmed)
            } else {
                None
            }
        });
        let _ = std::thread::Builder::new()
            .name("sunosync-notify".into())
            .spawn(move || {
                show_platform_toast(&heading, &body, cover_path.as_deref(), safe_url);
            });
    });
}

#[cfg(windows)]
fn show_platform_toast(
    heading: &str,
    body: &str,
    cover_path: Option<&Path>,
    action_url: Option<String>,
) {
    use tauri_winrt_notification::{Duration as ToastDuration, IconCrop, Toast};

    let mut toast = Toast::new("com.aarideev.sunosync")
        .title(heading)
        .text1(body)
        .duration(ToastDuration::Short)
        .sound(None);

    if let Some(path) = cover_path {
        if path.is_file() {
            toast = toast.icon(path, IconCrop::Square, heading);
        }
    }

    if let Some(url) = action_url {
        toast = toast.add_button("Abrir en Suno", "open").on_activated(move |_action| {
            let _ = crate::install::hidden_command("cmd")
                .args(["/C", "start", "", &url])
                .spawn();
            Ok(())
        });
    }

    let _ = toast.show();
}

#[cfg(target_os = "linux")]
fn show_platform_toast(
    heading: &str,
    body: &str,
    cover_path: Option<&Path>,
    action_url: Option<String>,
) {
    use notify_rust::{Notification, Timeout};

    let mut notification = Notification::new();
    notification
        .appname("SunoSync")
        .summary(heading)
        .body(body)
        .timeout(Timeout::Milliseconds(6000));

    if let Some(path) = cover_path {
        if let Some(path_str) = path.to_str() {
            notification.image_path(path_str);
        }
    }

    if action_url.is_some() {
        notification.action("open", "Abrir en Suno");
    }

    if let Ok(handle) = notification.show() {
        if let Some(url) = action_url {
            handle.wait_for_action(|action| {
                if action == "open" {
                    let _ = crate::install::hidden_command("xdg-open").arg(&url).spawn();
                }
            });
        }
    }
}

#[cfg(all(not(windows), not(target_os = "linux")))]
fn show_platform_toast(
    _heading: &str,
    _body: &str,
    _cover_path: Option<&Path>,
    _action_url: Option<String>,
) {
}

#[cfg(test)]
mod tests {
    use super::detect_image_ext;

    #[test]
    fn detects_png_jpg_and_webp_headers() {
        assert_eq!(
            detect_image_ext(&[0x89, b'P', b'N', b'G', 0x0D, 0x0A, 0x1A, 0x0A, 0]),
            Some("png")
        );
        assert_eq!(detect_image_ext(&[0xFF, 0xD8, 0xFF, 0xE0]), Some("jpg"));
        assert_eq!(detect_image_ext(b"RIFF\x00\x00\x00\x00WEBP"), Some("webp"));
        assert_eq!(detect_image_ext(b"<html>not an image"), None);
    }
}
