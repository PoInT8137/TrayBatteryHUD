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
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public bool IsCapsuleVisible { get; set; } = true;
    public Dictionary<string, string> CustomNames { get; set; } = new();
    public HashSet<string> HiddenDeviceIds { get; set; } = new();

    public void Normalize()
    {
        if (!Enum.IsDefined(DockMode))
            DockMode = TrayDockMode.LeftOfTray;

        if (CustomLeft is double cl && !double.IsFinite(cl))
            CustomLeft = null;

        if (CustomTop is double ct && !double.IsFinite(ct))
            CustomTop = null;

        PollIntervalSeconds = Math.Clamp(PollIntervalSeconds, 5, 300);
        LowBatteryThreshold = Math.Clamp(LowBatteryThreshold, 5, 50);
        CriticalBatteryThreshold = Math.Clamp(CriticalBatteryThreshold, 1, Math.Max(1, LowBatteryThreshold - 1));

        CustomNames ??= new Dictionary<string, string>();
        HiddenDeviceIds ??= new HashSet<string>();
    }
}
