using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DualScreen.UI;

/// <summary>
/// A message-only window that registers the secret reveal hotkey (Ctrl+Alt+Shift+D) so the app can be brought
/// back while hidden. It has no visible surface and never appears anywhere.
/// </summary>
public sealed class HotkeyWindow : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
    private const uint VK_D = 0x44;
    private const int Id = 0xD5;

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HwndSource _src;
    private readonly Action _onPressed;

    public HotkeyWindow(Action onPressed)
    {
        _onPressed = onPressed;
        _src = new HwndSource(new HwndSourceParameters("DualScreen.Hotkey")
        {
            Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) /* HWND_MESSAGE */,
        });
        _src.AddHook(Hook);
        try { RegisterHotKey(_src.Handle, Id, MOD_CONTROL | MOD_ALT | MOD_SHIFT | MOD_NOREPEAT, VK_D); }
        catch { /* another app may hold it; re-running the exe still reveals */ }
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == Id) { handled = true; _onPressed(); }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        try { UnregisterHotKey(_src.Handle, Id); } catch { }
        _src.Dispose();
    }
}
