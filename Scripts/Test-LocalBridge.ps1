$ErrorActionPreference = "Stop"
try {
    $result = Invoke-RestMethod -Method Get -Uri "http://127.0.0.1:47831/health" -TimeoutSec 3
} catch {
    Write-Error "No se pudo contactar con SunoSync en 127.0.0.1:47831. Abre la aplicación y vuelve a intentarlo. $($_.Exception.Message)"
    exit 1
}
if (-not $result.ok) { throw "El puente respondió, pero no indicó ok=true." }
if ([string]::IsNullOrWhiteSpace($result.theme) -or $result.theme -notmatch '^[a-z0-9-]{1,32}$') {
    throw "El puente está activo, pero no devuelve el tema. Reinicia SunoSync con el build actualizado."
}
Write-Host "Puente local activo: $($result.service) v$($result.version) · tema $($result.theme)" -ForegroundColor Green
