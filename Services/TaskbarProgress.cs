using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ArideevSunoPresence;

public sealed class TaskbarProgress
{
    private readonly Window _window;
    private ITaskbarList3? _taskbar;
    private HwndSource? _source;
    private bool _buttonsAdded;

    public event Action? OpenSunoRequested;
    public event Action? CopyRequested;
    public event Action? MiniPlayerRequested;

    public TaskbarProgress(Window window) => _window = window;

    public void Attach()
    {
        var handle = new WindowInteropHelper(_window).EnsureHandle();
        _source = HwndSource.FromHwnd(handle);
        _source?.AddHook(WndProc);
        try
        {
            _taskbar = (ITaskbarList3)new TaskbarList();
            _taskbar.HrInit();
        }
        catch
        {
            _taskbar = null;
        }
    }

    public void Update(double progress, bool hasTrack, bool paused)
    {
        if (_taskbar is null) return;
        var handle = new WindowInteropHelper(_window).Handle;
        if (handle == IntPtr.Zero) return;
        try
        {
            if (!hasTrack)
            {
                _taskbar.SetProgressState(handle, TaskbarProgressState.NoProgress);
                _taskbar.SetOverlayIcon(handle, IntPtr.Zero, null);
                return;
            }

            _taskbar.SetProgressState(handle, paused ? TaskbarProgressState.Paused : TaskbarProgressState.Normal);
            _taskbar.SetProgressValue(handle, (ulong)Math.Clamp(progress, 0, 100), 100);
            EnsureButtons(handle);
        }
        catch
        {
        }
    }

    private void EnsureButtons(IntPtr handle)
    {
        if (_buttonsAdded || _taskbar is null) return;
        var icon = LoadAppIcon();
        var buttons = new[]
        {
            Button(1, icon, "Abrir en Suno"),
            Button(2, icon, "Copiar canción"),
            Button(3, icon, "Mini reproductor")
        };
        _taskbar.ThumbBarAddButtons(handle, (uint)buttons.Length, buttons);
        _buttonsAdded = true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int wmCommand = 0x0111;
        const int thumbClicked = 0x1800;
        if (msg != wmCommand) return IntPtr.Zero;
        var notification = (wParam.ToInt32() >> 16) & 0xFFFF;
        if (notification != thumbClicked) return IntPtr.Zero;
        var id = wParam.ToInt32() & 0xFFFF;
        handled = true;
        if (id == 1) OpenSunoRequested?.Invoke();
        else if (id == 2) CopyRequested?.Invoke();
        else if (id == 3) MiniPlayerRequested?.Invoke();
        return IntPtr.Zero;
    }

    private static ThumbButton Button(uint id, IntPtr icon, string tip) => new()
    {
        dwMask = 0x1 | 0x2 | 0x4,
        iId = id,
        hIcon = icon,
        szTip = tip,
        dwFlags = 0
    };

    private IntPtr LoadAppIcon()
    {
        try
        {
            var path = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(path)) return IntPtr.Zero;
            return ExtractIcon(IntPtr.Zero, path, 0);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ExtractIcon(IntPtr hInst, string lpszExeFileName, int nIconIndex);

    private enum TaskbarProgressState
    {
        NoProgress = 0,
        Indeterminate = 1,
        Normal = 2,
        Error = 4,
        Paused = 8
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ThumbButton
    {
        public uint dwMask;
        public uint iId;
        public uint iBitmap;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szTip;
        public uint dwFlags;
    }

    [ComImport]
    [Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);
        void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
        void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
        void SetProgressState(IntPtr hwnd, TaskbarProgressState state);
        void RegisterTab(IntPtr hwndTab, IntPtr hwndMDI);
        void UnregisterTab(IntPtr hwndTab);
        void SetTabOrder(IntPtr hwndTab, IntPtr hwndInsertBefore);
        void SetTabActive(IntPtr hwndTab, IntPtr hwndMDI, uint reserved);
        void ThumbBarAddButtons(IntPtr hwnd, uint count, [MarshalAs(UnmanagedType.LPArray)] ThumbButton[] buttons);
        void ThumbBarUpdateButtons(IntPtr hwnd, uint count, [MarshalAs(UnmanagedType.LPArray)] ThumbButton[] buttons);
        void ThumbBarSetImageList(IntPtr hwnd, IntPtr himl);
        void SetOverlayIcon(IntPtr hwnd, IntPtr icon, [MarshalAs(UnmanagedType.LPWStr)] string? description);
        void SetThumbnailTooltip(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string tip);
        void SetThumbnailClip(IntPtr hwnd, IntPtr clip);
    }

    [ComImport]
    [Guid("56fdf344-fd6d-11d0-958a-006097c9a090")]
    [ClassInterface(ClassInterfaceType.None)]
    private class TaskbarList
    {
    }
}
