using System.Text.Json;
using Microsoft.Win32;

namespace SharedPc.Kiosk.Services;

internal static class OfficeSaveLocation
{
    private const string WordKey = @"Software\Microsoft\Office\16.0\Word\Options";
    private const string ExcelKey = @"Software\Microsoft\Office\16.0\Excel\Options";
    private const string GeneralKey = @"Software\Microsoft\Office\16.0\Common\General";
    private static readonly string MarkerPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SharedPc",
        "Kiosk",
        "office-save-backup.json");

    private static bool _changed;
    private static bool _keep;

    public static string Prepare(string preferredFolder, bool keepAfterExit)
    {
        var folder = BrowserDownloads.ResolveFolder(preferredFolder, keepAfterExit);

        if (!_changed && !keepAfterExit)
        {
            WriteMarker(Capture());
        }

        TrySet(WordKey, "DOC-PATH", folder, RegistryValueKind.String);
        TrySet(ExcelKey, "DefaultPath", folder, RegistryValueKind.String);
        TrySet(GeneralKey, "PreferCloudSaveLocations", 0, RegistryValueKind.DWord);

        if (keepAfterExit)
        {
            try
            {
                SaveFolderGuard.Apply(folder);
            }
            catch (Exception)
            {
            }
        }

        _changed = true;
        _keep = keepAfterExit;
        return folder;
    }

    public static void RecoverInterruptedPreview()
    {
        if (!File.Exists(MarkerPath))
        {
            return;
        }

        try
        {
            var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(MarkerPath));
            if (backup is not null)
            {
                Apply(backup);
            }
        }
        catch (IOException)
        {
        }
        catch (JsonException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        finally
        {
            TryDeleteMarker();
        }
    }

    public static void Restore()
    {
        if (!_changed || _keep)
        {
            return;
        }

        RecoverInterruptedPreview();
        _changed = false;
    }

    private static void TrySet(string key, string name, object value, RegistryValueKind kind)
    {
        try
        {
            using var sub = Registry.CurrentUser.CreateSubKey(key);
            sub?.SetValue(name, value, kind);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
        }
    }

    private static Backup Capture()
    {
        return new Backup
        {
            HadWord = TryRead(WordKey, "DOC-PATH", out var word),
            WordPath = word,
            HadExcel = TryRead(ExcelKey, "DefaultPath", out var excel),
            ExcelPath = excel,
            HadCloud = TryReadInt(GeneralKey, "PreferCloudSaveLocations", out var cloud),
            Cloud = cloud
        };
    }

    private static void Apply(Backup backup)
    {
        WriteOrDelete(WordKey, "DOC-PATH", backup.HadWord, backup.WordPath, RegistryValueKind.String);
        WriteOrDelete(ExcelKey, "DefaultPath", backup.HadExcel, backup.ExcelPath, RegistryValueKind.String);
        if (backup.HadCloud)
        {
            using var general = Registry.CurrentUser.CreateSubKey(GeneralKey);
            general?.SetValue("PreferCloudSaveLocations", backup.Cloud, RegistryValueKind.DWord);
        }
        else
        {
            using var general = Registry.CurrentUser.OpenSubKey(GeneralKey, writable: true);
            general?.DeleteValue("PreferCloudSaveLocations", throwOnMissingValue: false);
        }
    }

    private static void WriteOrDelete(string key, string name, bool had, string? value, RegistryValueKind kind)
    {
        if (!had || !IsSafeRestorePath(value))
        {
            using var delete = Registry.CurrentUser.OpenSubKey(key, writable: true);
            delete?.DeleteValue(name, throwOnMissingValue: false);
            return;
        }

        using var sub = Registry.CurrentUser.CreateSubKey(key);
        sub?.SetValue(name, value!, kind);
    }

    private static bool TryRead(string key, string name, out string? value)
    {
        value = Registry.CurrentUser.OpenSubKey(key)?.GetValue(name) as string;
        return value is not null;
    }

    private static bool TryReadInt(string key, string name, out int value)
    {
        var raw = Registry.CurrentUser.OpenSubKey(key)?.GetValue(name);
        if (raw is int number)
        {
            value = number;
            return true;
        }

        value = 0;
        return false;
    }

    private static string? FirstWritable(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        try
        {
            var full = Path.GetFullPath(folder);
            Directory.CreateDirectory(full);
            if (new DirectoryInfo(full).Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return null;
            }

            var probe = Path.Combine(full, ".sharedkiosk-probe");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsSafeRestorePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 260)
        {
            return false;
        }

        if (value.IndexOfAny(['\r', '\n', '\0']) >= 0)
        {
            return false;
        }

        return Path.IsPathRooted(value)
            && !value.Contains("..", StringComparison.Ordinal)
            && !value.StartsWith("http", StringComparison.OrdinalIgnoreCase);
    }

    private static void WriteMarker(Backup backup)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
        File.WriteAllText(MarkerPath, JsonSerializer.Serialize(backup));
    }

    private static void TryDeleteMarker()
    {
        try
        {
            if (File.Exists(MarkerPath))
            {
                File.Delete(MarkerPath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class Backup
    {
        public bool HadWord { get; set; }
        public string? WordPath { get; set; }
        public bool HadExcel { get; set; }
        public string? ExcelPath { get; set; }
        public bool HadCloud { get; set; }
        public int Cloud { get; set; }
    }
}
