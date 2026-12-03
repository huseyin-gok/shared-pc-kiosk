namespace SharedPc.Kiosk.Services;

internal static class DiskSpace
{
    public static bool TryGetFreeMegabytes(string path, out long freeMegabytes)
    {
        freeMegabytes = 0;
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrWhiteSpace(root))
            {
                root = Path.GetPathRoot(Environment.SystemDirectory);
            }

            if (string.IsNullOrWhiteSpace(root))
            {
                return false;
            }

            var drive = new DriveInfo(root);
            if (!drive.IsReady)
            {
                return false;
            }

            freeMegabytes = drive.AvailableFreeSpace / (1024 * 1024);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
