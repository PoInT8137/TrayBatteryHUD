using TrayBatteryHUD.Interop;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Providers;

public sealed class XInputBatteryProvider : IBatteryProvider
{
    public string Name => "XInput";

    public Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        return Task.Run(() => (IReadOnlyList<BatteryDevice>)ScanInternal(ct), ct);
    }

    private static List<BatteryDevice> ScanInternal(CancellationToken ct)
    {
        var results = new List<BatteryDevice>();
        for (uint i = 0; i < 4; i++)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                uint res = NativeMethods.XInputGetBatteryInformation(i, NativeMethods.BATTERY_DEVTYPE_GAMEPAD, out var info);
                if (res != 0) continue;

                // Принимаем только реальные беспроводные аккумуляторы/батарейки (исключаем DISCONNECTED, WIRED и UNKNOWN 0xFF)
                if (info.BatteryType != NativeMethods.BATTERY_TYPE_ALKALINE &&
                    info.BatteryType != NativeMethods.BATTERY_TYPE_NIMH)
                    continue;

                int percent = info.BatteryLevel switch
                {
                    NativeMethods.BATTERY_LEVEL_EMPTY => 5,
                    NativeMethods.BATTERY_LEVEL_LOW => 25,
                    NativeMethods.BATTERY_LEVEL_MEDIUM => 60,
                    NativeMethods.BATTERY_LEVEL_FULL => 100,
                    _ => 50
                };

                results.Add(new BatteryDevice
                {
                    Id = $"xinput:{i}",
                    GroupKey = $"xinput:{i}",
                    Name = $"Геймпад Xbox #{i + 1}",
                    BatteryPercent = percent,
                    IsOnline = true,
                    Type = DeviceType.Gamepad,
                    Connection = ConnectionKind.WirelessOther,
                    ProviderName = "XInput",
                    LastUpdated = DateTime.Now
                });
            }
            catch (DllNotFoundException)
            {
                break;
            }
            catch
            {
                // Пропускаем отдельный слот
            }
        }

        return results;
    }
}
