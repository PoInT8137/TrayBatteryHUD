using System.Collections.Concurrent;
using HidSharp;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Providers;

/// <summary>
/// Провайдер для беспроводных устройств, подключённых по радиоканалу 2.4 ГГц (USB-донглы).
/// Поддерживает Compx CX52850 (VGN/ATK/Darmoshark) и стандартный HID Battery Strength.
/// </summary>
public sealed class HidRadioBatteryProvider : IBatteryProvider
{
    public string Name => "HID 2.4G";

    // Кэш последнего известного заряда на случай, если мышь/клавиатура ушла в глубокий сон
    private readonly ConcurrentDictionary<string, (int Percent, bool Charging, DateTime SeenAt)> _lastKnown = new();

    public Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        return Task.Run(() => (IReadOnlyList<BatteryDevice>)ScanInternal(ct), ct);
    }

    private List<BatteryDevice> ScanInternal(CancellationToken ct)
    {
        var results = new List<BatteryDevice>();
        List<HidDevice> allHid;
        try
        {
            allHid = DeviceList.Local.GetHidDevices().ToList();
        }
        catch
        {
            return results;
        }

        // 1. Compx CX52850 / VGN / ATK / Darmoshark 2.4G Receiver (VID 0x3554, 17-byte vendor HID)
        var compxDevices = allHid
            .Where(d => d.VendorID == 0x3554 &&
                        d.GetMaxInputReportLength() == 17 &&
                        d.GetMaxOutputReportLength() == 17)
            .GroupBy(d => $"{d.VendorID:X4}:{d.ProductID:X4}");

        foreach (var group in compxDevices)
        {
            if (ct.IsCancellationRequested) break;
            var dev = group.First();
            var parsed = QueryCompx17Byte(dev);
            if (parsed != null)
                results.Add(parsed);
        }

        // 2. Logitech Unifying / Bolt / Lightspeed (VID 0x046D)
        var logiDevices = allHid
            .Where(d => d.VendorID == 0x046D &&
                        d.GetMaxInputReportLength() >= 7 &&
                        d.GetMaxOutputReportLength() >= 7 &&
                        HasUsagePage(d, 0xFF00))
            .GroupBy(d => $"{d.VendorID:X4}:{d.ProductID:X4}");

        foreach (var group in logiDevices)
        {
            if (ct.IsCancellationRequested) break;
            var dev = group.First();
            results.AddRange(QueryLogitechHidPlusPlus(dev));
        }

        return results;
    }

    private BatteryDevice? QueryCompx17Byte(HidDevice dev)
    {
        string key = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}";
        string rawName = SafeGetProductName(dev) ?? $"2.4G Receiver ({dev.VendorID:X4}:{dev.ProductID:X4})";
        string cleanName = DeviceClassifier.CleanName(rawName);

        try
        {
            using var stream = dev.Open();
            stream.ReadTimeout = 600;
            stream.WriteTimeout = 300;

            // Запрос батареи Compx CX52850 / VGN: Report ID 0x08, Cmd 0x04, Checksum = 0x55 - sum(bytes[0..15])
            byte[] req = new byte[17];
            req[0] = 0x08;
            req[1] = 0x04;
            int sum = 0;
            for (int i = 0; i < 16; i++) sum += req[i];
            req[16] = (byte)(0x55 - (sum & 0xFF));

            stream.Write(req);
            byte[] resp = new byte[17];
            int read = stream.Read(resp, 0, resp.Length);

            if (read >= 10 && resp[0] == 0x08 && resp[1] == 0x04 && resp[2] == 0x00)
            {
                // resp[5] == 0x02 (подключена), resp[6] == процент (0..100), resp[7] == зарядка (0/1)
                if (resp[5] != 0 && resp[6] <= 100)
                {
                    int pct = resp[6];
                    bool charging = resp[7] != 0;
                    _lastKnown[key] = (pct, charging, DateTime.Now);

                    return new BatteryDevice
                    {
                        Id = key,
                        GroupKey = key,
                        Name = cleanName,
                        BatteryPercent = pct,
                        IsCharging = charging,
                        IsOnline = true,
                        Type = DeviceClassifier.InferType(rawName),
                        Connection = ConnectionKind.Radio24G,
                        ProviderName = Name,
                        LastUpdated = DateTime.Now
                    };
                }
            }
        }
        catch
        {
            // Таймаут или устройство занято другим ПО — вернём кэш ниже, если есть
        }

        if (_lastKnown.TryGetValue(key, out var cached))
        {
            return new BatteryDevice
            {
                Id = key,
                GroupKey = key,
                Name = cleanName,
                BatteryPercent = cached.Percent,
                IsCharging = false,
                IsOnline = false,
                Type = DeviceClassifier.InferType(rawName),
                Connection = ConnectionKind.Radio24G,
                ProviderName = Name,
                LastUpdated = cached.SeenAt
            };
        }

        // Донгл воткнут, но устройство ещё ни разу не выходило на связь в этой сессии
        return new BatteryDevice
        {
            Id = key,
            GroupKey = key,
            Name = cleanName,
            BatteryPercent = null,
            IsCharging = false,
            IsOnline = false,
            Type = DeviceClassifier.InferType(rawName),
            Connection = ConnectionKind.Radio24G,
            ProviderName = Name,
            LastUpdated = DateTime.Now
        };
    }

    private static IEnumerable<BatteryDevice> QueryLogitechHidPlusPlus(HidDevice dev)
    {
        var found = new List<BatteryDevice>();
        try
        {
            if (dev.GetMaxOutputReportLength() < 7 || dev.GetMaxInputReportLength() < 7)
                return found;

            using var stream = dev.Open();
            stream.ReadTimeout = 150;
            stream.WriteTimeout = 150;

            string rawName = SafeGetProductName(dev) ?? "Logitech Wireless";
            string cleanName = DeviceClassifier.CleanName(rawName);

            for (byte devIndex = 1; devIndex <= 6; devIndex++)
            {
                byte[] req = new byte[7];
                req[0] = 0x10;
                req[1] = devIndex;
                req[2] = 0x81; // Get Register
                req[3] = 0x07; // Battery status
                stream.Write(req);

                byte[] resp = new byte[Math.Max(7, dev.GetMaxInputReportLength())];
                try
                {
                    int read = stream.Read(resp, 0, resp.Length);
                    if (read >= 7 && resp[0] == 0x10 && resp[1] == devIndex && resp[2] == 0x81 && resp[3] == 0x07)
                    {
                        int level = resp[4];
                        if (level is >= 0 and <= 100)
                        {
                            found.Add(new BatteryDevice
                            {
                                Id = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}:{devIndex}",
                                GroupKey = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}:{devIndex}",
                                Name = found.Count == 0 ? cleanName : $"{cleanName} #{devIndex}",
                                BatteryPercent = level,
                                IsOnline = true,
                                Type = DeviceClassifier.InferType(rawName),
                                Connection = ConnectionKind.Radio24G,
                                ProviderName = "HID++",
                                LastUpdated = DateTime.Now
                            });
                        }
                    }
                }
                catch
                {
                    // Следующий слот приёмника
                }
            }
        }
        catch
        {
            // Игнорируем ошибку открытия
        }

        return found;
    }

    private static bool HasUsagePage(HidDevice dev, ushort usagePage)
    {
        try
        {
            var rd = dev.GetReportDescriptor();
            return rd.DeviceItems.Any(i => i.Usages.GetAllValues().Any(u => (u >> 16) == usagePage));
        }
        catch
        {
            return false;
        }
    }

    private static string? SafeGetProductName(HidDevice dev)
    {
        try { return dev.GetProductName(); }
        catch { return null; }
    }
}
