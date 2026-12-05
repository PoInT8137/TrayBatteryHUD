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
    private static readonly SolidColorBrush LightSurface = Freeze(System.Windows.Media.Color.FromArgb(150, 255, 255, 255));
    private static readonly SolidColorBrush DarkSurface = Freeze(System.Windows.Media.Color.FromArgb(72, 18, 18, 22));
    private static readonly SolidColorBrush LightFlyoutSurface = Freeze(System.Windows.Media.Color.FromArgb(245, 248, 250, 252));
    private static readonly SolidColorBrush DarkFlyoutSurface = Freeze(System.Windows.Media.Color.FromArgb(242, 28, 28, 32));
    private static readonly SolidColorBrush LightHover = Freeze(System.Windows.Media.Color.FromArgb(195, 255, 255, 255));
    private static readonly SolidColorBrush DarkHover = Freeze(System.Windows.Media.Color.FromArgb(44, 255, 255, 255));
    private static readonly SolidColorBrush LightBorder = Freeze(System.Windows.Media.Color.FromArgb(42, 0, 0, 0));
    private static readonly SolidColorBrush DarkBorder = Freeze(System.Windows.Media.Color.FromArgb(36, 255, 255, 255));
    private static readonly SolidColorBrush LightTrack = Freeze(System.Windows.Media.Color.FromArgb(30, 0, 0, 0));
    private static readonly SolidColorBrush DarkTrack = Freeze(System.Windows.Media.Color.FromArgb(36, 255, 255, 255));
    private static readonly SolidColorBrush LightPrimaryText = Freeze(System.Windows.Media.Color.FromRgb(24, 24, 27));
    private static readonly SolidColorBrush DarkPrimaryText = Freeze(System.Windows.Media.Color.FromRgb(244, 244, 245));
    private static readonly SolidColorBrush LightSecondaryText = Freeze(System.Windows.Media.Color.FromRgb(100, 116, 139));
    private static readonly SolidColorBrush DarkSecondaryText = Freeze(System.Windows.Media.Color.FromRgb(161, 161, 170));
    private static readonly SolidColorBrush LightCard = Freeze(System.Windows.Media.Color.FromArgb(190, 255, 255, 255));
    private static readonly SolidColorBrush DarkCard = Freeze(System.Windows.Media.Color.FromArgb(170, 39, 39, 44));

    private static SolidColorBrush Freeze(System.Windows.Media.Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private readonly BatteryAggregatorService _aggregator = new();
    private readonly ConfigService _configService;
    private bool _isLightTheme;
    private bool _isRefreshing;
    private bool _refreshPending;
    private UpdateInfo? _availableUpdate;

    public ObservableCollection<DeviceItemViewModel> Devices { get; } = new();

    public bool IsEmpty => Devices.Count == 0;
    public AppConfig Config => _configService.Current;

    public UpdateInfo? AvailableUpdate => _availableUpdate;
    public bool HasUpdate => _availableUpdate != null;
    public string UpdateBannerTitle => _availableUpdate != null ? $"Доступна версия {_availableUpdate.LatestVersion}" : string.Empty;
    public string UpdateBannerSubtitle => "Скачается и установится автоматически...";

    public void SetAvailableUpdate(UpdateInfo? info)
    {
        _availableUpdate = info;
        OnPropertyChanged(nameof(AvailableUpdate));
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(UpdateBannerTitle));
    }

    public System.Windows.Media.Brush SurfaceBrush => _isLightTheme ? LightSurface : DarkSurface;
    public System.Windows.Media.Brush FlyoutSurfaceBrush => _isLightTheme ? LightFlyoutSurface : DarkFlyoutSurface;
    public System.Windows.Media.Brush HoverBrush => _isLightTheme ? LightHover : DarkHover;
    public System.Windows.Media.Brush BorderBrush => _isLightTheme ? LightBorder : DarkBorder;
    public System.Windows.Media.Brush TrackBrush => _isLightTheme ? LightTrack : DarkTrack;
    public System.Windows.Media.Brush PrimaryTextBrush => _isLightTheme ? LightPrimaryText : DarkPrimaryText;
    public System.Windows.Media.Brush SecondaryTextBrush => _isLightTheme ? LightSecondaryText : DarkSecondaryText;
    public System.Windows.Media.Brush CardBrush => _isLightTheme ? LightCard : DarkCard;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? DevicesUpdated;

    public MainViewModel(ConfigService configService)
    {
        _configService = configService;
        _isLightTheme = ThemeService.IsSystemLightTheme();
    }

    public bool RefreshTheme()
    {
        bool light = ThemeService.IsSystemLightTheme();
        if (light == _isLightTheme) return false;

        _isLightTheme = light;
        OnPropertyChanged(nameof(SurfaceBrush));
        OnPropertyChanged(nameof(FlyoutSurfaceBrush));
        OnPropertyChanged(nameof(HoverBrush));
        OnPropertyChanged(nameof(BorderBrush));
        OnPropertyChanged(nameof(TrackBrush));
        OnPropertyChanged(nameof(PrimaryTextBrush));
        OnPropertyChanged(nameof(SecondaryTextBrush));
        OnPropertyChanged(nameof(CardBrush));

        // Мгновенно пересоздаём ViewModel текущих устройств под новую тему
        if (Devices.Count > 0)
        {
            var raw = Devices.Select(d => d.RawDevice).ToList();
            Devices.Clear();
            foreach (var d in raw)
                Devices.Add(new DeviceItemViewModel(d, _configService.Current, _isLightTheme));
        }

        return true;
    }

    public async Task RefreshDevicesAsync(CancellationToken ct = default)
    {
        if (_isRefreshing)
        {
            _refreshPending = true;
            return;
        }

        _isRefreshing = true;
        try
        {
            do
            {
                _refreshPending = false;
                RefreshTheme();
                var list = await _aggregator.RefreshAsync(_configService.Current, ct);

                Devices.Clear();
                foreach (var d in list)
                    Devices.Add(new DeviceItemViewModel(d, _configService.Current, _isLightTheme));

                OnPropertyChanged(nameof(IsEmpty));
                DevicesUpdated?.Invoke(this, EventArgs.Empty);
            }
            while (_refreshPending && !ct.IsCancellationRequested);
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
