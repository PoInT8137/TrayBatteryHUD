using TrayBatteryHUD.Models;
using Windows.Devices.Enumeration;

namespace TrayBatteryHUD.Providers;

/// <summary>
/// Читает процент заряда через WinRT AssociationEndpoint (AEP) — находит Bluetooth-устройства,
/// у которых Windows хранит батарею на уровне конечной точки сопряжения, а не в PnP DevNode.
/// </summary>
public sealed class AepBatteryProvider : IBatteryProvider
{
    public string Name => "AEP";

    private const string BatteryProp = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private const string ConnectedProp = "System.Devices.Aep.IsConnected";
    private const string ContainerProp = "System.Devices.Aep.ContainerId";

    public async Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        var results = new List<BatteryDevice>();
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));

            string[] props = [BatteryProp, ConnectedProp, ContainerProp];
            var aeps = await DeviceInformation.FindAllAsync(
                string.Empty,
                props,
                DeviceInformationKind.AssociationEndpoint).AsTask(timeoutCts.Token);

            foreach (var dev in aeps)
            {
                if (timeoutCts.IsCancellationRequested) break;

                if (dev.Properties.TryGetValue(ConnectedProp, out object? connObj) && connObj is bool isConn && !isConn)
                    continue;

                if (!dev.Properties.TryGetValue(BatteryProp, out object? batObj) || batObj is null)
                    continue;

                int pct = Convert.ToInt32(batObj);
                if (pct is < 0 or > 100) continue;

                string cleanName = DeviceClassifier.CleanName(dev.Name);
                string groupKey = dev.Properties.TryGetValue(ContainerProp, out object? contObj) && contObj is Guid g && g != Guid.Empty
                    ? g.ToString("N")
                    : cleanName.ToLowerInvariant();

                results.Add(new BatteryDevice
                {
                    Id = $"aep:{dev.Id}",
                    GroupKey = groupKey,
                    Name = cleanName,
                    BatteryPercent = pct,
                    IsOnline = true,
                    Type = DeviceClassifier.InferType(dev.Name, dev.Id),
                    Connection = dev.Id.Contains("BluetoothLE", StringComparison.OrdinalIgnoreCase)
                        ? ConnectionKind.BluetoothLE
                        : ConnectionKind.Bluetooth,
                    ProviderName = Name,
                    LastUpdated = DateTime.Now
                });
            }
        }
        catch
        {
            // Таймаут или ошибка WinRT
        }

        return results;
    }
}
