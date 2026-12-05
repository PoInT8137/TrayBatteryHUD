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

    public static string CleanName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "Беспроводное устройство";

        string cleaned = rawName.Trim().Replace('_', ' ');
        cleaned = SuffixRegex().Replace(cleaned, "").Trim();
        cleaned = LePrefixRegex().Replace(cleaned, "").Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? rawName.Trim() : cleaned;
    }

    public static DeviceType InferType(string name, string? instanceId = null)
    {
        string nameLower = (name ?? string.Empty).ToLowerInvariant();
        string full = $"{nameLower} {(instanceId ?? string.Empty).ToLowerInvariant()}";

        if (full.Contains("mouse") || nameLower.Contains("мышь") || nameLower.Contains("vgn") ||
            nameLower.Contains("dragonfly") || nameLower.Contains("superlight") ||
            nameLower.Contains("deathadder") || nameLower.Contains("viper") || nameLower.Contains("mx master"))
            return DeviceType.Mouse;

        if (full.Contains("keyboard") || nameLower.Contains("клавиатур") || nameLower.Contains("wakizashi") ||
            nameLower.Contains("keychron") || full.Contains("kbd"))
            return DeviceType.Keyboard;

        if (full.Contains("gamepad") || full.Contains("controller") || full.Contains("xbox") ||
            nameLower.Contains("dualsense") || nameLower.Contains("dualshock") || full.Contains("xinput"))
            return DeviceType.Gamepad;

        if (nameLower.Contains("head") || nameLower.Contains("buds") || nameLower.Contains("pods") ||
            nameLower.Contains("audio") || nameLower.Contains("hands-free") || nameLower.Contains("350bt") ||
            nameLower.Contains("sony wh") || nameLower.Contains("sennheiser") || nameLower.Contains("jbl") ||
            BtWordRegex().IsMatch(name ?? string.Empty))
            return DeviceType.Headphones;

        return DeviceType.Generic;
    }
}
