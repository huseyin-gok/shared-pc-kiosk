using SharedPc.Kiosk.Models;

namespace SharedPc.Kiosk.Services;

internal static class NightlyMaintenance
{
    public static bool IsDue(KioskConfig config)
    {
        var now = DateTime.Now;
        return now.Hour == config.NightlyCleanupHour && now.Minute < 15 && !RanToday();
    }

    public static void Run()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        if (!string.Equals(identity.User?.Value, "S-1-5-18", StringComparison.Ordinal))
        {
            return;
        }

        KioskConfig config;
        try
        {
            config = ConfigStore.Load();
        }
        catch (Exception ex)
        {
            SessionCleaner.AppendLog("Gece temizliği yapılandırması okunamadı: " + ex.Message);
            return;
        }

        if (!IsDue(config))
        {
            return;
        }

        var result = SessionCleaner.CleanAsync(config, new HotspotClient(), requireLogout: true, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        SessionCleaner.AppendLog("Gece temizliği: " + result.Message);
        if (result.Status != CleanupStatus.Success)
        {
            return;
        }

        SessionCleaner.MarkSessionClosed();
        MarkDone();
        SessionLogoff.LogoffUserSessions(config.KioskUserName);
        KioskUpdate.Apply();
    }

    public static void MarkDone()
    {
        try
        {
            Directory.CreateDirectory(KioskPaths.JournalDirectory);
            File.WriteAllText(KioskPaths.NightlyStamp, DateTime.Now.ToString("yyyy-MM-dd"));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static bool RanToday()
    {
        try
        {
            if (!File.Exists(KioskPaths.NightlyStamp))
            {
                return false;
            }

            var text = File.ReadAllText(KioskPaths.NightlyStamp).Trim();
            return string.Equals(text, DateTime.Now.ToString("yyyy-MM-dd"), StringComparison.Ordinal);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
