using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using TrayBatteryHUD.Models;
using TrayBatteryHUD.Providers;
using TrayBatteryHUD.Services;

namespace TrayBatteryHUD.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly BatteryAggregatorService _aggregator = new();
    private readonly ConfigService _configService;
    private bool _isLightTheme;
    private bool _isRefreshing;

    public ObservableCollection<DeviceItemViewModel> Devices { get; } = new();

    public bool IsEmpty => Devices.Count == 0;
    public AppConfig Config => _configService.Current;

    public System.Windows.Media.Brush SurfaceBrush => _isLightTheme
        ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(145, 255, 255, 255))
        : new SolidColorBrush(System.Windows.Media.Color.FromArgb(72, 18, 18, 22));

    public System.Windows.Media.Brush FlyoutSurfaceBrush => _isLightTheme
        ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(242, 248, 250, 252))
        : new SolidColorBrush(System.Windows.Media.Color.FromArgb(240, 28, 28, 32));

    public System.Windows.Media.Brush HoverBrush => _isLightTheme
        ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(190, 255, 255, 255))
        : new SolidColorBrush(System.Windows.Media.Color.FromArgb(42, 255, 255, 255));

    public System.Windows.Media.Brush BorderBrush => _isLightTheme
        ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 0, 0, 0))
        : new SolidColorBrush(System.Windows.Media.Color.FromArgb(34, 255, 255, 255));

    public System.Windows.Media.Brush TrackBrush => _isLightTheme
        ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(30, 0, 0, 0))
        : new SolidColorBrush(System.Windows.Media.Color.FromArgb(35, 255, 255, 255));

    public System.Windows.Media.Brush PrimaryTextBrush => _isLightTheme
        ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(24, 24, 27))
        : new SolidColorBrush(System.Windows.Media.Color.FromRgb(244, 244, 245));

    public System.Windows.Media.Brush SecondaryTextBrush => _isLightTheme
        ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139))
        : new SolidColorBrush(System.Windows.Media.Color.FromRgb(161, 161, 170));

    public System.Windows.Media.Brush CardBrush => _isLightTheme
        ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(180, 255, 255, 255))
        : new SolidColorBrush(System.Windows.Media.Color.FromArgb(160, 39, 39, 44));

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? DevicesUpdated;

    public MainViewModel(ConfigService configService)
    {
        _configService = configService;
        _isLightTheme = ThemeService.IsSystemLightTheme();
    }

    public void RefreshTheme()
    {
        bool light = ThemeService.IsSystemLightTheme();
        if (light == _isLightTheme) return;

        _isLightTheme = light;
        OnPropertyChanged(nameof(SurfaceBrush));
        OnPropertyChanged(nameof(FlyoutSurfaceBrush));
        OnPropertyChanged(nameof(HoverBrush));
        OnPropertyChanged(nameof(BorderBrush));
        OnPropertyChanged(nameof(TrackBrush));
        OnPropertyChanged(nameof(PrimaryTextBrush));
        OnPropertyChanged(nameof(SecondaryTextBrush));
        OnPropertyChanged(nameof(CardBrush));
    }

    public async Task RefreshDevicesAsync(CancellationToken ct = default)
    {
        if (_isRefreshing) return;
        _isRefreshing = true;

        try
        {
            RefreshTheme();
            var list = await _aggregator.RefreshAsync(_configService.Current, ct);

            Devices.Clear();
            foreach (var d in list)
                Devices.Add(new DeviceItemViewModel(d, _configService.Current, _isLightTheme));

            OnPropertyChanged(nameof(IsEmpty));
            DevicesUpdated?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
