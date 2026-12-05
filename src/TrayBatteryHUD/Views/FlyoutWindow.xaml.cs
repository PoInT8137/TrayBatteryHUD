using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using TrayBatteryHUD.Interop;
using TrayBatteryHUD.Services;
using TrayBatteryHUD.ViewModels;

namespace TrayBatteryHUD.Views;

public partial class FlyoutWindow : Window
{
    private readonly MainViewModel _viewModel;
    public long LastDeactivatedTick { get; private set; }
    public event EventHandler? OpenSettingsRequested;

    public FlyoutWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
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
}
