using System.Diagnostics;

namespace SharedPc.Kiosk.Services;

internal static class KioskWatchdog
{
    private static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SharedPc",
        "Kiosk");

    private static string StampPath => Path.Combine(DirectoryPath, "clean-exit");
    private static string DesktopPath => Path.Combine(DirectoryPath, "desktop-session");

    public static void Start(bool alreadyWatched)
    {
        if (alreadyWatched)
        {
            return;
        }

        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe))
        {
            return;
        }

        Directory.CreateDirectory(DirectoryPath);
        var script = Path.Combine(DirectoryPath, "watch.ps1");
        var body = "$ErrorActionPreference = 'SilentlyContinue'\r\n"
            + "$stamp = " + Quote(StampPath) + "\r\n"
            + "$exe = " + Quote(exe) + "\r\n"
            + "Wait-Process -Id " + Environment.ProcessId + "\r\n"
            + "while ($true) {\r\n"
            + "  if (Test-Path -LiteralPath $stamp) { Remove-Item -LiteralPath $stamp -Force; exit }\r\n"
            + "  $p = Start-Process -FilePath $exe -ArgumentList '--watched' -WorkingDirectory (Split-Path $exe) -PassThru\r\n"
            + "  Wait-Process -Id $p.Id\r\n"
            + "  Start-Sleep -Seconds 2\r\n"
            + "}\r\n";
        File.WriteAllText(script, body);
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File " + Quote(script),
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch (Exception)
        {
        }
    }

    public static bool StayOnDesktop()
    {
        try
        {
            if (!File.Exists(DesktopPath))
            {
                return false;
            }

            var saved = File.ReadAllText(DesktopPath).Trim();
            return saved == CurrentSession();
        }
        catch (IOException)
        {
            return false;
        }
    }

    public static void RequestDesktop()
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(DesktopPath, CurrentSession());
            MarkCleanExit();
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public static void MarkCleanExit()
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(StampPath, "ok");
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string CurrentSession()
    {
        return Process.GetCurrentProcess().SessionId.ToString();
    }

    private static string Quote(string value)
    {
        return "'" + value.Replace("'", "''") + "'";
    }
}
