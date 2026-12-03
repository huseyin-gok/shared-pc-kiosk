using System.Runtime.InteropServices;

namespace SharedPc.Kiosk.Services;

internal sealed record PrintJobRow(string Printer, uint JobId, string Document, string Status, string Pages);

internal static class PrintQueue
{
    public static IReadOnlyList<PrintJobRow> List()
    {
        var rows = new List<PrintJobRow>();
        foreach (var printer in PrinterNames())
        {
            rows.AddRange(Jobs(printer));
        }

        return rows;
    }

    private static IEnumerable<string> PrinterNames()
    {
        if (!EnumPrinters(6, null, 4, IntPtr.Zero, 0, out var needed, out _) || needed == 0)
        {
            return [];
        }

        var buffer = Marshal.AllocHGlobal((int)needed);
        try
        {
            if (!EnumPrinters(6, null, 4, buffer, needed, out _, out var returned))
            {
                return [];
            }

            var names = new List<string>();
            var size = Marshal.SizeOf<PrinterInfo4>();
            for (var index = 0; index < returned; index++)
            {
                var info = Marshal.PtrToStructure<PrinterInfo4>(IntPtr.Add(buffer, index * size));
                var name = Marshal.PtrToStringUni(info.PrinterName);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    names.Add(name);
                }
            }

            return names;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static IEnumerable<PrintJobRow> Jobs(string printer)
    {
        if (!OpenPrinter(printer, out var handle, IntPtr.Zero))
        {
            return [];
        }

        try
        {
            EnumJobs(handle, 0, 64, 1, IntPtr.Zero, 0, out var needed, out _);
            if (needed == 0)
            {
                return [];
            }

            var buffer = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (!EnumJobs(handle, 0, 64, 1, buffer, needed, out _, out var returned))
                {
                    return [];
                }

                var rows = new List<PrintJobRow>();
                var size = Marshal.SizeOf<JobInfo1>();
                for (var index = 0; index < returned; index++)
                {
                    var info = Marshal.PtrToStructure<JobInfo1>(IntPtr.Add(buffer, index * size));
                    var document = Marshal.PtrToStringUni(info.Document);
                    var printed = info.PagesPrinted > 0 ? info.PagesPrinted : info.TotalPages;
                    rows.Add(new PrintJobRow(printer, info.JobId, string.IsNullOrWhiteSpace(document) ? "—" : document, StatusText(info.Status), printed.ToString()));
                }

                return rows;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            ClosePrinter(handle);
        }
    }

    public static bool Cancel(string printer, uint jobId)
    {
        if (string.IsNullOrWhiteSpace(printer) || jobId == 0 || !OpenPrinter(printer, out var handle, IntPtr.Zero))
        {
            return false;
        }

        try
        {
            return SetJob(handle, jobId, 0, IntPtr.Zero, 5);
        }
        finally
        {
            ClosePrinter(handle);
        }
    }

    private static string StatusText(uint status)
    {
        if ((status & 0x10) != 0) return "Yazdırılıyor";
        if ((status & 0x8) != 0) return "Sırada";
        if ((status & 0x1) != 0) return "Durdu";
        if ((status & 0x2) != 0) return "Hata";
        if ((status & 0x40) != 0) return "Kâğıt yok";
        if ((status & 0x20) != 0) return "Çevrimdışı";
        if ((status & 0x4) != 0) return "Siliniyor";
        if ((status & 0x80) != 0) return "Bitti";
        return "Bekliyor";
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PrinterInfo4
    {
        public IntPtr PrinterName;
        public IntPtr ServerName;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct JobInfo1
    {
        public uint JobId;
        public IntPtr PrinterName;
        public IntPtr MachineName;
        public IntPtr UserName;
        public IntPtr Document;
        public IntPtr Datatype;
        public IntPtr StatusText;
        public uint Status;
        public uint Priority;
        public uint Position;
        public uint TotalPages;
        public uint PagesPrinted;
        public SystemTime Submitted;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTime
    {
        public ushort Year;
        public ushort Month;
        public ushort DayOfWeek;
        public ushort Day;
        public ushort Hour;
        public ushort Minute;
        public ushort Second;
        public ushort Milliseconds;
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumPrinters(uint flags, string? name, uint level, IntPtr buffer, uint size, out uint needed, out uint returned);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool OpenPrinter(string name, out IntPtr handle, IntPtr defaults);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr handle);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumJobs(IntPtr handle, uint first, uint count, uint level, IntPtr buffer, uint size, out uint needed, out uint returned);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetJob(IntPtr handle, uint jobId, uint level, IntPtr job, uint command);
}
