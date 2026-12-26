use crate::settings::AppSettings;
use crate::track::TrackInfo;
use serde_json::{Value, json};
use std::time::{SystemTime, UNIX_EPOCH};
use tokio::{
    io::{AsyncRead, AsyncReadExt, AsyncWrite, AsyncWriteExt},
    time::{Duration, timeout},
};

pub const DEFAULT_COVER_URL: &str =
    "https://raw.githubusercontent.com/aariidev/DSsunoSync/v1.6.0/Assets/SunoSync.png";

#[cfg(windows)]
use tokio::net::windows::named_pipe::{ClientOptions, NamedPipeClient};
#[cfg(unix)]
use tokio::net::UnixStream;

#[cfg(windows)]
type IpcStream = NamedPipeClient;
#[cfg(unix)]
type IpcStream = UnixStream;

pub struct DiscordClient {
    pipe: Option<IpcStream>,
    client_id: String,
    user_id: String,
}

impl DiscordClient {
    pub fn new() -> Self {
        Self {
            pipe: None,
            client_id: String::new(),
            user_id: String::new(),
        }
    }

    #[allow(dead_code)]
    pub fn user_id(&self) -> &str {
        &self.user_id
    }

    pub async fn test_connection(&mut self, app_id: &str) -> Result<String, String> {
        if !valid_app_id(app_id) {
            return Err("Falta un Application ID válido de Discord.".into());
        }
        self.ensure(app_id).await?;
        Ok("Discord respondió al handshake.".into())
    }

    pub async fn clear_now(&mut self) -> Result<String, String> {
        if self.pipe.is_none() {
            return Ok("No había presencia activa que limpiar.".into());
        }
        self.set_activity(Value::Null).await?;
        Ok("Presencia de Discord limpiada.".into())
    }

    pub async fn publish(
        &mut self,
        settings: &AppSettings,
        track: &TrackInfo,
        position: f64,
        lyric: &str,
    ) -> Result<String, String> {
        if !settings.enabled {
            self.clear().await;
            return Ok("Rich Presence desactivada".into());
        }
        let app_id = settings.effective_discord_application_id();
        let app_id = app_id.as_str();
        if !valid_app_id(app_id) {
            return Err("Falta un Application ID válido de Discord.".into());
        }
        if !track.has_track {
            self.ensure(app_id).await?;
            self.set_activity(Value::Null).await?;
            return Ok("Discord conectado".into());
        }

        self.ensure(app_id).await?;
        let activity = build_activity(settings, track, position, lyric);
        self.set_activity(activity).await?;
        Ok("Publicado en Discord".into())
    }

    async fn clear(&mut self) {
        if self.pipe.is_some() {
            let _ = self.set_activity(Value::Null).await;
        }
        self.pipe = None;
        self.client_id.clear();
        self.user_id.clear();
    }

    async fn ensure(&mut self, app_id: &str) -> Result<(), String> {
        if self.pipe.is_some() && self.client_id == app_id {
            return Ok(());
        }
        self.pipe = None;
        let mut last_error = "Discord de escritorio no está abierto.".to_string();
        for index in 0..10 {
            let Ok(mut pipe) = open_ipc(index).await else {
                continue;
            };
            match handshake(&mut pipe, app_id).await {
                Ok(user_id) => {
                    self.pipe = Some(pipe);
                    self.client_id = app_id.to_string();
                    self.user_id = user_id;
                    return Ok(());
                }
                Err(error) => last_error = error,
            }
        }
        Err(last_error)
    }

    async fn set_activity(&mut self, activity: Value) -> Result<(), String> {
        let nonce = format!("{:x}", unix_ms());
        let payload = json!({
            "cmd": "SET_ACTIVITY",
            "nonce": nonce,
            "args": {
                "pid": std::process::id(),
                "activity": activity
            }
        });
        let pipe = self
            .pipe
            .as_mut()
            .ok_or_else(|| "Discord no está conectado.".to_string())?;
        let write_result = write_frame(pipe, 1, payload.to_string().as_bytes()).await;
        if let Err(error) = write_result {
            self.pipe = None;
            self.client_id.clear();
            return Err(error.to_string());
        }
        let response = timeout(Duration::from_secs(5), read_until_nonce(pipe, &nonce)).await;
        let response = match response {
            Ok(Ok(response)) => response,
            Ok(Err(error)) => {
                self.pipe = None;
                self.client_id.clear();
                return Err(error.to_string());
            }
            Err(_) => {
                self.pipe = None;
                self.client_id.clear();
                return Err("Discord no confirmó la presencia.".into());
            }
        };
        if response.get("evt").and_then(Value::as_str) == Some("ERROR") {
            self.pipe = None;
            self.client_id.clear();
            return Err("Discord rechazó la presencia.".into());
        }
        Ok(())
    }
}

