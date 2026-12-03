using System.Runtime.InteropServices;
using System.Text;

namespace SharedPc.Kiosk.Native;

internal static class TaskbarGuard
{
    private const int SwHide = 0;
    private const int SwShow = 5;
    private static readonly List<IntPtr> Hidden = [];

    public static void Hide()
    {
        HideClass("Shell_TrayWnd");
        HideClass("Shell_SecondaryTrayWnd");
    }

    public static void Restore()
    {
        ShowClass("Shell_TrayWnd");
        ShowClass("Shell_SecondaryTrayWnd");
        Hidden.Clear();
    }

    private static void HideClass(string className)
    {
        EnumWindows((handle, _) =>
        {
            var name = new StringBuilder(256);
            _ = GetClassName(handle, name, name.Capacity);
            if (!string.Equals(name.ToString(), className, StringComparison.Ordinal))
            {
                return true;
            }

            ShowWindow(handle, SwHide);
            Hidden.Add(handle);

            return true;
        }, IntPtr.Zero);
    }

    private static void ShowClass(string className)
    {
        EnumWindows((handle, _) =>
        {
            var name = new StringBuilder(256);
            _ = GetClassName(handle, name, name.Capacity);
            if (string.Equals(name.ToString(), className, StringComparison.Ordinal))
            {
                ShowWindow(handle, SwShow);
            }

            return true;
        }, IntPtr.Zero);
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr handle, StringBuilder name, int count);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr handle, int command);
}
