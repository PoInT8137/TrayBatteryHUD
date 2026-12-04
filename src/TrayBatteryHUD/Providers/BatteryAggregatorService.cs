using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Providers;

public sealed class BatteryAggregatorService
{
    private readonly IReadOnlyList<IBatteryProvider> _providers;

    public BatteryAggregatorService()
    {
        _providers =
        [
            new PnPBatteryProvider(),
            new AepBatteryProvider(),
            new HidRadioBatteryProvider(),
            new XInputBatteryProvider()
        ];
    }

    public async Task<IReadOnlyList<BatteryDevice>> RefreshAsync(AppConfig config, CancellationToken ct = default)
    {
        var tasks = _providers.Select(p => SafeQueryAsync(p, ct));
        var batches = await Task.WhenAll(tasks);

        var merged = new Dictionary<string, BatteryDevice>(StringComparer.OrdinalIgnoreCase);

        foreach (var batch in batches)
        {
            foreach (var dev in batch)
            {
                if (!dev.IsOnline && !config.ShowOfflineRadioDevices)
                    continue;

                string dedupeKey = !string.IsNullOrWhiteSpace(dev.GroupKey)
                    ? dev.GroupKey
                    : dev.Name.ToLowerInvariant();

                if (!merged.TryGetValue(dedupeKey, out var existing))
                {
                    merged[dedupeKey] = dev;
                }
                else if (existing.BatteryPercent is null && dev.BatteryPercent is not null)
                {
                    merged[dedupeKey] = dev;
                }
            }
        }

        var list = merged.Values
            .Where(d => !config.HiddenDeviceIds.Contains(d.Id))
            .Select(d =>
            {
                if (config.CustomNames.TryGetValue(d.Id, out string? custom) && !string.IsNullOrWhiteSpace(custom))
                    d.Name = custom;
                return d;
            })
            .OrderByDescending(d => d.IsOnline)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return list;
    }

    private static async Task<IReadOnlyList<BatteryDevice>> SafeQueryAsync(IBatteryProvider provider, CancellationToken ct)
    {
        try
        {
            Log($"Provider {provider.Name} start");
            var res = await provider.GetDevicesAsync(ct);
            Log($"Provider {provider.Name} done: {res.Count}");
            return res;
        }
        catch (Exception ex)
        {
            Log($"Provider {provider.Name} error: {ex.Message}");
            return Array.Empty<BatteryDevice>();
        }
    }

    private static void Log(string msg)
    {
        try
        {
            string dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TrayBatteryHUD");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(dir, "app.log"),
                $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}");
        }
        catch { }
    }
}
