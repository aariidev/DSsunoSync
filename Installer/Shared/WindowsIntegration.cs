using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using Microsoft.Win32;

namespace SunoSync.Setup;

internal sealed class InstalledAppInfo
{
    public bool Registered { get; set; }
    public bool LegacyRegistered { get; set; }
    public string VersionText { get; set; } = "";
    public Version Version { get; set; }
    public string InstallDir { get; set; } = "";
    public bool IsLegacy { get; set; }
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
        var prefix = dir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? dir : dir + Path.DirectorySeparatorChar;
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

    public static InstalledAppInfo ReadInstalledInfo()
    {
        var info = new InstalledAppInfo();
        var current = ReadUninstallKey(SetupConstants.NewUninstallKeyName);
        var legacy = ReadUninstallKey(SetupConstants.LegacyUninstallKeyName);
        info.LegacyRegistered = legacy.Registered;
        if (current.Registered)
        {
            info.Registered = true;
            info.VersionText = current.VersionText;
            info.InstallDir = current.InstallDir;
            info.IsLegacy = false;
        }
        else if (legacy.Registered)
        {
            info.Registered = true;
            info.VersionText = legacy.VersionText;
            info.InstallDir = legacy.InstallDir;
            info.IsLegacy = true;
        }
        info.Version = ParseVersion(info.VersionText);
        if (string.IsNullOrWhiteSpace(info.InstallDir)) info.InstallDir = SetupConstants.DefaultInstallDir;
        try { info.InstallDir = NormalizeDirectory(info.InstallDir); }
        catch { info.InstallDir = SetupConstants.DefaultInstallDir; }
        return info;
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
                if (string.IsNullOrWhiteSpace(location)) location = SetupConstants.DefaultInstallDir;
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

    public static List<Process> FindAppProcesses(string installDir)
    {
        var result = new List<Process>();
        var candidates = new List<Process>();
        foreach (var processName in new[] { SetupConstants.AppProcessName, SetupConstants.LegacyAppProcessName })
        {
            try { candidates.AddRange(Process.GetProcessesByName(processName)); }
            catch { }
        }
        foreach (var process in candidates)
        {
            var keep = false;
            try
            {
                var path = process.MainModule != null ? process.MainModule.FileName : null;
                keep = !string.IsNullOrEmpty(path) && IsPathInsideDirectory(path, installDir);
            }
            catch
            {
                keep = false;
            }
            if (keep) result.Add(process);
            else process.Dispose();
        }
        return result;
    }

    public static bool IsAppRunning(string installDir)
    {
        using (var list = new ProcessList(FindAppProcesses(installDir)))
        {
            return list.Items.Count > 0;
        }
    }

    public static bool CloseAppProcesses(string installDir, int waitBeforeKillMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(0, waitBeforeKillMs));
        while (DateTime.UtcNow < deadline)
        {
            if (!IsAppRunning(installDir)) return true;
            Thread.Sleep(120);
        }

        using (var running = new ProcessList(FindAppProcesses(installDir)))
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
            if (!IsAppRunning(installDir)) return true;
            Thread.Sleep(100);
        }
        return !IsAppRunning(installDir);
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

