namespace SharedPc.Kiosk.Services;

internal static class DesktopShortcut
{
    public static void Ensure()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
            {
                return;
            }

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrWhiteSpace(desktop))
            {
                return;
            }

            Directory.CreateDirectory(desktop);
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                return;
            }

            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(Path.Combine(desktop, "Shared PC Kiosk.lnk"));
            shortcut.TargetPath = exe;
            shortcut.WorkingDirectory = Path.GetDirectoryName(exe) ?? desktop;
            shortcut.IconLocation = exe + ",0";
            shortcut.Description = "Shared PC Kiosk";
            shortcut.Save();
        }
        catch (Exception)
        {
        }
    }
}
