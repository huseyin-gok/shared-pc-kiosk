using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using SharedPc.Kiosk;
using System.Text.Json;
using SharedPc.Kiosk.Models;

namespace SharedPc.Kiosk.Services;

internal static class UsageReport
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly object Gate = new();
    private static readonly HashSet<string> Programs = new(StringComparer.Ordinal)
    {
        "Word", "Excel", "Edge", "Chrome", "Palma", "ArkSigner", "İnternete Bağlan"
    };

    private static readonly Dictionary<string, LiveJob> Jobs = new(StringComparer.OrdinalIgnoreCase);
    private static bool _sending;
    private static ReportState _state = new();
    private static OpenSession? _open;
    private static string _folder = "";

    public static int Begin()
    {
        lock (Gate)
        {
            return BeginCore();
        }
    }

    private static int BeginCore()
    {
        Load();
        RollDay();
        if (_open is not null)
        {
            return _open.Number;
        }

        _open = new OpenSession
        {
            Number = _state.NextNumber,
            Started = DateTime.Now
        };
        _state.NextNumber++;
        Save();
        return _open.Number;
    }

    public static void NoteProgram(string label)
    {
        lock (Gate)
        {
            NoteProgramCore(label);
        }
    }

    private static void NoteProgramCore(string label)
    {
        if (_open is null)
        {
            BeginCore();
        }

        var name = Programs.Contains(label) ? label : "Program";
        _open!.Programs.TryGetValue(name, out var count);
        _open.Programs[name] = count + 1;
    }

    public static void SamplePrints()
    {
        lock (Gate)
        {
            SamplePrintsCore();
        }
    }

    public static void NoteFault(string text)
    {
        text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (text.Length == 0)
        {
            return;
        }

        if (text.Length > 180)
        {
            text = text[..180];
        }

        lock (Gate)
        {
            Load();
            RollDay();
            _state.Faults ??= [];
            _state.Faults.Add(new StoredFault
            {
                Time = DateTime.Now.ToString("HH:mm"),
                Text = text
            });
            if (_state.Faults.Count > 50)
            {
                _state.Faults.RemoveRange(0, _state.Faults.Count - 50);
            }

            Save();
            WriteDailyFile();
        }
    }

    private static void SamplePrintsCore()
    {
        if (_open is null)
        {
            return;
        }

        try
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var printer in PrinterNames())
            {
                foreach (var job in JobsOf(printer))
                {
                    var key = printer + ":" + job.Id;
                    seen.Add(key);
                    if (!Jobs.TryGetValue(key, out var live))
                    {
                        live = new LiveJob { Printer = printer };
                        Jobs[key] = live;
                    }

                    live.Pages = job.Pages;
                    if (!live.Counted && job.Finished && job.Pages > 0)
                    {
                        AddPrint(printer, job.Pages);
                        live.Counted = true;
                    }
                }
            }

            foreach (var key in Jobs.Keys.Where(key => !seen.Contains(key)).ToArray())
            {
                var live = Jobs[key];
                if (!live.Counted && live.Pages > 0)
                {
                    AddPrint(live.Printer, live.Pages);
                }

                Jobs.Remove(key);
            }
        }
        catch (Exception)
        {
        }
    }

    public static void End()
    {
        lock (Gate)
        {
            EndCore();
        }
    }

    private static void EndCore()
    {
        if (_open is null)
        {
            return;
        }

        SamplePrintsCore();
        _state.Sessions.Add(new StoredSession
        {
            Number = _open.Number,
            Start = _open.Started.ToString("HH:mm"),
            End = DateTime.Now.ToString("HH:mm"),
            Programs = new Dictionary<string, int>(_open.Programs, StringComparer.Ordinal),
            Prints = _open.Prints.ToDictionary(
                pair => pair.Key,
                pair => new StoredPrint { Jobs = pair.Value.Jobs, Pages = pair.Value.Pages },
                StringComparer.OrdinalIgnoreCase)
        });
        _open = null;
        Jobs.Clear();
        Save();
        WriteDailyFile();
    }

    public static async Task TrySendDueAsync(KioskConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.ReportUrl) || _sending)
        {
            return;
        }

        var now = DateTime.Now;
        var due = new TimeSpan(config.ReportSendHour, config.ReportSendMinute, 0);
        if (now.TimeOfDay < due)
        {
            return;
        }

        _sending = true;
        try
        {
            List<string> pending;
            lock (Gate)
            {
                Load();
                _state.SentDays ??= [];
                pending = [];
                if (Directory.Exists(_folder))
                {
                    foreach (var file in Directory.GetFiles(_folder, "*.txt"))
                    {
                        var day = Path.GetFileNameWithoutExtension(file);
                        if (day.Length != 10 || _state.SentDays.Contains(day, StringComparer.Ordinal))
                        {
                            continue;
                        }

                        if (!DateTime.TryParseExact(day, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var date))
                        {
                            continue;
                        }

                        if (date.Date > now.Date || (date.Date == now.Date && now.TimeOfDay < due))
                        {
                            continue;
                        }

                        pending.Add(file);
                    }
                }
            }

            foreach (var file in pending)
            {
                if (!await PostAsync(config, file).ConfigureAwait(false))
                {
                    return;
                }

                var sentDay = Path.GetFileNameWithoutExtension(file);
                lock (Gate)
                {
                    Load();
                    _state.SentDays ??= [];
                    if (!_state.SentDays.Contains(sentDay, StringComparer.Ordinal))
                    {
                        _state.SentDays.Add(sentDay);
                        Save();
                    }
                }

                KioskLog.Information("Günlük rapor gönderildi. " + sentDay);
            }
        }
        catch (Exception)
        {
            KioskLog.Warning("Günlük rapor gönderilemedi. Sunucu yanıt vermedi.");
        }
        finally
        {
            _sending = false;
        }
    }

    private static async Task<bool> PostAsync(KioskConfig config, string file)
    {
        var json = Path.ChangeExtension(file, ".json");
        var sendFile = File.Exists(json) ? json : file;
        var text = await File.ReadAllTextAsync(sendFile).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var jsonBody = sendFile.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
        using var request = new HttpRequestMessage(HttpMethod.Post, config.ReportUrl);
        request.Content = new StringContent(text, Encoding.UTF8, jsonBody ? "application/json" : "text/plain");
        request.Headers.TryAddWithoutValidation("X-SharedPc-Kiosk", Environment.MachineName);
        if (!string.IsNullOrWhiteSpace(config.ReportToken))
        {
            request.Headers.TryAddWithoutValidation("X-SharedPc-Token", config.ReportToken);
        }

        using var response = await Http.SendAsync(request).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            return true;
        }

        KioskLog.Warning("Günlük rapor gönderilemedi. HTTP " + (int)response.StatusCode + ".");
        return false;
    }

    private static void AddPrint(string printer, uint pages)
    {
        if (_open is null || string.IsNullOrWhiteSpace(printer) || pages == 0)
        {
            return;
        }

        if (!_open.Prints.TryGetValue(printer, out var total))
        {
            total = new PrintTotal();
            _open.Prints[printer] = total;
        }

        total.Jobs++;
        total.Pages += pages;
    }

    private static void Load()
    {
        _folder = Folder();
        var path = Path.Combine(_folder, "durum.json");
        if (!File.Exists(path))
        {
            _state = new ReportState { Day = DateTime.Now.ToString("yyyy-MM-dd") };
            return;
        }

        try
        {
            _state = JsonSerializer.Deserialize<ReportState>(File.ReadAllText(path)) ?? new ReportState();
        }
        catch (JsonException)
        {
            _state = new ReportState();
        }
        catch (IOException)
        {
            _state = new ReportState();
        }

        if (_state.NextNumber < 1)
        {
            _state.NextNumber = 1;
        }
    }

    private static void RollDay()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        if (string.Equals(_state.Day, today, StringComparison.Ordinal))
        {
            return;
        }

        if (_open is not null)
        {
            EndCore();
        }

        _state.Day = today;
        _state.Sessions = [];
        _state.Faults = [];
        _state.NextNumber = 1;
        Save();
    }

    public static bool RolledToNewDay()
    {
        lock (Gate)
        {
            Load();
            var before = _state.Day;
            RollDay();
            return !string.Equals(before, DateTime.Now.ToString("yyyy-MM-dd"), StringComparison.Ordinal);
        }
    }

    private static void Save()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "durum.json"), JsonSerializer.Serialize(_state));
    }

    private static void WriteDailyFile()
    {
        var builder = new StringBuilder();
        builder.Append("Tarih: ").AppendLine(_state.Day);
        builder.Append("Bilgisayar: ").AppendLine(Environment.MachineName);
        builder.Append("Oturum sayısı: ").Append(_state.Sessions.Count).AppendLine();
        builder.AppendLine();
        var programs = new Dictionary<string, int>(StringComparer.Ordinal);
        var prints = new Dictionary<string, PrintTotal>(StringComparer.OrdinalIgnoreCase);
        foreach (var session in _state.Sessions)
        {
            builder.Append("Oturum ").Append(session.Number)
                .Append(" | ").Append(session.Start).Append('-').Append(session.End)
                .Append(" | ").Append(FormatPrograms(session.Programs))
                .Append(" | ").Append(FormatPrints(session.Prints))
                .AppendLine();
            foreach (var program in session.Programs)
            {
                programs.TryGetValue(program.Key, out var count);
                programs[program.Key] = count + program.Value;
            }

            foreach (var print in session.Prints)
            {
                if (!prints.TryGetValue(print.Key, out var total))
                {
                    total = new PrintTotal();
                    prints[print.Key] = total;
                }

                total.Jobs += print.Value.Jobs;
                total.Pages += print.Value.Pages;
            }
        }

        builder.AppendLine();
        builder.AppendLine("Gün toplamı");
        foreach (var program in programs.OrderBy(pair => pair.Key, StringComparer.CurrentCulture))
        {
            builder.Append(program.Key).Append(": ").Append(program.Value).AppendLine();
        }

        if (prints.Count == 0)
        {
            builder.AppendLine("Yazıcı: iş yok");
        }

        foreach (var print in prints.OrderBy(pair => pair.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            builder.Append(print.Key).Append(": ").Append(print.Value.Jobs).Append(" iş, ")
                .Append(print.Value.Pages).AppendLine(" sayfa");
        }

        builder.AppendLine();
        _state.Faults ??= [];
        if (_state.Faults.Count == 0)
        {
            builder.AppendLine("Arıza yok");
        }
        else
        {
            builder.AppendLine("Arızalar");
            foreach (var fault in _state.Faults)
            {
                builder.Append(fault.Time).Append(' ').AppendLine(fault.Text);
            }
        }

        Directory.CreateDirectory(_folder);
        File.WriteAllText(DailyFile(), builder.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(_folder, _state.Day + ".json"), BuildJson(), Encoding.UTF8);
    }

    private static string BuildJson()
    {
        var oturumlar = _state.Sessions.Select(session => new
        {
            no = session.Number,
            baslangic = session.Start,
            bitis = session.End,
            programlar = session.Programs,
            yazicilar = session.Prints.Select(pair => new
            {
                ad = pair.Key,
                isAdedi = pair.Value.Jobs,
                sayfa = pair.Value.Pages
            })
        });
        var body = new
        {
            tarih = _state.Day,
            bilgisayar = Environment.MachineName,
            surum = KioskVersion.Current,
            oturumSayisi = _state.Sessions.Count,
            oturumlar,
            arizalar = (_state.Faults ?? []).Select(fault => new { saat = fault.Time, metin = fault.Text })
        };
        return JsonSerializer.Serialize(body);
    }

    private static string DailyFile()
    {
        return Path.Combine(_folder, _state.Day + ".txt");
    }

    private static string FormatPrograms(Dictionary<string, int> programs)
    {
        if (programs.Count == 0)
        {
            return "program yok";
        }

        return string.Join(", ", programs.OrderBy(pair => pair.Key, StringComparer.CurrentCulture)
            .Select(pair => pair.Key + " " + pair.Value));
    }

    private static string FormatPrints(Dictionary<string, StoredPrint> prints)
    {
        if (prints.Count == 0)
        {
            return "yazıcı yok";
        }

        return string.Join(", ", prints.Select(pair => pair.Key + " " + pair.Value.Jobs + " iş " + pair.Value.Pages + " sayfa"));
    }

    private static string Folder()
    {
        if (!string.IsNullOrWhiteSpace(_folder))
        {
            return _folder;
        }

        foreach (var candidate in new[]
        {
            KioskPaths.ReportDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SharedPc", "Kiosk", "rapor")
        })
        {
            try
            {
                Directory.CreateDirectory(candidate);
                var probe = Path.Combine(candidate, ".probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return candidate;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        throw new IOException("Rapor klasörü kullanılamıyor.");
    }

    private static IEnumerable<string> PrinterNames()
    {
        if (!EnumPrinters(6, null, 4, IntPtr.Zero, 0, out var needed, out _))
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

    private static IEnumerable<PrintJob> JobsOf(string printer)
    {
        if (!OpenPrinter(printer, out var handle, IntPtr.Zero))
        {
            return [];
        }

        try
        {
            EnumJobs(handle, 0, 64, 2, IntPtr.Zero, 0, out var needed, out _);
            if (needed == 0)
            {
                return [];
            }

            var buffer = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (!EnumJobs(handle, 0, 64, 2, buffer, needed, out _, out var returned))
                {
                    return [];
                }

                var jobs = new List<PrintJob>();
                var size = Marshal.SizeOf<JobInfo2>();
                for (var index = 0; index < returned; index++)
                {
                    var info = Marshal.PtrToStructure<JobInfo2>(IntPtr.Add(buffer, index * size));
                    var pages = info.PagesPrinted > 0 ? info.PagesPrinted : info.TotalPages;
                    var finished = (info.Status & 0x80) != 0 || (info.Status & 0x1000) != 0;
                    var dropped = (info.Status & 0x4) != 0 || (info.Status & 0x100) != 0 || (info.Status & 0x2) != 0;
                    if (!dropped)
                    {
                        jobs.Add(new PrintJob(info.JobId, pages, finished));
                    }
                }

                return jobs;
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

    private sealed class OpenSession
    {
        public int Number { get; set; }
        public DateTime Started { get; set; }
        public Dictionary<string, int> Programs { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, PrintTotal> Prints { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class PrintTotal
    {
        public int Jobs { get; set; }
        public uint Pages { get; set; }
    }

    private sealed class LiveJob
    {
        public string Printer { get; set; } = "";
        public uint Pages { get; set; }
        public bool Counted { get; set; }
    }

    private sealed record PrintJob(uint Id, uint Pages, bool Finished);

    private sealed class ReportState
    {
        public int NextNumber { get; set; } = 1;
        public string Day { get; set; } = "";
        public List<StoredSession> Sessions { get; set; } = [];
        public List<string> SentDays { get; set; } = [];
        public List<StoredFault> Faults { get; set; } = [];
    }

    private sealed class StoredFault
    {
        public string Time { get; set; } = "";
        public string Text { get; set; } = "";
    }

    private sealed class StoredSession
    {
        public int Number { get; set; }
        public string Start { get; set; } = "";
        public string End { get; set; } = "";
        public Dictionary<string, int> Programs { get; set; } = new(StringComparer.Ordinal);
        public Dictionary<string, StoredPrint> Prints { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class StoredPrint
    {
        public int Jobs { get; set; }
        public uint Pages { get; set; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PrinterInfo4
    {
        public IntPtr PrinterName;
        public IntPtr ServerName;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct JobInfo2
    {
        public uint JobId;
        public IntPtr PrinterName;
        public IntPtr MachineName;
        public IntPtr UserName;
        public IntPtr Document;
        public IntPtr NotifyName;
        public IntPtr Datatype;
        public IntPtr PrintProcessor;
        public IntPtr Parameters;
        public IntPtr DriverName;
        public IntPtr DevMode;
        public IntPtr StatusText;
        public IntPtr SecurityDescriptor;
        public uint Status;
        public uint Priority;
        public uint Position;
        public uint StartTime;
        public uint UntilTime;
        public uint TotalPages;
        public uint Size;
        public SystemTime Submitted;
        public uint Time;
        public uint PagesPrinted;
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
}
