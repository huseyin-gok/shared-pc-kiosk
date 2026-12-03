using System.Runtime.InteropServices;

namespace SharedPc.Kiosk.Services;

internal static class SmartCardWatch
{
    private const uint StatePresent = 0x00000020;

    public static IReadOnlyList<string> PresentReaders()
    {
        if (SCardEstablishContext(2, IntPtr.Zero, IntPtr.Zero, out var context) != 0)
        {
            return [];
        }

        try
        {
            var length = 0;
            var probe = SCardListReaders(context, null, IntPtr.Zero, ref length);
            if (probe != 0 || length <= 2)
            {
                return [];
            }

            var buffer = Marshal.AllocHGlobal(length * 2);
            try
            {
                var listed = SCardListReaders(context, null, buffer, ref length);
                if (listed != 0)
                {
                    return [];
                }

                var text = Marshal.PtrToStringUni(buffer, length) ?? "";
                var names = text.Split('\0', StringSplitOptions.RemoveEmptyEntries);
                var present = new List<string>();
                foreach (var name in names)
                {
                    if (IsPresent(context, name))
                    {
                        present.Add(name.Trim());
                    }
                }

                return present;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            SCardReleaseContext(context);
        }
    }

    private static bool IsPresent(IntPtr context, string reader)
    {
        var states = new[]
        {
            new ReaderState
            {
                Reader = reader,
                CurrentState = 0,
                Atr = new byte[36]
            }
        };
        if (SCardGetStatusChange(context, 0, states, 1) != 0)
        {
            return false;
        }

        return (states[0].EventState & StatePresent) != 0;
    }

    [DllImport("winscard.dll")]
    private static extern int SCardEstablishContext(uint scope, IntPtr reserved1, IntPtr reserved2, out IntPtr context);

    [DllImport("winscard.dll")]
    private static extern int SCardReleaseContext(IntPtr context);

    [DllImport("winscard.dll", CharSet = CharSet.Unicode)]
    private static extern int SCardListReaders(IntPtr context, string? groups, IntPtr readers, ref int length);

    [DllImport("winscard.dll", CharSet = CharSet.Unicode)]
    private static extern int SCardGetStatusChange(IntPtr context, int timeout, [In, Out] ReaderState[] states, int count);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ReaderState
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Reader;
        public IntPtr UserData;
        public uint CurrentState;
        public uint EventState;
        public uint AtrLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 36)]
        public byte[] Atr;
    }
}
