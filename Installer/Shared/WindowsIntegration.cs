using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SunoSync.Setup;

internal sealed class InstalledAppInfo
{
    public bool Registered { get; set; }
    public bool Packaged { get; set; }
    public bool ClassicRegistered { get; set; }
    public string ClassicInstallDir { get; set; } = "";
    public string PackageFamilyName { get; set; } = "";
    public string VersionText { get; set; } = "";
    public Version Version { get; set; }
    public string InstallDir { get; set; } = "";
    public bool IsLegacy { get; set; }
}

internal sealed class InstalledPackageInfo
{
    public string VersionText { get; set; } = "";
    public string PackageFamilyName { get; set; } = "";
    public string InstallLocation { get; set; } = "";
}

internal static class WindowsIntegration
{
    public static string NormalizeDirectory(string path)
    {
        var full = Path.GetFullPath((path ?? "").Trim().Trim('"'));
        var root = Path.GetPathRoot(full);
        if (!string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return full;
    }

    public static string NormalizeFile(string path)
    {
        return Path.GetFullPath((path ?? "").Trim().Trim('"'));
    }

    public static bool IsPathInsideDirectory(string filePath, string directory)
    {
        if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(directory)) return false;
        string file;
        string dir;
        try
        {
            file = NormalizeFile(filePath);
            dir = NormalizeDirectory(directory);
        }
        catch
        {
            return false;
        }
        if (string.Equals(file, dir, StringComparison.OrdinalIgnoreCase)) return true;
        var prefix = dir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
            ? dir
            : dir + Path.DirectorySeparatorChar;
        return file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public static Version ParseVersion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        Version parsed;
        if (!Version.TryParse(text.Trim().TrimStart('v', 'V'), out parsed)) return null;
        return new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build < 0 ? 0 : parsed.Build));
    }

    public static int CompareVersions(Version left, Version right)
    {
        if (left == null && right == null) return 0;
        if (left == null) return -1;
        if (right == null) return 1;
        return left.CompareTo(right);
    }

    public static Version SetupVersion
    {
        get { return ParseVersion(SetupConstants.CurrentVersion) ?? new Version(0, 0, 0); }
    }

    public static bool IsSupportedSystem()
    {
        return Environment.Is64BitOperatingSystem && Environment.OSVersion.Version.Major >= 10;
    }

    public static string GetPackagedExecutionAliasPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", SetupConstants.MsixExecutionAlias);
    }

    public static InstalledAppInfo ReadClassicInstalledInfo()
    {
        var info = new InstalledAppInfo();
        var current = ReadUninstallKey(SetupConstants.NewUninstallKeyName);
        var legacy = ReadUninstallKey(SetupConstants.LegacyUninstallKeyName);
        info.IsLegacy = legacy.Registered && !current.Registered;
        if (current.Registered)
        {
            info.Registered = true;
            info.VersionText = current.VersionText;
            info.InstallDir = current.InstallDir;
        }
        else if (legacy.Registered)
        {
            info.Registered = true;
            info.VersionText = legacy.VersionText;
            info.InstallDir = legacy.InstallDir;
        }
        info.Version = ParseVersion(info.VersionText);
        if (string.IsNullOrWhiteSpace(info.InstallDir)) info.InstallDir = SetupConstants.DefaultLegacyInstallDir;
        try { info.InstallDir = NormalizeDirectory(info.InstallDir); }
        catch { info.InstallDir = SetupConstants.DefaultLegacyInstallDir; }
        return info;
    }

    public static InstalledAppInfo ReadInstalledInfo()
    {
        var classic = ReadClassicInstalledInfo();
        classic.ClassicRegistered = classic.Registered;
        classic.ClassicInstallDir = classic.InstallDir;
        var package = ReadInstalledPackage();
        if (package == null) return classic;

        return new InstalledAppInfo
        {
            Registered = true,
            Packaged = true,
            PackageFamilyName = package.PackageFamilyName,
            VersionText = NormalizePackageVersion(package.VersionText),
            Version = ParseVersion(package.VersionText),
            InstallDir = package.InstallLocation,
            ClassicRegistered = classic.Registered,
            ClassicInstallDir = classic.InstallDir
        };
    }

    public static InstalledPackageInfo ReadInstalledPackage()
    {
        try
        {
            var script =
                "$ErrorActionPreference='SilentlyContinue'; " +
                "$p = @(Get-AppxPackage -Name '" + SetupConstants.MsixPackageName.Replace("'", "''") + "') | " +
                "Sort-Object Version -Descending | Select-Object -First 1; " +
                "if ($p) { [pscustomobject]@{ Version = $p.Version.ToString(); " +
                "PackageFamilyName = [string]$p.PackageFamilyName; " +
                "InstallLocation = [string]$p.InstallLocation } | ConvertTo-Json -Compress }";
            var output = RunWindowsPowerShell(script, 20000, out _, out var exitCode);
            if (exitCode != 0 || string.IsNullOrWhiteSpace(output)) return null;
            using (var document = JsonDocument.Parse(output.Trim()))
            {
                var root = document.RootElement;
                var info = new InstalledPackageInfo
                {
                    VersionText = ReadJsonString(root, "Version"),
                    PackageFamilyName = ReadJsonString(root, "PackageFamilyName"),
                    InstallLocation = ReadJsonString(root, "InstallLocation")
                };
                return string.IsNullOrWhiteSpace(info.PackageFamilyName) ? null : info;
            }
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo consultar el paquete MSIX instalado: " + ex.Message);
            return null;
        }
    }

    private static string ReadJsonString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    private static string NormalizePackageVersion(string versionText)
    {
        var parsed = ParseVersion(versionText);
        return parsed == null ? versionText : parsed.Major + "." + parsed.Minor + "." + Math.Max(0, parsed.Build);
    }

    private static InstalledAppInfo ReadUninstallKey(string keyPath)
    {
        var info = new InstalledAppInfo();
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(keyPath, false))
            {
                if (key == null) return info;
                info.Registered = true;
                info.VersionText = (key.GetValue("DisplayVersion") as string ?? "").Trim();
                var location = (key.GetValue("InstallLocation") as string ?? "").Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(location))
                {
                    try { location = NormalizeDirectory(location); }
                    catch { location = ""; }
                }
                if (string.IsNullOrWhiteSpace(location)) location = SetupConstants.DefaultLegacyInstallDir;
                info.InstallDir = location;
                info.IsLegacy = keyPath == SetupConstants.LegacyUninstallKeyName;
            }
        }
        catch
        {
            // Una clave dañada se trata como instalación no registrada.
        }
        return info;
    }

    public static bool CloseApplicationProcesses(int waitBeforeKillMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(0, waitBeforeKillMs));
        while (DateTime.UtcNow < deadline)
        {
            if (!HasAnyAppProcess()) return true;
            Thread.Sleep(120);
        }

        using (var running = new ProcessList(FindAnyAppProcesses()))
        {
            foreach (var process in running.Items)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                        process.WaitForExit(5000);
                    }
                }
                catch
                {
                    // Se comprueba al final si queda alguna copia en ejecución.
                }
            }
        }

        var exitDeadline = DateTime.UtcNow.AddSeconds(6);
        while (DateTime.UtcNow < exitDeadline)
        {
            if (!HasAnyAppProcess()) return true;
            Thread.Sleep(100);
        }
        return !HasAnyAppProcess();
    }

    private static List<Process> FindAnyAppProcesses()
    {
        var result = new List<Process>();
        foreach (var processName in new[] { SetupConstants.AppProcessName, SetupConstants.LegacyAppProcessName })
        {
            try { result.AddRange(Process.GetProcessesByName(processName)); }
            catch { }
        }
        return result;
    }

    private static bool HasAnyAppProcess()
    {
        using (var list = new ProcessList(FindAnyAppProcesses()))
        {
            return list.Items.Count > 0;
        }
    }

    private sealed class ProcessList : IDisposable
    {
        public List<Process> Items { get; private set; }
        public ProcessList(List<Process> items) { Items = items; }
        public void Dispose()
        {
            foreach (var item in Items)
            {
                try { item.Dispose(); } catch { }
            }
        }
    }

    public static void LaunchPackagedApp(string packageFamilyName = null, bool background = false)
    {
        if (background)
        {
            var aliasPath = GetPackagedExecutionAliasPath();
            if (File.Exists(aliasPath))
            {
                try
                {
                    var aliasStartInfo = new ProcessStartInfo(aliasPath, SetupConstants.BackgroundArgument)
                    {
                        UseShellExecute = true
                    };
                    if (Process.Start(aliasStartInfo) != null) return;
                }
                catch (Exception ex)
                {
                    SetupLog.Write("No se pudo iniciar SunoSync en segundo plano mediante el alias: " + ex.Message);
                }
            }
        }

        var familyName = packageFamilyName;
        if (string.IsNullOrWhiteSpace(familyName))
            familyName = ReadInstalledPackage()?.PackageFamilyName ?? "";
        if (string.IsNullOrWhiteSpace(familyName))
            throw new SetupException("No se encontró SunoSync instalado como paquete MSIX.");

        var appUserModelId = familyName + "!" + SetupConstants.MsixAppId;
        var startInfo = new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + appUserModelId)
        {
            UseShellExecute = true
        };
        if (Process.Start(startInfo) == null)
            throw new SetupException("Windows no pudo iniciar SunoSync.");
        if (!background)
            TryBringPackagedAppToForeground();
    }

    private static void TryBringPackagedAppToForeground()
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            foreach (var process in Process.GetProcessesByName(SetupConstants.AppProcessName))
            {
                try
                {
                    process.Refresh();
                    var handle = process.MainWindowHandle;
                    if (handle == IntPtr.Zero) continue;
                    ShowWindow(handle, SwRestore);
                    SetForegroundWindow(handle);
                    return;
                }
                catch (Exception ex)
                {
                    SetupLog.Write("No se pudo traer SunoSync al primer plano: " + ex.Message);
                }
                finally
                {
                    process.Dispose();
                }
            }
            Thread.Sleep(150);
        }
    }

    private const int SwRestore = 9;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    public static bool IsAdministrator()
    {
        using (var identity = WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static bool HasMachinePublisherTrust()
    {
        using (var certificate = LoadSigningCertificate())
        {
            if (certificate == null) return false;
            return CertificateExists(certificate.Thumbprint, StoreLocation.LocalMachine, StoreName.Root)
                && CertificateExists(certificate.Thumbprint, StoreLocation.LocalMachine, StoreName.TrustedPeople);
        }
    }

    public static void EnsureMachinePublisherTrust()
    {
        if (HasMachinePublisherTrust()) return;
        if (IsAdministrator())
        {
            InstallMachinePublisherTrust();
        }
        else
        {
            RunElevatedSelf("/TRUSTCERT");
        }
        if (!HasMachinePublisherTrust())
            throw new SetupException("Windows no confirmó la confianza del certificado de firma de aarideev.");
    }

    public static void InstallMachinePublisherTrust()
    {
        using (var certificate = LoadSigningCertificate())
        {
            if (certificate == null)
                throw new SetupException("No se encontró el certificado de firma integrado en el instalador.");
            EnsureCertificateInStore(certificate, StoreLocation.LocalMachine, StoreName.Root);
            EnsureCertificateInStore(certificate, StoreLocation.LocalMachine, StoreName.TrustedPeople);
            SetupLog.Write("Certificado de firma aarideev agregado a Root y TrustedPeople del equipo.");
        }
    }

    public static void RemoveMachinePublisherTrust()
    {
        try
        {
            if (!HasMachinePublisherTrust()) return;
            if (IsAdministrator()) RemoveMachinePublisherTrustDirect();
            else RunElevatedSelf("/UNTRUSTCERT");
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo quitar la confianza del certificado del equipo: " + ex.Message);
        }
    }

    public static void RemoveMachinePublisherTrustDirect()
    {
        using (var certificate = LoadSigningCertificate())
        {
            if (certificate == null) return;
            RemoveCertificateFromStore(certificate.Thumbprint, StoreLocation.LocalMachine, StoreName.Root);
            RemoveCertificateFromStore(certificate.Thumbprint, StoreLocation.LocalMachine, StoreName.TrustedPeople);
            SetupLog.Write("Certificado de firma aarideev quitado de Root y TrustedPeople del equipo.");
        }
    }

    private static void RunElevatedSelf(string arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = SetupConstants.CurrentExecutablePath,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "RunAs",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        try
        {
            using (var process = Process.Start(startInfo))
            {
                if (process == null)
                    throw new SetupException("Windows no pudo solicitar permisos de administrador.");
                if (!process.WaitForExit(120000))
                {
                    try { process.Kill(); } catch { }
                    throw new SetupException("La operación de certificado con permisos de administrador tardó demasiado.");
                }
                if (process.ExitCode != 0)
                    throw new SetupException("No se pudo confiar en el certificado con permisos de administrador.");
            }
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new SetupException("Se canceló el permiso de administrador necesario para confiar en el certificado de SunoSync.");
        }
    }

    public static void VerifyMsixSignature(string packagePath)
    {
        using (var expected = LoadSigningCertificate())
        {
            if (expected == null)
                throw new SetupException("No se encontró el certificado de firma integrado en el instalador.");
            X509Certificate signer;
            try
            {
#pragma warning disable SYSLIB0057
                signer = X509Certificate.CreateFromSignedFile(packagePath);
#pragma warning restore SYSLIB0057
            }
            catch (CryptographicException ex)
            {
                throw new SetupException("El paquete MSIX integrado no tiene una firma Authenticode válida.", ex);
            }
            using (signer)
            using (var actual = X509CertificateLoader.LoadCertificate(signer.GetRawCertData()))
            {
                var commonName = actual.GetNameInfo(X509NameType.SimpleName, false);
                if (!string.Equals(commonName, SetupConstants.Publisher, StringComparison.OrdinalIgnoreCase))
                    throw new SetupException("El paquete MSIX no está firmado por aarideev.");
                if (!string.Equals(actual.Thumbprint, expected.Thumbprint, StringComparison.OrdinalIgnoreCase))
                    throw new SetupException("La firma del paquete MSIX no coincide con el certificado de aarideev.");
                if (actual.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
                    throw new SetupException("El certificado que firmó el paquete MSIX ha caducado.");
                SetupLog.Write("Firma MSIX verificada: " + actual.Subject + " (" + actual.Thumbprint + ").");
            }
        }
    }

    public static void InstallMsixPackage(string packagePath)
    {
        var script =
            "$ErrorActionPreference='Stop'; " +
            "Add-AppxPackage -Path " + PowerShellLiteral(packagePath) +
            " -ForceUpdateFromAnyVersion -ForceApplicationShutdown -ErrorAction Stop";
        RunWindowsPowerShell(script, 180000, out var standardError, out var exitCode);
        if (exitCode != 0)
            throw new SetupException("Windows no pudo instalar el paquete MSIX: " + NormalizePowerShellError(standardError));
        var installed = ReadInstalledPackage();
        if (installed == null)
            throw new SetupException("El paquete MSIX se procesó pero Windows no lo reporta como instalado.");
        var installedVersion = ParseVersion(installed.VersionText);
        if (installedVersion == null
            || CompareVersions(installedVersion, SetupVersion) < 0)
            throw new SetupException("Windows instaló una versión distinta de la esperada (" + installed.VersionText + ").");
        SetupLog.Write("Paquete MSIX instalado desde " + packagePath);
    }

    public static void UninstallMsixPackage()
    {
        if (ReadInstalledPackage() == null) return;
        var script =
            "$ErrorActionPreference='Stop'; " +
            "$packages = @(Get-AppxPackage -Name '" + SetupConstants.MsixPackageName.Replace("'", "''") + "'); " +
            "foreach ($package in $packages) { Remove-AppxPackage -Package $package.PackageFullName -ErrorAction Stop }";
        RunWindowsPowerShell(script, 120000, out var standardError, out var exitCode);
        if (exitCode != 0)
            throw new SetupException("Windows no pudo quitar el paquete MSIX: " + NormalizePowerShellError(standardError));
        if (ReadInstalledPackage() != null)
            throw new SetupException("Windows siguió informando del paquete MSIX después de quitarlo.");
        SetupLog.Write("Paquete MSIX quitado.");
    }

    public static void InstallUninstallerFiles()
    {
        Directory.CreateDirectory(SetupConstants.LocalDataDir);
        WriteResourceToFile(SetupConstants.UninstallerResourceName, SetupConstants.UninstallerHelperPath);
        WriteResourceToFile(SetupConstants.AppIconResourceName, SetupConstants.IconCachePath);
    }

    public static string GetUninstallerHelperPath()
    {
        return SetupConstants.UninstallerHelperPath;
    }

    public static string GetIconCachePath()
    {
        return SetupConstants.IconCachePath;
    }

    private static void WriteResourceToFile(string resourceName, string destinationPath)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
        {
            if (stream == null)
                throw new SetupException("No se encontró el recurso integrado del instalador: " + resourceName);
            var temporaryPath = destinationPath + ".tmp";
            try
            {
                using (var output = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    stream.CopyTo(output);
                File.Move(temporaryPath, destinationPath, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
            }
        }
    }

    private static string RunWindowsPowerShell(string script, int timeoutMs, out string standardError, out int exitCode)
    {
        standardError = "";
        exitCode = -1;
        var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var powershellPath = Path.Combine(systemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var startInfo = new ProcessStartInfo
        {
            FileName = powershellPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add(
            "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; " + script);

        using (var process = new Process { StartInfo = startInfo })
        {
            if (!process.Start())
                throw new SetupException("No se pudo iniciar Windows PowerShell.");
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(); } catch { }
                throw new SetupException("Windows PowerShell tardó demasiado en completar la operación.");
            }
            var output = outputTask.GetAwaiter().GetResult();
            standardError = errorTask.GetAwaiter().GetResult();
            exitCode = process.ExitCode;
            return output;
        }
    }

    private static string NormalizePowerShellError(string errorText)
    {
        if (string.IsNullOrWhiteSpace(errorText)) return "error desconocido";
        var text = errorText.Trim();
        if (text.Length > 700) text = text.Substring(0, 700) + "...";
        return text;
    }

    private static string PowerShellLiteral(string value)
    {
        return "'" + (value ?? "").Replace("'", "''") + "'";
    }

    public static void RemovePublisherTrust()
    {
        try
        {
            using (var certificate = LoadSigningCertificate())
            {
                if (certificate == null) return;
                foreach (var storeName in new[] { StoreName.Root, StoreName.TrustedPublisher, StoreName.TrustedPeople })
                    RemoveCertificateFromStore(certificate.Thumbprint, StoreLocation.CurrentUser, storeName);
                SetupLog.Write("Certificado de firma aarideev quitado del usuario actual.");
            }
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo quitar la confianza del certificado del usuario actual: " + ex.Message);
        }
    }

    private static X509Certificate2 LoadSigningCertificate()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(SetupConstants.SigningCertificateResourceName))
        {
            if (stream == null) return null;
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                var certificate = X509CertificateLoader.LoadCertificate(memory.ToArray());
                if (certificate.Subject.IndexOf("CN=aarideev", StringComparison.OrdinalIgnoreCase) < 0
                    || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
                {
                    certificate.Dispose();
                    return null;
                }
                return certificate;
            }
        }
    }

    private static bool CertificateExists(string thumbprint, StoreLocation location, StoreName storeName)
    {
        try
        {
            using (var store = new X509Store(storeName, location))
            {
                store.Open(OpenFlags.ReadOnly);
                try
                {
                    return store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, false).Count > 0;
                }
                finally
                {
                    store.Close();
                }
            }
        }
        catch
        {
            return false;
        }
    }

    private static void EnsureCertificateInStore(X509Certificate2 certificate, StoreLocation location, StoreName storeName)
    {
        using (var store = new X509Store(storeName, location))
        {
            store.Open(OpenFlags.ReadWrite);
            try
            {
                var existing = store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, false);
                if (existing.Count == 0) store.Add(certificate);
            }
            finally
            {
                store.Close();
            }
        }
    }

    private static void RemoveCertificateFromStore(string thumbprint, StoreLocation location, StoreName storeName)
    {
        try
        {
            using (var store = new X509Store(storeName, location))
            {
                store.Open(OpenFlags.ReadWrite);
                try
                {
                    var existing = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, false);
                    foreach (var certificate in existing) store.Remove(certificate);
                }
                finally
                {
                    store.Close();
                }
            }
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo actualizar el almacén " + location + "\\" + storeName + ": " + ex.Message);
        }
    }

    public static void RemoveLegacyRegistration()
    {
        foreach (var keyName in new[] { SetupConstants.NewUninstallKeyName, SetupConstants.LegacyUninstallKeyName })
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(keyName, false); }
            catch (Exception ex) { SetupLog.Write("No se pudo quitar el registro de instalación anterior: " + ex.Message); }
        }
    }

    public static void RemoveLegacyStartupRegistration()
    {
        try
        {
            string command = null;
            using (var key = Registry.CurrentUser.OpenSubKey(SetupConstants.RunRegistryPath, true))
            {
                if (key == null) return;
                command = key.GetValue(SetupConstants.StartupRunValueName) as string;
                if (string.IsNullOrWhiteSpace(command)) return;
                var path = ExtractExecutablePath(command);
                if (!string.IsNullOrEmpty(path)
                    && string.Equals(NormalizeFile(path), NormalizeFile(GetPackagedExecutionAliasPath()), StringComparison.OrdinalIgnoreCase))
                    return;
                key.DeleteValue(SetupConstants.StartupRunValueName, false);
            }
            RemoveStartupApproval();
            SetupLog.Write("Inicio automático de la instalación anterior quitado: " + command);
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo quitar el inicio automático anterior: " + ex.Message);
        }
    }

    public static void RemoveStartupRegistration()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(SetupConstants.RunRegistryPath, true))
                key?.DeleteValue(SetupConstants.StartupRunValueName, false);
            RemoveStartupApproval();
            SetupLog.Write("Inicio automático de SunoSync quitado.");
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo quitar el inicio automático: " + ex.Message);
        }
    }

    private static void RemoveStartupApproval()
    {
        try
        {
            using (var approved = Registry.CurrentUser.OpenSubKey(SetupConstants.StartupApprovedRunPath, true))
                approved?.DeleteValue(SetupConstants.StartupRunValueName, false);
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo quitar la aprobación de inicio automático: " + ex.Message);
        }
    }

    private static string ExtractExecutablePath(string commandLine)
    {
        var text = (commandLine ?? "").Trim();
        if (text.StartsWith("\"", StringComparison.Ordinal))
        {
            var end = text.IndexOf('"', 1);
            if (end > 1) return text.Substring(1, end - 1);
            return "";
        }
        var space = text.IndexOf(' ');
        return space > 0 ? text.Substring(0, space) : text;
    }
}
