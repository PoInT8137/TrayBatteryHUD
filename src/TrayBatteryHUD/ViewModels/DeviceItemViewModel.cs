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

    private static SolidColorBrush Freeze(System.Windows.Media.Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public BatteryDevice RawDevice { get; }
    public string Id { get; }
    public string Name { get; }
    public string PercentText { get; }
    public double PercentValue { get; }
    public double MiniBarWidth { get; }
    public string IconGlyph { get; }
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

        IconGlyph = dev.Type switch
        {
            DeviceType.Headphones => "\uE7F6",
            DeviceType.Mouse => "\uE962",
            DeviceType.Keyboard => "\uE765",
            DeviceType.Gamepad => "\uE7FC",
            _ => "\uE839"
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
