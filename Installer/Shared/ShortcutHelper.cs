using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SunoSync.Setup;

internal static class ShortcutHelper
{
    public static void CreateShortcuts(string installDir, bool createDesktopShortcut)
    {
        var exePath = Path.Combine(installDir, SetupConstants.AppExeName);
        var uninstallerPath = Path.Combine(installDir, SetupConstants.UninstallerExeName);

        var startMenuDir = SetupConstants.StartMenuFolderPath;
        Directory.CreateDirectory(startMenuDir);
        CreateShortcut(Path.Combine(startMenuDir, SetupConstants.AppShortcutName), exePath, "", installDir,
            SetupConstants.SupportDescription, exePath);
        CreateShortcut(Path.Combine(startMenuDir, SetupConstants.UninstallShortcutName), uninstallerPath, "", installDir,
            "Desinstalar " + SetupConstants.AppName, uninstallerPath);

        if (createDesktopShortcut)
        {
            CreateShortcut(SetupConstants.DesktopShortcutPath, exePath, "", installDir,
                SetupConstants.SupportDescription, exePath);
        }
        else if (File.Exists(SetupConstants.DesktopShortcutPath))
        {
            try { File.Delete(SetupConstants.DesktopShortcutPath); } catch { }
        }
    }

    public static void CreateShortcut(string shortcutPath, string targetPath, string arguments,
        string workingDirectory, string description, string iconPath)
    {
        var directory = Path.GetDirectoryName(shortcutPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) throw new SetupException("Windows no pudo crear los accesos directos (WScript.Shell no disponible).");
        object shell = null;
        object shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
            var shortcutType = shortcut.GetType();
            SetComProperty(shortcutType, shortcut, "TargetPath", targetPath);
            if (!string.IsNullOrEmpty(arguments)) SetComProperty(shortcutType, shortcut, "Arguments", arguments);
            SetComProperty(shortcutType, shortcut, "WorkingDirectory", workingDirectory);
            if (!string.IsNullOrEmpty(description)) SetComProperty(shortcutType, shortcut, "Description", description);
            if (!string.IsNullOrEmpty(iconPath)) SetComProperty(shortcutType, shortcut, "IconLocation", iconPath + ",0");
            shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }
        catch (SetupException) { throw; }
        catch (Exception ex)
        {
            throw new SetupException("No se pudo crear el acceso directo " + Path.GetFileName(shortcutPath) + ".", ex);
        }
        finally
        {
            ReleaseComObject(shortcut);
            ReleaseComObject(shell);
        }
    }

    private static void SetComProperty(Type type, object target, string name, object value)
    {
        type.InvokeMember(name, BindingFlags.SetProperty, null, target, new object[] { value });
    }

    private static void ReleaseComObject(object instance)
    {
        if (instance == null) return;
        try
        {
            if (Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance);
        }
        catch { }
    }

    public static string GetShortcutTarget(string shortcutPath)
    {
        if (!File.Exists(shortcutPath)) return "";
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return "";
        object shell = null;
        object shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
            var value = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string;
            return value ?? "";
        }
        catch
        {
            return "";
        }
        finally
        {
            ReleaseComObject(shortcut);
            ReleaseComObject(shell);
        }
    }

    public static bool IsShortcutTargetingDirectory(string shortcutPath, string directory)
    {
        if (!File.Exists(shortcutPath)) return false;
        var target = GetShortcutTarget(shortcutPath);
        return !string.IsNullOrEmpty(target) && WindowsIntegration.IsPathInsideDirectory(target, directory);
    }

    public static void RemoveShortcuts()
    {
        var startMenuDir = SetupConstants.StartMenuFolderPath;
        TryDeleteFile(Path.Combine(startMenuDir, SetupConstants.AppShortcutName));
        TryDeleteFile(Path.Combine(startMenuDir, SetupConstants.UninstallShortcutName));
        try
        {
            if (Directory.Exists(startMenuDir) && Directory.GetFileSystemEntries(startMenuDir).Length == 0)
                Directory.Delete(startMenuDir, false);
        }
        catch { }
        TryDeleteFile(SetupConstants.DesktopShortcutPath);
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { SetupLog.Write("No se pudo quitar " + path + ": " + ex.Message); }
    }
}
