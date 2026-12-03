using SharedPc.Kiosk.Native;
using SharedPc.Kiosk.Services;
using SharedPc.Kiosk.UI;

namespace SharedPc.Kiosk;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--broker", StringComparison.OrdinalIgnoreCase))
        {
            BrokerHost.Run();
            return;
        }

        if (args.Length > 0 && string.Equals(args[0], "--nightly", StringComparison.OrdinalIgnoreCase))
        {
            NightlyMaintenance.Run();
            return;
        }

        if (args.Length > 0 && string.Equals(args[0], "--apply-update", StringComparison.OrdinalIgnoreCase))
        {
            KioskUpdate.Apply();
            return;
        }

        var watched = args.Any(arg => string.Equals(arg, "--watched", StringComparison.OrdinalIgnoreCase));
        if (watched && KioskWatchdog.StayOnDesktop())
        {
            TaskbarGuard.Restore();
            return;
        }

        OfficeSaveLocation.RecoverInterruptedPreview();
        BrowserDownloads.RecoverInterruptedPreview();
        if (KioskUpdate.TryScheduleLocalRestart())
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        using var mutex = new Mutex(true, @"Local\SharedPc.Kiosk.SingleInstance", out var created);
        if (!created)
        {
            return;
        }

        KioskWatchdog.Start(watched);
        if (watched)
        {
            try
            {
                UsageReport.NoteFault("Program yeniden açıldı.");
            }
            catch (Exception)
            {
            }
        }
        DesktopShortcut.Ensure();
        TaskbarGuard.Hide();
        KioskKeyFilter.Install();
        try
        {
            Application.Run(new AppBarForm());
        }
        finally
        {
            OfficeSaveLocation.Restore();
            BrowserDownloads.Restore();
            KioskKeyFilter.Remove();
            TaskbarGuard.Restore();
        }
    }
}
