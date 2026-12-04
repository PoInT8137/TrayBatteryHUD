using System.Collections.Concurrent;
using HidSharp;
using HidSharp.Reports;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Providers;

/// <summary>
/// Провайдер для беспроводных устройств, подключённых по радиоканалу 2.4 ГГц и HID:
/// 1. Универсальный стандарт HID Battery Strength (UsagePage 0x06 / Usage 0x20)
/// 2. Compx CX52850 / VGN / ATK / Darmoshark (VID 0x3554)
/// 3. Logitech HID++ 1.0 и HID++ 2.0 (VID 0x046D)
/// 4. Razer Wireless 90-byte Feature Report (VID 0x1532)
/// </summary>
public sealed class HidRadioBatteryProvider : IBatteryProvider
{
    public string Name => "HID 2.4G";

    private const uint UsageBatteryStrength = 0x00060020; // Generic Device Controls -> Battery Strength
    private static readonly HashSet<int> UpsVendorIds = [0x0D9F, 0x051D, 0x0764, 0x0463, 0x09AE];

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

        // 1. Универсальный стандарт HID Battery Strength (независимо от производителя)
        foreach (var dev in allHid)
        {
            if (ct.IsCancellationRequested) break;
            if (UpsVendorIds.Contains(dev.VendorID)) continue;
            var std = TryReadStandardHidBattery(dev);
            if (std != null)
                results.Add(std);
        }

        // 2. Compx CX52850 / VGN / ATK / Darmoshark 2.4G Receiver (VID 0x3554, 17-byte vendor HID)
        var compxDevices = allHid
            .Where(d => d.VendorID == 0x3554 &&
                        d.GetMaxInputReportLength() == 17 &&
                        d.GetMaxOutputReportLength() == 17)
            .GroupBy(d => $"{d.VendorID:X4}:{d.ProductID:X4}");

        foreach (var group in compxDevices)
        {
            if (ct.IsCancellationRequested) break;
            var parsed = QueryCompx17Byte(group.First());
            if (parsed != null)
                results.Add(parsed);
        }

        // 3. Logitech Unifying / Bolt / Lightspeed (VID 0x046D) — HID++ 2.0 и 1.0
        var logiDevices = allHid
            .Where(d => d.VendorID == 0x046D &&
                        d.GetMaxInputReportLength() >= 7 &&
                        d.GetMaxOutputReportLength() >= 7 &&
                        HasUsagePage(d, 0xFF00))
            .GroupBy(d => $"{d.VendorID:X4}:{d.ProductID:X4}");

        foreach (var group in logiDevices)
        {
            if (ct.IsCancellationRequested) break;
            results.AddRange(QueryLogitechHidPlusPlus(group.First()));
        }

        // 4. Razer Wireless (VID 0x1532, 90-byte Feature Report)
        var razerDevices = allHid
            .Where(d => d.VendorID == 0x1532 && d.GetMaxFeatureReportLength() >= 90)
            .GroupBy(d => $"{d.VendorID:X4}:{d.ProductID:X4}");

        foreach (var group in razerDevices)
        {
            if (ct.IsCancellationRequested) break;
            var razer = QueryRazerBattery(group.First());
            if (razer != null)
                results.Add(razer);
        }

