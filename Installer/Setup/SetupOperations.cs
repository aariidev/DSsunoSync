using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SunoSync.Setup;

internal sealed record SetupProgress(int Percent, string Message);

internal static class SetupOperations
{
    private const string ManifestFileName = "sunosync-install-manifest.json";
    private const int MoveFileDelayUntilReboot = 4;

    public static void Install(SetupArguments options, IProgress<SetupProgress> progress = null)
    {
        var installed = WindowsIntegration.ReadInstalledInfo();
        var selectedDirectory = string.IsNullOrWhiteSpace(options.InstallDirectory)
            ? installed.Registered ? installed.InstallDir : SetupConstants.DefaultInstallDir
            : options.InstallDirectory;
        var installDirectory = WindowsIntegration.NormalizeDirectory(selectedDirectory);
        ValidateInstallDirectory(installDirectory);
        if (installed.Registered
            && !string.Equals(installDirectory, installed.InstallDir, StringComparison.OrdinalIgnoreCase))
            throw new SetupException("Para actualizar una instalación existente, conserva su carpeta actual.");

        if (installed.Version != null
            && WindowsIntegration.CompareVersions(installed.Version, WindowsIntegration.SetupVersion) > 0)
            throw new SetupException("Ya hay una versión más reciente instalada (" + installed.VersionText + ").");

        SetupLog.Write("Instalando " + SetupConstants.AppName + " " + SetupConstants.CurrentVersion + " en " + installDirectory);
        Report(progress, 5, "Preparando la instalación…");
        if (!WindowsIntegration.CloseAppProcesses(installDirectory, 800))
            throw new SetupException("No se pudo cerrar SunoSync. Cierra la aplicación e inténtalo de nuevo.");

        var temporaryDirectory = Path.Combine(Path.GetTempPath(), "SunoSync-Setup-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temporaryDirectory);
            Report(progress, 15, "Verificando los archivos de SunoSync…");
            ExtractPayload(temporaryDirectory);

            var payloadFiles = Directory.GetFiles(temporaryDirectory, "*", SearchOption.AllDirectories);
            if (payloadFiles.Length == 0
                || !File.Exists(Path.Combine(temporaryDirectory, SetupConstants.AppExeName)))
                throw new SetupException("El paquete de instalación está vacío.");

            Directory.CreateDirectory(installDirectory);
            var previousFiles = ReadManifest(installDirectory);
            var installedFiles = new List<string>(payloadFiles.Length + 1);
            for (var index = 0; index < payloadFiles.Length; index++)
            {
                var source = payloadFiles[index];
                var relativePath = Path.GetRelativePath(temporaryDirectory, source);
                var destination = ResolveInstalledPath(installDirectory, relativePath);
                if (destination == null)
                    throw new InvalidDataException("El paquete contiene una ruta de archivo no válida.");

                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(source, destination, overwrite: true);
                installedFiles.Add(relativePath);
                var percent = 25 + (int)((index + 1) * 55.0 / payloadFiles.Length);
                Report(progress, percent, "Instalando archivos…");
            }

            var uninstallerPath = Path.Combine(installDirectory, SetupConstants.UninstallerExeName);
            using (var uninstallerStream = Assembly.GetExecutingAssembly().GetManifestResourceStream(SetupConstants.UninstallerResourceName))
            {
                if (uninstallerStream == null)
                    throw new SetupException("No se encontró el desinstalador integrado en el paquete.");
                using (var output = new FileStream(uninstallerPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    uninstallerStream.CopyTo(output);
            }
            installedFiles.Add(SetupConstants.UninstallerExeName);

            var currentFiles = new HashSet<string>(installedFiles, StringComparer.OrdinalIgnoreCase);
            foreach (var oldFile in previousFiles)
            {
                if (currentFiles.Contains(oldFile)) continue;
                var stalePath = ResolveInstalledPath(installDirectory, oldFile);
                if (stalePath != null) TryDeleteFile(stalePath);
            }

            File.WriteAllText(
                Path.Combine(installDirectory, ManifestFileName),
                JsonSerializer.Serialize(installedFiles));
            var estimatedSize = installedFiles
                .Select(path => ResolveInstalledPath(installDirectory, path))
                .Where(path => path != null && File.Exists(path))
                .Sum(path => new FileInfo(path).Length);

            Report(progress, 90, "Creando accesos directos…");
            ShortcutHelper.CreateShortcuts(installDirectory, options.CreateDesktopShortcut);
            WindowsIntegration.InstallPublisherTrust();
            WindowsIntegration.RegisterApplication(installDirectory, estimatedSize);
            if (installed.IsLegacy) RemoveLegacyUninstallerFiles(installDirectory);
            WindowsIntegration.RemoveLegacyRegistration();
            Report(progress, 100, "SunoSync está listo.");
            SetupLog.Write("Instalación completada.");

            if (options.Silent && !options.NoLaunch)
            {
                try
                {
                    WindowsIntegration.LaunchApp(installDirectory, background: !options.AfterUpdate);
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
        var installDirectory = !string.IsNullOrWhiteSpace(options.InstallDirectory)
            ? WindowsIntegration.NormalizeDirectory(options.InstallDirectory)
            : installed.Registered
                ? installed.InstallDir
                : Path.GetDirectoryName(SetupConstants.CurrentExecutablePath);
        if (string.IsNullOrWhiteSpace(installDirectory) || !Directory.Exists(installDirectory))
            throw new SetupException("No se encontró la carpeta de instalación de SunoSync.");
        installDirectory = WindowsIntegration.NormalizeDirectory(installDirectory);
        ValidateInstallDirectory(installDirectory);

        SetupLog.Write("Desinstalando SunoSync desde " + installDirectory);
        Report(progress, 10, "Cerrando SunoSync…");
        if (!WindowsIntegration.CloseAppProcesses(installDirectory, 800))
            throw new SetupException("No se pudo cerrar SunoSync. Ciérralo e inténtalo de nuevo.");

        WindowsIntegration.RemoveStartupRegistration(installDirectory);
        ShortcutHelper.RemoveShortcuts();
        Report(progress, 35, "Quitando los archivos de la aplicación…");

        var manifestPath = Path.Combine(installDirectory, ManifestFileName);
        var installedFiles = ReadManifest(installDirectory);
        if (installedFiles.Count == 0)
        {
            installedFiles.Add(SetupConstants.AppExeName);
            installedFiles.Add(SetupConstants.UninstallerExeName);
        }

        foreach (var relativePath in installedFiles)
        {
            var filePath = ResolveInstalledPath(installDirectory, relativePath);
            if (filePath == null) continue;
            if (string.Equals(filePath, SetupConstants.CurrentExecutablePath, StringComparison.OrdinalIgnoreCase))
                ScheduleUninstallerCleanup(filePath, installDirectory);
            else
                TryDeleteFile(filePath);
        }
        TryDeleteFile(manifestPath);
        WindowsIntegration.UnregisterApplication();
        WindowsIntegration.RemovePublisherTrust();

        RemoveEmptyDirectories(installDirectory);
        SetupLog.Write("Desinstalación completada.");
        if (options.RemoveUserData)
        {
            TryDeleteDirectory(SetupConstants.LocalDataDir);
            TryDeleteDirectory(SetupConstants.RoamingDataDir);
        }
        Report(progress, 100, "SunoSync se ha desinstalado.");
    }

    private static void ExtractPayload(string destinationDirectory)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(SetupConstants.PayloadResourceName))
        {
            if (stream == null) throw new SetupException("No se encontró el paquete de archivos integrado en el instalador.");
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var root = Path.GetFullPath(destinationDirectory);
                var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                    ? root
                    : root + Path.DirectorySeparatorChar;
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.FullName)) continue;
                    var targetPath = Path.GetFullPath(Path.Combine(root, entry.FullName));
                    if (!targetPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("El paquete contiene una ruta de extracción no válida.");

                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal)
                        || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(targetPath);
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
                    using (var input = entry.Open())
                    using (var output = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        input.CopyTo(output);
                }
            }
        }
    }

