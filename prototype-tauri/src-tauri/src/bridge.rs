use crate::track::{TrackInfo, valid_identifier};
use serde_json::Value;
use std::{
    collections::VecDeque,
    sync::{Arc, Mutex},
};
use tokio::{
    io::{AsyncReadExt, AsyncWriteExt},
    net::{TcpListener, TcpStream},
    sync::Semaphore,
    time::{Duration, timeout},
};

const MAX_BODY: usize = 32 * 1024;
const MAX_LYRICS_BODY: usize = 512 * 1024;
const MAX_HEADER: usize = 16 * 1024;

pub type CommandQueue = Arc<Mutex<VecDeque<String>>>;

pub fn valid_bridge_command(command: &str) -> bool {
    matches!(command, "toggle-play" | "next" | "prev" | "reload")
}

pub fn push_bridge_command(queue: &CommandQueue, command: &str) -> bool {
    if !valid_bridge_command(command) {
        return false;
    }
    let Ok(mut items) = queue.lock() else {
        return false;
    };
    if items.back().is_some_and(|last| last == command) {
        return true;
    }
    if items.len() >= 8 {
        items.pop_front();
    }
    items.push_back(command.to_string());
    true
}

fn pop_bridge_command(queue: &CommandQueue) -> Option<String> {
    queue.lock().ok()?.pop_front()
}

#[derive(Clone)]
pub struct BridgeConfig {
    pub token: String,
    pub theme: Arc<Mutex<String>>,
    pub commands: CommandQueue,
}

pub enum BridgeEvent {
    Track(TrackInfo),
    Lyrics { audio_id: String, payload: String },
    Status(String),
}

pub async fn run_bridge(
    config: BridgeConfig,
    events: tokio::sync::mpsc::UnboundedSender<BridgeEvent>,
    mut restart: tokio::sync::watch::Receiver<u64>,
) {
    loop {
        match TcpListener::bind(("127.0.0.1", 47831)).await {
            Ok(listener) => {
                let _ = events.send(BridgeEvent::Status(
                    "Puente local activo en 127.0.0.1:47831".into(),
                ));
                serve(listener, config.clone(), events.clone(), &mut restart).await;
            }
            Err(_) => {
                let _ = events.send(BridgeEvent::Status(
                    "Cierra la otra copia de SunoSync para que esta versión pueda usar el conector.".into(),
                ));
                tokio::select! {
                    _ = tokio::time::sleep(Duration::from_secs(2)) => {}
                    _ = restart.changed() => {}
                }
            }
        }
    }
}

async fn serve(
    listener: TcpListener,
    config: BridgeConfig,
    events: tokio::sync::mpsc::UnboundedSender<BridgeEvent>,
    restart: &mut tokio::sync::watch::Receiver<u64>,
) {
    let slots = Arc::new(Semaphore::new(8));
    loop {
        let accepted = tokio::select! {
            result = listener.accept() => result,
            _ = restart.changed() => return,
        };
        let Ok((stream, _)) = accepted else {
            continue;
        };
        let Ok(permit) = slots.clone().acquire_owned().await else {
            continue;
        };
        let config = config.clone();
        let events = events.clone();
        tokio::spawn(async move {
            let _permit = permit;
            let _ = timeout(
                Duration::from_secs(8),
                handle_client(stream, config, events),
            )
            .await;
        });
    }
}

