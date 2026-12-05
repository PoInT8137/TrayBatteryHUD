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
        string[]? deviceIds = GetPresentDeviceIds();
        if (deviceIds == null) return results;

        // Универсальное определение типа любого физического устройства по классу дочерних PnP-узлов в том же ContainerId
        var containerTypes = new Dictionary<Guid, DeviceType>();
        var candidates = new List<(string Id, uint DevInst, int Battery, Guid? ContainerId)>();

        foreach (string id in deviceIds)
        {
            if (ct.IsCancellationRequested) break;
            if (NativeMethods.CM_Locate_DevNode(out uint devInst, id, NativeMethods.CM_LOCATE_DEVNODE_NORMAL) != NativeMethods.CR_SUCCESS)
                continue;

            Guid? containerId = GetGuidProperty(devInst, NativeMethods.DEVPKEY_Device_ContainerId);
            if (containerId.HasValue && containerId.Value != Guid.Empty)
            {
                string? devClass = GetStringProperty(devInst, NativeMethods.DEVPKEY_Device_Class);
                var inferred = ClassToDeviceType(devClass, id);
                if (inferred != DeviceType.Generic)
                {
                    // Приоритет: Keyboard > Gamepad > Mouse > Headphones (клавиатуры часто имеют доп. HID Mouse-интерфейс)
                    if (!containerTypes.TryGetValue(containerId.Value, out var existing) ||
                        GetTypePriority(inferred) > GetTypePriority(existing))
                    {
                        containerTypes[containerId.Value] = inferred;
                    }
                }
            }

            if (!IsWirelessCandidate(id)) continue;

            int? battery = GetBatteryPercentProperty(devInst, NativeMethods.DEVPKEY_Device_BatteryPercentage);
            if (battery is null or < 0 or > 100) continue;

            candidates.Add((id, devInst, battery.Value, containerId));
        }

        foreach (var (id, devInst, battery, containerId) in candidates)
        {
            if (ct.IsCancellationRequested) break;

            string rawName = GetStringProperty(devInst, NativeMethods.DEVPKEY_Device_FriendlyName)
                          ?? GetStringProperty(devInst, NativeMethods.DEVPKEY_Device_DeviceDesc)
                          ?? id;

            if (rawName.Contains("UPS", StringComparison.OrdinalIgnoreCase) ||
                rawName.Contains("ИБП", StringComparison.OrdinalIgnoreCase) ||
                rawName.Contains("Microsoft ACPI", StringComparison.OrdinalIgnoreCase))
                continue;

            string cleanName = DeviceClassifier.CleanName(rawName);
            var conn = id.StartsWith("BTHLE", StringComparison.OrdinalIgnoreCase)
                ? ConnectionKind.BluetoothLE
                : id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)
                    ? ConnectionKind.Bluetooth
                    : ConnectionKind.Radio24G;

            string groupKey = (containerId.HasValue && containerId.Value != Guid.Empty)
                ? containerId.Value.ToString("N")
                : cleanName.ToLowerInvariant();

            DeviceType resolvedType = DeviceType.Generic;
            if (containerId.HasValue && containerTypes.TryGetValue(containerId.Value, out var fromContainer))
                resolvedType = fromContainer;
            if (resolvedType == DeviceType.Generic)
                resolvedType = DeviceClassifier.InferType(rawName, id);

            results.Add(new BatteryDevice
            {
                Id = $"pnp:{id}",
                GroupKey = groupKey,
                Name = cleanName,
                BatteryPercent = battery,
                IsOnline = true,
                Type = resolvedType,
                Connection = conn,
                ProviderName = "PnP",
                LastUpdated = DateTime.Now
            });
        }

        return results;
    }

    private static DeviceType ClassToDeviceType(string? devClass, string instanceId)
    {
        if (string.IsNullOrWhiteSpace(devClass)) return DeviceType.Generic;
        if (devClass.Equals("Keyboard", StringComparison.OrdinalIgnoreCase)) return DeviceType.Keyboard;
        if (devClass.Equals("Mouse", StringComparison.OrdinalIgnoreCase)) return DeviceType.Mouse;
        if (devClass.Equals("XboxComposite", StringComparison.OrdinalIgnoreCase) ||
            instanceId.Contains("IG_", StringComparison.OrdinalIgnoreCase)) return DeviceType.Gamepad;
        if (devClass.Equals("MEDIA", StringComparison.OrdinalIgnoreCase) ||
            devClass.Equals("AudioEndpoint", StringComparison.OrdinalIgnoreCase)) return DeviceType.Headphones;
        return DeviceType.Generic;
    }

    private static int GetTypePriority(DeviceType t) => t switch
    {
        DeviceType.Keyboard => 4,
        DeviceType.Gamepad => 3,
        DeviceType.Mouse => 2,
        DeviceType.Headphones => 1,
        _ => 0
    };

    private static string[]? GetPresentDeviceIds()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (NativeMethods.CM_Get_Device_ID_List_Size(out uint len, null, NativeMethods.CM_GETIDLIST_FILTER_PRESENT) != NativeMethods.CR_SUCCESS || len == 0)
                return null;

            var buf = new char[len];
            uint status = NativeMethods.CM_Get_Device_ID_List(null, buf, len, NativeMethods.CM_GETIDLIST_FILTER_PRESENT);
            if (status == NativeMethods.CR_SUCCESS)
                return new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries);

            if (status != NativeMethods.CR_BUFFER_SMALL)
                return null;
        }

        return null;
    }

    private static bool IsWirelessCandidate(string instanceId)
    {
        if (instanceId.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase) ||
            instanceId.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase) ||
            instanceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) ||
            instanceId.StartsWith("SWD\\PRINTENUM", StringComparison.OrdinalIgnoreCase))
            return false;

        foreach (int vid in DeviceClassifier.UpsVendorIds)
        {
            if (instanceId.Contains($"VID_{vid:X4}", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static int? GetBatteryPercentProperty(uint devInst, NativeMethods.DEVPROPKEY key)
    {
        uint size = 0;
        uint st = NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out uint propType, null, ref size, 0);
        if (st != NativeMethods.CR_BUFFER_SMALL || size == 0) return null;

        var data = new byte[size];
        if (NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out propType, data, ref size, 0) != NativeMethods.CR_SUCCESS)
            return null;

        if (propType == NativeMethods.DEVPROP_TYPE_BYTE && size >= 1)
            return data[0] <= 100 ? data[0] : null;

        if (propType == NativeMethods.DEVPROP_TYPE_UINT32 && size >= 4)
        {
            uint val = BitConverter.ToUInt32(data, 0);
            return val <= 100 ? (int)val : null;
        }

        return null;
    }

    private static string? GetStringProperty(uint devInst, NativeMethods.DEVPROPKEY key)
    {
        uint size = 0;
        uint st = NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out uint propType, null, ref size, 0);
        if (st != NativeMethods.CR_BUFFER_SMALL || size < 2 || propType != NativeMethods.DEVPROP_TYPE_STRING)
            return null;

        var data = new byte[size];
        if (NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out propType, data, ref size, 0) != NativeMethods.CR_SUCCESS || size < 2)
            return null;

        return Encoding.Unicode.GetString(data, 0, (int)size).TrimEnd('\0');
    }

    private static Guid? GetGuidProperty(uint devInst, NativeMethods.DEVPROPKEY key)
    {
        uint size = 0;
        uint st = NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out uint propType, null, ref size, 0);
        if (st != NativeMethods.CR_BUFFER_SMALL || size != 16 || propType != NativeMethods.DEVPROP_TYPE_GUID)
            return null;

        var data = new byte[16];
        if (NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out propType, data, ref size, 0) != NativeMethods.CR_SUCCESS || size != 16)
            return null;

        return new Guid(data);
    }
}
