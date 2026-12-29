use crate::discord::{self, valid_app_id};
use crate::extension;
use crate::settings::DEFAULT_DISCORD_APPLICATION_ID;
use crate::timeutil;
use crate::version;
use serde::Serialize;
use std::time::Duration;

pub const BRIDGE_HEALTH_URL: &str = "http://127.0.0.1:47831/health";

#[derive(Debug, Clone, PartialEq, Eq, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct DiagnosticCheck {
    pub id: String,
    pub label: String,
    /// One of "ok", "warn", "error".
    pub status: String,
    pub detail: String,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ConnectionReport {
    pub ok: bool,
    pub summary: String,
    pub checks: Vec<DiagnosticCheck>,
    pub report_text: String,
    pub checked_at: String,
}

#[derive(Debug, Clone)]
pub struct ReportInputs {
    pub effective_app_id: String,
    pub using_default_id: bool,
    pub discord_probe: Result<String, String>,
    pub local_port_probe: Result<String, String>,
    pub extracted_extension_version: String,
    pub live_extension_version: String,
    pub last_report_age_secs: Option<u64>,
    pub has_track: bool,
    pub is_playing: bool,
    pub browser_diagnosis: String,
}

pub async fn probe_local_health() -> Result<String, String> {
    let client = reqwest::Client::builder()
        .timeout(Duration::from_millis(1500))
        .no_proxy()
        .build()
        .map_err(|error| error.to_string())?;
    let response = client
        .get(BRIDGE_HEALTH_URL)
        .send()
        .await
        .map_err(|error| format!("Puerto 127.0.0.1:47831 no responde: {error}"))?;
    if !response.status().is_success() {
        return Err(format!(
            "El puente respondió HTTP {}.",
            response.status().as_u16()
        ));
    }
    let body = response
        .text()
        .await
        .map_err(|error| format!("No se pudo leer la respuesta local: {error}"))?;
    let value: serde_json::Value = serde_json::from_str(&body)
        .map_err(|_| "La respuesta del puerto 47831 no es de SunoSync.".to_string())?;
    if value.get("ok").and_then(serde_json::Value::as_bool) != Some(true) {
        return Err("El puerto 47831 respondió sin confirmar el puente.".into());
    }
    let remote_version = value
        .get("version")
        .and_then(serde_json::Value::as_str)
        .unwrap_or("desconocida");
    Ok(format!("Activo en 127.0.0.1:47831 (v{remote_version})"))
}

pub async fn probe_discord(effective_app_id: &str) -> Result<String, String> {
    discord::probe_ipc(effective_app_id)
        .await
        .map(|_| "Discord de escritorio conectado y respondiendo.".into())
}

pub fn build_connection_report(input: ReportInputs) -> ConnectionReport {
    let id_valid = valid_app_id(&input.effective_app_id);
    let id_check = if id_valid {
        let detail = if input.using_default_id {
            format!("ID integrada de SunoSync activa ({DEFAULT_DISCORD_APPLICATION_ID}).")
        } else {
            "Application ID personalizada válida.".into()
        };
        DiagnosticCheck {
            id: "discord_id".into(),
            label: "Application ID de Discord".into(),
            status: "ok".into(),
            detail,
        }
    } else {
        DiagnosticCheck {
            id: "discord_id".into(),
            label: "Application ID de Discord".into(),
            status: "error".into(),
            detail: "La ID configurada no tiene entre 17 y 20 dígitos.".into(),
        }
    };

    let discord_check = match &input.discord_probe {
        Ok(detail) => DiagnosticCheck {
            id: "discord_open".into(),
            label: "Discord abierto".into(),
            status: "ok".into(),
            detail: detail.clone(),
        },
        Err(detail) => DiagnosticCheck {
            id: "discord_open".into(),
            label: "Discord abierto".into(),
            status: "error".into(),
            detail: detail.clone(),
        },
    };

    let port_check = match &input.local_port_probe {
        Ok(detail) => DiagnosticCheck {
            id: "local_port".into(),
            label: "Puerto local (47831)".into(),
            status: "ok".into(),
            detail: detail.clone(),
        },
        Err(detail) => DiagnosticCheck {
            id: "local_port".into(),
            label: "Puerto local (47831)".into(),
            status: "error".into(),
            detail: detail.clone(),
        },
    };

    let extension_check = build_extension_check(
        &input.extracted_extension_version,
        &input.live_extension_version,
        input.last_report_age_secs,
        input.has_track,
        input.is_playing,
    );

    let checks = vec![discord_check, id_check, port_check, extension_check];
    let error_count = checks
        .iter()
        .filter(|check| check.status == "error")
        .count();
    let warn_count = checks.iter().filter(|check| check.status == "warn").count();
    let ok = error_count == 0 && warn_count == 0;

    let summary = if ok {
        "Todo está conectado y listo para publicar en Discord.".into()
    } else if error_count == 0 {
        "La base está lista, pero revisa los avisos para completar la conexión.".into()
    } else if error_count == 1 {
        "Hay 1 problema que impide completar la conexión.".into()
    } else {
        format!("Hay {error_count} problemas que impiden completar la conexión.")
    };

    let checked_at = timeutil::rfc3339_localish();
    let mut lines = vec![
        format!(
            "SunoSync {} · Diagnóstico de conexión",
            version::APP_VERSION
        ),
        format!("Fecha: {checked_at}"),
        format!("Sistema: {}", std::env::consts::OS),
        format!(
            "Discord ID: {}",
            if input.using_default_id {
                "integrada"
            } else {
                "personalizada"
            }
        ),
        format!("Resumen: {summary}"),
        String::new(),
    ];
    for check in &checks {
        let badge = match check.status.as_str() {
            "ok" => "OK",
            "warn" => "AVISO",
            _ => "ERROR",
        };
        lines.push(format!("[{badge}] {} — {}", check.label, check.detail));
    }
    if !input.browser_diagnosis.trim().is_empty() {
        lines.push(String::new());
        lines.push(format!("Navegador: {}", input.browser_diagnosis.trim()));
    }

    ConnectionReport {
        ok,
        summary,
        checks,
        report_text: lines.join("\n"),
        checked_at,
    }
}

