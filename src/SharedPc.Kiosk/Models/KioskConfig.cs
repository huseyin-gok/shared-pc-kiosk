using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedPc.Kiosk.Models;

public sealed class KioskConfig
{
    public const string ProfileId = "{B7E2D914-5C38-4A61-9F0D-2E8A4C6B1D73}";

    private static readonly string[] AllowedProperties =
    [
        nameof(KioskUserName),
        nameof(InternetConnectUrl),
        nameof(HotspotLogoutUrl),
        nameof(IdleTimeoutMinutes),
        nameof(PrinterName),
        nameof(WordPath),
        nameof(ExcelPath),
        nameof(BrowserPath),
        nameof(BrowserName),
        nameof(ChromePath),
        nameof(PalmaPath),
        nameof(ArkSignerPath),
        nameof(DownloadsPath),
        nameof(LauncherPath),
        nameof(ExitPasswordHash),
        nameof(NightlyCleanupHour),
        nameof(LowDiskMegabytes),
        nameof(UpdateFolder),
        nameof(ReportUrl),
        nameof(ReportToken),
        nameof(ReportSendHour),
        nameof(ReportSendMinute)
    ];

    public string KioskUserName { get; set; } = "SharedKiosk";
    public string InternetConnectUrl { get; set; } = "";
    public string HotspotLogoutUrl { get; set; } = "http://hotspot.local/logout";
    public int IdleTimeoutMinutes { get; set; } = 5;
    public string PrinterName { get; set; } = "";
    public string WordPath { get; set; } = "";
    public string ExcelPath { get; set; } = "";
    public string BrowserPath { get; set; } = "";
    public string BrowserName { get; set; } = "";
    public string ChromePath { get; set; } = "";
    public string PalmaPath { get; set; } = "";
    public string ArkSignerPath { get; set; } = "";
    public string DownloadsPath { get; set; } = "";
    public string LauncherPath { get; set; } = "";
    public string ExitPasswordHash { get; set; } = "";
    public int NightlyCleanupHour { get; set; } = 2;
    public int LowDiskMegabytes { get; set; } = 1024;
    public string UpdateFolder { get; set; } = "";
    public string ReportUrl { get; set; } = "";
    public string ReportToken { get; set; } = "";
    public int ReportSendHour { get; set; } = 17;
    public int ReportSendMinute { get; set; } = 20;

