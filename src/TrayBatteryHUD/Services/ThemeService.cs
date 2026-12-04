using Microsoft.Win32;

namespace TrayBatteryHUD.Services;

public static class ThemeService
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool IsSystemLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, writable: false);
            if (key?.GetValue("SystemUsesLightTheme") is int sysVal)
                return sysVal != 0;
            if (key?.GetValue("AppsUseLightTheme") is int appVal)
                return appVal != 0;
        }
        catch
        {
            // По умолчанию используем тёмную тему (как стандартную для панели задач Win11)
        }

        return false;
    }
}
