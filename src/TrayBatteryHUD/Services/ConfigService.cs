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

    private readonly object _sync = new();
    private readonly string _configPath;
    private readonly string _backupPath;

    public AppConfig Current { get; private set; }

    public ConfigService()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TrayBatteryHUD");
        try { Directory.CreateDirectory(dir); } catch { }

        _configPath = Path.Combine(dir, "config.json");
        _backupPath = Path.Combine(dir, "config.json.bak");
        Current = Load();
    }

    private AppConfig Load()
    {
        lock (_sync)
        {
            if (TryLoadFile(_configPath, out var cfg))
                return cfg;

            if (File.Exists(_configPath))
            {
                try
                {
                    File.Copy(_configPath, _configPath + ".corrupt", overwrite: true);
                }
                catch { }
            }

            if (TryLoadFile(_backupPath, out var backupCfg))
            {
                LogService.Write("Config recovered from config.json.bak");
                return backupCfg;
            }

            var defaults = new AppConfig();
            defaults.Normalize();
            return defaults;
        }
    }

    private static bool TryLoadFile(string path, out AppConfig config)
    {
        config = new AppConfig();
        try
        {
            if (!File.Exists(path)) return false;
            string json = File.ReadAllText(path);
            var parsed = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
            if (parsed == null) return false;
            parsed.Normalize();
            config = parsed;
            return true;
        }
        catch (Exception ex)
        {
            LogService.Write($"Config load error ({Path.GetFileName(path)}): {ex.Message}");
            return false;
        }
    }

    public void Save()
    {
        lock (_sync)
        {
            try
            {
                Current.Normalize();
                string? dir = Path.GetDirectoryName(_configPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                string json = JsonSerializer.Serialize(Current, JsonOptions);
                string tmpPath = _configPath + ".tmp";

                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var sw = new StreamWriter(fs))
                {
                    sw.Write(json);
                    sw.Flush();
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(_configPath))
                    File.Replace(tmpPath, _configPath, _backupPath, ignoreMetadataErrors: true);
                else
                    File.Move(tmpPath, _configPath, overwrite: true);
            }
            catch (Exception ex)
            {
                LogService.Write($"Config save error: {ex.Message}");
            }
        }
    }
}
