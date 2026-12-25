use serde::Serialize;
use serde_json::Value;
use sha2::{Digest, Sha256};
use std::{
    fs::{self, File},
    io::Write,
    path::PathBuf,
};

const USER_AGENT: &str = crate::version::USER_AGENT;

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct UpdatePackage {
    pub version: String,
    pub installer_path: String,
    pub sha256: String,
    pub notes: String,
    pub ready: bool,
    pub message: String,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct UpdateLog {
    pub percent: u8,
    pub status: String,
    pub line: String,
}

pub async fn download_latest(mut report: impl FnMut(UpdateLog)) -> Result<UpdatePackage, String> {
    log(
        &mut report,
        4,
        "Consultando la última publicación…",
        "Abriendo el canal de actualizaciones.",
    );
    let release = latest_release().await?;
    let tag = release
        .get("tag_name")
        .and_then(Value::as_str)
        .unwrap_or("")
        .to_string();
    let version = tag.trim_start_matches(['v', 'V']).to_string();
    let notes = release
        .get("body")
        .and_then(Value::as_str)
        .unwrap_or("")
        .to_string();
    log(
        &mut report,
        12,
        &format!("Publicación encontrada: {tag}"),
        &format!("Etiqueta remota {tag}."),
    );
    if !crate::version::is_newer(&version, crate::version::APP_VERSION) {
        log(
            &mut report,
            100,
            "SunoSync ya está actualizado.",
            &format!(
                "La copia instalada es {}. No hay una versión más nueva.",
                crate::version::APP_VERSION
            ),
        );
        return Ok(UpdatePackage {
            version: crate::version::APP_VERSION.into(),
            installer_path: String::new(),
            sha256: String::new(),
            notes,
            ready: false,
            message: format!(
                "SunoSync {} ya está actualizado.",
                crate::version::APP_VERSION
            ),
        });
    }

    let assets = release
        .get("assets")
        .and_then(Value::as_array)
        .cloned()
        .unwrap_or_default();
    let setup_name = update_asset_name(&version);
    let setup_asset = find_asset(&assets, &setup_name).or_else(|| find_platform_asset(&assets));

    let Some(asset) = setup_asset else {
        return Err("La publicación no trae el instalador de SunoSync.".into());
    };

    let asset_name = asset
        .get("name")
        .and_then(Value::as_str)
        .unwrap_or(&setup_name)
        .to_string();
    let download_url = asset
        .get("browser_download_url")
        .and_then(Value::as_str)
        .ok_or_else(|| "El instalador no tiene una dirección de descarga.".to_string())?
        .to_string();
    log(
        &mut report,
        20,
        "Descargando el instalador…",
        &format!("Archivo remoto: {asset_name}"),
    );

    let directory = crate::settings::local_data_dir().join("updates");
    fs::create_dir_all(&directory).map_err(|error| error.to_string())?;
    let installer_path = directory.join(&asset_name);
    download_file(&download_url, &installer_path, &mut report).await?;
    log(
        &mut report,
        78,
        "Instalador guardado.",
        &format!("Ruta local: {}", installer_path.display()),
    );

    let expected = expected_sha256(&assets, &asset_name, asset).await?;
    log(
        &mut report,
        86,
        "Comprobando SHA-256…",
        &format!("Huella esperada: {expected}"),
    );
    let actual = file_sha256(&installer_path)?;
    log(
        &mut report,
        92,
        "Comparando la huella del archivo…",
        &format!("Huella obtenida: {actual}"),
    );
    if !actual.eq_ignore_ascii_case(&expected) {
        let _ = fs::remove_file(&installer_path);
        return Err("El SHA-256 del instalador no coincide. Se ha borrado la descarga.".into());
    }
    log(
        &mut report,
        100,
        "Descarga verificada.",
        "SHA-256 correcto. La actualización está lista para instalar.",
    );
    Ok(UpdatePackage {
        version,
        installer_path: installer_path.display().to_string(),
        sha256: actual,
        notes,
        ready: true,
        message: "Descarga completada y SHA-256 verificado.".into(),
    })
}

async fn latest_release() -> Result<Value, String> {
    match latest_release_api().await {
        Ok(value) => Ok(value),
        Err(_) => latest_release_from_feed().await,
    }
}

async fn latest_release_api() -> Result<Value, String> {
    let client = client()?;
    let response = client
        .get("https://api.github.com/repos/aariidev/DSsunoSync/releases/latest")
        .send()
        .await
        .map_err(|error| error.to_string())?;
    if response.status().as_u16() == 403 {
        return Err("GitHub limitó las consultas. Inténtalo de nuevo en un momento.".into());
    }
    if !response.status().is_success() {
        return Err(format!("GitHub respondió {}.", response.status()));
    }
    let text = response.text().await.map_err(|error| error.to_string())?;
    serde_json::from_str(&text).map_err(|error| error.to_string())
}

async fn latest_release_from_feed() -> Result<Value, String> {
    let client = client()?;
    let text = client
        .get("https://github.com/aariidev/DSsunoSync/releases.atom")
        .send()
        .await
        .map_err(|error| error.to_string())?
        .text()
        .await
        .map_err(|error| error.to_string())?;
    let entry = text
        .split("<entry>")
        .nth(1)
        .ok_or_else(|| "No hay una versión publicada.".to_string())?;
    let title = entry
        .split("<title>")
        .nth(1)
        .and_then(|value| value.split("</title>").next())
        .unwrap_or("")
        .trim();
    let tag = title
        .split_whitespace()
        .find(|part| {
            part.starts_with('v') || part.chars().next().is_some_and(|ch| ch.is_ascii_digit())
        })
        .unwrap_or(title);
    let version = tag.trim_start_matches(['v', 'V']);
    if version.is_empty() {
        return Err("No se pudo leer la última versión publicada.".into());
    }
    let setup = update_asset_name(version);
    let download =
        format!("https://github.com/aariidev/DSsunoSync/releases/download/v{version}/{setup}");
    Ok(serde_json::json!({
        "tag_name": format!("v{version}"),
        "body": title,
        "assets": [
            {
                "name": setup,
                "browser_download_url": download
            },
            {
                "name": format!("{setup}.sha256"),
                "browser_download_url": format!("{download}.sha256")
            }
        ]
    }))
}

async fn download_file(
    url: &str,
    path: &PathBuf,
    report: &mut impl FnMut(UpdateLog),
) -> Result<(), String> {
    let client = client()?;
    let mut response = client
        .get(url)
        .send()
        .await
        .map_err(|error| error.to_string())?;
    if !response.status().is_success() {
        return Err(format!(
            "No se pudo descargar el instalador ({}).",
            response.status()
        ));
    }
    let total = response.content_length().unwrap_or(0);
    let mut file = File::create(path).map_err(|error| error.to_string())?;
    let mut downloaded = 0u64;
    let mut last_percent = 20u8;
    while let Some(chunk) = response.chunk().await.map_err(|error| error.to_string())? {
        file.write_all(&chunk).map_err(|error| error.to_string())?;
        downloaded += chunk.len() as u64;
        if total > 0 {
            let percent = 20 + ((downloaded * 55) / total) as u8;
            if percent >= last_percent + 5 {
                last_percent = percent;
                log(
                    report,
                    percent.min(75),
                    "Descargando el instalador…",
                    &format!("Recibidos {downloaded} de {total} bytes."),
                );
            }
        }
    }
    Ok(())
}

async fn expected_sha256(
    assets: &[Value],
    asset_name: &str,
    asset: &Value,
) -> Result<String, String> {
    if let Some(digest) = asset.get("digest").and_then(Value::as_str) {
        if let Some(hash) = digest.strip_prefix("sha256:") {
            return Ok(hash.to_string());
        }
    }
    let sidecar = format!("{asset_name}.sha256");
    if let Some(file) = find_asset(assets, &sidecar) {
        let url = file
            .get("browser_download_url")
            .and_then(Value::as_str)
            .ok_or_else(|| "El archivo SHA-256 no tiene dirección.".to_string())?;
        let text = client()?
            .get(url)
            .send()
            .await
            .map_err(|error| error.to_string())?
            .text()
            .await
            .map_err(|error| error.to_string())?;
        let hash = text
            .split_whitespace()
            .next()
            .unwrap_or("")
            .trim()
            .to_string();
        if hash.len() == 64 {
            return Ok(hash);
        }
    }
    Err("La publicación no incluye una huella SHA-256.".into())
}

fn file_sha256(path: &PathBuf) -> Result<String, String> {
    let bytes = fs::read(path).map_err(|error| error.to_string())?;
    let digest = Sha256::digest(bytes);
    Ok(digest.iter().map(|byte| format!("{byte:02x}")).collect())
}

fn update_asset_name(version: &str) -> String {
    #[cfg(windows)]
    {
        format!("ArideevSunoPresence-Setup-x64-{version}.exe")
    }
    #[cfg(not(windows))]
    {
        format!("SunoSync-{version}-x86_64.AppImage")
    }
}

fn find_platform_asset(assets: &[Value]) -> Option<&Value> {
    #[cfg(windows)]
    {
        assets.iter().find(|asset| {
            asset
                .get("name")
                .and_then(Value::as_str)
                .is_some_and(|name| {
                    name.ends_with(".exe")
                        && (name.starts_with("ArideevSunoPresence-Setup")
                            || name.starts_with("SunoSync-Setup"))
                })
        })
    }
    #[cfg(not(windows))]
    {
        assets
            .iter()
            .find(|asset| asset_name_ends_with(asset, ".appimage"))
            .or_else(|| {
                assets
                    .iter()
                    .find(|asset| asset_name_ends_with(asset, ".deb"))
            })
    }
}

#[cfg(not(windows))]
fn asset_name_ends_with(asset: &Value, suffix: &str) -> bool {
    asset
        .get("name")
        .and_then(Value::as_str)
        .is_some_and(|name| name.to_ascii_lowercase().ends_with(suffix))
}

fn find_asset<'a>(assets: &'a [Value], name: &str) -> Option<&'a Value> {
    assets.iter().find(|asset| {
        asset
            .get("name")
            .and_then(Value::as_str)
            .is_some_and(|value| value.eq_ignore_ascii_case(name))
    })
}

fn client() -> Result<reqwest::Client, String> {
    reqwest::Client::builder()
        .user_agent(USER_AGENT)
        .redirect(reqwest::redirect::Policy::limited(5))
        .connect_timeout(std::time::Duration::from_secs(6))
        .timeout(std::time::Duration::from_secs(180))
        .build()
        .map_err(|error| error.to_string())
}

fn log(report: &mut impl FnMut(UpdateLog), percent: u8, status: &str, line: &str) {
    let (_, _, _, hour, minute) = crate::timeutil::local_parts();
    let (_, _, second) = crate::timeutil::local_hms();
    report(UpdateLog {
        percent,
        status: status.into(),
        line: format!("[{hour:02}:{minute:02}:{second:02}] {line}"),
    });
}
