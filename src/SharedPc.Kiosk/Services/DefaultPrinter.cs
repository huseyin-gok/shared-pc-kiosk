using System.Runtime.InteropServices;
using System.Text;

namespace SharedPc.Kiosk.Services;

internal static class DefaultPrinter
{
    public static string Read()
    {
        var name = new StringBuilder(512);
        var length = name.Capacity;
        if (GetDefaultPrinter(name, ref length))
        {
            return name.ToString();
        }

        if (Marshal.GetLastWin32Error() != 122 || length <= 1)
        {
            return "";
        }

        name = new StringBuilder(length);
        return GetDefaultPrinter(name, ref length) ? name.ToString() : "";
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetDefaultPrinter(StringBuilder name, ref int length);
}
