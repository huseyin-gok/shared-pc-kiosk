using Microsoft.Win32;

namespace SharedPc.Kiosk.Services;

internal static class UsbStoragePolicy
{
    private static readonly string[] StorageClasses =
    [
        "{53f5630d-b6bf-11d0-94f2-00a0c91efb8b}",
        "{53f56308-b6bf-11d0-94f2-00a0c91efb8b}",
        "{53f56311-b6bf-11d0-94f2-00a0c91efb8b}",
        "{53f5630b-b6bf-11d0-94f2-00a0c91efb8b}",
        "{6AC27878-A6FA-4155-BA85-F98F491D4F33}"
    ];

    public static void ApplyForCurrentUser()
    {
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(@"Software\Policies\Microsoft\Windows\RemovableStorageDevices");
            root?.SetValue("Deny_All", 1, RegistryValueKind.DWord);
            foreach (var classId in StorageClasses)
            {
                using var key = root?.CreateSubKey(classId);
                key?.SetValue("Deny_Read", 1, RegistryValueKind.DWord);
                key?.SetValue("Deny_Write", 1, RegistryValueKind.DWord);
                key?.SetValue("Deny_Execute", 1, RegistryValueKind.DWord);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
        }
    }
}
