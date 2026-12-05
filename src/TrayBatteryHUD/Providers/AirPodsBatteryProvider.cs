using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using TrayBatteryHUD.Models;
using TrayBatteryHUD.Services;
using Windows.Devices.Bluetooth.Advertisement;

namespace TrayBatteryHUD.Providers;

/// <summary>
/// Пассивный слушатель BLE Advertisement пакетов Apple Continuity (CompanyId 0x004C, тип 0x07)
/// для чтения заряда AirPods (1/2/3/4/Pro/Pro 2/Max) и Beats.
/// </summary>
public sealed class AirPodsBatteryProvider : IBatteryProvider, IDisposable
{
    public string Name => "AirPods BLE";

    private const ushort AppleCompanyId = 0x004C;
    private const short MinRssiDbm = -72;
    private static readonly TimeSpan StaleTimeout = TimeSpan.FromMinutes(3);

    private readonly BluetoothLEAdvertisementWatcher? _watcher;
    private readonly ConcurrentDictionary<string, AirPodsReading> _readings = new();

    private sealed record AirPodsReading(
        string ModelName,
        int? LeftPercent,
        int? RightPercent,
        int? CasePercent,
        bool LeftCharging,
        bool RightCharging,
        bool CaseCharging,
        short Rssi,
        DateTime SeenAt);

    public AirPodsBatteryProvider()
    {
        try
        {
            var filter = new BluetoothLEAdvertisementFilter();
            var mfg = new BluetoothLEManufacturerData { CompanyId = AppleCompanyId };
            filter.Advertisement.ManufacturerData.Add(mfg);

            _watcher = new BluetoothLEAdvertisementWatcher(filter)
            {
                ScanningMode = BluetoothLEScanningMode.Passive
            };
            _watcher.Received += OnAdvertisementReceived;
            _watcher.Start();
            LogService.Write("AirPods BLE watcher started.");
        }
        catch (Exception ex)
        {
            LogService.Write($"AirPods BLE watcher init skipped: {ex.Message}");
            _watcher = null;
        }
    }

    private void OnAdvertisementReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
    {
        try
        {
            if (args.RawSignalStrengthInDBm < MinRssiDbm)
                return;

            foreach (var mfg in args.Advertisement.ManufacturerData)
            {
                if (mfg.CompanyId != AppleCompanyId) continue;
                byte[] data = mfg.Data.ToArray();
                if (data.Length < 10) continue;

                // Apple Proximity Pairing Message: type 0x07, length 0x19 (25 bytes)
                if (data[0] != 0x07 || data[1] != 0x19) continue;

                ushort modelId = (ushort)((data[3] << 8) | data[4]);
                string? modelName = ResolveModelName(modelId);
                if (modelName == null) continue;

                bool isFlipped = (data[5] & 0x20) == 0;
                int rawHigh = (data[6] >> 4) & 0x0F;
                int rawLow = data[6] & 0x0F;

                int rawLeft = isFlipped ? rawHigh : rawLow;
                int rawRight = isFlipped ? rawLow : rawHigh;
                int rawCase = data[7] & 0x0F;
                int chargeFlags = (data[7] >> 4) & 0x0F;

                int? leftPct = rawLeft <= 10 ? rawLeft * 10 : null;
                int? rightPct = rawRight <= 10 ? rawRight * 10 : null;
                int? casePct = rawCase <= 10 ? rawCase * 10 : null;

                if (leftPct == null && rightPct == null && casePct == null)
                    continue;

                bool chargeA = (chargeFlags & 0x01) != 0;
                bool chargeB = (chargeFlags & 0x02) != 0;
                bool leftCharging = isFlipped ? chargeB : chargeA;
                bool rightCharging = isFlipped ? chargeA : chargeB;
                bool caseCharging = (chargeFlags & 0x04) != 0;

                string key = $"airpods:{modelId:X4}";
                _readings[key] = new AirPodsReading(
                    modelName,
                    leftPct,
                    rightPct,
                    casePct,
                    leftCharging,
                    rightCharging,
                    caseCharging,
                    args.RawSignalStrengthInDBm,
                    DateTime.Now);
            }
        }
        catch
        {
            // Игнорируем некорректные пакеты
        }
    }

    public Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        var results = new List<BatteryDevice>();
        var now = DateTime.Now;

        foreach (var kv in _readings)
        {
            if (now - kv.Value.SeenAt > StaleTimeout)
            {
                _readings.TryRemove(kv.Key, out _);
                continue;
            }

            var r = kv.Value;

            // Основной процент для капсулы: минимум среди активных наушников (или кейса, если наушники в кейсе)
            int? mainPercent = (r.LeftPercent, r.RightPercent) switch
            {
                (int l, int rt) => Math.Min(l, rt),
                (int l, null) => l,
                (null, int rt) => rt,
                _ => r.CasePercent
            };

            if (mainPercent == null) continue;

            var parts = new List<string>();
            if (r.LeftPercent.HasValue)
                parts.Add($"Л: {r.LeftPercent}%{(r.LeftCharging ? "⚡" : "")}");
            if (r.RightPercent.HasValue)
                parts.Add($"П: {r.RightPercent}%{(r.RightCharging ? "⚡" : "")}");
            if (r.CasePercent.HasValue)
                parts.Add($"Кейс: {r.CasePercent}%{(r.CaseCharging ? "⚡" : "")}");

            string displayName = parts.Count > 0 ? $"{r.ModelName} ({string.Join(" · ", parts)})" : r.ModelName;
            bool isCharging = (r.LeftPercent.HasValue && r.LeftCharging) ||
                              (r.RightPercent.HasValue && r.RightCharging);

            results.Add(new BatteryDevice
            {
                Id = kv.Key,
                GroupKey = kv.Key,
                Name = displayName,
                BatteryPercent = mainPercent.Value,
                IsCharging = isCharging,
                IsOnline = true,
                Type = DeviceType.Headphones,
                Connection = ConnectionKind.Bluetooth,
                ProviderName = Name,
                LastUpdated = r.SeenAt
            });
        }

        return Task.FromResult<IReadOnlyList<BatteryDevice>>(results);
    }

    private static string? ResolveModelName(ushort modelId) => modelId switch
    {
        0x0220 => "AirPods",
        0x0F20 => "AirPods 2",
        0x1320 => "AirPods 3",
        0x1920 => "AirPods 4",
        0x1B20 => "AirPods 4 ANC",
        0x0E20 => "AirPods Pro",
        0x1420 => "AirPods Pro 2",
        0x2420 => "AirPods Pro 2",
        0x0A20 => "AirPods Max",
        0x1F20 => "AirPods Max",
        0x0B20 => "Powerbeats Pro",
        0x0C20 => "Beats Solo Pro",
        0x1120 => "Beats Studio Buds",
        0x1620 => "Beats Studio Buds+",
        0x1220 => "Beats Fit Pro",
        _ => null
    };

    public void Dispose()
    {
        try
        {
            if (_watcher != null)
            {
                _watcher.Received -= OnAdvertisementReceived;
                _watcher.Stop();
            }
        }
        catch { }
    }
}
