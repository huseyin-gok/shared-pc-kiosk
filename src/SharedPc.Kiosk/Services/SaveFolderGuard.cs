using System.Diagnostics;

namespace SharedPc.Kiosk.Services;

internal static class SaveFolderGuard
{
    public static void Apply(string downloadsPath)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
        if (string.IsNullOrWhiteSpace(profile) || string.IsNullOrWhiteSpace(sid) || !Directory.Exists(profile))
        {
            return;
        }

        var downloads = Path.GetFullPath(downloadsPath);
        var expected = Path.GetFullPath(Path.Combine(profile, "Downloads"));
        if (!string.Equals(downloads, expected, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Directory.CreateDirectory(downloads);
        Run("\"" + downloads + "\" /grant *" + sid + ":(OI)(CI)M");
        Run("\"" + downloads + "\" /deny *" + sid + ":(OI)(IO)(X)");
        StopProgramsUnder(downloads);
        Run("\"" + profile + "\" /grant *S-1-3-4:(NP)RX");
        Run("\"" + profile + "\" /deny *" + sid + ":(NP)(W,DC)");

        foreach (var dir in Directory.EnumerateDirectories(profile))
        {
            var info = new DirectoryInfo(dir);
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            if (info.Name.Equals("Downloads", StringComparison.OrdinalIgnoreCase)
                || info.Name.Equals("AppData", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Run("\"" + info.FullName + "\" /grant *S-1-3-4:(OI)(CI)RX");
            Run("\"" + info.FullName + "\" /deny *" + sid + ":(OI)(CI)(W,DC)");
        }
    }

    private static void StopProgramsUnder(string downloads)
    {
        var root = downloads.TrimEnd('\\') + "\\";
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                var path = process.MainModule?.FileName;
                if (string.IsNullOrWhiteSpace(path) || !path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                process.Kill(entireProcessTree: true);
            }
            catch (Exception)
            {
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    private static void Run(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "icacls.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (process is null || !process.WaitForExit(15000))
            {
                try
                {
                    process?.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            KioskLog.Warning("Kayıt klasörü kilitlenemedi.");
        }
    }
}
