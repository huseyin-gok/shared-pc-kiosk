using System.Runtime.InteropServices;
using System.Text;

namespace SharedPc.Kiosk.Native;

internal static class ProcessCommandLine
{
    public static bool Contains(int processId, string fragment)
    {
        var command = Read(processId);
        return command is not null && command.Contains(fragment, StringComparison.OrdinalIgnoreCase);
    }

    private static string? Read(int processId)
    {
        var process = OpenProcess(0x0410, false, processId);
        if (process == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var basic = new ProcessBasicInformation();
            var status = NtQueryInformationProcess(process, 0, ref basic, Marshal.SizeOf<ProcessBasicInformation>(), out _);
            if (status != 0 || basic.PebBaseAddress == IntPtr.Zero)
            {
                return null;
            }

            var parameters = ReadPointer(process, basic.PebBaseAddress + 0x20);
            if (parameters == IntPtr.Zero)
            {
                return null;
            }

            var length = ReadUInt16(process, parameters + 0x70);
            var buffer = ReadPointer(process, parameters + 0x78);
            if (length < 2 || length > 32768 || buffer == IntPtr.Zero)
            {
                return null;
            }

            var bytes = new byte[length];
            if (!ReadProcessMemory(process, buffer, bytes, bytes.Length, out var read) || read < 2)
            {
                return null;
            }

            return Encoding.Unicode.GetString(bytes, 0, read).TrimEnd('\0');
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static IntPtr ReadPointer(IntPtr process, IntPtr address)
    {
        var bytes = new byte[8];
        return ReadProcessMemory(process, address, bytes, bytes.Length, out var read) && read == 8
            ? (IntPtr)BitConverter.ToInt64(bytes, 0)
            : IntPtr.Zero;
    }

    private static ushort ReadUInt16(IntPtr process, IntPtr address)
    {
        var bytes = new byte[2];
        return ReadProcessMemory(process, address, bytes, bytes.Length, out var read) && read == 2
            ? BitConverter.ToUInt16(bytes, 0)
            : (ushort)0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, int size, out int read);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr process,
        int infoClass,
        ref ProcessBasicInformation information,
        int size,
        out int returned);
}
