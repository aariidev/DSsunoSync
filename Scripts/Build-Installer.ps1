[CmdletBinding()]
param(
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Runtime = "win-x64",
    [string]$SignToolPath,
    [string]$SigningThumbprint
)
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Publish = Join-Path $Root "publish"
$VersionFile = Join-Path $Root "syncversion"
$SetupProject = Join-Path $Root "Installer\Setup\SunoSyncSetup.csproj"
$PayloadDirectory = Join-Path $Root "obj\InstallerPayload"
$PayloadArchive = Join-Path $PayloadDirectory "$Runtime.zip"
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
if (-not (Test-Path -LiteralPath (Join-Path $Publish "ArideevSunoPresence.exe"))) {
    throw "No se encontró publish\ArideevSunoPresence.exe. Compila primero la aplicación."
}
if (-not (Test-Path -LiteralPath $SetupProject)) {
    throw "No se encontró el proyecto WPF del instalador: $SetupProject"
}

New-Item -ItemType Directory -Path $PayloadDirectory, $UninstallerPublish, $SetupPublish, $Dist -Force | Out-Null
if (Test-Path -LiteralPath $PayloadArchive) { Remove-Item -LiteralPath $PayloadArchive -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $Publish,
    $PayloadArchive,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false)

$publishArguments = @(
    $SetupProject, '-c', 'Release', '-r', $Runtime, '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:DebugType=None', '-p:DebugSymbols=false',
    '-p:UninstallerBuild=true',
    '-o', $UninstallerPublish
)
& dotnet publish @publishArguments
if ($LASTEXITCODE -ne 0) { throw "La compilación del desinstalador falló con código $LASTEXITCODE." }
$uninstallerExe = Join-Path $UninstallerPublish "SunoSyncUninstaller.exe"
if (-not (Test-Path -LiteralPath $uninstallerExe)) {
    throw "La compilación no produjo SunoSyncUninstaller.exe."
}
if ([string]::IsNullOrWhiteSpace($SignToolPath) -xor [string]::IsNullOrWhiteSpace($SigningThumbprint)) {
    throw "SignToolPath y SigningThumbprint deben especificarse juntos."
}
if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) {
    & $SignToolPath sign /sha1 $SigningThumbprint /s My /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $uninstallerExe
    if ($LASTEXITCODE -ne 0) { throw "SignTool falló al firmar el desinstalador (código $LASTEXITCODE)." }
}

& dotnet publish $SetupProject -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None -p:DebugSymbols=false `
    "-p:PayloadArchive=$PayloadArchive" `
    "-p:UninstallerExecutable=$uninstallerExe" `
    -o $SetupPublish
if ($LASTEXITCODE -ne 0) { throw "La compilación del instalador falló con código $LASTEXITCODE." }

$architecture = if ($Runtime -eq "win-arm64") { "arm64" } else { "x64" }
$setupExe = Join-Path $SetupPublish "SunoSyncSetup.exe"
if (-not (Test-Path -LiteralPath $setupExe)) {
    throw "La compilación no produjo SunoSyncSetup.exe."
}
$installerPath = Join-Path $Dist "ArideevSunoPresence-Setup-$architecture-$appVersion.exe"
Copy-Item -LiteralPath $setupExe -Destination $installerPath -Force
Write-Host "Instalador WPF creado: $installerPath" -ForegroundColor Green