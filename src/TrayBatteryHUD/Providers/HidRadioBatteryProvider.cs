using System.Collections.Concurrent;
using System.Diagnostics;
using HidSharp;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Providers;

/// <summary>
/// Провайдер для беспроводных устройств, подключённых по радиоканалу 2.4 ГГц и HID:
/// 1. Универсальный стандарт HID Battery Strength (UsagePage 0x06 / Usage 0x20)
/// 2. Compx CX52850 / VGN / ATK / Darmoshark (VID 0x3554)
/// 3. Logitech HID++ 2.0 и 1.0 (VID 0x046D)
/// 4. Razer Wireless 90-byte Feature Report (VID 0x1532)
/// </summary>
public sealed class HidRadioBatteryProvider : IBatteryProvider
{
    public string Name => "HID 2.4G";

    private const uint UsageBatteryStrength = 0x00060020; // Generic Device Controls -> Battery Strength
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(20);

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
            if (DeviceClassifier.UpsVendorIds.Contains(dev.VendorID)) continue;
            var std = TryReadStandardHidBattery(dev);
            if (std != null)
                results.Add(std);
        }

        // 2. Compx CX52850 / VGN / ATK / Darmoshark 2.4G Receiver (VID 0x3554, 17-byte vendor HID)
        var compxCandidates = allHid
            .Where(d => d.VendorID == 0x3554 &&
                        SafeMaxIn(d) == 17 &&
                        SafeMaxOut(d) == 17)
            .ToList();

        foreach (var dev in compxCandidates)
        {
            if (ct.IsCancellationRequested) break;
            var parsed = QueryCompx17Byte(dev, ct);
            if (parsed != null)
                results.Add(parsed);
        }

        // 3. Logitech Unifying / Bolt / Lightspeed (VID 0x046D) — сортируем интерфейсы по убыванию длины (20-байтный HID++ 2.0 первым)
        var logiGroups = allHid
            .Where(d => d.VendorID == 0x046D &&
                        SafeMaxIn(d) >= 7 &&
                        SafeMaxOut(d) >= 7 &&
                        HasUsagePage(d, 0xFF00))
            .GroupBy(d => $"{d.VendorID:X4}:{d.ProductID:X4}");

        foreach (var group in logiGroups)
        {
            if (ct.IsCancellationRequested) break;
            var inferredType = InferTypeFromSiblingHid(allHid, group.First().VendorID, group.First().ProductID);
            var ordered = group.OrderByDescending(SafeMaxOut).ToList();
            foreach (var dev in ordered)
            {
                var found = QueryLogitechHidPlusPlus(dev, inferredType, ct).ToList();
                if (found.Count > 0)
                {
                    results.AddRange(found);
                    break;
                }
            }
        }

        // 4. Razer Wireless (VID 0x1532, Feature Report >= 91 bytes)
        var razerGroups = allHid
            .Where(d => d.VendorID == 0x1532 && SafeMaxFeat(d) >= 91)
            .GroupBy(d => $"{d.VendorID:X4}:{d.ProductID:X4}");

        foreach (var group in razerGroups)
        {
            if (ct.IsCancellationRequested) break;
            foreach (var dev in group)
            {
                var razer = QueryRazerBattery(dev, ct);
                if (razer != null)
                {
                    results.Add(razer);
                    break;
                }
            }
        }

        return results;
    }

    private static BatteryDevice? TryReadStandardHidBattery(HidDevice dev)
    {
        try
        {
            int featLen = SafeMaxFeat(dev);
            if (featLen <= 1) return null;

            var rd = dev.GetReportDescriptor();
            foreach (var report in rd.FeatureReports)
            {
                int bitOffset = 8; // Пропускаем 1 байт ReportID
                foreach (var item in report.DataItems)
                {
                    var usages = item.Usages.GetAllValues().ToList();
                    int matchIdx = usages.IndexOf(UsageBatteryStrength);
                    if (matchIdx >= 0)
                    {
                        int elemIndex = item.ElementCount > 1 ? Math.Min(matchIdx, item.ElementCount - 1) : 0;
                        using var stream = dev.Open();
                        byte[] buf = new byte[featLen];
                        buf[0] = report.ReportID;
                        stream.GetFeature(buf);

                        if (item.TryReadValue(buf, bitOffset, elemIndex, out var dataVal))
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

                    bitOffset += item.TotalBits;
                }
            }
        }
        catch { }

        return null;
    }

    private BatteryDevice? QueryCompx17Byte(HidDevice dev, CancellationToken ct)
    {
        string key = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}";
        string rawName = SafeGetProductName(dev) ?? $"2.4G Receiver ({dev.VendorID:X4}:{dev.ProductID:X4})";
        string cleanName = DeviceClassifier.CleanName(rawName);

        try
        {
            using var stream = dev.Open();
            stream.ReadTimeout = 200;
            stream.WriteTimeout = 200;

            byte[] req = new byte[17];
            req[0] = 0x08;
            req[1] = 0x04;
            int sum = 0;
            for (int i = 0; i < 16; i++) sum += req[i];
            req[16] = (byte)(0x55 - (sum & 0xFF));

            stream.Write(req);

            // Читаем в цикле до 600мс, отбрасывая посторонние HID-пакеты
            var sw = Stopwatch.StartNew();
            byte[] resp = new byte[17];
            while (sw.ElapsedMilliseconds < 600 && !ct.IsCancellationRequested)
            {
                int read;
                try { read = stream.Read(resp, 0, resp.Length); }
                catch { break; }

                if (read >= 10 && resp[0] == 0x08 && resp[1] == 0x04)
                {
                    if (resp[2] == 0x00 && resp[5] != 0 && resp[6] <= 100)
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
                    break;
                }
            }
        }
        catch { }

        if (_lastKnown.TryGetValue(key, out var cached) && (DateTime.Now - cached.SeenAt) <= CacheTtl)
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

    private IEnumerable<BatteryDevice> QueryLogitechHidPlusPlus(HidDevice dev, DeviceType fallbackType, CancellationToken ct)
    {
        var found = new List<BatteryDevice>();
        try
        {
            int outLen = SafeMaxOut(dev);
            int inLen = SafeMaxIn(dev);
            if (outLen < 7 || inLen < 7) return found;

            using var stream = dev.Open();
            stream.ReadTimeout = 120;
            stream.WriteTimeout = 120;

            string rawName = SafeGetProductName(dev) ?? "Logitech Wireless";
            string cleanName = DeviceClassifier.CleanName(rawName);
            DeviceType resolvedType = DeviceClassifier.InferType(rawName);
            if (resolvedType == DeviceType.Generic && fallbackType != DeviceType.Generic)
                resolvedType = fallbackType;

            byte[] slots = [1, 2, 3, 4, 5, 6];

            foreach (byte devIndex in slots)
            {
                if (ct.IsCancellationRequested) break;
                string key = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}:{devIndex}";
                BatteryDevice? parsed = null;

                if (outLen >= 20 && inLen >= 20)
                    parsed = TryLogitechHid20(stream, devIndex, key, cleanName, resolvedType, ct);

                if (parsed == null)
                    parsed = TryLogitechHid10(stream, devIndex, outLen, inLen, key, cleanName, resolvedType, ct);

                if (parsed != null)
                    found.Add(parsed);
            }

            // Если на слотах 1..6 ничего не найдено (прямое подключение / Lightspeed 0xFF), пробуем 0xFF
            if (found.Count == 0 && outLen >= 20 && inLen >= 20 && !ct.IsCancellationRequested)
            {
                string key = $"hid:{dev.VendorID:X4}:{dev.ProductID:X4}:FF";
                var direct = TryLogitechHid20(stream, 0xFF, key, cleanName, resolvedType, ct);
                if (direct != null) found.Add(direct);
            }
        }
        catch { }

        return found;
    }

    private static BatteryDevice? TryLogitechHid20(HidStream stream, byte devIndex, string key, string cleanName, DeviceType deviceType, CancellationToken ct)
    {
        const byte swId = 0x0A;
        // 0x1004 = Unified Battery, 0x1000 = Battery Level Status, 0x1001 = Battery Voltage (G305/G502/G Pro и др.)
        ushort[] batteryFeatures = [0x1004, 0x1000, 0x1001];

        foreach (ushort featId in batteryFeatures)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                byte[] rootReq = new byte[20];
                rootReq[0] = 0x11;
                rootReq[1] = devIndex;
                rootReq[2] = 0x00; // IRoot
                rootReq[3] = swId; // Function 0x00 + SW ID
                rootReq[4] = (byte)(featId >> 8);
                rootReq[5] = (byte)(featId & 0xFF);
                stream.Write(rootReq);

                byte[]? rootResp = ReadMatchingHidPlusPlus(stream, 20, devIndex, 0x00, swId, ct);
                if (rootResp == null || rootResp[4] == 0) continue;

                byte featIndex = rootResp[4];
                byte funcByte = featId == 0x1004 ? (byte)(0x10 | swId) : swId;

                byte[] batReq = new byte[20];
                batReq[0] = 0x11;
                batReq[1] = devIndex;
                batReq[2] = featIndex;
                batReq[3] = funcByte;
                stream.Write(batReq);

                byte[]? batResp = ReadMatchingHidPlusPlus(stream, 20, devIndex, featIndex, swId, ct);
                if (batResp == null) continue;

                int pct;
                bool charging;

                if (featId == 0x1001)
                {
                    // Battery Voltage: batResp[4..5] = voltage in mV (big-endian), batResp[6] = flags (bit 7 = charging)
                    int mv = (batResp[4] << 8) | batResp[5];
                    if (mv < 900 || mv > 5000) continue;
                    // Для Li-Ion (3.3V..4.2V) и AA/AAA (1.0V..1.55V)
                    pct = mv >= 2500
                        ? Math.Clamp((int)Math.Round((mv - 3350) * 100.0 / (4150 - 3350)), 1, 100)
                        : Math.Clamp((int)Math.Round((mv - 1050) * 100.0 / (1520 - 1050)), 1, 100);
                    charging = (batResp[6] & 0x80) != 0;
                }
                else
                {
                    pct = batResp[4];
                    if (featId == 0x1004 && pct == 0 && batResp[5] != 0)
                    {
                        byte mask = batResp[5];
                        pct = (mask & 0x08) != 0 ? 100
                            : (mask & 0x04) != 0 ? 60
                            : (mask & 0x02) != 0 ? 25
                            : 5;
                    }
                    else if (pct == 0 && batResp[5] == 0)
                    {
                        continue; // Невалидные нулевые данные
                    }

                    charging = featId == 0x1004
                        ? (batResp[6] is 1 or 2)
                        : (batResp[6] is 1 or 2 or 4);
                }

                if (pct is >= 1 and <= 100)
                {
                    return new BatteryDevice
                    {
                        Id = key,
                        GroupKey = key,
                        Name = devIndex is 1 or 0xFF ? cleanName : $"{cleanName} #{devIndex}",
                        BatteryPercent = pct,
                        IsCharging = charging,
                        IsOnline = true,
                        Type = deviceType,
                        Connection = ConnectionKind.Radio24G,
                        ProviderName = "HID++ 2.0",
                        LastUpdated = DateTime.Now
                    };
                }
            }
            catch { }
        }

        return null;
    }

    private static byte[]? ReadMatchingHidPlusPlus(HidStream stream, int len, byte devIndex, byte featIndex, byte swId, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        byte[] buf = new byte[len];
        while (sw.ElapsedMilliseconds < 250 && !ct.IsCancellationRequested)
        {
            int r;
            try { r = stream.Read(buf, 0, len); }
            catch { return null; }

            if (r < 7 || buf[1] != devIndex) continue;
            if (buf[2] == 0xFF || buf[2] == 0x8F) return null; // HID++ Error response
            if (buf[0] == 0x11 && buf[2] == featIndex && (buf[3] & 0x0F) == swId)
                return buf;
        }
        return null;
    }

    private static BatteryDevice? TryLogitechHid10(HidStream stream, byte devIndex, int outLen, int inLen, string key, string cleanName, DeviceType deviceType, CancellationToken ct)
    {
        try
        {
            byte[] req = new byte[outLen >= 7 ? 7 : outLen];
            req[0] = 0x10;
            req[1] = devIndex;
            req[2] = 0x81; // Get Register
            req[3] = 0x07; // Battery status
            stream.Write(req);

            var sw = Stopwatch.StartNew();
            byte[] resp = new byte[Math.Max(7, inLen)];
            while (sw.ElapsedMilliseconds < 200 && !ct.IsCancellationRequested)
            {
                int read;
                try { read = stream.Read(resp, 0, resp.Length); }
                catch { break; }

                if (read < 7 || resp[1] != devIndex) continue;
                if (resp[2] == 0x8F) return null; // Error
                if (resp[0] == 0x10 && resp[2] == 0x81 && resp[3] == 0x07)
                {
                    // resp[4] == 0 означает неизвестно/спит — не показываем ложные 5%!
                    if (resp[4] == 0) return null;

                    int level = resp[4] switch
                    {
                        1 => 10,
                        3 => 30,
                        5 => 60,
                        7 => 100,
                        >= 10 and <= 100 => resp[4],
                        _ => -1
                    };
                    if (level < 0) return null;

                    bool charging = resp[5] is 0x20 or 0x21 or 0x22 or 0x25;
                    return new BatteryDevice
                    {
                        Id = key,
                        GroupKey = key,
                        Name = devIndex == 1 ? cleanName : $"{cleanName} #{devIndex}",
                        BatteryPercent = level,
                        IsCharging = charging,
                        IsOnline = true,
                        Type = deviceType,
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

    private static DeviceType InferTypeFromSiblingHid(List<HidDevice> allHid, int vid, int pid)
    {
        bool hasMouse = false, hasKbd = false;
        foreach (var d in allHid.Where(x => x.VendorID == vid && x.ProductID == pid))
        {
            try
            {
                var usages = d.GetReportDescriptor().DeviceItems.SelectMany(i => i.Usages.GetAllValues());
                foreach (uint u in usages)
                {
                    if (u == 0x00010002) hasMouse = true;
                    else if (u == 0x00010006) hasKbd = true;
                }
            }
            catch { }
        }
        if (hasMouse && !hasKbd) return DeviceType.Mouse;
        if (hasKbd && !hasMouse) return DeviceType.Keyboard;
        return DeviceType.Generic;
    }

    private static BatteryDevice? QueryRazerBattery(HidDevice dev, CancellationToken ct)
    {
        try
        {
            int featLen = SafeMaxFeat(dev);
            if (featLen < 91) return null;

            using var stream = dev.Open();
            byte[] txIds = [0x1F, 0x3F, 0xFF];

            foreach (byte txId in txIds)
            {
                if (ct.IsCancellationRequested) break;
                byte[] req = new byte[featLen];
                req[0] = 0x00; // ReportID
                req[1] = 0x00; // Status
                req[2] = txId; // Transaction ID
                req[6] = 0x02; // Data size
                req[7] = 0x07; // Command class: Power
                req[8] = 0x80; // Command ID: Get battery level

                byte crc = 0;
                for (int i = 3; i <= 88; i++) crc ^= req[i];
                req[89] = crc;

                stream.SetFeature(req);
                if (ct.WaitHandle.WaitOne(40)) break;

                byte[] resp = new byte[featLen];
                stream.GetFeature(resp);

                byte respCrc = 0;
                for (int i = 3; i <= 88; i++) respCrc ^= resp[i];

                if (resp[1] == 0x02 && resp[2] == txId && resp[7] == 0x07 && resp[8] == 0x80 && resp[89] == respCrc)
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
        }
        catch { }

        return null;
    }

    private static int SafeMaxIn(HidDevice d) { try { return d.GetMaxInputReportLength(); } catch { return 0; } }
    private static int SafeMaxOut(HidDevice d) { try { return d.GetMaxOutputReportLength(); } catch { return 0; } }
    private static int SafeMaxFeat(HidDevice d) { try { return d.GetMaxFeatureReportLength(); } catch { return 0; } }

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
