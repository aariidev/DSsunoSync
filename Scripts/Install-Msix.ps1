[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$PackagePath
)
$ErrorActionPreference = "Stop"

function Test-IsAdministrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if ([string]::IsNullOrWhiteSpace($PackagePath)) {
    $candidates = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter "*.msix" -File -ErrorAction SilentlyContinue)
    if ($candidates.Count -ne 1) {
        throw "Uso: .\Install-Msix.ps1 -PackagePath <archivo.msix>"
    }
    $PackagePath = $candidates[0].FullName
}
$PackagePath = (Resolve-Path -LiteralPath $PackagePath).Path
if (-not (Test-Path -LiteralPath $PackagePath -PathType Leaf)) {
    throw "No se encontro el paquete MSIX: $PackagePath"
}

if (-not (Test-IsAdministrator)) {
    Write-Host "Solicitando permisos de administrador para confiar en el certificado e instalar el MSIX..."
    $arguments = @(
        "-NoProfile",
        "-ExecutionPolicy", "Bypass",
        "-File", "`"$PSCommandPath`"",
        "-PackagePath", "`"$PackagePath`""
    )
    $process = Start-Process -FilePath "powershell.exe" -Verb RunAs -ArgumentList $arguments -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        throw "La instalacion elevada termino con codigo $($process.ExitCode)."
    }
    exit 0
}

$signature = Get-AuthenticodeSignature -LiteralPath $PackagePath
if (-not $signature.SignerCertificate) {
    throw "El MSIX no tiene una firma Authenticode."
}
if ($signature.SignerCertificate.Subject -notmatch "CN=aarideev") {
    throw "El MSIX no esta firmado por aarideev."
}
if ($signature.SignerCertificate.NotAfter -le (Get-Date)) {
    throw "El certificado de firma ha caducado."
}

$certificatePath = Join-Path $env:TEMP ("aarideev-codesigning-{0}.cer" -f $signature.SignerCertificate.Thumbprint)
try {
    Export-Certificate -Cert $signature.SignerCertificate -FilePath $certificatePath -Force | Out-Null
    Import-Certificate -FilePath $certificatePath -CertStoreLocation "Cert:\LocalMachine\Root" | Out-Null
    Import-Certificate -FilePath $certificatePath -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" | Out-Null
} finally {
    if (Test-Path -LiteralPath $certificatePath) { Remove-Item -LiteralPath $certificatePath -Force }
}

Add-AppxPackage -Path $PackagePath -ForceApplicationShutdown
$package = Get-AppxPackage -Name "Arideev.SunoSync" |
    Sort-Object Version -Descending |
    Select-Object -First 1
if (-not $package) {
    throw "El MSIX se proceso pero no aparece instalado."
}

Write-Host "SunoSync MSIX instalado: $($package.PackageFullName)" -ForegroundColor Green
Write-Host "Ya puedes abrir SunoSync by aarideev desde el menu Inicio."