fn build_extension_check(
    extracted: &str,
    live: &str,
    age_secs: Option<u64>,
    has_track: bool,
    is_playing: bool,
) -> DiagnosticCheck {
    let extracted_clean = extracted.trim();
    let live_clean = live.trim();
    if extracted_clean.is_empty() || extracted_clean == "no extraída" {
        return DiagnosticCheck {
            id: "extension".into(),
            label: "Extensión conectada".into(),
            status: "error".into(),
            detail: "La extensión aún no está extraída. Pulsa «Reintentar» para prepararla.".into(),
        };
    }

    let Some(age) = age_secs else {
        return DiagnosticCheck {
            id: "extension".into(),
            label: "Extensión conectada".into(),
            status: "warn".into(),
            detail: format!(
                "Sin señal del navegador todavía (extraída v{extracted_clean}). Abre Suno y recarga la pestaña o la extensión."
            ),
        };
    };

    if !live_clean.is_empty() {
        if let (Some(live_v), Some(app_v)) = (
            version::parse_version(live_clean),
            version::parse_version(extension::APP_VERSION),
        ) {
            if live_v != app_v {
                return DiagnosticCheck {
                    id: "extension".into(),
                    label: "Extensión conectada".into(),
                    status: "warn".into(),
                    detail: format!(
                        "La extensión del navegador está en v{live_clean} y la app en v{}. Actualízala desde la tienda o pulsa «Recargar extensión» si la cargaste descomprimida.",
                        extension::APP_VERSION
                    ),
                };
            }
        }
    }

    if age > 20 {
        return DiagnosticCheck {
            id: "extension".into(),
            label: "Extensión conectada".into(),
            status: "warn".into(),
            detail: format!(
                "Última señal hace {age} s. Abre la pestaña de Suno o recarga la extensión."
            ),
        };
    }

    let state = if has_track {
        if is_playing {
            "reproduciendo"
        } else {
            "en pausa"
        }
    } else {
        "esperando canción"
    };
    let ver = if !live_clean.is_empty() {
        live_clean
    } else {
        extracted_clean
    };
    DiagnosticCheck {
        id: "extension".into(),
        label: "Extensión conectada".into(),
        status: "ok".into(),
        detail: format!("Conectada (v{ver}) · {state} · señal hace {age} s."),
    }
}

pub fn launch_discord_app() -> Result<(), String> {
    #[cfg(windows)]
    {
        crate::install::hidden_command("cmd")
            .args(["/C", "start", "", "discord://"])
            .spawn()
            .map_err(|error| format!("No se pudo abrir Discord: {error}"))?;
        Ok(())
    }
    #[cfg(not(windows))]
    {
        let candidates: &[(&str, &[&str])] = &[
            ("discord", &[]),
            ("flatpak", &["run", "com.discordapp.Discord"]),
            ("xdg-open", &["discord://"]),
        ];
        for (program, args) in candidates {
            if crate::install::hidden_command(program)
                .args(*args)
                .spawn()
                .is_ok()
            {
                return Ok(());
            }
        }
        Err("No se encontró Discord en este equipo.".into())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn base_inputs() -> ReportInputs {
        ReportInputs {
            effective_app_id: DEFAULT_DISCORD_APPLICATION_ID.into(),
            using_default_id: true,
            discord_probe: Ok("Discord de escritorio conectado y respondiendo.".into()),
            local_port_probe: Ok("Activo en 127.0.0.1:47831 (v1.6.1)".into()),
            extracted_extension_version: extension::APP_VERSION.into(),
            live_extension_version: extension::APP_VERSION.into(),
            last_report_age_secs: Some(2),
            has_track: true,
            is_playing: true,
            browser_diagnosis: "Todo bien.".into(),
        }
    }

    #[test]
    fn report_is_ok_when_all_checks_pass() {
        let report = build_connection_report(base_inputs());
        assert!(report.ok);
        assert_eq!(report.checks.len(), 4);
        assert!(report.checks.iter().all(|check| check.status == "ok"));
        assert!(report.report_text.contains("[OK] Discord abierto"));
        assert!(report.report_text.contains("integrada"));
    }

    #[test]
    fn report_flags_closed_discord_and_stale_extension() {
        let mut inputs = base_inputs();
        inputs.discord_probe = Err("Discord de escritorio no está abierto.".into());
        inputs.last_report_age_secs = Some(45);
        let report = build_connection_report(inputs);
        assert!(!report.ok);
        assert_eq!(report.checks[0].status, "error");
        assert_eq!(report.checks[3].status, "warn");
        assert!(report.report_text.contains("[ERROR] Discord abierto"));
        assert!(report.report_text.contains("[AVISO] Extensión conectada"));
    }

    #[test]
    fn report_never_includes_track_title_or_token() {
        let inputs = base_inputs();
        let report = build_connection_report(inputs);
        assert!(!report.report_text.contains("SECRET_TOKEN"));
        assert!(!report.report_text.contains("Canción"));
    }
}
