using System.Text;
using TrayBatteryHUD.Interop;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Providers;

public sealed class PnPBatteryProvider : IBatteryProvider
{
    public string Name => "PnP";

    public Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        return Task.Run(() => (IReadOnlyList<BatteryDevice>)ScanInternal(ct), ct);
    }

    private static List<BatteryDevice> ScanInternal(CancellationToken ct)
    {
        var results = new List<BatteryDevice>();

        if (NativeMethods.CM_Get_Device_ID_List_Size(out uint len, null, NativeMethods.CM_GETIDLIST_FILTER_PRESENT) != NativeMethods.CR_SUCCESS || len == 0)
            return results;

        var buf = new char[len];
        if (NativeMethods.CM_Get_Device_ID_List(null, buf, len, NativeMethods.CM_GETIDLIST_FILTER_PRESENT) != NativeMethods.CR_SUCCESS)
            return results;

        var deviceIds = new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries);

        foreach (string id in deviceIds)
        {
            if (ct.IsCancellationRequested) break;
            if (!IsWirelessCandidate(id)) continue;

            if (NativeMethods.CM_Locate_DevNode(out uint devInst, id, NativeMethods.CM_LOCATE_DEVNODE_NORMAL) != NativeMethods.CR_SUCCESS)
                continue;

            byte? battery = GetByteProperty(devInst, NativeMethods.DEVPKEY_Device_BatteryPercentage);
            if (battery is null || battery > 100) continue;

            string rawName = GetStringProperty(devInst, NativeMethods.DEVPKEY_Device_FriendlyName)
                          ?? GetStringProperty(devInst, NativeMethods.DEVPKEY_Device_DeviceDesc)
                          ?? id;

            // Исключаем проводные ИБП и системные батареи
            if (rawName.Contains("UPS", StringComparison.OrdinalIgnoreCase) ||
                rawName.Contains("ИБП", StringComparison.OrdinalIgnoreCase) ||
                rawName.Contains("Battery", StringComparison.OrdinalIgnoreCase) && id.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase) ||
                rawName.Contains("Microsoft ACPI", StringComparison.OrdinalIgnoreCase))
                continue;

            Guid? containerId = GetGuidProperty(devInst, NativeMethods.DEVPKEY_Device_ContainerId);
            string cleanName = DeviceClassifier.CleanName(rawName);
            var conn = id.StartsWith("BTHLE", StringComparison.OrdinalIgnoreCase)
                ? ConnectionKind.BluetoothLE
                : id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)
                    ? ConnectionKind.Bluetooth
                    : ConnectionKind.Radio24G;

            string? groupKey = (containerId.HasValue && containerId.Value != Guid.Empty)
                ? containerId.Value.ToString("N")
                : cleanName.ToLowerInvariant();

            results.Add(new BatteryDevice
            {
                Id = $"pnp:{id}",
                GroupKey = groupKey,
                Name = cleanName,
                BatteryPercent = battery.Value,
                IsOnline = true,
                Type = DeviceClassifier.InferType(rawName, id),
                Connection = conn,
                ProviderName = "PnP",
                LastUpdated = DateTime.Now
            });
        }

        return results;
    }

    private static bool IsWirelessCandidate(string instanceId)
    {
        if (instanceId.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase) ||
            instanceId.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase) ||
            instanceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) ||
            instanceId.StartsWith("SWD\\PRINTENUM", StringComparison.OrdinalIgnoreCase) ||
            instanceId.StartsWith("HID\\VID_0D9F", StringComparison.OrdinalIgnoreCase) || // Powercom UPS
            instanceId.StartsWith("HID\\VID_051D", StringComparison.OrdinalIgnoreCase) || // APC UPS
            instanceId.StartsWith("HID\\VID_0764", StringComparison.OrdinalIgnoreCase))   // CyberPower UPS
            return false;

        return true;
    }

    private static byte? GetByteProperty(uint devInst, NativeMethods.DEVPROPKEY key)
    {
        uint size = 0;
        NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out uint propType, null, ref size, 0);
        if (size == 0) return null;

        var data = new byte[size];
        if (NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out propType, data, ref size, 0) != NativeMethods.CR_SUCCESS)
            return null;

        return data.Length >= 1 ? data[0] : null;
    }

    private static string? GetStringProperty(uint devInst, NativeMethods.DEVPROPKEY key)
    {
        uint size = 0;
        NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out uint propType, null, ref size, 0);
        if (size < 2) return null;

        var data = new byte[size];
        if (NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out propType, data, ref size, 0) != NativeMethods.CR_SUCCESS)
            return null;

        return Encoding.Unicode.GetString(data).TrimEnd('\0');
    }

    private static Guid? GetGuidProperty(uint devInst, NativeMethods.DEVPROPKEY key)
    {
        uint size = 0;
        NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out uint propType, null, ref size, 0);
        if (size != 16) return null;

        var data = new byte[16];
        if (NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out propType, data, ref size, 0) != NativeMethods.CR_SUCCESS)
            return null;

        return new Guid(data);
    }
}
