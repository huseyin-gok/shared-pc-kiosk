namespace SharedPc.Kiosk.Services;

internal static class OfficeApps
{
    public static string? Word(string? configured)
    {
        return Resolve(configured, "WINWORD.EXE");
    }

    public static string? Excel(string? configured)
    {
        return Resolve(configured, "EXCEL.EXE");
    }

    private static string? Resolve(string? configured, string fileName)
    {
        foreach (var candidate in Candidates(configured, fileName))
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return configured;
    }

    private static IEnumerable<string> Candidates(string? configured, string fileName)
    {
        foreach (var root in ProgramRoots())
        {
            yield return Path.Combine(root, "Microsoft Office", "Root", "Office16", fileName);
        }

        if (!string.IsNullOrWhiteSpace(configured))
        {
            yield return configured;
        }

        foreach (var root in ProgramRoots())
        {
            yield return Path.Combine(root, "Microsoft Office", "Office16", fileName);
        }
    }

    private static IEnumerable<string> ProgramRoots()
    {
        foreach (var root in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        })
        {
            if (!string.IsNullOrWhiteSpace(root))
            {
                yield return root;
            }
        }
    }

    private static bool Exists(string? path)
    {
        return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
    }
}
