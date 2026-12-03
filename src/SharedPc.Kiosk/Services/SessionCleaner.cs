using System.Security.Principal;
using SharedPc.Kiosk.Models;
using Microsoft.Win32;

namespace SharedPc.Kiosk.Services;

internal enum CleanupStatus
{
    Success,
    HotspotFailed,
    CleanupFailed
}

internal sealed record CleanupResult(CleanupStatus Status, string Message);

internal static class SessionCleaner
{
    private static readonly string[] BrowserProcessNames = ["msedge", "chrome"];
    private static readonly string[] OfficeProcessNames = ["WINWORD", "EXCEL"];
    private static readonly string[] SessionProcessNames =
    [
        "msedge", "chrome", "WINWORD", "EXCEL", "PALMA", "Palma",
        "ArkSignerBEs", "ArkSignerManagement", "ArkSignerServiceConn",
        "javaw", "java", "javaws", "jp2launcher"
    ];

    public static bool HasOpenDocuments()
    {
        return ProcessNames(BrowserProcessNames.Concat(OfficeProcessNames)).Any();
    }

    public static bool HasLeftovers(KioskConfig config)
    {
        if (File.Exists(KioskPaths.SessionMarker))
        {
            return true;
        }

        var downloads = config.ResolvedDownloadsPath();
        if (Directory.Exists(downloads) && !IsReparsePoint(downloads) && Directory.EnumerateFileSystemEntries(downloads).Any())
        {
            return true;
        }

        return BrowserProfileHasData(EdgeRoot(config))
            || BrowserProfileHasData(ChromeRoot(config))
            || DirectoryHasEntries(KioskBrowserRoot(config));
    }

    public static async Task<CleanupResult> CleanAsync(KioskConfig config, HotspotClient hotspot, bool requireLogout, CancellationToken cancellationToken)
    {
        if (requireLogout)
        {
            var logout = await hotspot.LogoutAsync(config.HotspotLogoutUrl, cancellationToken).ConfigureAwait(false);
            if (!logout.Ok)
            {
                return new CleanupResult(CleanupStatus.HotspotFailed, logout.Message);
            }
        }

        try
        {
            CloseSessionProcesses(config);
            ClearDownloads(config);
            ClearBrowserProfiles(config);
            ClearRecent(config);
            return new CleanupResult(CleanupStatus.Success, "Yerel oturum verileri temizlendi.");
        }
        catch (Exception ex)
        {
            return new CleanupResult(CleanupStatus.CleanupFailed, "Yerel temizlik tamamlanamadı. " + ex.Message);
        }
    }

    public static void MarkSessionOpen()
    {
        Directory.CreateDirectory(KioskPaths.JournalDirectory);
        File.WriteAllText(KioskPaths.SessionMarker, DateTimeOffset.UtcNow.ToString("O"));
    }

    public static void MarkSessionClosed()
    {
        if (File.Exists(KioskPaths.SessionMarker))
        {
            File.Delete(KioskPaths.SessionMarker);
        }
    }

