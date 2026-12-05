using System.Windows.Media;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.ViewModels;

public sealed class DeviceItemViewModel
{
    private static readonly SolidColorBrush OfflineBrush = Freeze(System.Windows.Media.Color.FromRgb(148, 163, 184));
    private static readonly SolidColorBrush OfflineBarBrush = Freeze(System.Windows.Media.Color.FromArgb(120, 148, 163, 184));
    private static readonly SolidColorBrush ChargingTextBrush = Freeze(System.Windows.Media.Color.FromRgb(74, 222, 128));
    private static readonly SolidColorBrush ChargingBarBrush = Freeze(System.Windows.Media.Color.FromRgb(34, 197, 94));
    private static readonly SolidColorBrush CriticalTextBrush = Freeze(System.Windows.Media.Color.FromRgb(248, 113, 113));
    private static readonly SolidColorBrush CriticalBarBrush = Freeze(System.Windows.Media.Color.FromRgb(239, 68, 68));
    private static readonly SolidColorBrush LowTextBrush = Freeze(System.Windows.Media.Color.FromRgb(251, 191, 36));
    private static readonly SolidColorBrush LowBarBrush = Freeze(System.Windows.Media.Color.FromRgb(245, 158, 11));
    private static readonly SolidColorBrush NormalLightTextBrush = Freeze(System.Windows.Media.Color.FromRgb(24, 24, 27));
    private static readonly SolidColorBrush NormalDarkTextBrush = Freeze(System.Windows.Media.Color.FromRgb(244, 244, 245));
    private static readonly SolidColorBrush NormalBarBrush = Freeze(System.Windows.Media.Color.FromRgb(56, 189, 248));

    // Векторные иконки (24x24) — гарантированно отображаются на любой Windows 10 и Windows 11
    private static readonly Geometry MouseGeometry = FreezeGeo(
        "M12,2 C8.13,2 5,5.13 5,9 L5,15 C5,18.87 8.13,22 12,22 C15.87,22 19,18.87 19,15 L19,9 C19,5.13 15.87,2 12,2 Z M17,15 C17,17.76 14.76,20 12,20 C9.24,20 7,17.76 7,15 L7,10 L17,10 L17,15 Z M11,8 L7,8 C7.34,5.79 9.01,4.08 11,3.62 L11,8 Z M13,8 L13,3.62 C14.99,4.08 16.66,5.79 17,8 L13,8 Z");

    private static readonly Geometry KeyboardGeometry = FreezeGeo(
        "M20,5 L4,5 C2.9,5 2,5.9 2,7 L2,17 C2,18.1 2.9,19 4,19 L20,19 C21.1,19 22,18.1 22,17 L22,7 C22,5.9 21.1,5 20,5 Z M11,8 L13,8 L13,10 L11,10 L11,8 Z M11,11 L13,11 L13,13 L11,13 L11,11 Z M8,8 L10,8 L10,10 L8,10 L8,8 Z M8,11 L10,11 L10,13 L8,13 L8,11 Z M5,8 L7,8 L7,10 L5,10 L5,8 Z M5,11 L7,11 L7,13 L5,13 L5,11 Z M16,17 L8,17 L8,15 L16,15 L16,17 Z M16,13 L14,13 L14,11 L16,11 L16,13 Z M16,10 L14,10 L14,8 L16,8 L16,10 Z M19,13 L17,13 L17,11 L19,11 L19,13 Z M19,10 L17,10 L17,8 L19,8 L19,10 Z");

    private static readonly Geometry HeadphonesGeometry = FreezeGeo(
        "M12,3 C7.03,3 3,7.03 3,12 L3,19 C3,20.1 3.9,21 5,21 L7,21 C8.1,21 9,20.1 9,19 L9,15 C9,13.9 8.1,13 7,13 L5,13 L5,12 C5,8.13 8.13,5 12,5 C15.87,5 19,8.13 19,12 L19,13 L17,13 C15.9,13 15,13.9 15,15 L15,19 C15,20.1 15.9,21 17,21 L19,21 C20.1,21 21,20.1 21,19 L21,12 C21,7.03 16.97,3 12,3 Z");

