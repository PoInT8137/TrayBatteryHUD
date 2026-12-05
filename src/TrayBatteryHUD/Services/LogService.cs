using System.IO;

namespace TrayBatteryHUD.Services;

public static class LogService
{
    private static readonly object Sync = new();
    private const long MaxLogBytes = 512 * 1024; // 512 KB

    public static string LogDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TrayBatteryHUD");

    private static readonly string LogPath = Path.Combine(LogDir, "app.log");
    private static readonly string OldLogPath = Path.Combine(LogDir, "app.log.old");
    private static readonly string ErrorLogPath = Path.Combine(LogDir, "errors.log");
    private static readonly string OldErrorLogPath = Path.Combine(LogDir, "errors.log.old");

    public static void Write(string message)
    {
        AppendLine(LogPath, OldLogPath, message);
    }

    public static void WriteError(string context, Exception ex)
    {
        string line = $"[ERROR] {context}: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}";
        AppendLine(LogPath, OldLogPath, line);
        AppendLine(ErrorLogPath, OldErrorLogPath, line);
    }

    public static void WriteError(string context, string message)
    {
        string line = $"[ERROR] {context}: {message}";
        AppendLine(LogPath, OldLogPath, line);
        AppendLine(ErrorLogPath, OldErrorLogPath, line);
    }

    public static string GetRecentErrors(int maxLines = 40)
    {
        lock (Sync)
        {
            try
            {
                if (!File.Exists(ErrorLogPath))
                    return "(ошибок не зафиксировано)";

                var lines = File.ReadAllLines(ErrorLogPath);
                if (lines.Length == 0)
                    return "(ошибок не зафиксировано)";

                return string.Join(Environment.NewLine, lines.TakeLast(maxLines));
            }
            catch
            {
                return "(не удалось прочитать errors.log)";
            }
        }
    }

    private static void AppendLine(string path, string oldPath, string message)
    {
        lock (Sync)
        {
            try
            {
                Directory.CreateDirectory(LogDir);
                if (File.Exists(path) && new FileInfo(path).Length > MaxLogBytes)
                {
                    File.Move(path, oldPath, overwrite: true);
                }

                File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
            }
            catch
            {
                // Не допускаем падения приложения из-за логгера
            }
        }
    }
}
