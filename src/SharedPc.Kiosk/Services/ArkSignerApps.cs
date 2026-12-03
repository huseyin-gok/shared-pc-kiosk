using System.Diagnostics;

namespace SharedPc.Kiosk.Services;

internal static class ArkSignerApps
{
    public static string? Resolve(string? configured)
    {
        var installs = Find(configured);
        return installs.Count == 0 ? null : installs[0].Path;
    }

    public static string VersionLabel(string? path)
    {
        var installs = Find(path);
        if (installs.Count == 0)
        {
            return "";
        }

        return installs.Count == 1
            ? "Sürüm " + installs[0].Version
            : "Sürüm " + installs[0].Version;
    }

    public static int Count(string? configured)
    {
        return Find(configured).Count;
    }

    private static IReadOnlyList<Install> Find(string? configured)
    {
        var found = new List<Install>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Candidates(configured))
        {
            if (!File.Exists(path))
            {
                continue;
            }

            var full = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(full);
            if (string.IsNullOrWhiteSpace(directory) || !seen.Add(directory))
            {
                continue;
            }

            found.Add(new Install(full, ReadVersion(full, directory)));
        }

        found.Sort((left, right) => CompareVersion(right.Version, left.Version));
        return found;
    }

    private static IEnumerable<string> Candidates(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            yield return configured;
        }

        foreach (var root in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        })
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                continue;
            }

            yield return Path.Combine(root, "Ark", "ArkSigner", "ArkSignerManagement.exe");
            yield return Path.Combine(root, "Programs", "Ark", "ArkSigner", "ArkSignerManagement.exe");

            IEnumerable<string> folders;
            try
            {
                folders = Directory.EnumerateDirectories(root, "ArkSigner*");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var folder in folders)
            {
                IEnumerable<string> matches;
                try
                {
                    matches = Directory.EnumerateFiles(folder, "ArkSignerManagement.exe", SearchOption.AllDirectories);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                foreach (var match in matches)
                {
                    yield return match;
                }
            }
        }
    }

    private static string ReadVersion(string path, string directory)
    {
        var folder = DirectoryNameVersion(directory);
        var file = FileVersion(path);
        if (string.IsNullOrWhiteSpace(folder))
        {
            return string.IsNullOrWhiteSpace(file) ? "bilinmiyor" : file;
        }

        if (string.IsNullOrWhiteSpace(file))
        {
            return folder;
        }

        return CompareVersion(folder, file) >= 0 ? folder : file;
    }

    private static string DirectoryNameVersion(string directory)
    {
        var name = new DirectoryInfo(directory).Name;
        var marker = name.LastIndexOf("v", StringComparison.OrdinalIgnoreCase);
        if (marker < 0 || marker == name.Length - 1)
        {
            return "";
        }

        var text = name[(marker + 1)..].Trim();
        return text.Length > 0 && char.IsDigit(text[0]) ? text : "";
    }

    private static string FileVersion(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var version = string.IsNullOrWhiteSpace(info.ProductVersion) ? info.FileVersion : info.ProductVersion;
            if (string.IsNullOrWhiteSpace(version))
            {
                return "";
            }

            var plus = version.IndexOf('+');
            return (plus > 0 ? version[..plus] : version).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    private static int CompareVersion(string left, string right)
    {
        var a = Parts(left);
        var b = Parts(right);
        var count = Math.Max(a.Length, b.Length);
        for (var index = 0; index < count; index++)
        {
            var av = index < a.Length ? a[index] : 0;
            var bv = index < b.Length ? b[index] : 0;
            var compared = av.CompareTo(bv);
            if (compared != 0)
            {
                return compared;
            }
        }

        return 0;
    }

    private static int[] Parts(string version)
    {
        var tokens = version.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var numbers = new int[tokens.Length];
        for (var index = 0; index < tokens.Length; index++)
        {
            var digits = new string(tokens[index].TakeWhile(char.IsDigit).ToArray());
            numbers[index] = int.TryParse(digits, out var number) ? number : 0;
        }

        return numbers;
    }

    private sealed record Install(string Path, string Version);
}
