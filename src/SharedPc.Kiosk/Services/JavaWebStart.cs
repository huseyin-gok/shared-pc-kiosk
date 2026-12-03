namespace SharedPc.Kiosk.Services;

internal static class JavaWebStart
{
    public static string? Find()
    {
        foreach (var root in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        })
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }

            foreach (var folder in new[] { "Java", "OpenWebStart" })
            {
                var baseDir = Path.Combine(root, folder);
                if (!Directory.Exists(baseDir))
                {
                    continue;
                }

                var found = Directory.EnumerateFiles(baseDir, "javaws.exe", SearchOption.AllDirectories)
                    .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (found is not null)
                {
                    return found;
                }
            }
        }

        return null;
    }

    public static void Unblock(string filePath)
    {
        try
        {
            File.Delete(filePath + ":Zone.Identifier");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