fn build_activity(settings: &AppSettings, track: &TrackInfo, position: f64, lyric: &str) -> Value {
    let details = if settings.private_mode {
        format_template(&settings.private_details_template, track, lyric, position)
    } else {
        format_template(
            if track.is_playing {
                &settings.playing_details_template
            } else {
                &settings.paused_details_template
            },
            track,
            lyric,
            position,
        )
    };
    let state = if settings.private_mode {
        format_template(&settings.private_state_template, track, lyric, position)
    } else {
        format_template(
            if track.is_playing {
                &settings.playing_state_template
            } else {
                &settings.paused_presence_text
            },
            track,
            lyric,
            position,
        )
    };

    let mut assets = serde_json::Map::new();
    let hover = hover_text(settings, track, lyric, position);
    if !hover.is_empty() {
        assets.insert("large_text".into(), json!(hover));
    }
    if settings.discord_show_cover {
        let cover = track
            .cover_url
            .as_deref()
            .map(str::trim)
            .filter(|url| !url.is_empty() && url.len() <= 256)
            .unwrap_or(DEFAULT_COVER_URL);
        assets.insert("large_image".into(), json!(cover));
        if let Some(page) = track.page_url.as_deref().filter(|url| url.len() <= 512) {
            assets.insert("large_url".into(), json!(page));
        }
    }

    let activity_name = {
        let name = settings.discord_activity_name.trim();
        if name.is_empty() {
            "Suno".to_string()
        } else {
            limit(name, 128)
        }
    };
    let mut activity = json!({
        "name": activity_name,
        "type": 2,
        "details": details,
        "state": state,
        "assets": assets,
    });

    if settings.discord_show_timer && track.is_playing {
        let start = unix_secs() - position.max(0.0) as i64;
        let mut timestamps = json!({ "start": start });
        if track.duration_seconds > 0 {
            timestamps["end"] = json!(start + track.duration_seconds as i64);
        }
        activity["timestamps"] = timestamps;
    }

    let page = track
        .page_url
        .clone()
        .unwrap_or_else(|| "https://suno.com".into());
    let mut buttons = Vec::new();
    if settings.discord_first_button {
        buttons.push(json!({
            "label": button_label(&settings.discord_button_label, "Escuchar en Suno"),
            "url": page
        }));
    }
    if settings.discord_second_button {
        let profile = if track.artist_handle.is_empty() {
            "https://suno.com".to_string()
        } else {
            format!("https://suno.com/@{}", track.artist_handle)
        };
        if profile != page || !settings.discord_first_button {
            buttons.push(json!({
                "label": button_label(&settings.discord_second_button_label, "Ver perfil"),
                "url": profile
            }));
        }
    }
    if !buttons.is_empty() {
        activity["buttons"] = json!(buttons);
    }
    activity
}

fn hover_text(settings: &AppSettings, track: &TrackInfo, lyric: &str, position: f64) -> String {
    let template = settings.discord_hover_template.trim();
    if !template.is_empty() {
        return format_template(template, track, lyric, position);
    }
    if !track.is_playing {
        return "En pausa".into();
    }
    if !track.album.is_empty()
        && !track.album.eq_ignore_ascii_case(&track.title)
        && !track.album.eq_ignore_ascii_case(&track.artist)
    {
        return limit(&track.album, 128);
    }
    String::new()
}

fn button_label(value: &str, fallback: &str) -> String {
    let trimmed = value.trim();
    let label = if trimmed.is_empty() { fallback } else { trimmed };
    limit(label, 32)
}

