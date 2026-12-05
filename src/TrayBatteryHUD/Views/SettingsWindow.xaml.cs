using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using TrayBatteryHUD.Interop;
using TrayBatteryHUD.Models;
using TrayBatteryHUD.Services;

namespace TrayBatteryHUD.Views;

public partial class SettingsWindow : Window
{
    private readonly ConfigService _configService;
    private readonly Func<Task> _checkUpdatesAction;
    private readonly Func<Task> _feedbackAction;
    public event EventHandler? SettingsSaved;

    public SettingsWindow(ConfigService configService, Func<Task> checkUpdatesAction, Func<Task> feedbackAction)
    {
        InitializeComponent();
        _configService = configService;
        _checkUpdatesAction = checkUpdatesAction;
        _feedbackAction = feedbackAction;

        PollIntervalBox.PreviewKeyDown += NumericOnly_PreviewKeyDown;
        LowThresholdBox.PreviewKeyDown += NumericOnly_PreviewKeyDown;
        System.Windows.DataObject.AddPastingHandler(PollIntervalBox, NumericOnly_Pasting);
        System.Windows.DataObject.AddPastingHandler(LowThresholdBox, NumericOnly_Pasting);

        LoadFromConfig();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int dark = 1;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }
        catch { }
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

        AutostartService.SetEnabled(AutostartCheck.IsChecked == true);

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
            await _checkUpdatesAction();
        }
        catch (Exception ex)
        {
            LogService.Write($"Settings update check error: {ex.Message}");
        }
        finally
        {
            if (IsLoaded)
            {
                CheckUpdateBtn.Content = "Обновления";
                CheckUpdateBtn.IsEnabled = true;
            }
        }
    }

    private async void Feedback_Click(object sender, RoutedEventArgs e)
    {
        FeedbackBtn.IsEnabled = false;
        FeedbackBtn.Content = "Сбор логов...";
        try
        {
            await _feedbackAction();
        }
        catch (Exception ex)
        {
            LogService.WriteError("SettingsFeedback", ex);
        }
        finally
        {
            if (IsLoaded)
            {
                FeedbackBtn.Content = "Фидбек / Баг";
                FeedbackBtn.IsEnabled = true;
            }
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void NumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(c => c is >= '0' and <= '9');
    }

    private static void NumericOnly_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Space)
            e.Handled = true;
    }

    private static void NumericOnly_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(typeof(string)) ||
            e.DataObject.GetData(typeof(string)) is not string text ||
            !text.All(c => c is >= '0' and <= '9'))
        {
            e.CancelCommand();
        }
    }
}
