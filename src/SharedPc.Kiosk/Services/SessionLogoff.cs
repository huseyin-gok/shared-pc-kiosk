using System.Runtime.InteropServices;

namespace SharedPc.Kiosk.Services;

internal static class SessionLogoff
{
    public static void LogoffCurrent(string userName)
    {
        if (!string.Equals(Environment.UserName, userName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ExitWindowsEx(0, 0);
    }

    public static void LogoffUserSessions(string userName)
    {
        if (!WtsEnumerateSessions(IntPtr.Zero, 0, 1, out var pointer, out var count))
        {
            return;
        }

        try
        {
            if (count is < 1 or > 32)
            {
                return;
            }

            var size = Marshal.SizeOf<WtsSessionInfo>();
            for (var index = 0; index < count; index++)
            {
                var info = Marshal.PtrToStructure<WtsSessionInfo>(IntPtr.Add(pointer, index * size));
                if (info.SessionId == 0 || !SessionUserIs(info.SessionId, userName))
                {
                    continue;
                }

                WtsLogoffSession(IntPtr.Zero, info.SessionId, true);
            }
        }
        finally
        {
            WtsFreeMemory(pointer);
        }
    }

    private static bool SessionUserIs(int sessionId, string userName)
    {
        if (!WtsQuerySessionInformation(IntPtr.Zero, sessionId, 5, out var buffer, out _))
        {
            return false;
        }

        try
        {
            var name = Marshal.PtrToStringUni(buffer);
            return string.Equals(name, userName, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            WtsFreeMemory(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WtsSessionInfo
    {
        public int SessionId;
        public IntPtr WinStationName;
        public int State;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ExitWindowsEx(uint flags, uint reason);

    [DllImport("wtsapi32.dll", EntryPoint = "WTSEnumerateSessionsW", SetLastError = true)]
    private static extern bool WtsEnumerateSessions(IntPtr server, int reserved, int version, out IntPtr sessionInfo, out int count);

    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WtsQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll", EntryPoint = "WTSLogoffSession", SetLastError = true)]
    private static extern bool WtsLogoffSession(IntPtr server, int sessionId, bool wait);

    [DllImport("wtsapi32.dll", EntryPoint = "WTSFreeMemory")]
    private static extern void WtsFreeMemory(IntPtr memory);
}
