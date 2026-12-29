use crate::settings::{settings_path, token_is_valid};
use std::{fs, path::PathBuf};

pub const APP_VERSION: &str = crate::version::APP_VERSION;

const TOKEN_PLACEHOLDER: &str = "__SUNOSYNC_BRIDGE_TOKEN__";
const TOKEN_DECLARATION: &str = r#"const BRIDGE_AUTH_TOKEN = "__SUNOSYNC_BRIDGE_TOKEN__";"#;
const VERSION_PLACEHOLDER: &str = "__SUNOSYNC_VERSION__";

const MANIFEST: &str = include_str!("../../../BrowserExtension/manifest.json");
const PAGE_BRIDGE: &str = include_str!("../../../BrowserExtension/page-bridge.js");
const CONTENT: &str = include_str!("../../../BrowserExtension/content.js");
const BACKGROUND: &str = include_str!("../../../BrowserExtension/background.js");
const POPUP_HTML: &str = include_str!("../../../BrowserExtension/popup.html");
const POPUP_JS: &str = include_str!("../../../BrowserExtension/popup.js");
const ICON_16: &[u8] = include_bytes!("../../../BrowserExtension/icons/icon16.png");
const ICON_32: &[u8] = include_bytes!("../../../BrowserExtension/icons/icon32.png");
const ICON_48: &[u8] = include_bytes!("../../../BrowserExtension/icons/icon48.png");
const ICON_128: &[u8] = include_bytes!("../../../BrowserExtension/icons/icon128.png");

pub fn extension_dir() -> PathBuf {
    settings_path()
        .parent()
        .map(|directory| directory.join("BrowserExtension"))
        .unwrap_or_else(|| PathBuf::from("BrowserExtension"))
}

pub fn ensure_bridge_token(token: &mut String) -> Result<bool, String> {
    if token_is_valid(token) {
        return Ok(false);
    }
    let mut bytes = [0u8; 32];
    getrandom::getrandom(&mut bytes).map_err(|error| error.to_string())?;
    *token = bytes.iter().map(|byte| format!("{byte:02X}")).collect();
    Ok(true)
}

pub fn extract_extension(token: &str) -> Result<(), String> {
    if !token_is_valid(token) {
        return Err("No hay un token válido para preparar la extensión.".into());
    }
    if !MANIFEST.contains(VERSION_PLACEHOLDER) {
        return Err("La extensión no contiene el marcador de versión.".into());
    }
    let background = inject_token(BACKGROUND, token)?;

    let root = extension_dir();
    fs::create_dir_all(root.join("icons")).map_err(|error| error.to_string())?;
    write_text(
        &root.join("manifest.json"),
        &MANIFEST.replace(VERSION_PLACEHOLDER, APP_VERSION),
    )?;
    write_text(&root.join("page-bridge.js"), PAGE_BRIDGE)?;
    write_text(&root.join("content.js"), CONTENT)?;
    write_text(&root.join("background.js"), &background)?;
    write_text(&root.join("popup.html"), POPUP_HTML)?;
    write_text(&root.join("popup.js"), POPUP_JS)?;
    write_bytes(&root.join("icons").join("icon16.png"), ICON_16)?;
    write_bytes(&root.join("icons").join("icon32.png"), ICON_32)?;
    write_bytes(&root.join("icons").join("icon48.png"), ICON_48)?;
    write_bytes(&root.join("icons").join("icon128.png"), ICON_128)?;
    Ok(())
}

pub fn manifest_version() -> String {
    let path = extension_dir().join("manifest.json");
    let Ok(text) = fs::read_to_string(path) else {
        return "no extraída".into();
    };
    serde_json::from_str::<serde_json::Value>(&text)
        .ok()
        .and_then(|value| value.get("version")?.as_str().map(str::to_string))
        .filter(|version| !version.is_empty() && version != VERSION_PLACEHOLDER)
        .unwrap_or_else(|| "desconocida".into())
}

fn write_text(path: &std::path::Path, text: &str) -> Result<(), String> {
    fs::write(path, text).map_err(|error| error.to_string())
}

fn write_bytes(path: &std::path::Path, bytes: &[u8]) -> Result<(), String> {
    fs::write(path, bytes).map_err(|error| error.to_string())
}

// Solo se sustituye la declaración del token. El marcador de
// BRIDGE_TOKEN_PLACEHOLDER debe quedarse tal cual para que la copia extraída
// detecte que lleva el token incrustado y la de tienda sepa que debe emparejarse.
fn inject_token(source: &str, token: &str) -> Result<String, String> {
    if !source.contains(TOKEN_DECLARATION) || !source.contains(TOKEN_PLACEHOLDER) {
        return Err("La extensión no contiene la declaración del token del puente.".into());
    }
    Ok(source.replacen(
        TOKEN_DECLARATION,
        &format!(r#"const BRIDGE_AUTH_TOKEN = "{token}";"#),
        1,
    ))
}

#[cfg(test)]
mod tests {
    use super::{BACKGROUND, TOKEN_DECLARATION, TOKEN_PLACEHOLDER, inject_token};

    #[test]
    fn injects_token_only_into_auth_declaration() {
        let token = "a".repeat(64);
        let injected = inject_token(BACKGROUND, &token).expect("token inyectado");
        assert!(injected.contains(&format!(r#"const BRIDGE_AUTH_TOKEN = "{token}";"#)));
        assert!(injected.contains(&format!(
            r#"const BRIDGE_TOKEN_PLACEHOLDER = "{TOKEN_PLACEHOLDER}";"#
        )));
        assert!(!injected.contains(TOKEN_DECLARATION));
    }

    #[test]
    fn store_copy_keeps_placeholder_for_pairing() {
        assert!(BACKGROUND.contains(TOKEN_DECLARATION));
    }
}
