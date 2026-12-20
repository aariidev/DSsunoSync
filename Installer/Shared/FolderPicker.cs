using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SunoSync.Setup;

/// <summary>Selector de carpetas moderno (IFileOpenDialog) con reserva WinForms.</summary>
internal static class FolderPicker
{
    private const uint FosNoChangeDir = 0x00000008;
    private const uint FosPickFolders = 0x00000020;
    private const uint FosForceFileSystem = 0x00000040;
    private const uint FosPathMustExist = 0x00000800;
    private const uint SigdnFileSysPath = 0x80058000;

    public static string PickFolder(Window owner, string initialPath)
    {
        try
        {
            return PickWithShell(owner, initialPath);
        }
        catch (Exception ex)
        {
            SetupLog.Write("Selector moderno no disponible: " + ex.Message);
            return PickWithWinForms(owner, initialPath);
        }
    }

    private static string PickWithShell(Window owner, string initialPath)
    {
        var dialogGuid = new Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7");
        var dialogIid = typeof(IFileDialog).GUID;
        IFileDialog dialog = null;
        IShellItem startFolder = null;
        IShellItem resultItem = null;
        try
        {
            var hr = CoCreateInstance(ref dialogGuid, IntPtr.Zero, 1, ref dialogIid, out dialog);
            if (hr != 0 || dialog == null) Marshal.ThrowExceptionForHR(hr);

            uint options;
            dialog.GetOptions(out options);
            options |= FosPickFolders | FosForceFileSystem | FosPathMustExist | FosNoChangeDir;
            dialog.SetOptions(options);
            dialog.SetTitle("Selecciona la carpeta de instalación");
            dialog.SetOkButtonLabel("Seleccionar carpeta");

            var folder = FindExistingFolder(initialPath);
            if (!string.IsNullOrEmpty(folder))
            {
                try
                {
                    var shellItemIid = typeof(IShellItem).GUID;
                    SHCreateItemFromParsingName(folder, IntPtr.Zero, ref shellItemIid, out startFolder);
                    if (startFolder != null) dialog.SetFolder(startFolder);
                }
                catch
                {
                    // Si la carpeta inicial no se puede usar, el selector abre su ubicación por defecto.
                }
            }

            var ownerHandle = new WindowInteropHelper(owner).Handle;
            var showResult = dialog.Show(ownerHandle);
            if (showResult != 0) return null;

            dialog.GetResult(out resultItem);
            if (resultItem == null) return null;
            string path;
            resultItem.GetDisplayName(SigdnFileSysPath, out path);
            return path;
        }
        finally
        {
            Release(resultItem);
            Release(startFolder);
            Release(dialog);
        }
    }

    private static string PickWithWinForms(Window owner, string initialPath)
    {
        using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
        {
            dialog.Description = "Selecciona la carpeta de instalación";
            dialog.ShowNewFolderButton = true;
            var folder = FindExistingFolder(initialPath);
            if (!string.IsNullOrEmpty(folder)) dialog.SelectedPath = folder;
            var result = dialog.ShowDialog(new WinFormsOwner(owner));
            return result == System.Windows.Forms.DialogResult.OK ? dialog.SelectedPath : null;
        }
    }

    private static string FindExistingFolder(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            var current = path.Trim().Trim('"');
            while (!string.IsNullOrEmpty(current) && !Directory.Exists(current))
            {
                var parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent) || parent == current) return null;
                current = parent;
            }
            return Directory.Exists(current) ? current : null;
        }
        catch
        {
            return null;
        }
    }

    private sealed class WinFormsOwner : System.Windows.Forms.IWin32Window
    {
        private readonly IntPtr _handle;
        public WinFormsOwner(Window window) { _handle = new WindowInteropHelper(window).Handle; }
        public IntPtr Handle { get { return _handle; } }
    }

    private static void Release(object instance)
    {
        if (instance == null) return;
        try
        {
            if (Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance);
        }
        catch { }
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext,
        ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IFileDialog ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem ppv);

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr parent);
        void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
        void SetFileTypeIndex(uint iFileType);
        void GetFileTypeIndex(out uint piFileType);
        uint Advise(IntPtr pfde, out uint pdwCookie);
        void Unadvise(uint dwCookie);
        void SetOptions(uint fos);
        void GetOptions(out uint pfos);
        void SetDefaultFolder(IShellItem psi);
        void SetFolder(IShellItem psi);
        void GetFolder(out IShellItem ppsi);
        void GetCurrentSelection(out IShellItem ppsi);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
        void GetResult(out IShellItem ppsi);
        void AddPlace(IShellItem psi, int fdap);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
        void Close(int hr);
        void SetClientGuid(ref Guid guid);
        void ClearClientData();
        void SetFilter(IntPtr pFilter);
    }
}