async fn handle_client(
    mut stream: TcpStream,
    config: BridgeConfig,
    events: tokio::sync::mpsc::UnboundedSender<BridgeEvent>,
) -> std::io::Result<()> {
    let Some((header, initial_body)) = read_header(&mut stream).await? else {
        return Ok(());
    };
    let header_text = String::from_utf8_lossy(&header);
    let mut lines = header_text.split("\r\n");
    let request_line = lines.next().unwrap_or("");
    let mut parts = request_line.split_whitespace();
    let method = parts.next().unwrap_or("");
    let path = parts.next().unwrap_or("").split('?').next().unwrap_or("");

    let mut origin = None;
    let mut token = None;
    let mut content_type = None;
    let mut content_length = None;
    for line in lines {
        let Some((name, value)) = line.split_once(':') else {
            continue;
        };
        let name = name.trim();
        let value = value.trim();
        if name.eq_ignore_ascii_case("Origin") {
            origin = Some(value.to_string());
        } else if name.eq_ignore_ascii_case("X-SunoSync-Token") {
            token = Some(value.to_string());
        } else if name.eq_ignore_ascii_case("Content-Type") {
            content_type = Some(value.to_string());
        } else if name.eq_ignore_ascii_case("Content-Length") {
            content_length = value.parse::<usize>().ok();
        }
    }

    let has_origin = origin.as_deref().is_some_and(|value| !value.is_empty());
    let allowed_origin = !has_origin || origin.as_deref().is_some_and(is_extension_origin);
    if !allowed_origin {
        write_response(&mut stream, 403, "Forbidden", "", None).await?;
        return Ok(());
    }

    let cors = cors_headers(origin.as_deref());
    if method == "OPTIONS" {
        write_response(&mut stream, 204, "No Content", "", Some(&cors)).await?;
        return Ok(());
    }

    if method == "GET" && path == "/health" {
        let body = serde_json::json!({
            "ok": true,
            "service": "SunoSync by aarideev",
            "version": crate::version::APP_VERSION,
            "theme": config
                .theme
                .lock()
                .map(|theme| theme.clone())
                .unwrap_or_else(|_| "rose".into()),
        })
        .to_string();
        write_response(&mut stream, 200, "OK", &body, Some(&cors)).await?;
        return Ok(());
    }

    if !origin.as_deref().is_some_and(is_extension_origin) {
        write_response(&mut stream, 403, "Forbidden", "", None).await?;
        return Ok(());
    }
    // La extensión publicada en Chrome Web Store / Edge Add-ons no lleva el
    // token incrustado. Solo puede emparejarse desde un origen de extensión
    // válido; una página web normal no supera el filtro de Origin ni el CORS.
    if method == "POST" && path == "/pair" {
        let body = serde_json::json!({
            "ok": true,
            "token": config.token,
            "version": crate::version::APP_VERSION,
        })
        .to_string();
        write_response(&mut stream, 200, "OK", &body, Some(&cors)).await?;
        return Ok(());
    }
    if token
        .as_deref()
        .is_none_or(|value| !tokens_equal(value, &config.token))
    {
        write_response(&mut stream, 401, "Unauthorized", "", Some(&cors)).await?;
        return Ok(());
    }

    if method == "GET" && path == "/command" {
        let cmd = pop_bridge_command(&config.commands);
        let body = serde_json::json!({ "ok": true, "command": cmd }).to_string();
        write_response(&mut stream, 200, "OK", &body, Some(&cors)).await?;
        return Ok(());
    }

    let lyrics_request = method == "POST" && path == "/lyrics";
    if method != "POST" || (path != "/track" && !lyrics_request) {
        write_response(&mut stream, 404, "Not Found", "", Some(&cors)).await?;
        return Ok(());
    }
    let content_ok = content_type
        .as_deref()
        .map(|value| value.split(';').next().unwrap_or("").trim())
        .is_some_and(|value| value.eq_ignore_ascii_case("application/json"));
    if !content_ok {
        write_response(&mut stream, 415, "Unsupported Media Type", "", Some(&cors)).await?;
        return Ok(());
    }

    let max_body = if lyrics_request {
        MAX_LYRICS_BODY
    } else {
        MAX_BODY
    };
    let Some(length) = content_length.filter(|length| *length <= max_body) else {
        write_response(&mut stream, 413, "Payload Too Large", "", Some(&cors)).await?;
        return Ok(());
    };
    let body = read_body(&mut stream, length, &initial_body).await?;

    if lyrics_request {
        if let Some((audio_id, payload)) = read_aligned(&body) {
            let _ = events.send(BridgeEvent::Lyrics { audio_id, payload });
            write_response(&mut stream, 200, "OK", "{\"ok\":true}", Some(&cors)).await?;
        } else {
            let _ = events.send(BridgeEvent::Status(
                "La extensión envió una letra que no se pudo leer.".into(),
            ));
            write_response(&mut stream, 400, "Bad Request", "", Some(&cors)).await?;
        }
        return Ok(());
    }

    match serde_json::from_slice::<TrackInfo>(&body) {
        Ok(track) => {
            let _ = events.send(BridgeEvent::Track(track.sanitized()));
            let cmd = pop_bridge_command(&config.commands);
            let reply = match cmd {
                Some(command) => serde_json::json!({ "ok": true, "command": command }).to_string(),
                None => "{\"ok\":true}".to_string(),
            };
            write_response(&mut stream, 200, "OK", &reply, Some(&cors)).await?;
        }
        Err(_) => write_response(&mut stream, 400, "Bad Request", "", Some(&cors)).await?,
    }
    Ok(())
}

