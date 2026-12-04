using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    private readonly string _configPath;

    public AppConfig Current { get; private set; }

    public ConfigService()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TrayBatteryHUD");
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "config.json");
        Current = Load();
    }

    private AppConfig Load()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                string json = File.ReadAllText(_configPath);
                return JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
            }
        }
        catch
        {
            // При повреждении конфига используем настройки по умолчанию
        }

        return new AppConfig();
    }

    public void Save()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(Current, JsonOptions);
            File.WriteAllText(_configPath, json);
        }
        catch (Exception ex)
        {
            try
            {
                string logPath = Path.Combine(Path.GetDirectoryName(_configPath)!, "app.log");
                File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] Config save error: {ex.Message}{Environment.NewLine}");
            }
            catch { }
        }
    }
}
