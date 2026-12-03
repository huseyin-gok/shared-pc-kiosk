using System.Security.Principal;
using Microsoft.Win32;

namespace SharedPc.Kiosk.Services;

// Ctrl+Alt+Del Windows güvenlik birleşimidir; Pro sürümünde program tarafından yakalanamaz.
// Kiosk açıkken bu ekranda yalnız İptal kalır. Kullanıcı ilke anahtarına standart hesap yazamadığı
// için değerler SYSTEM olarak çalışan hazırlık hizmetinde yazılır.
internal static class SecurityScreenPolicy
{
    private const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    private const string SystemKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string MachineSystemKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    public static void Secure(string kioskUserName)
    {
        using (var user = OpenUserHive(kioskUserName))
        {
            if (user is not null)
            {
                using var system = user.CreateSubKey(SystemKey);
                system.SetValue("DisableLockWorkstation", 1, RegistryValueKind.DWord);
                system.SetValue("DisableTaskMgr", 1, RegistryValueKind.DWord);
                system.SetValue("DisableChangePassword", 1, RegistryValueKind.DWord);
                using var explorer = user.CreateSubKey(ExplorerKey);
                explorer.SetValue("NoLogoff", 1, RegistryValueKind.DWord);
                explorer.SetValue("NoClose", 1, RegistryValueKind.DWord);
            }
        }

        using var machine = Registry.LocalMachine.CreateSubKey(MachineSystemKey);
        machine.SetValue("HideFastUserSwitching", 1, RegistryValueKind.DWord);
    }

    public static void Release(string kioskUserName)
    {
        using (var user = OpenUserHive(kioskUserName))
        {
            if (user is not null)
            {
                using var explorer = user.OpenSubKey(ExplorerKey, writable: true);
                explorer?.DeleteValue("NoLogoff", throwOnMissingValue: false);
                explorer?.DeleteValue("NoClose", throwOnMissingValue: false);
            }
        }

        using var machine = Registry.LocalMachine.CreateSubKey(MachineSystemKey);
        machine.SetValue("HideFastUserSwitching", 0, RegistryValueKind.DWord);
    }

    public static bool KioskRunningInUserSession()
    {
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("SharedPc.Kiosk"))
        {
            using (process)
            {
                if (process.SessionId != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static RegistryKey? OpenUserHive(string kioskUserName)
    {
        try
        {
            var sid = (SecurityIdentifier)new NTAccount(kioskUserName).Translate(typeof(SecurityIdentifier));
            return Registry.Users.OpenSubKey(sid.Value, writable: true);
        }
        catch (IdentityNotMappedException)
        {
            return null;
        }
    }
}
