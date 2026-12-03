using System.Reflection;

namespace SharedPc.Kiosk;

internal static class KioskVersion
{
    public static string Current { get; } = Read();

    private static string Read()
    {
        var version = typeof(KioskVersion).Assembly.GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
