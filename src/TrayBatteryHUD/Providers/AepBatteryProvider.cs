using TrayBatteryHUD.Models;
using Windows.Devices.Enumeration;

namespace TrayBatteryHUD.Providers;

/// <summary>
/// Читает процент заряда через WinRT AssociationEndpoint (AEP) для подключённых Bluetooth/BLE устройств.
/// </summary>
public sealed class AepBatteryProvider : IBatteryProvider
{
    public string Name => "AEP";

    private const string BatteryProp = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private const string ConnectedProp = "System.Devices.Aep.IsConnected";
    private const string ContainerProp = "System.Devices.Aep.ContainerId";

    // AQS-фильтр: только подключённые Bluetooth Classic и BLE конечные точки
    private const string BluetoothAqsFilter =
        "(System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR " +
        "System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\") AND " +
        "System.Devices.Aep.IsConnected:=System.StructuredQueryType.Boolean#True";

    public async Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        var results = new List<BatteryDevice>();
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(3));

            string[] props = [BatteryProp, ConnectedProp, ContainerProp];
            var aeps = await DeviceInformation.FindAllAsync(
                BluetoothAqsFilter,
                props,
                DeviceInformationKind.AssociationEndpoint).AsTask(timeoutCts.Token);

            foreach (var dev in aeps)
            {
                if (timeoutCts.IsCancellationRequested) break;
                try
                {
                    if (!dev.Properties.TryGetValue(ConnectedProp, out object? connObj) || connObj is not true)
                        continue;

                    if (!dev.Properties.TryGetValue(BatteryProp, out object? batObj) || batObj is null)
                        continue;

                    int? pct = batObj switch
                    {
                        byte b => b,
                        int i => i,
                        uint u when u <= 100 => (int)u,
                        short s => s,
                        ushort us => us,
                        _ => null
                    };
                    if (pct is null or < 0 or > 100) continue;

                    string cleanName = DeviceClassifier.CleanName(dev.Name);
                    string groupKey = dev.Properties.TryGetValue(ContainerProp, out object? contObj) && contObj is Guid g && g != Guid.Empty
                        ? g.ToString("N")
                        : cleanName.ToLowerInvariant();

                    results.Add(new BatteryDevice
                    {
                        Id = $"aep:{dev.Id}",
                        GroupKey = groupKey,
                        Name = cleanName,
                        BatteryPercent = pct.Value,
                        IsOnline = true,
                        Type = DeviceClassifier.InferType(dev.Name, dev.Id),
                        Connection = dev.Id.Contains("BluetoothLE", StringComparison.OrdinalIgnoreCase)
                            ? ConnectionKind.BluetoothLE
                            : ConnectionKind.Bluetooth,
                        ProviderName = Name,
                        LastUpdated = DateTime.Now
                    });
                }
                catch
                {
                    // Пропускаем отдельный некорректный элемент
                }
            }
        }
        catch
        {
            // Таймаут или ошибка WinRT
        }

        return results;
    }
}
