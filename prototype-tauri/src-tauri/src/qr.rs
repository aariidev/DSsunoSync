use qrcode::{EcLevel, QrCode};
use serde::Serialize;

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct QrMatrix {
    pub size: usize,
    pub modules: Vec<bool>,
}

pub fn qr_matrix(payload: &str) -> Result<QrMatrix, String> {
    let payload = payload.trim();
    if payload.is_empty() {
        return Err("Escribe algo para generar el código QR.".into());
    }
    if payload.len() > 2048 {
        return Err("Ese texto es demasiado largo para el QR.".into());
    }
    let code = QrCode::with_error_correction_level(payload.as_bytes(), EcLevel::H)
        .map_err(|_| "No se pudo generar el QR.".to_string())?;
    let size = code.width();
    let modules = (0..size)
        .flat_map(|y| (0..size).map(move |x| (x, y)))
        .map(|(x, y)| code[(x, y)] == qrcode::Color::Dark)
        .collect();
    Ok(QrMatrix { size, modules })
}
