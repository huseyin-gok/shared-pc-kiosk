using SharedPc.Kiosk.Models;

namespace SharedPc.Kiosk.Services;

internal static class ConfigStore
{
    public static KioskConfig Load()
    {
        var path = ResolvePath();
        return KioskConfig.Parse(File.ReadAllText(path));
    }

    public static string ResolvePath()
    {
        if (File.Exists(KioskPaths.ConfigPath))
        {
            return KioskPaths.ConfigPath;
        }

        var besideExe = Path.Combine(AppContext.BaseDirectory, KioskPaths.ConfigFileName);
        if (File.Exists(besideExe))
        {
            return besideExe;
        }

        throw new FileNotFoundException(
            "Kiosk yapılandırması bulunamadı. Kurulum config.json dosyasını ProgramData altına yazar.",
            KioskPaths.ConfigPath);
    }
}