        return results;
    }

    private static BatteryDevice? TryReadStandardHidBattery(HidDevice dev)
    {
        try
        {
            if (dev.GetMaxFeatureReportLength() <= 0) return null;
            var rd = dev.GetReportDescriptor();

            foreach (var report in rd.FeatureReports)
            {
                foreach (var item in report.DataItems)
                {
                    if (!item.Usages.GetAllValues().Contains(UsageBatteryStrength))
                        continue;

                    using var stream = dev.Open();
                    byte[] buf = new byte[dev.GetMaxFeatureReportLength()];
                    buf[0] = report.ReportID;
                    stream.GetFeature(buf);

                    if (item.TryReadValue(buf, 0, 0, out var dataVal))
                    {
                        int rawVal = dataVal.GetLogicalValue();
                        int min = item.LogicalMinimum;
                        int max = item.LogicalMaximum;
                        int pct = max > min
                            ? (int)Math.Round((rawVal - min) * 100.0 / (max - min))
                            : rawVal;

                        if (pct is >= 0 and <= 100)
                        {
                            string rawName = SafeGetProductName(dev) ?? $"HID Device ({dev.VendorID:X4}:{dev.ProductID:X4})";
                            return new BatteryDevice
                            {
                                Id = $"hidstd:{dev.VendorID:X4}:{dev.ProductID:X4}",
                                GroupKey = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}",
                                Name = DeviceClassifier.CleanName(rawName),
                                BatteryPercent = pct,
                                IsOnline = true,
                                Type = DeviceClassifier.InferType(rawName),
                                Connection = ConnectionKind.Radio24G,
                                ProviderName = "HID Std",
                                LastUpdated = DateTime.Now
                            };
                        }
                    }
                }
            }
        }
        catch
        {
            // Устройство не поддерживает стандартный Feature-репорт батареи
        }

        return null;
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
        catch { }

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

    private IEnumerable<BatteryDevice> QueryLogitechHidPlusPlus(HidDevice dev)
    {
        var found = new List<BatteryDevice>();
        try
        {
            int outLen = dev.GetMaxOutputReportLength();
            int inLen = dev.GetMaxInputReportLength();
            if (outLen < 7 || inLen < 7) return found;

            using var stream = dev.Open();
            stream.ReadTimeout = 150;
            stream.WriteTimeout = 150;

            string rawName = SafeGetProductName(dev) ?? "Logitech Wireless";
            string cleanName = DeviceClassifier.CleanName(rawName);
            byte[] slots = [1, 2, 3, 4, 5, 6, 0xFF];

            foreach (byte devIndex in slots)
            {
                string key = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}:{devIndex}";
                BatteryDevice? parsed = null;

                // Пробуем HID++ 2.0 (Unified Battery 0x1004, затем Battery Status 0x1000) если поддерживается 20-byte report
                if (outLen >= 20 && inLen >= 20)
                {
                    parsed = TryLogitechHid20(stream, devIndex, key, cleanName, rawName);
                }

                // Fallback на HID++ 1.0 Register 0x07
                if (parsed == null && devIndex != 0xFF)
                {
                    parsed = TryLogitechHid10(stream, devIndex, inLen, key, cleanName, rawName);
                }

                if (parsed != null)
                {
                    _lastKnown[key] = (parsed.BatteryPercent ?? 0, parsed.IsCharging, DateTime.Now);
                    found.Add(parsed);
                }
            }
        }
        catch { }

        return found;
    }

    private static BatteryDevice? TryLogitechHid20(HidStream stream, byte devIndex, string key, string cleanName, string rawName)
    {
        // Получаем индекс фичи через IRoot (0x0000), функция 0x00 (GetFeature)
        ushort[] batteryFeatures = [0x1004, 0x1000];
        foreach (ushort featId in batteryFeatures)
        {
            try
            {
                byte[] rootReq = new byte[20];
                rootReq[0] = 0x11; // Long HID++ 2.0 report
                rootReq[1] = devIndex;
                rootReq[2] = 0x00; // IRoot feature index
                rootReq[3] = 0x0A; // GetFeature + SW ID 0x0A
                rootReq[4] = (byte)(featId >> 8);
                rootReq[5] = (byte)(featId & 0xFF);
                stream.Write(rootReq);

                byte[] rootResp = new byte[20];
                int r = stream.Read(rootResp, 0, 20);
                if (r < 7 || rootResp[0] != 0x11 || rootResp[1] != devIndex || rootResp[2] == 0xFF)
                    continue;

                byte featIndex = rootResp[4];
                if (featIndex == 0) continue;

                // Функция 0x00 (или 0x01 для 0x1004 GetStatus) -> запрашиваем статус батареи
                byte[] batReq = new byte[20];
                batReq[0] = 0x11;
                batReq[1] = devIndex;
                batReq[2] = featIndex;
                batReq[3] = featId == 0x1004 ? (byte)0x1A : (byte)0x0A;
                stream.Write(batReq);

                byte[] batResp = new byte[20];
                int br = stream.Read(batResp, 0, 20);
                if (br >= 7 && batResp[0] == 0x11 && batResp[1] == devIndex && batResp[2] == featIndex)
                {
                    int pct = batResp[4];
                    if (pct is >= 0 and <= 100)
                    {
                        bool charging = featId == 0x1004 ? (batResp[6] is 1 or 2) : (batResp[6] == 1);
                        return new BatteryDevice
                        {
                            Id = key,
                            GroupKey = key,
                            Name = devIndex is 1 or 0xFF ? cleanName : $"{cleanName} #{devIndex}",
                            BatteryPercent = pct,
                            IsCharging = charging,
                            IsOnline = true,
                            Type = DeviceClassifier.InferType(rawName),
                            Connection = ConnectionKind.Radio24G,
                            ProviderName = "HID++ 2.0",
                            LastUpdated = DateTime.Now
                        };
                    }
                }
            }
            catch { }
        }

        return null;
    }

    private static BatteryDevice? TryLogitechHid10(HidStream stream, byte devIndex, int inLen, string key, string cleanName, string rawName)
    {
        try
        {
            byte[] req = new byte[7];
            req[0] = 0x10;
            req[1] = devIndex;
            req[2] = 0x81; // Get Register
            req[3] = 0x07; // Battery status
            stream.Write(req);

            byte[] resp = new byte[Math.Max(7, inLen)];
            int read = stream.Read(resp, 0, resp.Length);
            if (read >= 7 && resp[0] == 0x10 && resp[1] == devIndex && resp[2] == 0x81 && resp[3] == 0x07)
            {
                int level = resp[4];
                if (level is >= 0 and <= 100)
                {
                    return new BatteryDevice
                    {
                        Id = key,
                        GroupKey = key,
                        Name = devIndex == 1 ? cleanName : $"{cleanName} #{devIndex}",
                        BatteryPercent = level,
                        IsOnline = true,
                        Type = DeviceClassifier.InferType(rawName),
                        Connection = ConnectionKind.Radio24G,
                        ProviderName = "HID++ 1.0",
                        LastUpdated = DateTime.Now
                    };
                }
            }
        }
        catch { }

        return null;
    }

    private static BatteryDevice? QueryRazerBattery(HidDevice dev)
    {
        try
        {
            using var stream = dev.Open();
            byte[] req = new byte[91]; // ReportID 0x00 + 90 bytes Razer packet
            req[0] = 0x00;
            req[1] = 0x00; // Status
            req[2] = 0x1F; // Transaction ID
            req[6] = 0x02; // Data size
            req[7] = 0x07; // Command class: Power
            req[8] = 0x80; // Command ID: Get battery level

            byte crc = 0;
            for (int i = 3; i <= 88; i++) crc ^= req[i];
            req[89] = crc;

            stream.SetFeature(req);
            Thread.Sleep(50);

            byte[] resp = new byte[91];
            stream.GetFeature(resp);

            if (resp[1] == 0x02 && resp[7] == 0x07 && resp[8] == 0x80)
            {
                int pct = (int)Math.Round(resp[10] * 100.0 / 255.0);
                if (pct is >= 0 and <= 100)
                {
                    string rawName = SafeGetProductName(dev) ?? "Razer Wireless";
                    return new BatteryDevice
                    {
                        Id = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}",
                        GroupKey = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}",
                        Name = DeviceClassifier.CleanName(rawName),
                        BatteryPercent = pct,
                        IsOnline = true,
                        Type = DeviceClassifier.InferType(rawName),
                        Connection = ConnectionKind.Radio24G,
                        ProviderName = "Razer HID",
                        LastUpdated = DateTime.Now
                    };
                }
            }
        }
        catch { }

        return null;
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
