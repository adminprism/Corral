using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Desktop;

internal sealed class HotkeyWindow : INativeWindow
{
    private HWND _hwnd;
    public event Action<int>? Hotkey;
    public event Action? DisplayChanged;

    public unsafe void Open()
    {
        _hwnd = Windowing.Create(Windowing.MessageClass, WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0, this);
        var mods = HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT | HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        if (PInvoke.RegisterHotKey(_hwnd, 1, mods, 0x20).Value == 0)
            Log.Error("Ctrl+Alt+Space не зарегистрирована.");
        if (PInvoke.RegisterHotKey(_hwnd, 2, mods, 0x44).Value == 0)
            Log.Error("Ctrl+Alt+D не зарегистрирована.");
    }

    public void ArmEscape(bool armed)
    {
        if (_hwnd.IsNull) return;
        if (armed)
        {
            if (PInvoke.RegisterHotKey(_hwnd, 3, HOT_KEY_MODIFIERS.MOD_NOREPEAT, 0x1B).Value == 0)
                Log.Error("Escape для показа поверх окон не зарегистрирована.");
        }
        else
        {
            PInvoke.UnregisterHotKey(_hwnd, 3);
        }
    }

    public void Close()
    {
        if (!_hwnd.IsNull)
        {
            PInvoke.UnregisterHotKey(_hwnd, 1);
            PInvoke.UnregisterHotKey(_hwnd, 2);
            PInvoke.UnregisterHotKey(_hwnd, 3);
        }

        Windowing.Destroy(_hwnd);
        _hwnd = HWND.Null;
    }

    public nint HandleMessage(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        if (message == 0x0312)
        {
            Hotkey?.Invoke((int)wParam);
            return 0;
        }

        if (message == 0x007E)
        {
            DisplayChanged?.Invoke();
            return 0;
        }

        return PInvoke.DefWindowProc(new HWND(hwnd), message, wParam, lParam);
    }
}
