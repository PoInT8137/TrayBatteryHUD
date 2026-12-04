namespace TrayBatteryHUD.Models;

public sealed class BatteryDevice
{
    public required string Id { get; init; }
    public string? GroupKey { get; init; }
    public required string Name { get; set; }
    public int? BatteryPercent { get; set; }
    public bool IsCharging { get; set; }
    public bool IsOnline { get; set; } = true;
    public DeviceType Type { get; set; } = DeviceType.Generic;
    public ConnectionKind Connection { get; set; } = ConnectionKind.Bluetooth;
    public string ProviderName { get; init; } = string.Empty;
    public DateTime LastUpdated { get; set; } = DateTime.Now;
}
