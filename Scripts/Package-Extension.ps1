$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$version = (Get-Content -LiteralPath (Join-Path $repoRoot "syncversion") -Raw).Trim()
$extSource = Join-Path $repoRoot "BrowserExtension"
$distDir = Join-Path $repoRoot "dist"
$stageDir = Join-Path $repoRoot "obj\StoreExtensionStage"
$zipPath = Join-Path $distDir "SunoSync-Extension-$version.zip"

if (Test-Path -LiteralPath $stageDir) {
    Remove-Item -LiteralPath $stageDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path (Join-Path $stageDir "icons") | Out-Null
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

$manifestSource = Get-Content -LiteralPath (Join-Path $extSource "manifest.json") -Raw -Encoding UTF8
if ($manifestSource -notmatch "__SUNOSYNC_VERSION__") {
    throw "manifest.json no contiene el marcador __SUNOSYNC_VERSION__."
}
$manifest = $manifestSource -replace "__SUNOSYNC_VERSION__", $version
# UTF-8 sin BOM: Chrome Web Store y Edge rechazan un manifest con BOM.
[IO.File]::WriteAllText(
    (Join-Path $stageDir "manifest.json"),
    $manifest,
    [Text.UTF8Encoding]::new($false)
)

foreach ($file in @("background.js", "content.js", "page-bridge.js", "popup.html", "popup.js")) {
    Copy-Item -LiteralPath (Join-Path $extSource $file) -Destination (Join-Path $stageDir $file) -Force
}

# La versión de tienda debe conservar el marcador del token para emparejarse
# con la app local en lugar de llevar un token incrustado.
$background = Get-Content -LiteralPath (Join-Path $stageDir "background.js") -Raw -Encoding UTF8
if ($background -notmatch 'const BRIDGE_AUTH_TOKEN = "__SUNOSYNC_BRIDGE_TOKEN__";') {
    throw "background.js no conserva el marcador del token para la versión de tienda."
}
Get-ChildItem -LiteralPath (Join-Path $extSource "icons") -Filter "*.png" -File |
    Copy-Item -Destination (Join-Path $stageDir "icons") -Force

if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
Compress-Archive -Path (Join-Path $stageDir "*") -DestinationPath $zipPath -CompressionLevel Optimal
Remove-Item -LiteralPath $stageDir -Recurse -Force

Write-Host "Paquete listo para Chrome Web Store / Edge Add-ons: $zipPath"