    public static void LaunchApp(string installDir, bool background)
    {
        var exePath = Path.Combine(installDir, SetupConstants.AppExeName);
        if (!File.Exists(exePath)) throw new SetupException("No se encontró " + SetupConstants.AppExeName + " en la carpeta de instalación.");
        var startInfo = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = background ? SetupConstants.BackgroundArgument : "",
            WorkingDirectory = installDir,
            UseShellExecute = true
        };
        Process.Start(startInfo);
    }

    public static void InstallPublisherTrust()
    {
        try
        {
            using (var certificate = LoadSigningCertificate())
            {
                if (certificate == null)
                {
                    SetupLog.Write("No se encontró el certificado de firma integrado; se omite la confianza del publicador.");
                    return;
                }

                EnsureCertificateInStore(certificate, StoreName.Root);
                EnsureCertificateInStore(certificate, StoreName.TrustedPublisher);
                SetupLog.Write("Certificado de firma aarideev agregado a Root y TrustedPublisher del usuario actual.");
            }
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo registrar la confianza del certificado de firma: " + ex.Message);
        }
    }

    public static void RemovePublisherTrust()
    {
        try
        {
            using (var certificate = LoadSigningCertificate())
            {
                if (certificate == null) return;
                RemoveCertificateFromStore(certificate.Thumbprint, StoreName.Root);
                RemoveCertificateFromStore(certificate.Thumbprint, StoreName.TrustedPublisher);
                SetupLog.Write("Certificado de firma aarideev quitado de Root y TrustedPublisher del usuario actual.");
            }
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo quitar la confianza del certificado de firma: " + ex.Message);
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

    private static void EnsureCertificateInStore(X509Certificate2 certificate, StoreName storeName)
    {
        using (var store = new X509Store(storeName, StoreLocation.CurrentUser))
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

    private static void RemoveCertificateFromStore(string thumbprint, StoreName storeName)
    {
        using (var store = new X509Store(storeName, StoreLocation.CurrentUser))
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

    public static void RegisterApplication(string installDir, long estimatedSizeBytes)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(SetupConstants.NewUninstallKeyName))
            {
                if (key == null) throw new SetupException("No se pudo crear el registro de desinstalación.");
                var exePath = Path.Combine(installDir, SetupConstants.AppExeName);
                var uninstallerPath = Path.Combine(installDir, SetupConstants.UninstallerExeName);
                key.SetValue("DisplayName", SetupConstants.AppName, RegistryValueKind.String);
                key.SetValue("DisplayVersion", SetupConstants.CurrentVersion, RegistryValueKind.String);
                key.SetValue("Publisher", SetupConstants.Publisher, RegistryValueKind.String);
                key.SetValue("DisplayIcon", exePath, RegistryValueKind.String);
                key.SetValue("InstallLocation", installDir + Path.DirectorySeparatorChar, RegistryValueKind.String);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                key.SetValue("UninstallString", "\"" + uninstallerPath + "\"", RegistryValueKind.String);
                key.SetValue("QuietUninstallString", "\"" + uninstallerPath + "\" /SILENT", RegistryValueKind.String);
                key.SetValue("URLInfoAbout", SetupConstants.ProjectUrl, RegistryValueKind.String);
                key.SetValue("URLUpdateInfo", SetupConstants.ProjectUrl + "/releases", RegistryValueKind.String);
                key.SetValue("HelpLink", SetupConstants.ProjectUrl, RegistryValueKind.String);
                key.SetValue("Comments", SetupConstants.SupportDescription, RegistryValueKind.String);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                var sizeKb = (int)Math.Min(int.MaxValue, Math.Max(0, estimatedSizeBytes / 1024));
                key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
            }
        }
        catch (SetupException) { throw; }
        catch (Exception ex)
        {
            throw new SetupException("No se pudo escribir el registro de desinstalación de SunoSync.", ex);
        }
    }

    public static void RemoveLegacyRegistration()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(SetupConstants.LegacyUninstallKeyName, false); }
        catch (Exception ex) { SetupLog.Write("No se pudo quitar el registro heredado: " + ex.Message); }
    }

    public static void UnregisterApplication()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(SetupConstants.NewUninstallKeyName, false); }
        catch (Exception ex) { SetupLog.Write("No se pudo quitar el registro de desinstalación: " + ex.Message); }
        RemoveLegacyRegistration();
    }

    public static void RemoveStartupRegistration(string installDir)
    {
        try
        {
            var removed = false;
            using (var key = Registry.CurrentUser.OpenSubKey(SetupConstants.RunRegistryPath, true))
            {
                if (key == null) return;
                var value = key.GetValue(SetupConstants.StartupRunValueName) as string;
                if (string.IsNullOrWhiteSpace(value))
                {
                    removed = true;
                }
                else
                {
                    var path = ExtractExecutablePath(value);
                    if (!string.IsNullOrEmpty(path) && IsPathInsideDirectory(path, installDir))
                    {
                        key.DeleteValue(SetupConstants.StartupRunValueName, false);
                        removed = true;
                    }
                }
            }
            if (removed) RemoveStartupApproval();
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo quitar el inicio automático: " + ex.Message);
        }
    }

    private static void RemoveStartupApproval()
    {
        using (var approved = Registry.CurrentUser.OpenSubKey(SetupConstants.StartupApprovedRunPath, true))
        {
            if (approved == null) return;
            approved.DeleteValue(SetupConstants.StartupRunValueName, false);
        }
    }

    private static string ExtractExecutablePath(string commandLine)
    {
        var text = commandLine.Trim();
        if (text.StartsWith("\"", StringComparison.Ordinal))
        {
            var end = text.IndexOf('"', 1);
            if (end > 1) return text.Substring(1, end - 1);
            return "";
        }
        var space = text.IndexOf(' ');
        return space > 0 ? text.Substring(0, space) : text;
    }

    public static void OpenFolder(string path)
    {
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
    }
}
