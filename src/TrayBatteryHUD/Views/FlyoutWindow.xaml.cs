using System.Windows;
using TrayBatteryHUD.ViewModels;

namespace TrayBatteryHUD.Views;

public partial class FlyoutWindow : Window
{
    private readonly MainViewModel _viewModel;
    public event EventHandler? OpenSettingsRequested;

    public FlyoutWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        Hide();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await _viewModel.RefreshDevicesAsync();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }
}
