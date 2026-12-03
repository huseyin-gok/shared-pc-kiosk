using Microsoft.Win32;

namespace SharedPc.Kiosk.Services;

internal static class ShellBrowsePolicy
{
    private const int AllDrives = 0x03FFFFFF;

    public static void ApplyForCurrentUser()
    {
        try
        {
            using var explorer = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer");
            explorer?.SetValue("NoDrives", AllDrives, RegistryValueKind.DWord);
            explorer?.SetValue("NoViewOnDrive", AllDrives, RegistryValueKind.DWord);
            explorer?.SetValue("NoNetHood", 1, RegistryValueKind.DWord);

            using var network = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Network");
            network?.SetValue("NoEntireNetwork", 1, RegistryValueKind.DWord);
            network?.SetValue("NoComputersNearMe", 1, RegistryValueKind.DWord);

            using var hidden = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\NonEnum");
            hidden?.SetValue("{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", 1, RegistryValueKind.DWord);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
        }
    }
}
