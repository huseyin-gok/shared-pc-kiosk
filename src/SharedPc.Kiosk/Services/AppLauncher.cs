namespace SharedPc.Kiosk.Services;

internal static class AppLauncher
{
    public static System.Diagnostics.Process? Start(string exePath, string? argument, string? workingDirectory, IReadOnlyList<string>? browserArguments = null)
    {
        var exe = Path.GetFullPath(exePath);
        if (!File.Exists(exe))
        {
            throw new FileNotFoundException("Program bulunamadı.", exe);
        }

        var start = new System.Diagnostics.ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            WorkingDirectory = Directory.Exists(workingDirectory) ? workingDirectory : Path.GetDirectoryName(exe) ?? Environment.SystemDirectory
        };

        if (browserArguments is not null)
        {
            foreach (var browserArgument in browserArguments)
            {
                if (!IsKioskBrowserArgument(browserArgument))
                {
                    throw new InvalidOperationException("Tarayıcı bağımsız değişkeni kabul edilmedi.");
                }

                start.ArgumentList.Add(browserArgument);
            }
        }

        if (!string.IsNullOrWhiteSpace(argument))
        {
            if (!IsSafeArgument(argument))
            {
                throw new InvalidOperationException("Program bağımsız değişkeni kabul edilmedi.");
            }

            start.ArgumentList.Add(argument);
        }

        return System.Diagnostics.Process.Start(start);
    }

    private static bool IsSafeArgument(string argument)
    {
        if (argument.StartsWith('-') || argument.StartsWith('/'))
        {
            return false;
        }

        if (File.Exists(argument))
        {
            return true;
        }

        if (Uri.TryCreate(argument, UriKind.Absolute, out var uri))
        {
            return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
        }

        return false;
    }

    private static bool IsKioskBrowserArgument(string argument)
    {
        if (argument is "--no-first-run" or "--no-default-browser-check" or "--disable-session-crashed-bubble")
        {
            return true;
        }

        var trust = ArkSignerTrust.ChromeArgument();
        if (trust is not null && string.Equals(argument, trust, StringComparison.Ordinal))
        {
            return true;
        }

        const string prefix = "--user-data-dir=";
        if (!argument.StartsWith(prefix, StringComparison.Ordinal) || argument.Contains('"', StringComparison.Ordinal))
        {
            return false;
        }

        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SharedPc",
            "KioskBrowser");
        var full = Path.GetFullPath(argument[prefix.Length..]);
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
