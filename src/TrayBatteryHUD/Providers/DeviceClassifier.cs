using System.Text.RegularExpressions;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Providers;

internal static partial class DeviceClassifier
{
    [GeneratedRegex(@"\s+(Hands-Free(\s+AG)?|Avrcp\s+Transport|Stereo|Audio\s+Gateway|2\.4G\s+Receiver|Wireless\s+Receiver)$", RegexOptions.IgnoreCase)]
    private static partial Regex SuffixRegex();

    [GeneratedRegex(@"^LE-", RegexOptions.IgnoreCase)]
    private static partial Regex LePrefixRegex();

    public static string CleanName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "Беспроводное устройство";

        string cleaned = SuffixRegex().Replace(rawName.Trim(), "").Trim();
        cleaned = LePrefixRegex().Replace(cleaned, "").Trim();
        cleaned = cleaned.Replace('_', ' ').Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? rawName.Trim() : cleaned;
    }

    public static DeviceType InferType(string name, string? instanceId = null)
    {
        string s = $"{name} {instanceId}".ToLowerInvariant();

        if (s.Contains("mouse") || s.Contains("мышь") || s.Contains("vgn") || s.Contains("dragonfly") || s.Contains("superlight") || s.Contains("deathadder") || s.Contains("viper"))
            return DeviceType.Mouse;

        if (s.Contains("keyboard") || s.Contains("клавиатур") || s.Contains("wakizashi") || s.Contains("keychron") || s.Contains("kbd"))
            return DeviceType.Keyboard;

        if (s.Contains("gamepad") || s.Contains("controller") || s.Contains("xbox") || s.Contains("dualsense") || s.Contains("dualshock") || s.Contains("xinput"))
            return DeviceType.Gamepad;

        if (s.Contains("head") || s.Contains("buds") || s.Contains("pods") || s.Contains("audio") || s.Contains("bt") || s.Contains("hands-free") || s.Contains("350bt") || s.Contains("sony wh") || s.Contains("sennheiser") || s.Contains("jbl"))
            return DeviceType.Headphones;

        return DeviceType.Generic;
    }
}
