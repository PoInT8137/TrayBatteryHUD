using System.Windows;
using System.Windows.Controls;
using TrayBatteryHUD.Models;
using TrayBatteryHUD.Services;

namespace TrayBatteryHUD.Views;

public partial class SettingsWindow : Window
{
    private readonly ConfigService _configService;
    public event EventHandler? SettingsSaved;

    public SettingsWindow(ConfigService configService)
    {
        InitializeComponent();
        _configService = configService;
        LoadFromConfig();
    }

    private void LoadFromConfig()
    {
        var cfg = _configService.Current;
        foreach (ComboBoxItem item in DockModeCombo.Items)
        {
            if (item.Tag?.ToString() == cfg.DockMode.ToString())
            {
                DockModeCombo.SelectedItem = item;
                break;
            }
        }

        PollIntervalBox.Text = cfg.PollIntervalSeconds.ToString();
        LowThresholdBox.Text = cfg.LowBatteryThreshold.ToString();
        HideFullscreenCheck.IsChecked = cfg.HideInFullscreen;
        ShowOfflineRadioCheck.IsChecked = cfg.ShowOfflineRadioDevices;
        AutostartCheck.IsChecked = AutostartService.IsEnabled();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var cfg = _configService.Current;

        if (DockModeCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<TrayDockMode>(item.Tag?.ToString(), out var mode))
        {
            cfg.DockMode = mode;
        }

        if (int.TryParse(PollIntervalBox.Text, out int interval))
            cfg.PollIntervalSeconds = Math.Clamp(interval, 5, 300);

        if (int.TryParse(LowThresholdBox.Text, out int low))
            cfg.LowBatteryThreshold = Math.Clamp(low, 5, 50);

        cfg.HideInFullscreen = HideFullscreenCheck.IsChecked == true;
        cfg.ShowOfflineRadioDevices = ShowOfflineRadioCheck.IsChecked == true;

        bool autostart = AutostartCheck.IsChecked == true;
        cfg.AutostartEnabled = autostart;
        AutostartService.SetEnabled(autostart);

        _configService.Save();
        SettingsSaved?.Invoke(this, EventArgs.Empty);
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
