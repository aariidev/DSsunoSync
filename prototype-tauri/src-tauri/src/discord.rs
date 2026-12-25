use crate::settings::AppSettings;
use crate::track::TrackInfo;
use serde_json::{Value, json};
use std::time::{SystemTime, UNIX_EPOCH};
use tokio::{
    io::{AsyncReadExt, AsyncWriteExt},
    net::windows::named_pipe::{ClientOptions, NamedPipeClient},
    time::{Duration, timeout},
};

pub struct DiscordClient {
    pipe: Option<NamedPipeClient>,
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
    ) -> Result<String, String> {
        if !settings.enabled {
            self.clear().await;
            return Ok("Rich Presence desactivada".into());
        }
        let app_id = settings.discord_application_id.trim();
        if !valid_app_id(app_id) {
            return Err("Falta un Application ID válido de Discord.".into());
        }
        if !track.has_track {
            self.ensure(app_id).await?;
            self.set_activity(Value::Null).await?;
            return Ok("Discord conectado".into());
        }

        self.ensure(app_id).await?;
        let activity = build_activity(settings, track, position);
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
            let path = format!(r"\\.\pipe\discord-ipc-{index}");
            let Ok(mut pipe) = ClientOptions::new().open(&path) else {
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

fn build_activity(settings: &AppSettings, track: &TrackInfo, position: f64) -> Value {
    let details = if settings.private_mode {
        "Escuchando en Suno".to_string()
    } else {
        format_template(
            if track.is_playing {
                &settings.playing_details_template
            } else {
                &settings.paused_details_template
            },
            track,
        )
    };
    let state = if settings.private_mode {
        "Modo privado".to_string()
    } else {
        let base = format_template(
            if track.is_playing {
                &settings.playing_state_template
            } else {
                &settings.paused_presence_text
            },
            track,
        );
        append_style(&base, &presence_style(track))
    };

    let mut assets = serde_json::Map::new();
    if !track.is_playing {
        assets.insert("large_text".into(), json!("En pausa"));
    } else if !track.album.is_empty()
        && !track.album.eq_ignore_ascii_case(&track.title)
        && !track.album.eq_ignore_ascii_case(&track.artist)
    {
        assets.insert("large_text".into(), json!(limit(&track.album, 128)));
    }
    if let Some(cover) = track.cover_url.as_deref().filter(|url| url.len() <= 256) {
        assets.insert("large_image".into(), json!(cover));
    }
    if let Some(page) = track.page_url.as_deref().filter(|url| url.len() <= 512) {
        assets.insert("large_url".into(), json!(page));
    }

    let mut activity = json!({
        "name": "Suno",
        "type": 2,
        "details": details,
        "state": state,
        "assets": assets,
    });

    if track.is_playing {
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
    let mut buttons = vec![json!({ "label": "Escuchar en Suno", "url": page })];
    if settings.discord_second_button {
        let profile = if track.artist_handle.is_empty() {
            "https://suno.com".to_string()
        } else {
            format!("https://suno.com/@{}", track.artist_handle)
        };
        if profile != page {
            buttons.push(json!({ "label": "Ver perfil", "url": profile }));
        }
    }
    activity["buttons"] = json!(buttons);
    activity
}

fn format_template(template: &str, track: &TrackInfo) -> String {
    let rendered = template
        .replace("{artista}", &track.artist)
        .replace("{cancion}", &track.title)
        .replace("{album}", &track.album)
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

fn presence_style(track: &TrackInfo) -> String {
    if track.is_sample {
        if track.style.trim().is_empty() || track.style.eq_ignore_ascii_case("sample") {
            "Sample".into()
        } else if track.style.to_ascii_lowercase().contains("sample") {
            track.style.clone()
        } else {
            format!("Sample · {}", track.style)
        }
    } else {
        track.style.clone()
    }
}

fn append_style(state: &str, style: &str) -> String {
    if style.trim().is_empty() {
        limit(state, 128)
    } else if state.trim().is_empty() {
        limit(style, 128)
    } else {
        limit(&format!("{state} · {style}"), 128)
    }
}

fn limit(value: &str, max: usize) -> String {
    value.chars().take(max).collect()
}

fn valid_app_id(value: &str) -> bool {
    (17..=20).contains(&value.len()) && value.bytes().all(|byte| byte.is_ascii_digit())
}

async fn handshake(pipe: &mut NamedPipeClient, app_id: &str) -> Result<String, String> {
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

async fn wait_ready(pipe: &mut NamedPipeClient) -> std::io::Result<Option<String>> {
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

async fn read_until_nonce(pipe: &mut NamedPipeClient, nonce: &str) -> std::io::Result<Value> {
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

async fn write_frame(
    pipe: &mut NamedPipeClient,
    opcode: i32,
    payload: &[u8],
) -> std::io::Result<()> {
    let mut header = [0u8; 8];
    header[..4].copy_from_slice(&opcode.to_le_bytes());
    header[4..].copy_from_slice(&(payload.len() as i32).to_le_bytes());
    pipe.write_all(&header).await?;
    pipe.write_all(payload).await?;
    pipe.flush().await
}

async fn read_frame(pipe: &mut NamedPipeClient) -> std::io::Result<(i32, Vec<u8>)> {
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
