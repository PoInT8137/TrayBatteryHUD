using System.Diagnostics;
using Microsoft.Win32;

namespace TrayBatteryHUD.Services;

public static class AutostartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string AppName = "TrayBatteryHUD";

    private static string? CurrentExePath =>
        Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;

    public static bool IsEnabled()
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            if (runKey?.GetValue(AppName) is not string val || string.IsNullOrWhiteSpace(val))
                return false;

            string? current = CurrentExePath;
            if (!string.IsNullOrWhiteSpace(current))
            {
                string trimmed = val.Trim().Trim('"');
                if (!string.Equals(trimmed, current, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            // Проверяем, не отключён ли автозапуск пользователем в Диспетчере задач Windows 11
            using var approvedKey = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath, writable: false);
            if (approvedKey?.GetValue(AppName) is byte[] bytes && bytes.Length > 0 && bytes[0] != 0x02 && bytes[0] != 0x06)
                return false;

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (runKey == null) return false;

            if (enabled)
            {
                string? exePath = CurrentExePath;
                if (string.IsNullOrWhiteSpace(exePath)) return false;

                runKey.SetValue(AppName, $"\"{exePath}\"");

                // Снимаем возможную блокировку в StartupApproved
                try
                {
                    using var approvedKey = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath, writable: true);
                    approvedKey?.DeleteValue(AppName, throwOnMissingValue: false);
                }
                catch { }
            }
            else
            {
                runKey.DeleteValue(AppName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex)
        {
            LogService.Write($"Autostart update error: {ex.Message}");
            return false;
        }
    }
}
