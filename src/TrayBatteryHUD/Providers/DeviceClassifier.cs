using System.Text.RegularExpressions;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Providers;

internal static partial class DeviceClassifier
{
    public static readonly HashSet<int> UpsVendorIds = [0x0D9F, 0x051D, 0x0764, 0x0463, 0x09AE];

    [GeneratedRegex(@"\s+(Hands-Free(\s+AG)?|Avrcp\s+Transport|Stereo|Audio\s+Gateway|2\.4G\s+Receiver|Wireless\s+Receiver)$", RegexOptions.IgnoreCase)]
    private static partial Regex SuffixRegex();

    [GeneratedRegex(@"^LE-", RegexOptions.IgnoreCase)]
    private static partial Regex LePrefixRegex();

    [GeneratedRegex(@"\bBT\b", RegexOptions.IgnoreCase)]
    private static partial Regex BtWordRegex();

    [GeneratedRegex(@"\b(M\d{3}|G\d{3}|G\s*Pro|MX\s*Master|MX\s*Anywhere|MX\s*Vertical|MX\s*Ergo|Pebble|Lift|DeathAdder|Viper|Basilisk|Orochi|Aerox|Rival|Sensei|Pulsefire|Superlight|Dragonfly|VGN|Lamzu|Darmoshark|Bloody)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MouseModelRegex();

    [GeneratedRegex(@"\b(K\d{3}|G\d{3}\s*TKL|G915|G715|MX\s*Keys|MX\s*Mechanical|Pop\s*Keys|Keychron|Wakizashi|BlackWidow|Huntsman|Apex\s*Pro|Alloy|RK\d{2}|Anne\s*Pro)\b", RegexOptions.IgnoreCase)]
    private static partial Regex KeyboardModelRegex();

    public static string CleanName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "Беспроводное устройство";

        string cleaned = rawName.Trim().Replace('_', ' ');
        cleaned = SuffixRegex().Replace(cleaned, "").Trim();
        cleaned = LePrefixRegex().Replace(cleaned, "").Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? rawName.Trim() : cleaned;
    }

    public static DeviceType InferType(string? name, string? instanceId = null, string? pnpClass = null)
    {
        if (!string.IsNullOrWhiteSpace(pnpClass))
        {
            if (pnpClass.Equals("Mouse", StringComparison.OrdinalIgnoreCase)) return DeviceType.Mouse;
            if (pnpClass.Equals("Keyboard", StringComparison.OrdinalIgnoreCase)) return DeviceType.Keyboard;
        }

        string safeName = (name ?? string.Empty).Replace('_', ' ');
        string nameLower = safeName.ToLowerInvariant();
        string full = $"{nameLower} {(instanceId ?? string.Empty).ToLowerInvariant()}";

        if (full.Contains("mouse") || nameLower.Contains("мышь") || nameLower.Contains("мышк") ||
            MouseModelRegex().IsMatch(safeName))
            return DeviceType.Mouse;

        if (full.Contains("keyboard") || nameLower.Contains("клавиатур") || full.Contains("kbd") ||
            KeyboardModelRegex().IsMatch(safeName))
            return DeviceType.Keyboard;

        if (full.Contains("gamepad") || full.Contains("controller") || full.Contains("xbox") ||
            nameLower.Contains("dualsense") || nameLower.Contains("dualshock") || full.Contains("xinput"))
            return DeviceType.Gamepad;

        if (nameLower.Contains("head") || nameLower.Contains("buds") || nameLower.Contains("pods") ||
            nameLower.Contains("audio") || nameLower.Contains("hands-free") || nameLower.Contains("350bt") ||
            nameLower.Contains("sony wh") || nameLower.Contains("sennheiser") || nameLower.Contains("jbl") ||
            nameLower.Contains("airpods") || nameLower.Contains("beats") ||
            BtWordRegex().IsMatch(safeName))
            return DeviceType.Headphones;

        return DeviceType.Generic;
    }
}
