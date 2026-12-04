using System.IO;
using System.Text.Json;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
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
            string json = JsonSerializer.Serialize(Current, JsonOptions);
            File.WriteAllText(_configPath, json);
        }
        catch
        {
            // Игнорируем временную ошибку записи
        }
    }
}
