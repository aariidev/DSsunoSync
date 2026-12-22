using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SunoSync.Setup;

internal static class ShortcutHelper
{
    public static void CreatePackagedShortcuts(string packageFamilyName, bool createDesktopShortcut)
    {
        if (string.IsNullOrWhiteSpace(packageFamilyName))
            throw new SetupException("No se encontró el identificador de familia del paquete MSIX.");

        var uninstallerPath = SetupConstants.UninstallerHelperPath;
        var iconPath = File.Exists(SetupConstants.IconCachePath) ? SetupConstants.IconCachePath : "";
        CreateShortcut(
            SetupConstants.UninstallShortcutPath,
            uninstallerPath,
            "",
            Path.GetDirectoryName(uninstallerPath) ?? "",
            "Desinstalar " + SetupConstants.AppName,
            iconPath);

        if (createDesktopShortcut)
        {
            var explorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            var arguments = "shell:AppsFolder\\" + packageFamilyName + "!" + SetupConstants.MsixAppId;
            CreateShortcut(
                SetupConstants.DesktopShortcutPath,
                explorerPath,
                arguments,
                "",
                SetupConstants.SupportDescription,
                iconPath);
        }
        else
        {
            TryDeleteFile(SetupConstants.DesktopShortcutPath);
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
            SetComProperty(shortcutType, shortcut, "WorkingDirectory", workingDirectory ?? "");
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

    public static void RemoveShortcuts()
    {
        TryDeleteFile(SetupConstants.DesktopShortcutPath);
        TryDeleteFile(SetupConstants.UninstallShortcutPath);
        RemoveLegacyShortcuts();
    }

    public static void RemoveLegacyShortcuts()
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
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { SetupLog.Write("No se pudo quitar " + path + ": " + ex.Message); }
    }
}
