using System.Drawing;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using TrayBatteryHUD.Models;
using TrayBatteryHUD.Services;
using TrayBatteryHUD.ViewModels;
using TrayBatteryHUD.Views;
using Forms = System.Windows.Forms;

namespace TrayBatteryHUD;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private ConfigService _configService = null!;
    private MainViewModel _viewModel = null!;
    private CapsuleWindow _capsuleWindow = null!;
    private FlyoutWindow? _flyoutWindow;
    private SettingsWindow? _settingsWindow;
    private Forms.NotifyIcon? _trayIcon;
    private DispatcherTimer _pollTimer = null!;
    private DispatcherTimer _stateTimer = null!;

    private static void Log(string msg)
    {
        try
        {
            string dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TrayBatteryHUD");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(dir, "app.log"),
                $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}");
        }
        catch { }
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, exArgs) =>
        {
            Log($"DispatcherUnhandledException: {exArgs.Exception}");
            exArgs.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, exArgs) =>
        {
            Log($"UnhandledException: {exArgs.ExceptionObject}");
        };

        try
        {
            Log("Starting TrayBatteryHUD...");
            _singleInstanceMutex = new Mutex(true, "TrayBatteryHUD_SingleInstance_Mutex", out bool isNew);
            if (!isNew)
            {
                Log("Another instance is already running, exiting.");
                Shutdown();
                return;
            }

            _configService = new ConfigService();
            _viewModel = new MainViewModel(_configService);

            _capsuleWindow = new CapsuleWindow(_viewModel, _configService);
            _capsuleWindow.CapsuleClicked += (_, _) => ToggleFlyout();

            SetupTrayIcon();

            _capsuleWindow.Show();
            _capsuleWindow.Reposition();
            Log($"Capsule shown at Left={_capsuleWindow.Left}, Top={_capsuleWindow.Top}, W={_capsuleWindow.ActualWidth}, H={_capsuleWindow.ActualHeight}");

            await _viewModel.RefreshDevicesAsync();
            _capsuleWindow.Reposition();
            Log($"Refreshed {_viewModel.Devices.Count} devices. Capsule Left={_capsuleWindow.Left}, Top={_capsuleWindow.Top}");

            _pollTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(Math.Clamp(_configService.Current.PollIntervalSeconds, 5, 300))
            };
            _pollTimer.Tick += async (_, _) => await _viewModel.RefreshDevicesAsync();
            _pollTimer.Start();

            _stateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _stateTimer.Tick += (_, _) => UpdateVisibilityAndZOrder();
            _stateTimer.Start();

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            UpdateVisibilityAndZOrder();
            Log("Startup complete.");

            if (_configService.Current.CheckUpdatesOnStartup)
            {
                _ = Task.Delay(5000).ContinueWith(_ =>
                    Dispatcher.InvokeAsync(() => CheckForUpdatesAsync(silent: true)),
                    TaskScheduler.Default);
            }
        }
        catch (Exception ex)
        {
            Log($"Startup error: {ex}");
        }
    }

    private void SetupTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Показать / скрыть плашку", null, (_, _) => ToggleCapsuleVisibility());
        menu.Items.Add("Обновить сейчас", null, async (_, _) => await _viewModel.RefreshDevicesAsync());
        menu.Items.Add(new Forms.ToolStripSeparator());

        var dockMenu = new Forms.ToolStripMenuItem("Позиция плашки");
        dockMenu.DropDownItems.Add("Над треем", null, (_, _) => SetDockMode(TrayDockMode.AboveTray));
        dockMenu.DropDownItems.Add("Слева от трея", null, (_, _) => SetDockMode(TrayDockMode.LeftOfTray));
        dockMenu.DropDownItems.Add("Свободно (перетаскивание)", null, (_, _) => SetDockMode(TrayDockMode.Custom));
        menu.Items.Add(dockMenu);

        menu.Items.Add("Настройки...", null, (_, _) => OpenSettings());
        menu.Items.Add("Проверить обновления...", null, async (_, _) => await CheckForUpdatesAsync(silent: false));
        menu.Items.Add("Скопировать диагностику устройств", null, (_, _) => CopyDiagnostics());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => Shutdown());

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = CreateBatteryTrayIcon(),
            Text = "TrayBatteryHUD — заряд устройств",
            Visible = true,
            ContextMenuStrip = menu
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                ToggleFlyout();
        };
    }

    private static Icon CreateBatteryTrayIcon()
    {
        using var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        using var pen = new Pen(Color.White, 1.4f);
        using var brush = new SolidBrush(Color.FromArgb(34, 197, 94));
        g.DrawRectangle(pen, 2, 4, 10, 8);
        g.FillRectangle(brush, 4, 6, 6, 4);
        g.FillRectangle(Brushes.White, 12, 6, 2, 4);
        return Icon.FromHandle(bmp.GetHicon());
    }

    private void ToggleCapsuleVisibility()
    {
        _configService.Current.IsCapsuleVisible = !_configService.Current.IsCapsuleVisible;
        _configService.Save();
        UpdateVisibilityAndZOrder();
    }

    private void SetDockMode(TrayDockMode mode)
    {
        _configService.Current.DockMode = mode;
        _configService.Save();
        _capsuleWindow.Reposition();
    }

    private void ToggleFlyout()
    {
        if (_flyoutWindow == null)
        {
            _flyoutWindow = new FlyoutWindow(_viewModel);
            _flyoutWindow.OpenSettingsRequested += (_, _) => OpenSettings();
        }

        if (_flyoutWindow.IsVisible)
        {
            _flyoutWindow.Hide();
            return;
        }

        _flyoutWindow.Show();
        _flyoutWindow.UpdateLayout();
        TrayPositionService.PositionFlyoutAboveCapsule(_flyoutWindow, _capsuleWindow);
        _flyoutWindow.Activate();
    }

    private void OpenSettings()
    {
        if (_settingsWindow != null && _settingsWindow.IsVisible)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_configService);
        _settingsWindow.SettingsSaved += async (_, _) =>
        {
            _pollTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(_configService.Current.PollIntervalSeconds, 5, 300));
            _capsuleWindow.Reposition();
            await _viewModel.RefreshDevicesAsync();
            UpdateVisibilityAndZOrder();
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private static void CopyDiagnostics()
    {
        try
        {
            string report = DiagnosticsService.BuildReport();
            System.Windows.Clipboard.SetText(report);
            System.Windows.MessageBox.Show(
                "Отчёт диагностики скопирован в буфер обмена (Ctrl+V).\nОтправьте его разработчику для добавления поддержки ваших устройств.",
                "Диагностика TrayBatteryHUD",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Ошибка диагностики: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task CheckForUpdatesAsync(bool silent)
    {
        var result = await UpdateService.CheckForUpdateAsync();
        if (result.Status == UpdateCheckStatus.Error)
        {
            if (!silent)
            {
                System.Windows.MessageBox.Show(
                    $"Не удалось проверить обновления.\nПричина: {result.ErrorMessage}",
                    "TrayBatteryHUD",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            return;
        }

        if (result.Status == UpdateCheckStatus.UpToDate || result.Info == null)
        {
            if (!silent)
            {
                System.Windows.MessageBox.Show(
                    $"У вас установлена актуальная версия ({UpdateService.CurrentVersion}).",
                    "TrayBatteryHUD",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            return;
        }

        var info = result.Info;
        var ans = System.Windows.MessageBox.Show(
            $"Доступна новая версия TrayBatteryHUD {info.LatestVersion} (у вас {UpdateService.CurrentVersion}).\n\nСкачать и установить обновление автоматически?",
            "Доступно обновление",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (ans == MessageBoxResult.Yes)
        {
            if (await UpdateService.DownloadAndInstallAsync(info))
            {
                Shutdown();
            }
            else if (!silent)
            {
                System.Windows.MessageBox.Show(
                    "Не удалось скачать обновление. Попробуйте позже.",
                    "Ошибка обновления",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }

    private void UpdateVisibilityAndZOrder()
    {
        bool shouldShow = _configService.Current.IsCapsuleVisible;
        if (shouldShow && _configService.Current.HideInFullscreen && FullscreenDetector.IsFullscreenActive())
            shouldShow = false;

        if (shouldShow)
        {
            if (!_capsuleWindow.IsVisible)
                _capsuleWindow.Show();

            if (_configService.Current.DockMode == TrayDockMode.LeftOfTray)
            {
                _capsuleWindow.Reposition();
                if (_flyoutWindow?.IsVisible != true)
                    _capsuleWindow.EnsureTopMostIfNeeded();
            }
        }
        else if (_capsuleWindow.IsVisible)
        {
            _capsuleWindow.Hide();
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.InvokeAsync(() => _capsuleWindow.Reposition());
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        Dispatcher.InvokeAsync(async () =>
        {
            _viewModel.RefreshTheme();
            await _viewModel.RefreshDevicesAsync();
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _pollTimer?.Stop();
        _stateTimer?.Stop();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
