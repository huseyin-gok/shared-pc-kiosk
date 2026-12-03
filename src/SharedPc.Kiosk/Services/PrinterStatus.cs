using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SharedPc.Kiosk.Services;

internal readonly record struct PrinterSnapshot(string Name, string Text, bool Problem, bool IsDefault);

internal static class PrinterStatus
{
    private const uint WorkOffline = 0x00000400;
    private const uint EnumLocal = 0x2;
    private const uint EnumConnections = 0x4;

    private static readonly Regex SaveAsPort = new(@"^(PORTPROMPT:|FILE:|NUL:|XPSPort:|SHRFAX:)", RegexOptions.IgnoreCase);
    private static readonly Regex SaveAsName = new(
        "Print to PDF|XPS Document Writer|OneNote|PDFCreator|CutePDF|doPDF|Bullzip|Adobe PDF|Nitro PDF|Foxit|Dosyaya Yazdir|Fax",
        RegexOptions.IgnoreCase);

    // Kurulumdaki Test-SharedPcSaveAsPrinter ile aynı kural: dosyaya kaydeden yazıcılar listelenmez.
    public static IReadOnlyList<PrinterSnapshot> ReadAll()
    {
        var defaultName = DefaultPrinter.Read();
        var list = new List<PrinterSnapshot>();
        foreach (var info in Enumerate())
        {
            if (SaveAsPort.IsMatch(info.Port) || SaveAsName.IsMatch(info.Name + " " + info.Driver + " " + info.Port))
            {
                continue;
            }

            var (text, problem) = Describe(info.Status, info.Attributes);
            list.Add(new PrinterSnapshot(info.Name, text, problem, string.Equals(info.Name, defaultName, StringComparison.OrdinalIgnoreCase)));
        }

        list.Sort((left, right) => left.IsDefault != right.IsDefault
            ? (left.IsDefault ? -1 : 1)
            : string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase));
        return list;
    }

    private static (string Text, bool Problem) Describe(uint status, uint attributes)
    {
        if ((attributes & WorkOffline) != 0)
        {
            status |= 0x80;
        }

        foreach (var item in Problems)
        {
            if ((status & item.Bit) != 0)
            {
                return (item.Text, true);
            }
        }

        if ((status & 0x400) != 0)
        {
            return ("Yazdırıyor", false);
        }

        if ((status & 0x20000) != 0)
        {
            return ("Toner az", false);
        }

        return ("Hazır", false);
    }

    private readonly record struct PrinterRow(string Name, string Port, string Driver, uint Status, uint Attributes);

    private static List<PrinterRow> Enumerate()
    {
        var rows = new List<PrinterRow>();
        const uint flags = EnumLocal | EnumConnections;
        EnumPrinters(flags, null, 2, IntPtr.Zero, 0, out var needed, out _);
        if (needed == 0)
        {
            return rows;
        }

        var buffer = Marshal.AllocHGlobal((int)needed);
        try
        {
            if (!EnumPrinters(flags, null, 2, buffer, needed, out _, out var returned))
            {
                return rows;
            }

            var size = Marshal.SizeOf<PrinterInfo2>();
            for (var index = 0; index < returned; index++)
            {
                var info = Marshal.PtrToStructure<PrinterInfo2>(IntPtr.Add(buffer, index * size));
                var name = Marshal.PtrToStringUni(info.PrinterName) ?? "";
                if (name.Length == 0)
                {
                    continue;
                }

                rows.Add(new PrinterRow(
                    name,
                    Marshal.PtrToStringUni(info.PortName) ?? "",
                    Marshal.PtrToStringUni(info.DriverName) ?? "",
                    info.Status,
                    info.Attributes));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        return rows;
    }

    private static readonly (uint Bit, string Text)[] Problems =
    [
        (0x8, "Kağıt sıkıştı"),
        (0x10, "Kağıt bitti"),
        (0x40, "Kağıt sorunu"),
        (0x400000, "Kapak açık"),
        (0x40000, "Toner yok"),
        (0x800, "Tepsi dolu"),
        (0x2, "Hata"),
        (0x80, "Çevrimdışı"),
        (0x1000, "Kullanılamıyor"),
        (0x1, "Duraklatıldı"),
        (0x100000, "Müdahale gerekli")
    ];

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PrinterInfo2
    {
        public IntPtr ServerName;
        public IntPtr PrinterName;
        public IntPtr ShareName;
        public IntPtr PortName;
        public IntPtr DriverName;
        public IntPtr Comment;
        public IntPtr Location;
        public IntPtr DevMode;
        public IntPtr SepFile;
        public IntPtr PrintProcessor;
        public IntPtr Datatype;
        public IntPtr Parameters;
        public IntPtr SecurityDescriptor;
        public uint Attributes;
        public uint Priority;
        public uint DefaultPriority;
        public uint StartTime;
        public uint UntilTime;
        public uint Status;
        public uint Jobs;
        public uint AveragePpm;
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumPrinters(uint flags, string? name, uint level, IntPtr buffer, uint size, out uint needed, out uint returned);
}
