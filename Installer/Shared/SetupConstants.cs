using System;
using System.IO;
using System.Reflection;

namespace SunoSync.Setup;

/// <summary>Constantes y rutas compartidas por el instalador y el desinstalador.</summary>
internal static class SetupConstants
{
    public const string AppName = "SunoSync by aarideev";
    public const string AppShortName = "SunoSync";
    public const string Publisher = "aarideev";
    public const string AppExeName = "SunoSync.exe";
    public const string UninstallerExeName = "Uninstall.exe";
    public const string UninstallerProcessName = "SunoSyncUninstaller";
    public const string AppProcessName = "SunoSync";
    public const string LegacyAppProcessName = "ArideevSunoPresence";
    public const string ProjectUrl = "https://github.com/aariidev/DSsunoSync";
    public const string SupportDescription = "Sincroniza tu estado de Suno con Discord";
    public const string BackgroundArgument = "--background";

    public const string StartupRunValueName = "Arideev Suno Presence";
    public const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string StartupApprovedRunPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public const string UninstallRegistryRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    public const string NewUninstallKeyName = UninstallRegistryRoot + @"\ArideevSunoSync";
    public const string LegacyUninstallKeyName = UninstallRegistryRoot + @"\{A2E3149B-DB2A-4B5A-A30E-0A2D3E0E0200}_is1";

    public const string StartMenuFolderName = "SunoSync by aarideev";
    public const string AppShortcutName = "SunoSync by aarideev.lnk";
    public const string UninstallShortcutName = "Desinstalar SunoSync by aarideev.lnk";
    public const string DesktopShortcutName = "SunoSync by aarideev.lnk";

    public const string UninstallerResourceName = "uninstaller.exe";
    public const string SigningCertificateResourceName = "signing.cer";
    public const string AppIconResourceName = "app.ico";
    public const string MsixPackageResourceName = "package.msix";
    public const string MsixPackageName = "Arideev.SunoSync";
    public const string MsixAppId = "SunoSync";
    public const string MsixExecutionAlias = "ArideevSunoSync.exe";
    public const string MsixPackageTempName = "SunoSync.msix";
    public const string AppIconFileName = "Arideev.ico";

    public static string CurrentVersion { get; } = ResolveVersion();

    /// <summary>Carpeta de la instalación clásica; solo se usa para migrarla y limpiarla.</summary>
    public static string DefaultLegacyInstallDir
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "Arideev", "Suno Presence");
        }
    }

    public static string LocalDataDir
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Arideev", "SunoPresence");
        }
    }

    public static string RoamingDataDir
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arideev", "SunoPresence");
        }
    }

    public static string UpdatesCacheDir
    {
        get { return Path.Combine(LocalDataDir, "Updates"); }
    }

    public static string LogFilePath
    {
        get { return Path.Combine(LocalDataDir, "Logs", "setup.log"); }
    }

    public static string UninstallerHelperPath
    {
        get { return Path.Combine(LocalDataDir, UninstallerExeName); }
    }

    public static string IconCachePath
    {
        get { return Path.Combine(LocalDataDir, AppIconFileName); }
    }

    public static string StartMenuFolderPath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), StartMenuFolderName); }
    }

    public static string UninstallShortcutPath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), UninstallShortcutName); }
    }

    public static string DesktopShortcutPath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), DesktopShortcutName); }
    }

    public static string CurrentExecutablePath
    {
        get
        {
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
                return process.MainModule?.FileName
                    ?? throw new InvalidOperationException("Windows no pudo determinar la ruta del instalador.");
        }
    }

    private static string ResolveVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        if (version == null) return "0.0.0";
        return version.Major + "." + version.Minor + "." + Math.Max(0, version.Build);
    }
}
