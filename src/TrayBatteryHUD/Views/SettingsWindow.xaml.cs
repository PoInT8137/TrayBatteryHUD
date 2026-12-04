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
        VersionText.Text = $"v{UpdateService.CurrentVersion}";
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
        CheckUpdatesCheck.IsChecked = cfg.CheckUpdatesOnStartup;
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
        cfg.CheckUpdatesOnStartup = CheckUpdatesCheck.IsChecked == true;

        bool autostart = AutostartCheck.IsChecked == true;
        cfg.AutostartEnabled = autostart;
        AutostartService.SetEnabled(autostart);

        _configService.Save();
        SettingsSaved?.Invoke(this, EventArgs.Empty);
        Close();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateBtn.IsEnabled = false;
        CheckUpdateBtn.Content = "Проверка...";
        try
        {
            var result = await UpdateService.CheckForUpdateAsync();
            if (result.Status == UpdateCheckStatus.Error)
            {
                System.Windows.MessageBox.Show(
                    $"Не удалось проверить обновления.\nПричина: {result.ErrorMessage}",
                    "Ошибка проверки обновлений",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (result.Status == UpdateCheckStatus.UpToDate || result.Info == null)
            {
                System.Windows.MessageBox.Show(
                    $"У вас установлена актуальная версия ({UpdateService.CurrentVersion}).",
                    "Обновления",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var info = result.Info;
            var ans = System.Windows.MessageBox.Show(
                $"Доступна новая версия {info.LatestVersion} (текущая {UpdateService.CurrentVersion}).\n\nСкачать и установить сейчас?",
                "Доступно обновление TrayBatteryHUD",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (ans == MessageBoxResult.Yes)
            {
                CheckUpdateBtn.Content = "Скачивание...";
                if (await UpdateService.DownloadAndInstallAsync(info))
                    System.Windows.Application.Current.Shutdown();
                else
                    System.Windows.MessageBox.Show("Не удалось скачать обновление.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        finally
        {
            CheckUpdateBtn.Content = "Проверить обновления";
            CheckUpdateBtn.IsEnabled = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void NumericOnly_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }
}
