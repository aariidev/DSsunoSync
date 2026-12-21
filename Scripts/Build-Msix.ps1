[CmdletBinding()]
param(
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Runtime = "win-x64",
    [string]$SignToolPath,
    [string]$SigningThumbprint,
    [string]$MakeAppxPath
)
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Publish = Join-Path $Root "publish"
$VersionFile = Join-Path $Root "syncversion"
$MsixSource = Join-Path $Root "Packaging\Msix"
$StageDirectory = Join-Path $Root "obj\MsixPackage\$Runtime"
$Dist = Join-Path $Root "dist"

if (-not (Test-Path -LiteralPath $VersionFile)) {
    throw "No se encontró el archivo syncversion en la raíz del proyecto."
}
$appVersion = (Get-Content -LiteralPath $VersionFile -Raw).Trim()
if ($appVersion -notmatch '^\d+\.\d+\.\d+$') {
    throw "La versión de syncversion ($appVersion) no tiene el formato X.Y.Z."
}
if (-not (Test-Path -LiteralPath (Join-Path $Publish "SunoSync.exe"))) {
    throw "No se encontró publish\SunoSync.exe. Compila primero la aplicación."
}
if ([string]::IsNullOrWhiteSpace($SignToolPath) -xor [string]::IsNullOrWhiteSpace($SigningThumbprint)) {
    throw "SignToolPath y SigningThumbprint deben especificarse juntos."
}
if (-not [string]::IsNullOrWhiteSpace($SignToolPath) -and -not (Test-Path -LiteralPath $SignToolPath)) {
    throw "No se encontró SignTool en $SignToolPath."
}
if ([string]::IsNullOrWhiteSpace($MakeAppxPath)) {
    $programFilesX86 = [Environment]::GetEnvironmentVariable("ProgramFiles(x86)")
    $makeAppx = Get-ChildItem -Path (Join-Path $programFilesX86 "Windows Kits\10\bin\*\x64\makeappx.exe") -File -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending |
        Select-Object -First 1
    if (-not $makeAppx) { throw "No se encontró makeappx.exe en el Windows SDK." }
    $MakeAppxPath = $makeAppx.FullName
}
if (-not (Test-Path -LiteralPath $MakeAppxPath)) {
    throw "No se encontró MakeAppx en $MakeAppxPath."
}

$architecture = if ($Runtime -eq "win-arm64") { "arm64" } else { "x64" }
New-Item -ItemType Directory -Path $Dist -Force | Out-Null
if (Test-Path -LiteralPath $StageDirectory) { Remove-Item -LiteralPath $StageDirectory -Recurse -Force }
New-Item -ItemType Directory -Path $StageDirectory -Force | Out-Null
Copy-Item -Path (Join-Path $Publish "*") -Destination $StageDirectory -Recurse -Force
Copy-Item -LiteralPath (Join-Path $MsixSource "Assets") -Destination $StageDirectory -Recurse -Force

$manifestTemplate = [IO.File]::ReadAllText((Join-Path $MsixSource "AppxManifest.template.xml"))
$manifest = $manifestTemplate.
    Replace("{{VERSION}}", "$appVersion.0").
    Replace("{{ARCHITECTURE}}", $architecture)
$manifestPath = Join-Path $StageDirectory "AppxManifest.xml"
[IO.File]::WriteAllText($manifestPath, $manifest, (New-Object System.Text.UTF8Encoding($false)))

$packagePath = Join-Path $Dist "ArideevSunoPresence-$architecture-$appVersion.msix"
if (Test-Path -LiteralPath $packagePath) { Remove-Item -LiteralPath $packagePath -Force }

& $MakeAppxPath pack /d $StageDirectory /p $packagePath /o
if ($LASTEXITCODE -ne 0) { throw "MakeAppx falló al empaquetar el MSIX (código $LASTEXITCODE)." }
if (-not (Test-Path -LiteralPath $packagePath)) { throw "MakeAppx no produjo el archivo MSIX." }

if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) {
    & $SignToolPath sign /sha1 $SigningThumbprint /s My /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $packagePath
    if ($LASTEXITCODE -ne 0) { throw "SignTool falló al firmar el MSIX (código $LASTEXITCODE)." }
}

Copy-Item -LiteralPath (Join-Path $Root "Scripts\Install-Msix.ps1") -Destination (Join-Path $Dist "Install-Msix.ps1") -Force
Write-Host "MSIX creado: $packagePath" -ForegroundColor Green
