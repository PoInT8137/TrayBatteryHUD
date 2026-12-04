namespace TrayBatteryHUD.Models;

public enum TrayDockMode
{
    AboveTray,
    LeftOfTray,
    Custom
}

public sealed class AppConfig
{
    public TrayDockMode DockMode { get; set; } = TrayDockMode.LeftOfTray;
    public double? CustomLeft { get; set; }
    public double? CustomTop { get; set; }
    public int PollIntervalSeconds { get; set; } = 30;
    public int LowBatteryThreshold { get; set; } = 25;
    public int CriticalBatteryThreshold { get; set; } = 10;
    public bool HideInFullscreen { get; set; } = true;
    public bool ShowOfflineRadioDevices { get; set; } = false;
    public bool AutostartEnabled { get; set; } = false;
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public bool IsCapsuleVisible { get; set; } = true;
    public Dictionary<string, string> CustomNames { get; set; } = new();
    public HashSet<string> HiddenDeviceIds { get; set; } = new();
}