    private static readonly Geometry GamepadGeometry = FreezeGeo(
        "M15,7.5 L15,2 L9,2 L9,7.5 L12,10.5 L15,7.5 Z M7.5,9 L2,9 L2,15 L7.5,15 L10.5,12 L7.5,9 Z M9,16.5 L9,22 L15,22 L15,16.5 L12,13.5 L9,16.5 Z M16.5,9 L13.5,12 L16.5,15 L22,15 L22,9 L16.5,9 Z");

    private static readonly Geometry GenericGeometry = FreezeGeo(
        "M17.71,7.71 L12,2 L11,2 L11,9.59 L6.41,5 L5,6.41 L10.59,12 L5,17.59 L6.41,19 L11,14.41 L11,22 L12,22 L17.71,16.29 L13.41,12 L17.71,7.71 Z M13,5.83 L14.88,7.71 L13,9.59 L13,5.83 Z M14.88,16.29 L13,18.17 L13,14.41 L14.88,16.29 Z");

    private static SolidColorBrush Freeze(System.Windows.Media.Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Geometry FreezeGeo(string pathData)
    {
        var g = Geometry.Parse(pathData);
        g.Freeze();
        return g;
    }

    public BatteryDevice RawDevice { get; }
    public string Id { get; }
    public string Name { get; }
    public string PercentText { get; }
    public double PercentValue { get; }
    public double MiniBarWidth { get; }
    public Geometry IconGeometry { get; }
    public string ConnectionText { get; }
    public string UpdatedText { get; }
    public bool IsCharging { get; }
    public bool IsOnline { get; }
    public System.Windows.Media.Brush AccentBrush { get; }
    public System.Windows.Media.Brush BarBrush { get; }

    public DeviceItemViewModel(BatteryDevice dev, AppConfig config, bool isLightTheme)
    {
        RawDevice = dev;
        Id = dev.Id;
        Name = dev.Name;
        IsCharging = dev.IsCharging;
        IsOnline = dev.IsOnline;

        PercentValue = dev.BatteryPercent ?? 0;
        MiniBarWidth = Math.Max(3, Math.Round(PercentValue / 100.0 * 32.0, 1));

        PercentText = dev.BatteryPercent.HasValue
            ? (dev.IsCharging ? $"{dev.BatteryPercent}%⚡" : $"{dev.BatteryPercent}%")
            : "Спит";

        IconGeometry = dev.Type switch
        {
            DeviceType.Headphones => HeadphonesGeometry,
            DeviceType.Mouse => MouseGeometry,
            DeviceType.Keyboard => KeyboardGeometry,
            DeviceType.Gamepad => GamepadGeometry,
            _ => GenericGeometry
        };

        ConnectionText = dev.Connection switch
        {
            ConnectionKind.Bluetooth => "Bluetooth",
            ConnectionKind.BluetoothLE => "Bluetooth LE",
            ConnectionKind.Radio24G => "Радиоканал 2.4 ГГц",
            _ => "Беспроводное"
        };

        UpdatedText = dev.IsOnline
            ? $"Обновлено в {dev.LastUpdated:HH:mm:ss}"
            : $"Нет связи (посл. {dev.LastUpdated:HH:mm})";

        AccentBrush = ResolveTextBrush(dev, config, isLightTheme);
        BarBrush = ResolveBarBrush(dev, config);
    }

    private static System.Windows.Media.Brush ResolveTextBrush(BatteryDevice dev, AppConfig config, bool isLightTheme)
    {
        if (!dev.IsOnline || !dev.BatteryPercent.HasValue) return OfflineBrush;
        if (dev.IsCharging) return ChargingTextBrush;

        int pct = dev.BatteryPercent.Value;
        if (pct <= config.CriticalBatteryThreshold) return CriticalTextBrush;
        if (pct <= config.LowBatteryThreshold) return LowTextBrush;
        return isLightTheme ? NormalLightTextBrush : NormalDarkTextBrush;
    }

    private static System.Windows.Media.Brush ResolveBarBrush(BatteryDevice dev, AppConfig config)
    {
        if (!dev.IsOnline || !dev.BatteryPercent.HasValue) return OfflineBarBrush;
        if (dev.IsCharging) return ChargingBarBrush;

        int pct = dev.BatteryPercent.Value;
        if (pct <= config.CriticalBatteryThreshold) return CriticalBarBrush;
        if (pct <= config.LowBatteryThreshold) return LowBarBrush;
        return NormalBarBrush;
    }
}
