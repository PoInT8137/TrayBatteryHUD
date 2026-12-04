using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Providers;

public interface IBatteryProvider
{
    string Name { get; }
    Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default);
}
