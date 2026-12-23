using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SunoSync.Setup;

internal sealed record SetupProgress(int Percent, string Message);

internal static class SetupOperations
{
    private const string LegacyManifestFileName = "sunosync-install-manifest.json";
    private const int MoveFileDelayUntilReboot = 4;

    public static void Install(SetupArguments options, IProgress<SetupProgress> progress = null)
    {
        var installed = WindowsIntegration.ReadInstalledInfo();
        if (installed.Packaged
            && installed.Version != null
            && WindowsIntegration.CompareVersions(installed.Version, WindowsIntegration.SetupVersion) > 0)
            throw new SetupException("Ya hay una versión más reciente instalada (" + installed.VersionText + ").");

        SetupLog.Write("Instalando " + SetupConstants.AppName + " " + SetupConstants.CurrentVersion + " como MSIX.");
        SetupLog.Write("Instalador en ejecución: " + SetupConstants.CurrentExecutablePath);
        Report(progress, 5, "Preparando la instalación…");
        SetupLog.Write("Cerrando SunoSync si sigue abierto…");
        if (!WindowsIntegration.CloseApplicationProcesses(800))
            throw new SetupException("No se pudo cerrar SunoSync. Cierra la aplicación e inténtalo de nuevo.");

        var temporaryDirectory = Path.Combine(Path.GetTempPath(), "SunoSync-Setup-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temporaryDirectory);
            SetupLog.Write("Directorio temporal: " + temporaryDirectory);
            Report(progress, 15, "Extrayendo el paquete MSIX firmado…");
            var packagePath = Path.Combine(temporaryDirectory, SetupConstants.MsixPackageTempName);
            ExtractResource(SetupConstants.MsixPackageResourceName, packagePath);
            SetupLog.Write("Paquete MSIX extraído en: " + packagePath);

            Report(progress, 30, "Verificando la firma de aarideev…");
            WindowsIntegration.VerifyMsixSignature(packagePath);

            if (!WindowsIntegration.HasMachinePublisherTrust())
                Report(progress, 45, "Solicitando permiso de administrador para confiar en la firma de aarideev…");
            WindowsIntegration.EnsureMachinePublisherTrust();
            SetupLog.Write("Confianza del certificado de aarideev confirmada.");

            Report(progress, 60, "Instalando el paquete MSIX en Windows…");
            SetupLog.Write("Instalando paquete MSIX desde: " + packagePath);
            WindowsIntegration.InstallMsixPackage(packagePath);
            var package = WindowsIntegration.ReadInstalledPackage()
                ?? throw new SetupException("Windows no confirmó la instalación del paquete MSIX.");
            SetupLog.Write("Paquete instalado: " + package.PackageFamilyName + " · v" + package.VersionText);
            if (!string.IsNullOrWhiteSpace(package.InstallLocation))
                SetupLog.Write("Ubicación de la aplicación: " + package.InstallLocation);

            Report(progress, 82, "Preparando accesos directos y el desinstalador…");
            WindowsIntegration.InstallUninstallerFiles();
            SetupLog.Write("Desinstalador preparado en: " + SetupConstants.UninstallerHelperPath);
            ShortcutHelper.RemoveLegacyShortcuts();
            var createDesktopShortcut = options.Silent
                ? File.Exists(SetupConstants.DesktopShortcutPath)
                : options.CreateDesktopShortcut;
            ShortcutHelper.CreatePackagedShortcuts(package.PackageFamilyName, createDesktopShortcut);
            SetupLog.Write("Accesos directos actualizados.");
            SetupLog.Write("Datos locales: " + SetupConstants.LocalDataDir);
            SetupLog.Write("Preferencias: " + SetupConstants.RoamingDataDir);

            WindowsIntegration.RemoveLegacyStartupRegistration();
            WindowsIntegration.RemoveLegacyRegistration();
            if (installed.ClassicRegistered)
                RemoveLegacyInstallation(installed.ClassicInstallDir);

            Report(progress, 100, "SunoSync está listo.");
            SetupLog.Write("Instalación MSIX completada: " + package.PackageFamilyName + " " + package.VersionText);

            if (options.Silent && !options.NoLaunch)
            {
                try
                {
                    SetupLog.Write("Abriendo SunoSync en primer plano…");
                    WindowsIntegration.LaunchPackagedApp(package.PackageFamilyName, background: false);
                }
                catch (Exception ex)
                {
                    SetupLog.Write("La aplicación se instaló, pero no se pudo iniciar: " + ex.Message);
                }
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(temporaryDirectory)) Directory.Delete(temporaryDirectory, recursive: true);
            }
            catch (Exception ex)
            {
                SetupLog.Write("No se pudo quitar el directorio temporal " + temporaryDirectory + ": " + ex.Message);
            }
        }
    }

    public static void Uninstall(SetupArguments options, IProgress<SetupProgress> progress = null)
    {
        var installed = WindowsIntegration.ReadInstalledInfo();
        SetupLog.Write("Desinstalando SunoSync.");
        Report(progress, 8, "Cerrando SunoSync…");
        if (!WindowsIntegration.CloseApplicationProcesses(800))
            throw new SetupException("No se pudo cerrar SunoSync. Ciérralo e inténtalo de nuevo.");

        Report(progress, 20, "Quitando el paquete MSIX…");
        WindowsIntegration.UninstallMsixPackage();

        Report(progress, 45, "Quitando accesos directos…");
        ShortcutHelper.RemoveShortcuts();
        WindowsIntegration.RemoveStartupRegistration();

        Report(progress, 58, "Limpiando registros de instalaciones anteriores…");
        WindowsIntegration.RemoveLegacyRegistration();
        if (installed.ClassicRegistered)
            RemoveLegacyInstallation(installed.ClassicInstallDir);

        Report(progress, 70, "Retirando la confianza del certificado…");
        WindowsIntegration.RemovePublisherTrust();
        WindowsIntegration.RemoveMachinePublisherTrust();

        Report(progress, 88, "Programando la limpieza final del desinstalador…");
        var currentExecutable = WindowsIntegration.NormalizeFile(SetupConstants.CurrentExecutablePath);
        var filesToRemove = new List<string>();
        if (Path.GetFileName(currentExecutable).Equals(SetupConstants.UninstallerExeName, StringComparison.OrdinalIgnoreCase))
            filesToRemove.Add(currentExecutable);
        filesToRemove.Add(WindowsIntegration.GetUninstallerHelperPath());
        filesToRemove.Add(WindowsIntegration.GetIconCachePath());

        var directoriesToRemove = new List<string>();
        if (options.RemoveUserData)
        {
            directoriesToRemove.Add(SetupConstants.LocalDataDir);
            directoriesToRemove.Add(SetupConstants.RoamingDataDir);
        }

        var cleanupFiles = filesToRemove
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Where(path => !string.Equals(path, currentExecutable, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var file in cleanupFiles) TryDeleteFile(file);

        var scheduledFiles = filesToRemove
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var scheduledDirectories = directoriesToRemove
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        ScheduleCleanupAfterExit(scheduledFiles, scheduledDirectories);

        Report(progress, 100, "SunoSync se ha desinstalado.");
        SetupLog.Write("Desinstalación completada.");
    }

    private static void ExtractResource(string resourceName, string destinationPath)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
        {
            if (stream == null)
                throw new SetupException("No se encontró el paquete MSIX integrado en el instalador.");
            using (var output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
                stream.CopyTo(output);
        }
    }

    private static void RemoveLegacyInstallation(string installDirectory)
    {
        if (string.IsNullOrWhiteSpace(installDirectory)) return;
        string directory;
        try { directory = WindowsIntegration.NormalizeDirectory(installDirectory); }
        catch (Exception ex)
        {
            SetupLog.Write("La carpeta de la instalación anterior no es válida: " + ex.Message);
            return;
        }

        if (!IsSafeLegacyDirectory(directory) || !Directory.Exists(directory)) return;

        SetupLog.Write("Quitando archivos de la instalación clásica en " + directory);
        var files = new HashSet<string>(ReadLegacyManifest(directory), StringComparer.OrdinalIgnoreCase);
        files.Add(SetupConstants.AppExeName);
        files.Add(SetupConstants.UninstallerExeName);
        files.Add(LegacyManifestFileName);
        var currentExecutable = WindowsIntegration.NormalizeFile(SetupConstants.CurrentExecutablePath);
        foreach (var relativePath in files)
        {
            var path = ResolveLegacyPath(directory, relativePath);
            if (path == null || string.Equals(path, currentExecutable, StringComparison.OrdinalIgnoreCase)) continue;
            TryDeleteFile(path);
        }
        TryDeleteFile(Path.Combine(directory, LegacyManifestFileName));
        RemoveLegacyUninstallerFiles(directory);
        RemoveEmptyDirectories(directory);
    }

    private static bool IsSafeLegacyDirectory(string directory)
    {
        try
        {
            var root = Path.GetPathRoot(directory);
            if (string.Equals(directory, root, StringComparison.OrdinalIgnoreCase)) return false;
            var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(windowsDirectory)
                && WindowsIntegration.IsPathInsideDirectory(directory, windowsDirectory))
                return false;
            if (WindowsIntegration.IsPathInsideDirectory(directory, SetupConstants.LocalDataDir)
                || WindowsIntegration.IsPathInsideDirectory(SetupConstants.LocalDataDir, directory))
                return false;
            if (WindowsIntegration.IsPathInsideDirectory(directory, SetupConstants.RoamingDataDir)
                || WindowsIntegration.IsPathInsideDirectory(SetupConstants.RoamingDataDir, directory))
                return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static List<string> ReadLegacyManifest(string installDirectory)
    {
        var path = Path.Combine(installDirectory, LegacyManifestFileName);
        try
        {
            if (!File.Exists(path)) return new List<string>();
            return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? new List<string>();
        }
        catch (Exception ex)
        {
            SetupLog.Write("El manifiesto de la instalación anterior no se pudo leer: " + ex.Message);
            return new List<string>();
        }
    }

    private static string ResolveLegacyPath(string installDirectory, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)) return null;
        try
        {
            if ((File.GetAttributes(installDirectory) & FileAttributes.ReparsePoint) != 0) return null;
            var fullPath = Path.GetFullPath(Path.Combine(installDirectory, relativePath));
            if (!WindowsIntegration.IsPathInsideDirectory(fullPath, installDirectory)
                || string.Equals(fullPath, installDirectory, StringComparison.OrdinalIgnoreCase))
                return null;

            var parent = Path.GetDirectoryName(fullPath);
            while (!string.IsNullOrEmpty(parent)
                   && WindowsIntegration.IsPathInsideDirectory(parent, installDirectory))
            {
                if (Directory.Exists(parent)
                    && (File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
                    return null;
                if (string.Equals(parent, installDirectory, StringComparison.OrdinalIgnoreCase)) break;
                parent = Path.GetDirectoryName(parent);
            }
            if (File.Exists(fullPath)
                && (File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
                return null;
            return fullPath;
        }
        catch
        {
            return null;
        }
    }

    private static void RemoveLegacyUninstallerFiles(string installDirectory)
    {
        try
        {
            foreach (var path in Directory.GetFiles(installDirectory, "unins*", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(path);
                if (Regex.IsMatch(name, @"^unins\d{3}\.(exe|dat|msg)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    TryDeleteFile(path);
            }
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudieron quitar algunos archivos del desinstalador heredado: " + ex.Message);
        }
    }

    private static void RemoveEmptyDirectories(string installDirectory)
    {
        try
        {
            RemoveEmptyDirectoriesRecursively(installDirectory);
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudieron quitar algunas carpetas vacías: " + ex.Message);
        }
    }

    private static void RemoveEmptyDirectoriesRecursively(string parentDirectory)
    {
        foreach (var directory in Directory.GetDirectories(parentDirectory))
        {
            try
            {
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) continue;
                RemoveEmptyDirectoriesRecursively(directory);
                Directory.Delete(directory, recursive: false);
            }
            catch { }
        }
        try { Directory.Delete(parentDirectory, recursive: false); } catch { }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo quitar " + path + ": " + ex.Message);
        }
    }

    private static void ScheduleCleanupAfterExit(IReadOnlyCollection<string> files, IReadOnlyCollection<string> directories)
    {
        if (files.Count == 0 && directories.Count == 0) return;
        var scriptPath = Path.Combine(Path.GetTempPath(), "SunoSync-Cleanup-" + Guid.NewGuid().ToString("N") + ".ps1");
        try
        {
            var lines = new List<string>
            {
                "$ErrorActionPreference = 'SilentlyContinue'",
                "$setupProcessId = " + Process.GetCurrentProcess().Id,
                "while (Get-Process -Id $setupProcessId -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 250 }",
                "Start-Sleep -Milliseconds 180"
            };
            foreach (var file in files)
                lines.Add("Remove-Item -LiteralPath " + PowerShellLiteral(file) + " -Force -ErrorAction SilentlyContinue");
            foreach (var directory in directories)
                lines.Add("Remove-Item -LiteralPath " + PowerShellLiteral(directory) + " -Recurse -Force -ErrorAction SilentlyContinue");
            lines.Add("Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue");
            File.WriteAllText(scriptPath, string.Join(Environment.NewLine, lines), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var powershellPath = Path.Combine(systemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            var startInfo = new ProcessStartInfo
            {
                FileName = powershellPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(scriptPath);
            if (Process.Start(startInfo) == null)
                throw new SetupException("No se pudo iniciar la limpieza final.");
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo iniciar la limpieza final: " + ex.Message);
            TryDeleteFile(scriptPath);
            var currentExecutable = WindowsIntegration.NormalizeFile(SetupConstants.CurrentExecutablePath);
            if (files.Any(path => string.Equals(path, currentExecutable, StringComparison.OrdinalIgnoreCase))
                && !MoveFileEx(currentExecutable, null, MoveFileDelayUntilReboot))
                SetupLog.Write("No se pudo programar la eliminación de " + currentExecutable
                    + ". Código de Windows: " + Marshal.GetLastWin32Error());
        }
    }

    private static string PowerShellLiteral(string value)
    {
        return "'" + (value ?? "").Replace("'", "''") + "'";
    }

    private static void Report(IProgress<SetupProgress> progress, int percent, string message)
    {
        SetupLog.Write(percent + "% · " + message);
        progress?.Report(new SetupProgress(percent, message));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "MoveFileExW")]
    private static extern bool MoveFileEx(string existingFileName, string newFileName, int flags);
}
