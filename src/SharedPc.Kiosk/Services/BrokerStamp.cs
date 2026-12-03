using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedPc.Kiosk.Services;

internal static class BrokerStamp
{
    private static string FilePath => Path.Combine(KioskPaths.Root, "broker.pid");

    public static void Write()
    {
        Directory.CreateDirectory(KioskPaths.Root);
        File.WriteAllText(FilePath, Environment.ProcessId.ToString());
        var security = new FileSecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            FileSystemRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            FileSystemRights.Read,
            AccessControlType.Allow));
        new FileInfo(FilePath).SetAccessControl(security);
    }

    public static bool Matches(uint processId)
    {
        try
        {
            var text = File.ReadAllText(FilePath).Trim();
            return uint.TryParse(text, out var saved) && saved == processId;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
