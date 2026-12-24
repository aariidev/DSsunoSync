using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ArideevSunoPresence;

public sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 0x51A7;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint VkM = 0x4D;
    private readonly Window _window;
    private HwndSource? _source;
    private bool _registered;

    public event Action? Pressed;

    public GlobalHotkey(Window window) => _window = window;

    public void Register()
    {
        var helper = new WindowInteropHelper(_window);
        if (helper.Handle == IntPtr.Zero) helper.EnsureHandle();
        _source = HwndSource.FromHwnd(helper.Handle);
        _source?.AddHook(WndProc);
        _registered = RegisterHotKey(helper.Handle, HotkeyId, ModControl | ModShift, VkM);
    }

    public void Dispose()
    {
        var handle = new WindowInteropHelper(_window).Handle;
        if (_registered && handle != IntPtr.Zero) UnregisterHotKey(handle, HotkeyId);
        _source?.RemoveHook(WndProc);
        _registered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int wmHotkey = 0x0312;
        if (msg == wmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
