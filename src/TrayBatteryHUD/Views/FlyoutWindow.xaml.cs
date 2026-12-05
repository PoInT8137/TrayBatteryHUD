using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using TrayBatteryHUD.Interop;
using TrayBatteryHUD.Services;
using TrayBatteryHUD.ViewModels;

namespace TrayBatteryHUD.Views;

public partial class FlyoutWindow : Window
{
    private readonly MainViewModel _viewModel;
    public long LastDeactivatedTick { get; private set; }
    public event EventHandler? OpenSettingsRequested;
    public event EventHandler? InstallUpdateRequested;

    public FlyoutWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
    }

    public void PlayOpenAnimation()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(185);
        FlyoutCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
        FlyoutSlide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(12, 0, dur) { EasingFunction = ease });
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        IntPtr exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle.ToInt64() | NativeMethods.WS_EX_TOOLWINDOW));
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        LastDeactivatedTick = Environment.TickCount64;
        Hide();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Hide();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.RefreshDevicesAsync();
        }
        catch (Exception ex)
        {
            LogService.Write($"Flyout refresh error: {ex.Message}");
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        InstallUpdateBtn.IsEnabled = false;
        InstallUpdateBtn.Content = "Загрузка...";
        InstallUpdateRequested?.Invoke(this, EventArgs.Empty);
    }
}
