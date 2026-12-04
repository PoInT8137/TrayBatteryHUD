using TrayBatteryHUD.Models;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace TrayBatteryHUD.Providers;

/// <summary>
/// Резервный провайдер для BLE-устройств, которые не пробрасывают заряд в PnP,
/// но отдают стандартный GATT Battery Service (0x180F / 0x2A19).
/// </summary>
public sealed class BleGattBatteryProvider : IBatteryProvider
{
    public string Name => "BLE GATT";

    private static readonly Guid BatteryServiceUuid = new("0000180F-0000-1000-8000-00805F9B34FB");
    private static readonly Guid BatteryLevelCharUuid = new("00002A19-0000-1000-8000-00805F9B34FB");

    public async Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        var results = new List<BatteryDevice>();
        try
        {
            string selector = BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
            var devices = await DeviceInformation.FindAllAsync(selector).AsTask(ct);

            foreach (var info in devices)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    using var ble = await BluetoothLEDevice.FromIdAsync(info.Id).AsTask(ct);
                    if (ble == null) continue;

                    var svcResult = await ble.GetGattServicesForUuidAsync(BatteryServiceUuid, BluetoothCacheMode.Cached).AsTask(ct);
                    if (svcResult.Status != GattCommunicationStatus.Success || svcResult.Services.Count == 0)
                        continue;

                    using var svc = svcResult.Services[0];
                    var charResult = await svc.GetCharacteristicsForUuidAsync(BatteryLevelCharUuid, BluetoothCacheMode.Cached).AsTask(ct);
                    if (charResult.Status != GattCommunicationStatus.Success || charResult.Characteristics.Count == 0)
                        continue;

                    var readResult = await charResult.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(ct);
                    if (readResult.Status != GattCommunicationStatus.Success || readResult.Value == null)
                        continue;

                    using var reader = DataReader.FromBuffer(readResult.Value);
                    if (reader.UnconsumedBufferLength < 1) continue;
                    byte level = reader.ReadByte();
                    if (level > 100) continue;

                    string cleanName = DeviceClassifier.CleanName(ble.Name);
                    results.Add(new BatteryDevice
                    {
                        Id = $"ble:{ble.BluetoothAddress:X12}",
                        GroupKey = cleanName.ToLowerInvariant(),
                        Name = cleanName,
                        BatteryPercent = level,
                        IsOnline = true,
                        Type = DeviceClassifier.InferType(ble.Name, info.Id),
                        Connection = ConnectionKind.BluetoothLE,
                        ProviderName = Name,
                        LastUpdated = DateTime.Now
                    });
                }
                catch
                {
                    // Пропускаем недоступное BLE-устройство
                }
            }
        }
        catch
        {
            // Bluetooth адаптер может быть выключен
        }

        return results;
    }
}
