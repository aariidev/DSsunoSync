[CmdletBinding()]
param(
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Runtime = "win-x64",
    [string]$MsixPackage,
    [string]$SignToolPath,
    [string]$SigningThumbprint
)
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$VersionFile = Join-Path $Root "syncversion"
$SetupProject = Join-Path $Root "Installer\Setup\SunoSyncSetup.csproj"
$UninstallerPublish = Join-Path $Root "obj\InstallerUninstallerPublish\$Runtime"
$SetupPublish = Join-Path $Root "obj\InstallerPublish\$Runtime"
$Dist = Join-Path $Root "dist"

if (-not (Test-Path -LiteralPath $VersionFile)) {
    throw "No se encontró el archivo syncversion en la raíz del proyecto."
}
$appVersion = (Get-Content -LiteralPath $VersionFile -Raw).Trim()
if ($appVersion -notmatch '^\d+\.\d+\.\d+$') {
    throw "La versión de syncversion ($appVersion) no tiene el formato X.Y.Z."
}
if (-not (Test-Path -LiteralPath $SetupProject)) {
    throw "No se encontró el proyecto WPF del instalador: $SetupProject"
}
if ([string]::IsNullOrWhiteSpace($SignToolPath) -xor [string]::IsNullOrWhiteSpace($SigningThumbprint)) {
    throw "SignToolPath y SigningThumbprint deben especificarse juntos."
}
if (-not [string]::IsNullOrWhiteSpace($SignToolPath) -and -not (Test-Path -LiteralPath $SignToolPath)) {
    throw "No se encontró SignTool en $SignToolPath."
}

$architecture = if ($Runtime -eq "win-arm64") { "arm64" } else { "x64" }
if ([string]::IsNullOrWhiteSpace($MsixPackage)) {
    $MsixPackage = Join-Path $Dist "ArideevSunoPresence-$architecture-$appVersion.msix"
}
if (-not (Test-Path -LiteralPath $MsixPackage)) {
    throw "No se encontró el MSIX en $MsixPackage. Ejecuta primero .\Scripts\Build-Msix.ps1."
}
$MsixPackage = (Resolve-Path -LiteralPath $MsixPackage).Path

New-Item -ItemType Directory -Path $Dist -Force | Out-Null
if (Test-Path -LiteralPath $UninstallerPublish) { Remove-Item -LiteralPath $UninstallerPublish -Recurse -Force }
if (Test-Path -LiteralPath $SetupPublish) { Remove-Item -LiteralPath $SetupPublish -Recurse -Force }
New-Item -ItemType Directory -Path $UninstallerPublish, $SetupPublish -Force | Out-Null

$uninstallerArguments = @(
    $SetupProject, '-c', 'Release', '-r', $Runtime, '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:DebugType=None', '-p:DebugSymbols=false',
    '-p:UninstallerBuild=true',
    '-o', $UninstallerPublish
)
& dotnet publish @uninstallerArguments
if ($LASTEXITCODE -ne 0) { throw "La compilación del desinstalador falló con código $LASTEXITCODE." }
$uninstallerExe = Join-Path $UninstallerPublish "SunoSyncUninstaller.exe"
if (-not (Test-Path -LiteralPath $uninstallerExe)) {
    throw "La compilación no produjo SunoSyncUninstaller.exe."
}
if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) {
    & $SignToolPath sign /sha1 $SigningThumbprint /s My /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $uninstallerExe
    if ($LASTEXITCODE -ne 0) { throw "SignTool falló al firmar el desinstalador integrado (código $LASTEXITCODE)." }
}

$setupArguments = @(
    $SetupProject, '-c', 'Release', '-r', $Runtime, '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:DebugType=None', '-p:DebugSymbols=false',
    "-p:MsixPackage=$MsixPackage",
    "-p:UninstallerExecutable=$uninstallerExe",
    '-o', $SetupPublish
)
& dotnet publish @setupArguments
if ($LASTEXITCODE -ne 0) { throw "La compilación del instalador falló con código $LASTEXITCODE." }

$setupExe = Join-Path $SetupPublish "SunoSyncSetup.exe"
if (-not (Test-Path -LiteralPath $setupExe)) {
    throw "La compilación no produjo SunoSyncSetup.exe."
}
$installerPath = Join-Path $Dist "ArideevSunoPresence-Setup-$architecture-$appVersion.exe"
Copy-Item -LiteralPath $setupExe -Destination $installerPath -Force
if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) {
    & $SignToolPath sign /sha1 $SigningThumbprint /s My /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $installerPath
    if ($LASTEXITCODE -ne 0) { throw "SignTool falló al firmar el instalador (código $LASTEXITCODE)." }
}
Write-Host "Instalador WPF con MSIX integrado creado: $installerPath" -ForegroundColor Green
