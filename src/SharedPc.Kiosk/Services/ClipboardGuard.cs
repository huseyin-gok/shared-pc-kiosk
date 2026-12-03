using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SharedPc.Kiosk.Services;

internal static class ClipboardGuard
{
    public static void Clear()
    {
        try
        {
            Clipboard.Clear();
        }
        catch (ExternalException)
        {
            try
            {
                Clipboard.Clear();
            }
            catch (ExternalException)
            {
            }
        }
    }
}