fn format_template(template: &str, track: &TrackInfo, lyric: &str, position: f64) -> String {
    let remaining = (track.duration_seconds as f64 - position).max(0.0);
    let rendered = template
        .replace("{artista}", &track.artist)
        .replace("{cancion}", &track.title)
        .replace("{album}", &track.album)
        .replace("{estilo}", &track.style)
        .replace("{linea}", lyric)
        .replace("{tiempo}", &clock(position))
        .replace("{restante}", &clock(remaining))
        .replace(
            "{estado}",
            if track.is_playing {
                "Reproduciendo"
            } else {
                "En pausa"
            },
        )
        .replace(['\r', '\n'], " ");
    limit(rendered.trim(), 128)
}

fn clock(seconds: f64) -> String {
    let total = seconds.max(0.0) as i64;
    format!("{}:{:02}", total / 60, total % 60)
}

fn limit(value: &str, max: usize) -> String {
    value.chars().take(max).collect()
}

pub fn valid_app_id(value: &str) -> bool {
    (17..=20).contains(&value.len()) && value.bytes().all(|byte| byte.is_ascii_digit())
}

pub async fn probe_ipc(app_id: &str) -> Result<String, String> {
    if !valid_app_id(app_id) {
        return Err("El Application ID de Discord no es válido.".into());
    }
    let mut last_error = "Discord de escritorio no está abierto.".to_string();
    for index in 0..10 {
        let Ok(mut pipe) = open_ipc(index).await else {
            continue;
        };
        match handshake(&mut pipe, app_id).await {
            Ok(user_id) => return Ok(user_id),
            Err(error) => last_error = error,
        }
    }
    Err(last_error)
}

#[cfg(windows)]
async fn open_ipc(index: u32) -> std::io::Result<IpcStream> {
    let path = format!(r"\\.\pipe\discord-ipc-{index}");
    ClientOptions::new().open(&path)
}

#[cfg(unix)]
async fn open_ipc(index: u32) -> std::io::Result<IpcStream> {
    let mut last_error = std::io::Error::new(std::io::ErrorKind::NotFound, "discord ipc");
    for path in unix_ipc_paths(index) {
        match UnixStream::connect(&path).await {
            Ok(stream) => return Ok(stream),
            Err(error) => last_error = error,
        }
    }
    Err(last_error)
}

#[cfg(unix)]
fn unix_ipc_paths(index: u32) -> Vec<std::path::PathBuf> {
    let name = format!("discord-ipc-{index}");
    let mut paths = Vec::new();
    if let Some(runtime) = std::env::var_os("XDG_RUNTIME_DIR") {
        let runtime = std::path::PathBuf::from(runtime);
        paths.push(runtime.join(&name));
        paths.push(runtime.join("app/com.discordapp.Discord").join(&name));
        paths.push(runtime.join("snap.discord").join(&name));
    }
    paths.push(std::path::PathBuf::from("/tmp").join(name));
    paths
}

async fn handshake<T>(pipe: &mut T, app_id: &str) -> Result<String, String>
where
    T: AsyncRead + AsyncWrite + Unpin,
{
    let payload = json!({ "v": 1, "client_id": app_id }).to_string();
    write_frame(pipe, 0, payload.as_bytes())
        .await
        .map_err(|error| error.to_string())?;
    let ready = timeout(Duration::from_secs(6), wait_ready(pipe))
        .await
        .map_err(|_| "Discord no respondió al handshake.".to_string())?
        .map_err(|error| error.to_string())?;
    ready.ok_or_else(|| "Discord rechazó el handshake.".into())
}

async fn wait_ready<T>(pipe: &mut T) -> std::io::Result<Option<String>>
where
    T: AsyncRead + AsyncWrite + Unpin,
{
    loop {
        let (opcode, payload) = read_frame(pipe).await?;
        if opcode == 3 {
            write_frame(pipe, 4, &payload).await?;
            continue;
        }
        if opcode == 2 {
            return Ok(None);
        }
        if opcode != 1 {
            continue;
        }
        let value: Value = serde_json::from_slice(&payload).unwrap_or(Value::Null);
        match value.get("evt").and_then(Value::as_str) {
            Some("READY") => {
                let user_id = value
                    .pointer("/data/user/id")
                    .and_then(Value::as_str)
                    .unwrap_or("")
                    .to_string();
                return Ok(Some(user_id));
            }
            Some("ERROR") => return Ok(None),
            _ => {}
        }
    }
}

