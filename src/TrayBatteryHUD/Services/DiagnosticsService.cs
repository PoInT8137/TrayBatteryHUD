using System.Text;
using HidSharp;
using TrayBatteryHUD.Interop;

namespace TrayBatteryHUD.Services;

public static class DiagnosticsService
{
    public static string BuildReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== TrayBatteryHUD v{UpdateService.CurrentVersion} Diagnostics ===");
        sb.AppendLine($"OS: {Environment.OSVersion}");
        sb.AppendLine();

        sb.AppendLine("--- PnP Devices with BatteryPercentage ---");
        try
        {
            if (NativeMethods.CM_Get_Device_ID_List_Size(out uint len, null, NativeMethods.CM_GETIDLIST_FILTER_PRESENT) == NativeMethods.CR_SUCCESS && len > 0)
            {
                var buf = new char[len];
                if (NativeMethods.CM_Get_Device_ID_List(null, buf, len, NativeMethods.CM_GETIDLIST_FILTER_PRESENT) == NativeMethods.CR_SUCCESS)
                {
                    foreach (string id in new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (NativeMethods.CM_Locate_DevNode(out uint devInst, id, NativeMethods.CM_LOCATE_DEVNODE_NORMAL) != NativeMethods.CR_SUCCESS)
                            continue;

                        var key = NativeMethods.DEVPKEY_Device_BatteryPercentage;
                        uint size = 0;
                        NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out _, null, ref size, 0);
                        if (size == 0) continue;

                        var data = new byte[size];
                        if (NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out _, data, ref size, 0) == NativeMethods.CR_SUCCESS && data.Length > 0)
                        {
                            sb.AppendLine($"  {data[0]}% | {id}");
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"  PnP error: {ex.Message}");
        }

        sb.AppendLine();
        sb.AppendLine("--- USB/HID Devices (VID/PID) ---");
        try
        {
            var grouped = DeviceList.Local.GetHidDevices()
                .GroupBy(d => $"{d.VendorID:X4}:{d.ProductID:X4}");

            foreach (var g in grouped)
            {
                var first = g.First();
                string mfg = Safe(() => first.GetManufacturer());
                string prod = Safe(() => first.GetProductName());
                sb.AppendLine($"  VID={first.VendorID:X4} PID={first.ProductID:X4} Mfg='{mfg}' Prod='{prod}' (interfaces: {g.Count()})");
                foreach (var d in g)
                {
                    string usages = Safe(() =>
                    {
                        var rd = d.GetReportDescriptor();
                        return string.Join(",", rd.DeviceItems.SelectMany(i => i.Usages.GetAllValues()).Distinct().Select(u => $"0x{u:X8}"));
                    });
                    sb.AppendLine($"    In={d.GetMaxInputReportLength()} Out={d.GetMaxOutputReportLength()} Feat={d.GetMaxFeatureReportLength()} Usages=[{usages}]");
                }
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"  HID error: {ex.Message}");
        }

        return sb.ToString();
    }

    private static string Safe(Func<string> fn)
    {
        try { return fn() ?? string.Empty; }
        catch { return string.Empty; }
    }
}
