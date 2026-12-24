using TrayFolder.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TrayFolder.Services;

/// <summary>
/// Registers global hotkeys with Windows and calls <paramref name="pressed"/> with the id of the one
/// pressed. WM_HOTKEY goes to a message-only window that this class owns (the XAML flyout may not
/// exist, and the app has no other window), so hotkeys cost nothing while idle: no polling, no hook.
/// </summary>
internal sealed unsafe class HotkeyRegistrar : IHotkeyRegistrar, IDisposable
{
    private const string WindowClassName = "TrayFolderHotkeyWindow";
    private const uint WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;

    private readonly Action<uint> _pressed;
    private readonly WNDPROC _windowProc;
    private HWND _hwnd;

    public HotkeyRegistrar(Action<uint> pressed)
    {
        _pressed = pressed;
        _windowProc = WindowProc;
    }

    // MOD_NOREPEAT: holding the keys down toggles the flyout once, not repeatedly.
    public bool Register(uint id, HotkeyGesture gesture) => EnsureWindow() && PInvoke.RegisterHotKey(
        _hwnd, (int)id, (HOT_KEY_MODIFIERS)((uint)gesture.Modifiers | ModNoRepeat), gesture.VirtualKey);

    public void Unregister(uint id) => PInvoke.UnregisterHotKey(_hwnd, (int)id);

    public void Dispose()
    {
        if (!_hwnd.IsNull)
        {
            // Destroying the window also frees every hotkey registered to it.
            PInvoke.DestroyWindow(_hwnd);
            _hwnd = HWND.Null;
            using FreeLibrarySafeHandle module = PInvoke.GetModuleHandle((string?)null);
            PInvoke.UnregisterClass(WindowClassName, module);
        }
    }

    private bool EnsureWindow()
    {
        if (!_hwnd.IsNull)
        {
            return true;
        }

        using FreeLibrarySafeHandle module = PInvoke.GetModuleHandle((string?)null);
        fixed (char* className = WindowClassName)
        {
            WNDCLASSW windowClass = new()
            {
                lpfnWndProc = _windowProc,
                hInstance = (HINSTANCE)module.DangerousGetHandle(),
                lpszClassName = className,
            };
            PInvoke.RegisterClass(windowClass);
        }

        // HWND_MESSAGE parent: invisible, not enumerated, receives messages only.
        _hwnd = PInvoke.CreateWindowEx(0, WindowClassName, WindowClassName, 0, 0, 0, 0, 0,
            new HWND(-3), null, module, null);
        return !_hwnd.IsNull;
    }

    private LRESULT WindowProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (message == WmHotkey)
        {
            _pressed((uint)wParam.Value);
            return default;
        }

        return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
    }
}
