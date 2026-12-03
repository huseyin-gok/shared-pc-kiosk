using System.Runtime.InteropServices;

namespace SharedPc.Kiosk.Native;

internal static class KioskKeyFilter
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int LlkhfUp = 0x80;
    private const int VkTab = 0x09;
    private const int VkEscape = 0x1B;
    private const int VkMenu = 0x12;
    private const int VkControl = 0x11;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;

    private static IntPtr _hook;
    private static HookProc? _callback;
    private static Control? _ui;
    private static Action? _altTab;
    private static bool _altTabHeld;

    public static void Install()
    {
        if (_hook != IntPtr.Zero)
        {
            return;
        }

        _callback = Filter;
        _hook = SetWindowsHookEx(WhKeyboardLl, _callback, GetModuleHandle(null), 0);
    }

    public static void BindAltTab(Control ui, Action showWindows)
    {
        _ui = ui;
        _altTab = showWindows;
    }

    public static void Remove()
    {
        if (_hook == IntPtr.Zero)
        {
            return;
        }

        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _callback = null;
        _ui = null;
        _altTab = null;
        _altTabHeld = false;
    }

    private static IntPtr Filter(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && (wParam == WmKeyDown || wParam == WmKeyUp || wParam == WmSysKeyDown || wParam == WmSysKeyUp))
        {
            var data = Marshal.PtrToStructure<KbdLl>(lParam);
            if (HandleAltTab(data, (data.Flags & LlkhfUp) != 0))
            {
                return (IntPtr)1;
            }

            if ((wParam == WmKeyDown || wParam == WmSysKeyDown) && ShouldBlock(data.VkCode))
            {
                return (IntPtr)1;
            }
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private static bool HandleAltTab(KbdLl data, bool keyUp)
    {
        if (data.VkCode != VkTab || !IsDown(VkMenu))
        {
            return false;
        }

        if (keyUp)
        {
            _altTabHeld = false;
            return true;
        }

        if (_altTabHeld)
        {
            return true;
        }

        _altTabHeld = true;
        var ui = _ui;
        var show = _altTab;
        if (ui is not null && show is not null && ui.IsHandleCreated)
        {
            try
            {
                ui.BeginInvoke(show);
            }
            catch (InvalidOperationException)
            {
            }
        }

        return true;
    }

    private static bool ShouldBlock(int key)
    {
        if (key is VkLWin or VkRWin)
        {
            return true;
        }

        var alt = IsDown(VkMenu);
        var control = IsDown(VkControl);
        if (alt && key == VkEscape)
        {
            return true;
        }

        return control && key == VkEscape;
    }

    private static bool IsDown(int key)
    {
        return (GetAsyncKeyState(key) & 0x8000) != 0;
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLl
    {
        public int VkCode;
        public int ScanCode;
        public int Flags;
        public int Time;
        public IntPtr Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc callback, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);
}