fn read_aligned(body: &[u8]) -> Option<(String, String)> {
    let value: Value = serde_json::from_slice(body).ok()?;
    let audio_id = value.get("audioId")?.as_str()?.trim().to_string();
    if !valid_identifier(&audio_id) {
        return None;
    }
    if let Some(status) = value.get("status").and_then(Value::as_str) {
        if status == "login" || status == "missing" {
            return Some((audio_id, format!("{{\"status\":\"{status}\"}}")));
        }
    }
    let payload = value.get("payload")?;
    if !payload.is_object() {
        return None;
    }
    Some((audio_id, payload.to_string()))
}

fn is_extension_origin(origin: &str) -> bool {
    let Some(host) = origin.strip_prefix("chrome-extension://") else {
        return false;
    };
    let host = host.trim_end_matches('/');
    host.len() == 32 && host.bytes().all(|byte| (b'a'..=b'p').contains(&byte))
}

fn tokens_equal(left: &str, right: &str) -> bool {
    if left.len() != right.len() {
        return false;
    }
    left.bytes()
        .zip(right.bytes())
        .fold(0u8, |acc, (a, b)| acc | (a ^ b))
        == 0
}

fn cors_headers(origin: Option<&str>) -> Vec<(String, String)> {
    let mut headers = vec![
        ("Vary".into(), "Origin".into()),
        (
            "Access-Control-Allow-Methods".into(),
            "GET, POST, OPTIONS".into(),
        ),
        (
            "Access-Control-Allow-Headers".into(),
            "Content-Type, X-SunoSync-Token".into(),
        ),
        ("Access-Control-Max-Age".into(), "600".into()),
    ];
    if let Some(origin) = origin.filter(|value| is_extension_origin(value)) {
        headers.push(("Access-Control-Allow-Origin".into(), origin.to_string()));
    }
    headers
}

async fn read_header(stream: &mut TcpStream) -> std::io::Result<Option<(Vec<u8>, Vec<u8>)>> {
    let mut buffer = Vec::new();
    let mut chunk = [0u8; 1024];
    while buffer.len() < MAX_HEADER {
        let read = stream.read(&mut chunk).await?;
        if read == 0 {
            return Ok(None);
        }
        buffer.extend_from_slice(&chunk[..read]);
        if let Some(index) = find_header_end(&buffer) {
            let header = buffer[..index].to_vec();
            let rest = buffer[index..].to_vec();
            return Ok(Some((header, rest)));
        }
    }
    Err(std::io::Error::new(
        std::io::ErrorKind::InvalidData,
        "HTTP header demasiado grande",
    ))
}

fn find_header_end(buffer: &[u8]) -> Option<usize> {
    buffer
        .windows(4)
        .position(|window| window == b"\r\n\r\n")
        .map(|index| index + 4)
}

async fn read_body(
    stream: &mut TcpStream,
    length: usize,
    initial: &[u8],
) -> std::io::Result<Vec<u8>> {
    if initial.len() > length {
        return Err(std::io::Error::new(
            std::io::ErrorKind::InvalidData,
            "cuerpo HTTP inesperado",
        ));
    }
    let mut body = vec![0u8; length];
    body[..initial.len()].copy_from_slice(initial);
    let mut offset = initial.len();
    while offset < length {
        let read = stream.read(&mut body[offset..]).await?;
        if read == 0 {
            return Err(std::io::Error::new(
                std::io::ErrorKind::UnexpectedEof,
                "cuerpo incompleto",
            ));
        }
        offset += read;
    }
    Ok(body)
}

async fn write_response(
    stream: &mut TcpStream,
    status: u16,
    reason: &str,
    body: &str,
    headers: Option<&[(String, String)]>,
) -> std::io::Result<()> {
    let mut response = format!(
        "HTTP/1.1 {status} {reason}\r\nConnection: close\r\nContent-Length: {}\r\nContent-Type: application/json; charset=utf-8\r\n",
        body.len()
    );
    if let Some(headers) = headers {
        for (name, value) in headers {
            response.push_str(name);
            response.push_str(": ");
            response.push_str(value);
            response.push_str("\r\n");
        }
    }
    response.push_str("\r\n");
    response.push_str(body);
    stream.write_all(response.as_bytes()).await?;
    stream.flush().await
}

