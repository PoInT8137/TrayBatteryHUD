using System.Reflection;
using System.Text.Json;
using HidSharp.Reports;
using TrayBatteryHUD.Models;
using TrayBatteryHUD.Providers;
using TrayBatteryHUD.Services;

namespace TrayBatteryHUD.Tests;

public class AdversarialBugHuntTests
{
    [Fact]
    public void HidSharp_TryReadValue_ParameterSemantics_MustMatchBitOffset()
    {
        // Проверяем реальную сигнатуру HidSharp DataItem.TryReadValue — если 2-й параметр в байтах, а не битах, тест поймает баг!
        var methods = typeof(DataItem).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name == "TryReadValue")
            .ToList();

        Assert.NotEmpty(methods);
        var m4 = methods.FirstOrDefault(m => m.GetParameters().Length == 4);
        Assert.NotNull(m4);

        var p = m4!.GetParameters();
        // Если параметр называется "offset" (байты), а не "bitOffset", это КРИТИЧЕСКИЙ баг в HidRadioBatteryProvider!
        Assert.Equal("bitOffset", p[1].Name, ignoreCase: true);
    }

    [Theory]
    [InlineData("Logitech M330", null, DeviceType.Mouse)]
    [InlineData("MX Anywhere 3", null, DeviceType.Mouse)]
    [InlineData("Logi Pebble M350", null, DeviceType.Mouse)]
    [InlineData("G305 LIGHTSPEED", null, DeviceType.Mouse)]
    [InlineData("Logitech K380", null, DeviceType.Keyboard)]
    [InlineData("MX Keys Mini", null, DeviceType.Keyboard)]
    [InlineData("K270 Wireless", null, DeviceType.Keyboard)]
    [InlineData("ARDOR_Wakizashi-1", "BTHLE\\DEV_CA1F7A36ED9D", DeviceType.Keyboard)]
    [InlineData("AirPods Pro", "BTHENUM\\DEV_1234", DeviceType.Headphones)]
    [InlineData("LE-HD 350BT Hands-Free AG", "BTHENUM\\123", DeviceType.Headphones)]
    [InlineData("USB Receiver", "HID\\VID_046D&PID_C52B", DeviceType.Generic)]
    public void DeviceClassifier_RealWorldNames_ShouldDetectCorrectType(string name, string? id, DeviceType expected)
    {
        var actual = DeviceClassifier.InferType(name, id);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void DeviceClassifier_ExtremeInputs_NeverThrow()
    {
        string[] nasty = ["", "   ", "___", "LE-", "Hands-Free AG", new string('A', 10000), "🎧🖱⌨️", "\0\r\n\t"];
        foreach (var s in nasty)
        {
            string cleaned = DeviceClassifier.CleanName(s);
            Assert.False(string.IsNullOrWhiteSpace(cleaned));
            _ = DeviceClassifier.InferType(s, s);
        }
    }

    [Fact]
    public void AppConfig_Normalize_SurvivesCorruptedValues()
    {
        var cfg = new AppConfig
        {
            DockMode = (TrayDockMode)999,
            CustomLeft = double.NaN,
            CustomTop = double.PositiveInfinity,
            PollIntervalSeconds = -100,
            LowBatteryThreshold = 500,
            CriticalBatteryThreshold = 999,
            CustomNames = null!,
            HiddenDeviceIds = null!
        };

        cfg.Normalize();

        Assert.True(Enum.IsDefined(cfg.DockMode));
        Assert.Null(cfg.CustomLeft);
        Assert.Null(cfg.CustomTop);
        Assert.InRange(cfg.PollIntervalSeconds, 5, 300);
        Assert.InRange(cfg.LowBatteryThreshold, 5, 50);
        Assert.True(cfg.CriticalBatteryThreshold < cfg.LowBatteryThreshold);
        Assert.NotNull(cfg.CustomNames);
        Assert.NotNull(cfg.HiddenDeviceIds);
    }

    [Fact]
    public void AppConfig_JsonRoundTrip_WithNullCustomCoords_NeverFails()
    {
        var cfg = new AppConfig { ShowOfflineRadioDevices = true };
        cfg.Normalize();
        string json = JsonSerializer.Serialize(cfg);
        var back = JsonSerializer.Deserialize<AppConfig>(json);
        Assert.NotNull(back);
        Assert.True(back!.ShowOfflineRadioDevices);
    }

    private sealed class FaultyProvider : IBatteryProvider
    {
        public string Name => "Faulty";
        public Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated hardware crash");
    }

    private sealed class StaticProvider(string name, IReadOnlyList<BatteryDevice> items) : IBatteryProvider
    {
        public string Name => name;
        public Task<IReadOnlyList<BatteryDevice>> GetDevicesAsync(CancellationToken ct = default)
            => Task.FromResult(items);
    }

    [Fact]
    public async Task Aggregator_MustRejectOutOfRangePercentages_AndSurviveProviderCrashes()
    {
        var badDevices = new List<BatteryDevice>
        {
            new() { Id = "bad1", GroupKey = "g1", Name = "GlitchMouse", BatteryPercent = 255, IsOnline = true },
            new() { Id = "bad2", GroupKey = "g2", Name = "NegMouse", BatteryPercent = -10, IsOnline = true },
            new() { Id = "good1", GroupKey = "g3", Name = "GoodMouse", BatteryPercent = 75, IsOnline = true, IsCharging = false },
            new() { Id = "good1_dup", GroupKey = "g3", Name = "GoodMouse", BatteryPercent = 75, IsOnline = true, IsCharging = true }
        };

        var agg = new BatteryAggregatorService([
            new FaultyProvider(),
            new StaticProvider("Mock", badDevices)
        ]);

        var cfg = new AppConfig();
        var tasks = Enumerable.Range(0, 10).Select(_ => agg.RefreshAsync(cfg));
        var results = await Task.WhenAll(tasks);

        foreach (var list in results)
        {
            Assert.Single(list);
            Assert.Equal("GoodMouse", list[0].Name);
            Assert.Equal(75, list[0].BatteryPercent);
            Assert.True(list[0].IsCharging);
        }
    }
}
