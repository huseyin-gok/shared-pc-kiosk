namespace SharedPc.Kiosk.Services;

internal sealed record DownloadEntry(
    string Name,
    string FullPath,
    string Extension,
    long Length,
    bool CanOpen,
    string Reason);

internal static class DownloadCatalog
{
    private static readonly HashSet<string> WordExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".doc", ".docx", ".rtf", ".txt"
    };

    private static readonly HashSet<string> ExcelExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".xls", ".xlsx", ".csv"
    };

    private static readonly HashSet<string> BlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".bat", ".cmd", ".com", ".scr", ".msi", ".msp", ".ps1", ".psm1", ".psd1",
        ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".reg", ".msc", ".dll",
        ".iso", ".img", ".vhd", ".vhdx", ".jar", ".cpl", ".lnk", ".url", ".application",
        ".docm", ".dotm", ".xlsm", ".xltm", ".xlsb", ".pptm", ".potm", ".py", ".inf", ".job"
    };

    public static IReadOnlyList<DownloadEntry> List(string downloadsPath)
    {
        var root = RequireDownloadsRoot(downloadsPath);
        if (!Directory.Exists(root))
        {
            return [];
        }

        var entries = new List<DownloadEntry>();
        foreach (var path in Directory.EnumerateFileSystemEntries(root))
        {
            if (IsReparsePoint(path))
            {
                entries.Add(new DownloadEntry(Path.GetFileName(path), path, "", 0, false, "Bağlantı açılamaz"));
                continue;
            }

            if (Directory.Exists(path))
            {
                if (Path.GetFileName(path).Equals("logs", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                entries.Add(new DownloadEntry(Path.GetFileName(path), path, "", 0, false, "Klasör açılamaz"));
                continue;
            }

            var extension = Path.GetExtension(path);
            var length = new FileInfo(path).Length;
            var (canOpen, reason) = Describe(extension);
            entries.Add(new DownloadEntry(Path.GetFileName(path), path, extension, length, canOpen, reason));
        }

        return entries
            .OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public static string? ResolveLauncher(string downloadsPath, string filePath, string? wordPath, string? excelPath, string? browserPath)
    {
        var root = RequireDownloadsRoot(downloadsPath);
        var full = Path.GetFullPath(filePath);
        if (!IsChildOf(root, full) || IsReparsePoint(full) || Directory.Exists(full))
        {
            return null;
        }

        var extension = Path.GetExtension(full);
        if (BlockedExtensions.Contains(extension) || !Describe(extension).CanOpen)
        {
            return null;
        }

        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return Existing(browserPath);
        }

        if (WordExtensions.Contains(extension))
        {
            return Existing(wordPath);
        }

        if (ExcelExtensions.Contains(extension))
        {
            return Existing(excelPath);
        }

        if (extension.Equals(".jnlp", StringComparison.OrdinalIgnoreCase))
        {
            return JavaWebStart.Find();
        }

        return null;
    }

    public static string RequireDownloadsRoot(string downloadsPath)
    {
        var full = Path.GetFullPath(downloadsPath);
        if (IsReparsePoint(full))
        {
            throw new InvalidOperationException("İndirilenler klasörü bir bağlantı olduğu için kullanılmayacak.");
        }

        return full;
    }

    private static (bool CanOpen, string Reason) Describe(string extension)
    {
        if (BlockedExtensions.Contains(extension))
        {
            return (false, "Çalıştırılabilir dosya veya betik açılamaz");
        }

        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return (true, "Tarayıcı");
        }

        if (WordExtensions.Contains(extension))
        {
            return (true, "Word");
        }

        if (ExcelExtensions.Contains(extension))
        {
            return (true, "Excel");
        }

        if (extension.Equals(".jnlp", StringComparison.OrdinalIgnoreCase))
        {
            return JavaWebStart.Find() is null
                ? (false, "Java bulunamadı")
                : (true, "Java");
        }

        return (false, "Bu tür açılmaz");
    }

    private static string? Existing(string? path)
    {
        return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
    }

    private static bool IsChildOf(string root, string fullPath)
    {
        var comparison = StringComparison.OrdinalIgnoreCase;
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(prefix, comparison);
    }

    private static bool IsReparsePoint(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return false;
        }

        return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    }
}