#[cfg(test)]
mod tests {
    use super::{BridgeConfig, handle_client, is_extension_origin, valid_bridge_command};
    use std::{
        collections::VecDeque,
        sync::{Arc, Mutex},
    };
    use tokio::{
        io::{AsyncReadExt, AsyncWriteExt},
        net::{TcpListener, TcpStream},
        time::timeout,
    };

    async fn bridge_request(origin: Option<&str>, path: &str, token: Option<&str>) -> String {
        let token_value = "ab".repeat(32);
        let config = BridgeConfig {
            token: token_value,
            theme: Arc::new(Mutex::new("rose".into())),
            commands: Arc::new(Mutex::new(VecDeque::new())),
        };
        let listener = TcpListener::bind(("127.0.0.1", 0)).await.expect("listener");
        let address = listener.local_addr().expect("address");
        let (tx, _rx) = tokio::sync::mpsc::unbounded_channel();
        let server = tokio::spawn(async move {
            let (stream, _) = listener.accept().await.expect("accept");
            handle_client(stream, config, tx).await.expect("handle");
        });

        let mut client = TcpStream::connect(address).await.expect("connect");
        let valid_paths = ["/command", "/pair"];
        assert!(valid_paths.contains(&path), "ruta de prueba no soportada");
        let method = if path == "/command" { "GET" } else { "POST" };
        let mut request = format!("{method} {path} HTTP/1.1\r\nHost: 127.0.0.1\r\n");
        if let Some(origin) = origin {
            request.push_str(&format!("Origin: {origin}\r\n"));
        }
        if let Some(token) = token {
            request.push_str(&format!("X-SunoSync-Token: {token}\r\n"));
        }
        request.push_str("Connection: close\r\n\r\n");
        client.write_all(request.as_bytes()).await.expect("write");
        let mut response = Vec::new();
        client.read_to_end(&mut response).await.expect("read");
        timeout(std::time::Duration::from_secs(2), server)
            .await
            .expect("timeout")
            .expect("join");
        String::from_utf8_lossy(&response).into_owned()
    }

    #[tokio::test]
    async fn pair_only_answers_extension_origins() {
        let origin = "chrome-extension://abcdefghijklmnopabcdefghijklmnop";
        let ok = bridge_request(Some(origin), "/pair", None).await;
        assert!(ok.starts_with("HTTP/1.1 200 OK"));
        assert!(ok.contains(&format!("\"token\":\"{}\"", "ab".repeat(32))));
        assert!(ok.contains(
            "Access-Control-Allow-Origin: chrome-extension://abcdefghijklmnopabcdefghijklmnop"
        ));

        let web = bridge_request(Some("https://suno.com"), "/pair", None).await;
        assert!(web.starts_with("HTTP/1.1 403 Forbidden"));

        let missing = bridge_request(None, "/pair", None).await;
        assert!(missing.starts_with("HTTP/1.1 403 Forbidden"));
    }

    #[tokio::test]
    async fn commands_require_the_bridge_token() {
        let origin = "chrome-extension://abcdefghijklmnopabcdefghijklmnop";
        let denied = bridge_request(Some(origin), "/command", None).await;
        assert!(denied.starts_with("HTTP/1.1 401 Unauthorized"));

        let allowed = bridge_request(Some(origin), "/command", Some(&"ab".repeat(32))).await;
        assert!(allowed.starts_with("HTTP/1.1 200 OK"));
        assert!(allowed.contains("\"command\":null"));
    }

    #[test]
    fn accepts_only_real_chromium_extension_origins() {
        assert!(is_extension_origin(
            "chrome-extension://abcdefghijklmnopabcdefghijklmnop"
        ));
        assert!(!is_extension_origin(
            "chrome-extension://abcdefghijklmnopabcdefghijklmno"
        ));
        assert!(!is_extension_origin(
            "chrome-extension://abcdefghijklmnopqrstuvwxyzabcdef"
        ));
        assert!(!is_extension_origin("https://suno.com"));
        assert!(!is_extension_origin("null"));
        assert!(!is_extension_origin(""));
    }

    #[test]
    fn validates_bridge_commands() {
        assert!(valid_bridge_command("toggle-play"));
        assert!(valid_bridge_command("next"));
        assert!(valid_bridge_command("prev"));
        assert!(valid_bridge_command("reload"));
        assert!(!valid_bridge_command("rm -rf"));
    }
}
