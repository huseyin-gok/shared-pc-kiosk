using System.Diagnostics;

namespace SharedPc.Kiosk.Services;

internal static class KioskUpdate
{
    private const string ProductName = "Shared PC Kiosk";
    private const string InstalledDirectory = @"C:\Program Files\SharedPc\Kiosk";

    public static string PendingMessage()
    {
        var pending = ReadVersion(Path.Combine(KioskPaths.PendingUpdateDirectory, "SharedPc.Kiosk.exe"));
        var current = ReadVersion(Environment.ProcessPath ?? "");
        if (pending is null || current is null || pending <= current)
        {
            return "";
        }

        return "Sürüm " + Format(pending) + " sonraki açılışta yüklenecek.";
    }

    public static void Apply()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        if (!string.Equals(identity.User?.Value, "S-1-5-18", StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            var config = ConfigStore.Load();
            if (!TrySource(config.UpdateFolder, out var sourceDir, out var remote))
            {
                return;
            }

            Directory.CreateDirectory(KioskPaths.PendingUpdateDirectory);
            if (!CopyTree(sourceDir, KioskPaths.PendingUpdateDirectory))
            {
                SessionCleaner.AppendLog("Yeni sürüm beklemeye alınamadı.");
                return;
            }

            var installedExe = Path.Combine(InstalledDirectory, "SharedPc.Kiosk.exe");
            if (!File.Exists(installedExe) || UserSessionRunning() || remote <= ReadVersion(installedExe))
            {
                return;
            }

            if (CopyTree(KioskPaths.PendingUpdateDirectory, InstalledDirectory))
            {
                SessionCleaner.AppendLog("Sürüm " + Format(remote) + " kuruldu.");
            }
        }
        catch (Exception ex)
        {
            SessionCleaner.AppendLog("Sürüm uygulanamadı: " + ex.Message);
        }
    }

    public static bool TryScheduleLocalRestart()
    {
        try
        {
            var config = ConfigStore.Load();
            if (string.IsNullOrWhiteSpace(config.UpdateFolder))
            {
                return false;
            }

            var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (baseDir.StartsWith(InstalledDirectory, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var probe = Path.Combine(baseDir, ".write-probe");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);

            if (!TrySource(config.UpdateFolder, out var sourceDir, out var remote))
            {
                return false;
            }

            var current = ReadVersion(Environment.ProcessPath ?? "");
            if (current is null || remote <= current)
            {
                return false;
            }

            var pending = Path.Combine(Path.GetTempPath(), "SharedPc-Kiosk-pending");
            if (!CopyTree(sourceDir, pending))
            {
                return false;
            }

            var script = Path.Combine(Path.GetTempPath(), "SharedPc-Kiosk-apply.ps1");
            var body = "$ErrorActionPreference = 'Stop'\r\n"
                + "Wait-Process -Id " + Environment.ProcessId + " -ErrorAction SilentlyContinue\r\n"
                + "& robocopy.exe " + Quote(pending) + " " + Quote(baseDir) + " /E /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP /XF config.json\r\n"
                + "if ($LASTEXITCODE -ge 8) { exit 1 }\r\n"
                + "Start-Process -FilePath " + Quote(Path.Combine(baseDir, "SharedPc.Kiosk.exe")) + " -WorkingDirectory " + Quote(baseDir) + "\r\n";
            File.WriteAllText(script, body);
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -WindowStyle Hidden -File " + Quote(script),
                CreateNoWindow = true,
                UseShellExecute = false
            });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TrySource(string? folder, out string sourceDir, out Version remote)
    {
        sourceDir = "";
        remote = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        sourceDir = Path.GetFullPath(folder);
        if (!IsSafeFolder(sourceDir) || DirectoryHasReparse(sourceDir))
        {
            return false;
        }

        var exe = Path.Combine(sourceDir, "SharedPc.Kiosk.exe");
        var version = ReadVersion(exe);
        if (version is null)
        {
            return false;
        }

        remote = version;
        return true;
    }

    private static bool UserSessionRunning()
    {
        foreach (var process in Process.GetProcessesByName("SharedPc.Kiosk"))
        {
            using (process)
            {
                if (process.Id != Environment.ProcessId && process.SessionId != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool CopyTree(string source, string destination)
    {
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Directory.CreateDirectory(destination);
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "robocopy.exe",
            Arguments = Quote(source) + " " + Quote(destination) + " /E /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP /XF config.json",
            CreateNoWindow = true,
            UseShellExecute = false
        });
        if (process is null)
        {
            return false;
        }

        process.WaitForExit(120_000);
        return process.HasExited && process.ExitCode < 8;
    }

    private static Version? ReadVersion(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return null;
        }

        var info = FileVersionInfo.GetVersionInfo(exePath);
        if (info.ProductName is null || !info.ProductName.Contains(ProductName, StringComparison.Ordinal))
        {
            return null;
        }

        var raw = string.IsNullOrWhiteSpace(info.FileVersion) ? info.ProductVersion : info.FileVersion;
        if (string.IsNullOrWhiteSpace(raw) || !Version.TryParse(raw.Split(' ')[0].Split('+')[0], out var version))
        {
            return null;
        }

        return new Version(version.Major, version.Minor, Math.Max(version.Build, 0));
    }

    private static bool IsSafeFolder(string path)
    {
        if (!Path.IsPathRooted(path) || path.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        var users = Path.GetFullPath(@"C:\Users");
        var programData = Path.GetFullPath(KioskPaths.Root);
        return !path.StartsWith(users + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(path, users, StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith(programData + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(path, programData, StringComparison.OrdinalIgnoreCase);
    }

    private static bool DirectoryHasReparse(string path)
    {
        return new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    private static string Format(Version version)
    {
        return version.Major + "." + version.Minor + "." + version.Build;
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "") + "\"";
    }
}