async fn read_until_nonce<T>(pipe: &mut T, nonce: &str) -> std::io::Result<Value>
where
    T: AsyncRead + AsyncWrite + Unpin,
{
    loop {
        let (opcode, payload) = read_frame(pipe).await?;
        if opcode == 3 {
            write_frame(pipe, 4, &payload).await?;
            continue;
        }
        if opcode != 1 {
            continue;
        }
        let value: Value = serde_json::from_slice(&payload).unwrap_or(Value::Null);
        if value.get("nonce").and_then(Value::as_str) == Some(nonce) {
            return Ok(value);
        }
    }
}

async fn write_frame<T>(pipe: &mut T, opcode: i32, payload: &[u8]) -> std::io::Result<()>
where
    T: AsyncWrite + Unpin,
{
    let mut header = [0u8; 8];
    header[..4].copy_from_slice(&opcode.to_le_bytes());
    header[4..].copy_from_slice(&(payload.len() as i32).to_le_bytes());
    pipe.write_all(&header).await?;
    pipe.write_all(payload).await?;
    pipe.flush().await
}

async fn read_frame<T>(pipe: &mut T) -> std::io::Result<(i32, Vec<u8>)>
where
    T: AsyncRead + Unpin,
{
    let mut header = [0u8; 8];
    pipe.read_exact(&mut header).await?;
    let opcode = i32::from_le_bytes(header[..4].try_into().unwrap());
    let length = i32::from_le_bytes(header[4..].try_into().unwrap());
    if length < 0 || length > 1024 * 1024 {
        return Err(std::io::Error::new(
            std::io::ErrorKind::InvalidData,
            "trama Discord no válida",
        ));
    }
    let mut payload = vec![0u8; length as usize];
    pipe.read_exact(&mut payload).await?;
    Ok((opcode, payload))
}

fn unix_ms() -> u128 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|duration| duration.as_millis())
        .unwrap_or(0)
}

fn unix_secs() -> i64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|duration| duration.as_secs() as i64)
        .unwrap_or(0)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::settings::AppSettings;
    use crate::track::TrackInfo;

    fn sample_track() -> TrackInfo {
        TrackInfo {
            has_track: true,
            title: "Noche de neón".into(),
            artist: "aarideev".into(),
            album: "Luces".into(),
            style: "synthwave".into(),
            is_playing: true,
            duration_seconds: 180,
            page_url: Some("https://suno.com/song/demo".into()),
            cover_url: Some("https://cdn.example/cover.jpg".into()),
            artist_handle: "aarideev".into(),
            ..TrackInfo::default()
        }
    }

    #[test]
    fn template_fills_lyric_style_and_time() {
        let track = sample_track();
        let rendered = format_template(
            "{cancion} · {linea} · {estilo} · {tiempo} · {restante}",
            &track,
            "bajo la luz",
            65.0,
        );
        assert_eq!(
            rendered,
            "Noche de neón · bajo la luz · synthwave · 1:05 · 1:55"
        );
    }

    #[test]
    fn custom_presence_uses_saved_options() {
        let mut settings = AppSettings::default();
        settings.discord_activity_name = "SunoSync".into();
        settings.discord_show_timer = false;
        settings.discord_first_button = false;
        settings.discord_second_button = true;
        settings.discord_second_button_label = "Perfil".into();
        settings.discord_hover_template = "{estado}".into();
        settings.playing_state_template = "{linea}".into();
        let activity = build_activity(&settings, &sample_track(), 12.0, "hola");
        assert_eq!(activity["name"], "SunoSync");
        assert_eq!(activity["state"], "hola");
        assert!(activity.get("timestamps").is_none());
        assert_eq!(activity["assets"]["large_text"], "Reproduciendo");
        assert_eq!(activity["buttons"][0]["label"], "Perfil");
        assert_eq!(activity["buttons"].as_array().map(Vec::len), Some(1));
    }
}
