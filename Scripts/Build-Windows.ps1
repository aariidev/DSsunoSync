[CmdletBinding()]
param(
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Runtime = "win-x64",
    [switch]$SkipInstaller,
    [string]$SignToolPath,
    [string]$SigningThumbprint
)
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Project = Join-Path $Root "ArideevSunoPresence.csproj"
$VersionFile = Join-Path $Root "syncversion"
$Publish = Join-Path $Root "publish"
if (-not (Test-Path -LiteralPath $VersionFile)) {
    throw "No se encontró el archivo syncversion en la raíz del proyecto."
}
$appVersion = (Get-Content -LiteralPath $VersionFile -Raw).Trim()
if ([string]::IsNullOrWhiteSpace($appVersion)) {
    throw "El archivo syncversion está vacío."
}
if ($appVersion -notmatch '^\d+\.\d+\.\d+$') {
    throw "La versión de syncversion ($appVersion) no tiene el formato X.Y.Z."
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 10 SDK no está instalado. Instala el SDK de .NET 10 y vuelve a ejecutar este script."
}
$version = (& dotnet --version).Trim()
if ([version]($version -replace '-.*$','') -lt [version]"10.0.100") {
    throw "Se necesita .NET SDK 10.0.100 o posterior. Detectado: $version"
}

if (Test-Path $Publish) { Remove-Item $Publish -Recurse -Force }
New-Item -ItemType Directory -Path $Publish -Force | Out-Null
& dotnet publish $Project -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $Publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

Write-Host "EXE autónomo de SunoSync creado: $Publish\SunoSync.exe (v$appVersion)" -ForegroundColor Green
Write-Host "La extensión está integrada en el EXE y se extrae en AppData al iniciar." -ForegroundColor Green

if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) {
    if ([string]::IsNullOrWhiteSpace($SigningThumbprint)) {
        throw "SignToolPath y SigningThumbprint deben especificarse juntos."
    }
    & $SignToolPath sign /sha1 $SigningThumbprint /s My /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 (Join-Path $Publish "SunoSync.exe")
    if ($LASTEXITCODE -ne 0) { throw "SignTool falló al firmar la aplicación (código $LASTEXITCODE)." }
}

if (-not $SkipInstaller) {
    & (Join-Path $PSScriptRoot "Build-Msix.ps1") -Runtime $Runtime -SignToolPath $SignToolPath -SigningThumbprint $SigningThumbprint
    & (Join-Path $PSScriptRoot "Build-Installer.ps1") -Runtime $Runtime -SignToolPath $SignToolPath -SigningThumbprint $SigningThumbprint
}