    public static void AppendLog(string message)
    {
        try
        {
            Directory.CreateDirectory(KioskPaths.JournalDirectory);
            File.AppendAllText(KioskPaths.BrokerLog, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void CloseSessionProcesses(KioskConfig config)
    {
        var names = SessionProcessNames;
        var userSid = SidOf(config.KioskUserName);
        foreach (var process in ProcessNames(names).ToArray())
        {
            try
            {
                if (process.Id == Environment.ProcessId || !string.Equals(OwnerSid(process), userSid, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (process.CloseMainWindow())
                {
                    process.WaitForExit(4000);
                }

                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(4000);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                AppendLog("Süreç kapatılamadı: " + ex.Message);
            }
        }
    }

    private static IEnumerable<System.Diagnostics.Process> ProcessNames(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            System.Diagnostics.Process[] found;
            try
            {
                found = System.Diagnostics.Process.GetProcessesByName(name);
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            foreach (var process in found)
            {
                yield return process;
            }
        }
    }

    private static void ClearDownloads(KioskConfig config)
    {
        var root = DownloadCatalog.RequireDownloadsRoot(config.ResolvedDownloadsPath());
        var expected = KioskConfig.ExpectedDownloadsPath(config.KioskUserName);
        if (!string.Equals(root, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("İndirilenler yolu kiosk profili dışında.");
        }

        if (!Directory.Exists(root))
        {
            ClearSessionDownloads();
            return;
        }

        foreach (var child in Directory.EnumerateFileSystemEntries(root))
        {
            DeletePath(child);
        }

        ClearSessionDownloads();
    }

    private static void ClearSessionDownloads()
    {
        var full = Path.GetFullPath(KioskPaths.SessionDownloads);
        if (!string.Equals(full, Path.GetFullPath(KioskPaths.SessionDownloads), StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(full)
            || IsReparsePoint(full))
        {
            return;
        }

        foreach (var child in Directory.EnumerateFileSystemEntries(full).ToArray())
        {
            if (!IsReparsePoint(child))
            {
                DeletePath(child);
            }
        }
    }

    private static void ClearBrowserProfiles(KioskConfig config)
    {
        DeleteBrowserProfiles(config, EdgeRoot(config));
        DeleteBrowserProfiles(config, ChromeRoot(config));
        DeleteTreeIfUnderUser(config, KioskBrowserRoot(config));
    }

    private static void DeleteBrowserProfiles(KioskConfig config, string root)
    {
        var full = Path.GetFullPath(root);
        if (!IsUnderUser(config, full) || !Directory.Exists(full) || IsReparsePoint(full))
        {
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(full))
        {
            if (IsReparsePoint(directory))
            {
                continue;
            }

            var name = Path.GetFileName(directory);
            var personal = name.Equals("Default", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Guest Profile", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase);
            if (personal)
            {
                DeletePath(directory);
            }
        }
    }

    private static bool BrowserProfileHasData(string root)
    {
        if (!Directory.Exists(root) || IsReparsePoint(root))
        {
            return false;
        }

        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(directory);
            if (name.Equals("Default", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Guest Profile", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
            {
                if (Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void ClearRecent(KioskConfig config)
    {
        var recent = Path.Combine(ProfileRoot(config), "AppData", "Roaming", "Microsoft", "Windows", "Recent");
        DeleteChildrenIfSafe(config, recent);
        DeleteChildrenIfSafe(config, Path.Combine(recent, "AutomaticDestinations"));
        DeleteChildrenIfSafe(config, Path.Combine(recent, "CustomDestinations"));
        DeleteChildrenIfSafe(config, Path.Combine(ProfileRoot(config), "AppData", "Roaming", "Microsoft", "Office", "Recent"));
        DeleteOfficeLockFiles(config, Path.Combine(ProfileRoot(config), "AppData", "Local", "Temp"));
        ClearRecentRegistry(config);
    }

    private static void DeleteOfficeLockFiles(KioskConfig config, string temp)
    {
        var full = Path.GetFullPath(temp);
        if (!full.StartsWith(ProfileRoot(config) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(full)
            || IsReparsePoint(full))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(full, "~$*", SearchOption.TopDirectoryOnly))
        {
            DeletePath(file);
        }
    }

    private static void ClearRecentRegistry(KioskConfig config)
    {
        var sid = SidOf(config.KioskUserName);
        using var user = Registry.Users.OpenSubKey(sid, writable: true);
        if (user is null)
        {
            return;
        }

        DeleteSubKeys(user, @"Software\Microsoft\Windows\CurrentVersion\Explorer\RecentDocs");
        foreach (var relative in new[]
        {
            @"Software\Microsoft\Office\16.0\Word\File MRU",
            @"Software\Microsoft\Office\16.0\Excel\File MRU",
            @"Software\Microsoft\Office\16.0\Word\User MRU",
            @"Software\Microsoft\Office\16.0\Excel\User MRU",
            @"Software\Microsoft\Office\16.0\Word\Place MRU",
            @"Software\Microsoft\Office\16.0\Excel\Place MRU"
        })
        {
            using var key = user.OpenSubKey(relative, writable: true);
            if (key is null)
            {
                continue;
            }

            foreach (var value in key.GetValueNames())
            {
                if (value.Length > 0)
                {
                    key.DeleteValue(value, throwOnMissingValue: false);
                }
            }
        }
    }

    private static void DeleteSubKeys(RegistryKey user, string relative)
    {
        using var key = user.OpenSubKey(relative, writable: true);
        if (key is null)
        {
            return;
        }

        foreach (var child in key.GetSubKeyNames())
        {
            key.DeleteSubKeyTree(child, throwOnMissingSubKey: false);
        }

        foreach (var value in key.GetValueNames())
        {
            if (value.Length > 0)
            {
                key.DeleteValue(value, throwOnMissingValue: false);
            }
        }
    }

    private static void DeleteChildrenIfSafe(KioskConfig config, string path)
    {
        var full = Path.GetFullPath(path);
        if (!IsUnderUser(config, full)
            || !full.Contains(@"\AppData\Roaming\Microsoft\", StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(full)
            || IsReparsePoint(full))
        {
            return;
        }

        foreach (var child in Directory.EnumerateFileSystemEntries(full))
        {
            DeletePath(child);
        }
    }

    private static void DeletePath(string path)
    {
        var attributes = File.GetAttributes(path);
        if (attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            TryDelete(() =>
            {
                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    Directory.Delete(path, recursive: false);
                }
                else
                {
                    File.Delete(path);
                }
            }, path);
            return;
        }

        if (attributes.HasFlag(FileAttributes.Directory))
        {
            foreach (var child in Directory.EnumerateFileSystemEntries(path))
            {
                DeletePath(child);
            }

            TryDelete(() => Directory.Delete(path, recursive: false), path);
            return;
        }

        TryDelete(() =>
        {
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }, path);
    }

    private static void TryDelete(Action delete, string path)
    {
        try
        {
            delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog("Silinemedi, atlandı: " + path);
        }
    }

    private static string KioskBrowserRoot(KioskConfig config)
    {
        return Path.Combine(ProfileRoot(config), "AppData", "Local", "SharedPc", "KioskBrowser");
    }

    private static bool DirectoryHasEntries(string path)
    {
        return Directory.Exists(path) && !IsReparsePoint(path) && Directory.EnumerateFileSystemEntries(path).Any();
    }

    private static void DeleteTreeIfUnderUser(KioskConfig config, string path)
    {
        var full = Path.GetFullPath(path);
        if (!IsUnderUser(config, full) || !Directory.Exists(full) || IsReparsePoint(full))
        {
            return;
        }

        foreach (var child in Directory.EnumerateFileSystemEntries(full).ToArray())
        {
            if (!IsReparsePoint(child))
            {
                DeletePath(child);
            }
        }

        if (!Directory.EnumerateFileSystemEntries(full).Any())
        {
            Directory.Delete(full, recursive: false);
        }
    }

    private static string EdgeRoot(KioskConfig config)
    {
        return Path.Combine(ProfileRoot(config), "AppData", "Local", "Microsoft", "Edge", "User Data");
    }

    private static string ChromeRoot(KioskConfig config)
    {
        return Path.Combine(ProfileRoot(config), "AppData", "Local", "Google", "Chrome", "User Data");
    }

    private static string ProfileRoot(KioskConfig config)
    {
        return Path.GetFullPath(Path.Combine(@"C:\Users", config.KioskUserName));
    }

    private static bool IsUnderUser(KioskConfig config, string fullPath)
    {
        var root = ProfileRoot(config) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static string SidOf(string userName)
    {
        var account = new NTAccount(userName);
        return ((SecurityIdentifier)account.Translate(typeof(SecurityIdentifier))).Value;
    }

    private static string? OwnerSid(System.Diagnostics.Process process)
    {
        var handle = Native.NativeMethods.OpenProcess(Native.NativeMethods.ProcessQueryLimitedInformation, false, (uint)process.Id);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            if (!Native.NativeMethods.OpenProcessToken(handle, Native.NativeMethods.TokenQuery, out var token))
            {
                return null;
            }

            try
            {
                using var identity = new WindowsIdentity(token);
                return identity.User?.Value;
            }
            finally
            {
                Native.NativeMethods.CloseHandle(token);
            }
        }
        finally
        {
            Native.NativeMethods.CloseHandle(handle);
        }
    }

    private static bool IsReparsePoint(string path)
    {
        return (File.Exists(path) || Directory.Exists(path))
            && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    }
}
