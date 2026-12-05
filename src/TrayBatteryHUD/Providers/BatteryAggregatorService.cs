using TrayBatteryHUD.Models;
using TrayBatteryHUD.Services;

namespace TrayBatteryHUD.Providers;

public sealed class BatteryAggregatorService
{
    private readonly IReadOnlyList<IBatteryProvider> _providers;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public BatteryAggregatorService()
        : this([
            new PnPBatteryProvider(),
            new AepBatteryProvider(),
            new AirPodsBatteryProvider(),
            new HidRadioBatteryProvider(),
            new XInputBatteryProvider()
        ])
    {
    }

    internal BatteryAggregatorService(IReadOnlyList<IBatteryProvider> providers)
    {
        _providers = providers;
    }

    public async Task<IReadOnlyList<BatteryDevice>> RefreshAsync(AppConfig config, CancellationToken ct = default)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            var tasks = _providers.Select(p => SafeQueryAsync(p, ct));
            var batches = await Task.WhenAll(tasks);

            var merged = new Dictionary<string, BatteryDevice>(StringComparer.OrdinalIgnoreCase);

            foreach (var batch in batches)
            {
                foreach (var dev in batch)
                {
                    if (dev.BatteryPercent is < 0 or > 100)
                        continue;

                    if (!dev.IsOnline && !config.ShowOfflineRadioDevices)
                        continue;

                    string dedupeKey = !string.IsNullOrWhiteSpace(dev.GroupKey)
                        ? dev.GroupKey
                        : dev.Name.ToLowerInvariant();

                    if (!merged.TryGetValue(dedupeKey, out var existing))
                    {
                        merged[dedupeKey] = dev;
                    }
                    else
                    {
                        // Приоритет: онлайн > оффлайн, наличие процента > null, свежее > старое; сохраняем флаг зарядки
                        bool charging = existing.IsCharging || dev.IsCharging;
                        bool replace = (!existing.IsOnline && dev.IsOnline)
                                    || (existing.BatteryPercent is null && dev.BatteryPercent is not null)
                                    || (existing.IsOnline == dev.IsOnline && dev.BatteryPercent is not null && dev.LastUpdated > existing.LastUpdated);

                        if (replace)
                        {
                            dev.IsCharging = charging;
                            merged[dedupeKey] = dev;
                        }
                        else
                        {
                            existing.IsCharging = charging;
                        }
                    }
                }
            }

            return merged.Values
                .Where(d => !config.HiddenDeviceIds.Contains(d.Id) &&
                            (d.GroupKey == null || !config.HiddenDeviceIds.Contains(d.GroupKey)))
                .Select(d =>
                {
                    if ((config.CustomNames.TryGetValue(d.Id, out string? custom) ||
                        (d.GroupKey != null && config.CustomNames.TryGetValue(d.GroupKey, out custom))) &&
                        !string.IsNullOrWhiteSpace(custom))
                    {
                        d.Name = custom;
                    }
                    return d;
                })
                .OrderByDescending(d => d.IsOnline)
                .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static async Task<IReadOnlyList<BatteryDevice>> SafeQueryAsync(IBatteryProvider provider, CancellationToken ct)
    {
        try
        {
            LogService.Write($"Provider {provider.Name} start");
            var res = await provider.GetDevicesAsync(ct);
            LogService.Write($"Provider {provider.Name} done: {res.Count}");
            return res;
        }
        catch (Exception ex)
        {
            LogService.Write($"Provider {provider.Name} error: {ex.Message}");
            return Array.Empty<BatteryDevice>();
        }
    }
}
