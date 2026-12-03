namespace SharedPc.Kiosk.Services;

internal static class KioskPaths
{
    public const string Root = @"C:\ProgramData\SharedPc\Kiosk";
    public const string ConfigFileName = "config.json";
    public const string PipeName = "SharedKioskBroker";
    public const string InstalledLauncher = @"C:\Program Files\SharedPc\Kiosk\SharedPc.Kiosk.exe";

    public static string ConfigPath => Path.Combine(Root, ConfigFileName);
    public static string JournalDirectory => Path.Combine(Root, "journal");
    public static string SessionMarker => Path.Combine(JournalDirectory, "session.active");
    public static string BrokerLog => Path.Combine(JournalDirectory, "broker.log");
    public static string NightlyStamp => Path.Combine(JournalDirectory, "nightly-last.txt");
    public static string UpdatesDirectory => Path.Combine(Root, "updates");
    public static string PendingUpdateDirectory => Path.Combine(UpdatesDirectory, "pending");
    public static string SessionDownloads => Path.Combine(Root, "Downloads");
    public static string ReportDirectory => Path.Combine(Root, "rapor");
}