    public static KioskConfig Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Yapılandırma bir nesne olmalıdır.");
        }

        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!string.Equals(property.Name, nameof(ExitPasswordHash), StringComparison.Ordinal)
                && (property.Name.Contains("password", StringComparison.OrdinalIgnoreCase)
                || property.Name.Contains("parola", StringComparison.OrdinalIgnoreCase)
                || property.Name.Contains("secret", StringComparison.OrdinalIgnoreCase)
                || property.Name.Contains("sifre", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException("Yapılandırmada parola alanı bulunamaz.");
            }

            if (!AllowedProperties.Contains(property.Name, StringComparer.Ordinal))
            {
                throw new InvalidDataException($"Tanımsız yapılandırma alanı: {property.Name}");
            }
        }

        var config = JsonSerializer.Deserialize<KioskConfig>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = false,
            ReadCommentHandling = JsonCommentHandling.Disallow
        }) ?? throw new InvalidDataException("Yapılandırma okunamadı.");

        config.Validate();
        config.FillMissingBrowsers();
        return config;
    }

    private void FillMissingBrowsers()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!File.Exists(ChromePath))
        {
            ChromePath = FirstExisting(
                Path.Combine(programFiles, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(programFilesX86, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(localAppData, @"Google\Chrome\Application\chrome.exe")) ?? ChromePath;
        }

        if (!File.Exists(BrowserPath))
        {
            BrowserPath = FirstExisting(
                Path.Combine(programFilesX86, @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(programFiles, @"Microsoft\Edge\Application\msedge.exe")) ?? (File.Exists(ChromePath) ? ChromePath : BrowserPath);
        }
    }

    private static string? FirstExisting(params string[] paths)
    {
        return paths.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path));
    }

    public void Validate()
    {
        if (!Regex.IsMatch(KioskUserName, "^[A-Za-z0-9._-]{1,20}$"))
        {
            throw new InvalidDataException("Kiosk hesap adı geçersiz.");
        }

        if (IdleTimeoutMinutes is < 1 or > 240)
        {
            throw new InvalidDataException("Boşta kalma süresi 1 ile 240 dakika arasında olmalıdır.");
        }

        if (NightlyCleanupHour is < 0 or > 23)
        {
            throw new InvalidDataException("Gece temizlik saati 0 ile 23 arasında olmalıdır.");
        }

        if (LowDiskMegabytes is < 256 or > 20480)
        {
            throw new InvalidDataException("Disk uyarı sınırı 256 ile 20480 MB arasında olmalıdır.");
        }

        ValidateUpdateFolder();
        ValidateOptionalHttpUrl(ReportUrl, "Rapor adresi");
        ValidateReportToken();
        if (ReportSendHour is < 0 or > 23 || ReportSendMinute is < 0 or > 59)
        {
            throw new InvalidDataException("Rapor saati geçersiz.");
        }

        ValidateHttpUrl(InternetConnectUrl, "İnternete Bağlan adresi");
        ValidateHttpUrl(HotspotLogoutUrl, "Hotspot çıkış adresi");
        ValidateOptionalPath(WordPath, "Word yolu");
        ValidateOptionalPath(ExcelPath, "Excel yolu");
        ValidateOptionalPath(BrowserPath, "Tarayıcı yolu");
        ValidateOptionalPath(ChromePath, "Chrome yolu");
        ValidateOptionalPath(PalmaPath, "Palma yolu");
        ValidateOptionalPath(ArkSignerPath, "ArkSigner yolu");
        ValidateOptionalPath(LauncherPath, "Başlatıcı yolu");

        if (!string.IsNullOrWhiteSpace(DownloadsPath))
        {
            var expected = ExpectedDownloadsPath(KioskUserName);
            var full = Path.GetFullPath(DownloadsPath);
            if (!string.Equals(full, expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("İndirilenler yolu kiosk profilinin Downloads klasörü olmalıdır.");
            }
        }
    }

    public string ResolvedDownloadsPath()
    {
        return string.IsNullOrWhiteSpace(DownloadsPath)
            ? ExpectedDownloadsPath(KioskUserName)
            : Path.GetFullPath(DownloadsPath);
    }

    public static string ExpectedDownloadsPath(string userName)
    {
        return Path.GetFullPath(Path.Combine(@"C:\Users", userName, "Downloads"));
    }

    public bool IsCurrentKioskUser()
    {
        return string.Equals(Environment.UserName, KioskUserName, StringComparison.OrdinalIgnoreCase);
    }

    private void ValidateReportToken()
    {
        if (string.IsNullOrWhiteSpace(ReportToken))
        {
            ReportToken = "";
            return;
        }

        if (ReportToken.Length > 80 || ReportToken.IndexOfAny(['\r', '\n', ' ']) >= 0)
        {
            throw new InvalidDataException("Rapor anahtarı geçersiz.");
        }
    }

    private static void ValidateOptionalHttpUrl(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        ValidateHttpUrl(value, label);
    }

    private static void ValidateHttpUrl(string value, string label)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidDataException($"{label} http veya https olmalıdır.");
        }
    }

    private void ValidateUpdateFolder()
    {
        if (string.IsNullOrWhiteSpace(UpdateFolder))
        {
            UpdateFolder = "";
            return;
        }

        if (!Path.IsPathRooted(UpdateFolder))
        {
            throw new InvalidDataException("Sürüm klasörü tam yol olmalıdır.");
        }

        var full = Path.GetFullPath(UpdateFolder);
        var users = Path.GetFullPath(@"C:\Users");
        if (!Path.IsPathRooted(full)
            || full.StartsWith(users + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || string.Equals(full, users, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Sürüm klasörü C:\\Users altında olamaz.");
        }

        UpdateFolder = full;
    }

    private static void ValidateOptionalPath(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var full = Path.GetFullPath(value);
        if (!full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{label} bir exe dosyası olmalıdır.");
        }
    }
}
