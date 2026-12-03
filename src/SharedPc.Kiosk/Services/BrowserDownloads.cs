using System.Diagnostics;
using SharedPc.Kiosk.Native;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace SharedPc.Kiosk.Services;

internal static class BrowserDownloads
{
    private static readonly string MarkerPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SharedPc",
        "Kiosk",
        "browser-download-backup.json");

    private static bool _changed;
    private static bool _keep;

    public static bool IsBrowser(string exePath)
    {
        var name = Path.GetFileName(exePath);
        return name.Equals("msedge.exe", StringComparison.OrdinalIgnoreCase)
            || name.Equals("chrome.exe", StringComparison.OrdinalIgnoreCase);
    }

    public static string ProfileDirectory(string exePath)
    {
        var leaf = Path.GetFileName(exePath).Equals("chrome.exe", StringComparison.OrdinalIgnoreCase) ? "Chrome" : "Edge";
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SharedPc",
            "KioskBrowser",
            leaf);
    }

    public static IReadOnlyList<string> LaunchArguments(string exePath)
    {
        var arguments = new List<string>
        {
            "--user-data-dir=" + ProfileDirectory(exePath),
            "--no-first-run",
            "--no-default-browser-check",
            "--disable-session-crashed-bubble"
        };
        var trust = ArkSignerTrust.ChromeArgument();
        if (trust is not null)
        {
            arguments.Add(trust);
        }

        return arguments;
    }

    public static void CloseKioskProfile(string exePath)
    {
        StopProfile(exePath);
    }

    public static string ResolveFolder(string preferredFolder, bool kioskUser)
    {
        if (kioskUser)
        {
            var preferred = FirstWritable(preferredFolder);
            if (preferred is not null)
            {
                return preferred;
            }
        }

        var session = FirstWritable(KioskPaths.SessionDownloads);
        if (session is null)
        {
            throw new IOException("Kiosk İndirilenler klasörü kullanılamıyor.");
        }

        return session;
    }

    public static int Clear(string folder, string allowedUserFolder)
    {
        var full = Path.GetFullPath(folder);
        if (!IsSessionFolder(full, allowedUserFolder))
        {
            throw new InvalidOperationException("Yalnız kiosk İndirilenler klasörü silinebilir.");
        }

        if (!Directory.Exists(full) || new DirectoryInfo(full).Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return 0;
        }

        var removed = 0;
        foreach (var child in Directory.EnumerateFileSystemEntries(full).ToArray())
        {
            if (new DirectoryInfo(child).Attributes.HasFlag(FileAttributes.ReparsePoint)
                || File.GetAttributes(child).HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            if (Directory.Exists(child))
            {
                Directory.Delete(child, recursive: true);
            }
            else
            {
                File.SetAttributes(child, FileAttributes.Normal);
                File.Delete(child);
            }

            removed++;
        }

        return removed;
    }

    private static bool IsSessionFolder(string full, string allowedUserFolder)
    {
        if (string.Equals(full, Path.GetFullPath(KioskPaths.SessionDownloads), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(allowedUserFolder)
            && string.Equals(full, Path.GetFullPath(allowedUserFolder), StringComparison.OrdinalIgnoreCase);
    }

    public static string Prepare(string preferredFolder, bool keepAfterExit)
    {
        var folder = ResolveFolder(preferredFolder, keepAfterExit);

        Backup? previous = null;
        var readable = true;
        try
        {
            previous = Capture();
        }
        catch (UnauthorizedAccessException)
        {
            readable = false;
        }
        catch (System.Security.SecurityException)
        {
            readable = false;
        }

        var wroteEdge = TrySetPolicy(@"Software\Policies\Microsoft\Edge", folder);
        var wroteChrome = TrySetPolicy(@"Software\Policies\Google\Chrome", folder);
        if ((wroteEdge || wroteChrome) && readable && previous is not null)
        {
            if (!_changed && !keepAfterExit)
            {
                WriteMarker(previous);
            }

            _changed = true;
            _keep = keepAfterExit;
        }

        return folder;
    }

    public static void EnsureProfile(string exePath, string downloadFolder)
    {
        var root = ProfileDirectory(exePath);
        var profile = Path.Combine(root, "Default");
        Directory.CreateDirectory(profile);
        if (new DirectoryInfo(root).Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return;
        }

        if (ProfileRunning(exePath) && PreferencesUseFolder(profile, downloadFolder))
        {
            return;
        }

        StopProfile(exePath);

        var preferences = Path.Combine(profile, "Preferences");
        JsonNode rootNode;
        try
        {
            rootNode = File.Exists(preferences)
                ? JsonNode.Parse(File.ReadAllText(preferences)) ?? new JsonObject()
                : new JsonObject();
        }
        catch (JsonException)
        {
            rootNode = new JsonObject();
        }
        catch (IOException)
        {
            return;
        }

        var download = rootNode["download"] as JsonObject ?? new JsonObject();
        download["default_directory"] = downloadFolder;
        download["prompt_for_download"] = false;
        download["directory_upgrade"] = true;
        rootNode["download"] = download;
        var save = rootNode["savefile"] as JsonObject ?? new JsonObject();
        save["default_directory"] = downloadFolder;
        rootNode["savefile"] = save;
        File.WriteAllText(preferences, rootNode.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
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
            try
            {
                File.Delete(MarkerPath);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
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

    private static bool PreferencesUseFolder(string profile, string downloadFolder)
    {
        var preferences = Path.Combine(profile, "Preferences");
        if (!File.Exists(preferences))
        {
            return false;
        }

        try
        {
            var node = JsonNode.Parse(File.ReadAllText(preferences));
            var current = node?["download"]?["default_directory"]?.GetValue<string>();
            return string.Equals(current, downloadFolder, StringComparison.OrdinalIgnoreCase);
        }
        catch (IOException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void StopProfile(string exePath)
    {
        var name = Path.GetFileNameWithoutExtension(exePath);
        var profile = ProfileDirectory(exePath);
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                if (!ProcessCommandLine.Contains(process.Id, profile))
                {
                    continue;
                }

                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                }
            }
        }
    }

    private static bool ProfileRunning(string exePath)
    {
        var name = Path.GetFileNameWithoutExtension(exePath);
        var profile = ProfileDirectory(exePath);
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                if (ProcessCommandLine.Contains(process.Id, profile))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TrySetPolicy(string key, string folder)
    {
        try
        {
            SetPolicy(key, folder);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (System.Security.SecurityException)
        {
            return false;
        }
    }

    private static void SetPolicy(string key, string folder)
    {
        using var policy = Registry.CurrentUser.CreateSubKey(key);
        policy?.SetValue("DownloadDirectory", folder, RegistryValueKind.String);
        policy?.SetValue("PromptForDownloadLocation", 0, RegistryValueKind.DWord);
        policy?.SetValue("DownloadRestrictions", 0, RegistryValueKind.DWord);
        policy?.SetValue(
            "ExemptDomainFileTypePairsFromFileTypeDownloadWarnings",
            "[{\"file_extension\":\"jnlp\",\"domains\":[\"*\"]}]",
            RegistryValueKind.String);
    }

    private static Backup Capture()
    {
        return new Backup
        {
            Edge = ReadPolicy(@"Software\Policies\Microsoft\Edge"),
            Chrome = ReadPolicy(@"Software\Policies\Google\Chrome")
        };
    }

    private static PolicyValue ReadPolicy(string key)
    {
        using var policy = Registry.CurrentUser.OpenSubKey(key);
        return new PolicyValue
        {
            HadDirectory = policy?.GetValue("DownloadDirectory") is string directory && directory.Length > 0,
            Directory = policy?.GetValue("DownloadDirectory") as string,
            HadPrompt = policy?.GetValue("PromptForDownloadLocation") is int,
            Prompt = policy?.GetValue("PromptForDownloadLocation") is int prompt ? prompt : 0
        };
    }

    private static void Apply(Backup backup)
    {
        try
        {
            WritePolicy(@"Software\Policies\Microsoft\Edge", backup.Edge);
            WritePolicy(@"Software\Policies\Google\Chrome", backup.Chrome);
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (System.Security.SecurityException)
        {
        }
    }

    private static void WritePolicy(string key, PolicyValue? value)
    {
        value ??= new PolicyValue();
        using var policy = Registry.CurrentUser.CreateSubKey(key);
        if (policy is null)
        {
            return;
        }

        if (value.HadDirectory && !string.IsNullOrWhiteSpace(value.Directory))
        {
            policy.SetValue("DownloadDirectory", value.Directory, RegistryValueKind.String);
        }
        else
        {
            policy.DeleteValue("DownloadDirectory", throwOnMissingValue: false);
        }

        if (value.HadPrompt)
        {
            policy.SetValue("PromptForDownloadLocation", value.Prompt, RegistryValueKind.DWord);
        }
        else
        {
            policy.DeleteValue("PromptForDownloadLocation", throwOnMissingValue: false);
        }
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

    private static void WriteMarker(Backup backup)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
        File.WriteAllText(MarkerPath, JsonSerializer.Serialize(backup));
    }

    private sealed class Backup
    {
        public PolicyValue? Edge { get; set; }
        public PolicyValue? Chrome { get; set; }
    }

    private sealed class PolicyValue
    {
        public bool HadDirectory { get; set; }
        public string? Directory { get; set; }
        public bool HadPrompt { get; set; }
        public int Prompt { get; set; }
    }
}
