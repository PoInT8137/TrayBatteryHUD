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
            string[]? ids = GetPresentDeviceIds();
            if (ids != null)
            {
                foreach (string id in ids)
                {
                    if (NativeMethods.CM_Locate_DevNode(out uint devInst, id, NativeMethods.CM_LOCATE_DEVNODE_NORMAL) != NativeMethods.CR_SUCCESS)
                        continue;

                    var key = NativeMethods.DEVPKEY_Device_BatteryPercentage;
                    uint size = 0;
                    uint st = NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out uint propType, null, ref size, 0);
                    if (st != NativeMethods.CR_BUFFER_SMALL || size == 0) continue;

                    var data = new byte[size];
                    if (NativeMethods.CM_Get_DevNode_Property(devInst, ref key, out propType, data, ref size, 0) == NativeMethods.CR_SUCCESS && data.Length > 0)
                    {
                        string val = propType == NativeMethods.DEVPROP_TYPE_UINT32 && size >= 4
                            ? $"{BitConverter.ToUInt32(data, 0)}%"
                            : $"{data[0]}%";
                        sb.AppendLine($"  {val} (type=0x{propType:X}) | {id}");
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
                    try
                    {
                        int maxIn = SafeInt(() => d.GetMaxInputReportLength());
                        int maxOut = SafeInt(() => d.GetMaxOutputReportLength());
                        int maxFeat = SafeInt(() => d.GetMaxFeatureReportLength());
                        string usages = Safe(() =>
                        {
                            var rd = d.GetReportDescriptor();
                            return string.Join(",", rd.DeviceItems.SelectMany(i => i.Usages.GetAllValues()).Distinct().Select(u => $"0x{u:X8}"));
                        });
                        sb.AppendLine($"    In={maxIn} Out={maxOut} Feat={maxFeat} Usages=[{usages}]");
                    }
                    catch (Exception ex)
                    {
                        sb.AppendLine($"    Interface read error: {ex.Message}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"  HID error: {ex.Message}");
        }

        sb.AppendLine();
        sb.AppendLine("--- Recent Error Log ---");
        sb.AppendLine(LogService.GetRecentErrors(30));

        return sb.ToString();
    }

    public static string BuildFeedbackIssueUrl()
    {
        string title = Uri.EscapeDataString($"[Фидбек / Баг] TrayBatteryHUD v{UpdateService.CurrentVersion}");
        string body = Uri.EscapeDataString(
            $"**Версия:** v{UpdateService.CurrentVersion}\n" +
            $"**ОС:** {Environment.OSVersion}\n\n" +
            $"**Описание проблемы или предложения:**\n(напишите здесь, что произошло или чего не хватает)\n\n" +
            $"**Диагностика и логи (нажмите Ctrl+V ниже — они уже скопированы в буфер обмена):**\n```text\n\n```");
        return $"https://github.com/PoInT8137/TrayBatteryHUD/issues/new?title={title}&body={body}";
    }

    private static string[]? GetPresentDeviceIds()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (NativeMethods.CM_Get_Device_ID_List_Size(out uint len, null, NativeMethods.CM_GETIDLIST_FILTER_PRESENT) != NativeMethods.CR_SUCCESS || len == 0)
                return null;

            var buf = new char[len];
            uint st = NativeMethods.CM_Get_Device_ID_List(null, buf, len, NativeMethods.CM_GETIDLIST_FILTER_PRESENT);
            if (st == NativeMethods.CR_SUCCESS)
                return new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (st != NativeMethods.CR_BUFFER_SMALL)
                return null;
        }
        return null;
    }

    private static string Safe(Func<string> fn)
    {
        try { return fn() ?? string.Empty; }
        catch { return string.Empty; }
    }

    private static int SafeInt(Func<int> fn)
    {
        try { return fn(); }
        catch { return -1; }
    }
}