    private static List<string> ReadManifest(string installDirectory)
    {
        var path = Path.Combine(installDirectory, ManifestFileName);
        try
        {
            if (!File.Exists(path)) return new List<string>();
            return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? new List<string>();
        }
        catch (Exception ex)
        {
            SetupLog.Write("El manifiesto de instalación no se pudo leer: " + ex.Message);
            return new List<string>();
        }
    }

    private static string ResolveInstalledPath(string installDirectory, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)) return null;
        try
        {
            if (Directory.Exists(installDirectory)
                && (File.GetAttributes(installDirectory) & FileAttributes.ReparsePoint) != 0)
                return null;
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

    private static void ValidateInstallDirectory(string installDirectory)
    {
        var root = Path.GetPathRoot(installDirectory);
        if (string.Equals(installDirectory, root, StringComparison.OrdinalIgnoreCase))
            throw new SetupException("Selecciona una carpeta, no la raíz de la unidad.");
        if (File.Exists(installDirectory))
            throw new SetupException("La ubicación elegida corresponde a un archivo, no a una carpeta.");

        var localData = WindowsIntegration.NormalizeDirectory(SetupConstants.LocalDataDir);
        if (WindowsIntegration.IsPathInsideDirectory(installDirectory, localData)
            || WindowsIntegration.IsPathInsideDirectory(localData, installDirectory))
            throw new SetupException("La carpeta de instalación no puede coincidir con la carpeta de datos personales de SunoSync.");

        var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windowsDirectory)
            && WindowsIntegration.IsPathInsideDirectory(installDirectory, windowsDirectory))
            throw new SetupException("No se puede instalar SunoSync dentro de la carpeta de Windows.");
    }

    private static void RemoveEmptyDirectories(string installDirectory)
    {
        try
        {
            RemoveEmptyDirectoriesRecursively(installDirectory);
            try { Directory.Delete(installDirectory, recursive: false); }
            catch { }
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

    private static void ScheduleUninstallerCleanup(string executablePath, string installDirectory)
    {
        var scriptPath = Path.Combine(Path.GetTempPath(), "SunoSync-Cleanup-" + Guid.NewGuid().ToString("N") + ".ps1");
        try
        {
            var script = string.Join(Environment.NewLine,
                "$setupProcessId = " + Process.GetCurrentProcess().Id,
                "while (Get-Process -Id $setupProcessId -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 400 }",
                "$executablePath = " + PowerShellLiteral(executablePath),
                "$installDirectory = " + PowerShellLiteral(installDirectory),
                "Remove-Item -LiteralPath $executablePath -Force -ErrorAction SilentlyContinue",
                "if (Test-Path -LiteralPath $installDirectory -PathType Container) {",
                "    $remainingItems = Get-ChildItem -LiteralPath $installDirectory -Force -ErrorAction SilentlyContinue",
                "    if (-not $remainingItems) { Remove-Item -LiteralPath $installDirectory -Force -ErrorAction SilentlyContinue }",
                "}",
                "Start-Sleep -Milliseconds 300",
                "Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue");
            File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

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
                throw new SetupException("No se pudo iniciar la limpieza final del desinstalador.");
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo iniciar la limpieza final del desinstalador: " + ex.Message);
            TryDeleteFile(scriptPath);
            if (!MoveFileEx(executablePath, null, MoveFileDelayUntilReboot))
                SetupLog.Write("No se pudo programar la eliminación de " + executablePath + ". Código de Windows: " + Marshal.GetLastWin32Error());
        }
    }

    private static string PowerShellLiteral(string value)
    {
        return "'" + value.Replace("'", "''") + "'";
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception ex)
        {
            SetupLog.Write("No se pudo quitar la carpeta de datos " + path + ": " + ex.Message);
        }
    }

    private static void Report(IProgress<SetupProgress> progress, int percent, string message)
    {
        progress?.Report(new SetupProgress(percent, message));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "MoveFileExW")]
    private static extern bool MoveFileEx(string existingFileName, string newFileName, int flags);
}