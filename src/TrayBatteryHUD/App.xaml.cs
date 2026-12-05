using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using TrayBatteryHUD.Interop;
using TrayBatteryHUD.Models;
using TrayBatteryHUD.Services;
using TrayBatteryHUD.ViewModels;
using TrayBatteryHUD.Views;
using Forms = System.Windows.Forms;

namespace TrayBatteryHUD;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private bool _isExiting;
    private readonly SemaphoreSlim _updateCheckLock = new(1, 1);

    private ConfigService _configService = null!;
    private MainViewModel _viewModel = null!;
    private CapsuleWindow _capsuleWindow = null!;
    private FlyoutWindow? _flyoutWindow;
    private SettingsWindow? _settingsWindow;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ContextMenuStrip? _trayMenu;
    private Icon? _trayIconObj;
    private DispatcherTimer? _pollTimer;
    private DispatcherTimer? _stateTimer;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, exArgs) =>
        {
            LogService.WriteError("DispatcherUnhandledException", exArgs.Exception);
            exArgs.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, exArgs) =>
        {
            if (exArgs.ExceptionObject is Exception ex)
                LogService.WriteError("UnhandledException", ex);
            else
                LogService.WriteError("UnhandledException", exArgs.ExceptionObject?.ToString() ?? "Unknown");
        };

        try
        {
            LogService.Write($"Starting TrayBatteryHUD v{UpdateService.CurrentVersion}...");
            _singleInstanceMutex = new Mutex(true, "TrayBatteryHUD_SingleInstance_Mutex", out bool isNew);
            _ownsMutex = isNew;
            if (!isNew)
            {
                LogService.Write("Another instance is already running, exiting.");
                Shutdown();
                return;
            }

            _configService = new ConfigService();
            _viewModel = new MainViewModel(_configService);

            _capsuleWindow = new CapsuleWindow(_viewModel, _configService);
            _capsuleWindow.CapsuleClicked += (_, _) => ToggleFlyout();

            SetupTrayIcon();

            // Исключаем мелькание в (0,0) при первом показе
            _capsuleWindow.Opacity = 0;
            _capsuleWindow.Show();
            _capsuleWindow.UpdateLayout();
            _capsuleWindow.Reposition();
            _capsuleWindow.Opacity = 1;

            LogService.Write($"Capsule shown at Left={_capsuleWindow.Left}, Top={_capsuleWindow.Top}, W={_capsuleWindow.ActualWidth}, H={_capsuleWindow.ActualHeight}");

            _pollTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(Math.Clamp(_configService.Current.PollIntervalSeconds, 5, 300))
            };
            _pollTimer.Tick += (_, _) => _ = SafeRunAsync(() => _viewModel.RefreshDevicesAsync());

            _stateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _stateTimer.Tick += (_, _) => UpdateVisibilityAndZOrder();

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;

            await _viewModel.RefreshDevicesAsync();
            if (_isExiting) return;

            _capsuleWindow.Reposition();
            LogService.Write($"Refreshed {_viewModel.Devices.Count} devices. Capsule Left={_capsuleWindow.Left}, Top={_capsuleWindow.Top}");

            _pollTimer.Start();
            _stateTimer.Start();

            UpdateVisibilityAndZOrder();
            LogService.Write("Startup complete.");

            if (_configService.Current.CheckUpdatesOnStartup)
            {
                _ = Task.Delay(5000).ContinueWith(_ =>
                {
                    if (!_isExiting)
                        Dispatcher.InvokeAsync(() => SafeRunAsync(() => CheckForUpdatesAsync(silent: true)));
                }, TaskScheduler.Default);
            }
        }
        catch (Exception ex)
        {
            LogService.Write($"Startup error: {ex}");
        }
    }

    private static async Task SafeRunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            LogService.Write($"Async action error: {ex.Message}");
        }
    }

    private void SetupTrayIcon()
    {
        _trayMenu = new Forms.ContextMenuStrip();
        _trayMenu.Items.Add("Показать / скрыть плашку", null, (_, _) => ToggleCapsuleVisibility());
        _trayMenu.Items.Add("Обновить сейчас", null, (_, _) => _ = SafeRunAsync(() => _viewModel.RefreshDevicesAsync()));
        _trayMenu.Items.Add(new Forms.ToolStripSeparator());

        var dockMenu = new Forms.ToolStripMenuItem("Позиция плашки");
        dockMenu.DropDownItems.Add("Над треем", null, (_, _) => SetDockMode(TrayDockMode.AboveTray));
        dockMenu.DropDownItems.Add("Слева от трея", null, (_, _) => SetDockMode(TrayDockMode.LeftOfTray));
        dockMenu.DropDownItems.Add("Свободно (перетаскивание)", null, (_, _) => SetDockMode(TrayDockMode.Custom));
        _trayMenu.Items.Add(dockMenu);

        _trayMenu.Items.Add("Настройки...", null, (_, _) => OpenSettings());
        _trayMenu.Items.Add("Проверить обновления...", null, (_, _) => _ = SafeRunAsync(() => CheckForUpdatesAsync(silent: false)));
        _trayMenu.Items.Add("Сообщить о баге / Фидбек...", null, (_, _) => _ = SafeRunAsync(OpenFeedbackAsync));
        _trayMenu.Items.Add("Открыть папку с логами", null, (_, _) => OpenLogsFolder());
        _trayMenu.Items.Add(new Forms.ToolStripSeparator());
        _trayMenu.Items.Add("Выход", null, (_, _) => Shutdown());

        _trayIconObj = CreateBatteryTrayIcon();
        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _trayIconObj,
            Text = "TrayBatteryHUD — заряд устройств",
            Visible = true,
            ContextMenuStrip = _trayMenu
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                ToggleFlyout();
        };
    }

    private static Icon CreateBatteryTrayIcon()
    {
        try
        {
            var res = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (res?.Stream != null)
            {
                using var s = res.Stream;
                return new Icon(s, 32, 32);
            }
        }
        catch { }

        using var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        using var pen = new Pen(Color.White, 1.4f);
        using var brush = new SolidBrush(Color.FromArgb(34, 197, 94));
        g.DrawRectangle(pen, 2, 4, 10, 8);
        g.FillRectangle(brush, 4, 6, 6, 4);
        g.FillRectangle(Brushes.White, 12, 6, 2, 4);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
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
            _flyoutWindow.InstallUpdateRequested += (_, _) => _ = SafeRunAsync(InstallAvailableUpdateAsync);
        }

        if (_flyoutWindow.IsVisible)
        {
            _flyoutWindow.Hide();
            return;
        }

        // Защита от повторного открытия при клике по трею, когда Deactivated только что закрыл Flyout
        if (Environment.TickCount64 - _flyoutWindow.LastDeactivatedTick < 250)
            return;

        _flyoutWindow.Opacity = 0;
        _flyoutWindow.Show();
        _flyoutWindow.UpdateLayout();
        TrayPositionService.PositionFlyoutAboveCapsule(_flyoutWindow, _capsuleWindow);
        _flyoutWindow.Opacity = 1;
        _flyoutWindow.PlayOpenAnimation();

        IntPtr hwnd = new WindowInteropHelper(_flyoutWindow).Handle;
        if (hwnd != IntPtr.Zero)
            NativeMethods.SetForegroundWindow(hwnd);
        _flyoutWindow.Activate();
    }

    private void OpenSettings()
    {
        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_configService, () => CheckForUpdatesAsync(silent: false), OpenFeedbackAsync);
        _settingsWindow.SettingsSaved += (_, _) => _ = SafeRunAsync(async () =>
        {
            if (_pollTimer != null)
                _pollTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(_configService.Current.PollIntervalSeconds, 5, 300));
            _capsuleWindow.Reposition();
            await _viewModel.RefreshDevicesAsync();
            UpdateVisibilityAndZOrder();
        });
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private static async Task OpenFeedbackAsync()
    {
        string report = await Task.Run(DiagnosticsService.BuildReport);
        System.Windows.Clipboard.SetText(report);

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = DiagnosticsService.BuildFeedbackIssueUrl(),
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            LogService.WriteError("OpenFeedbackBrowser", ex);
        }

        System.Windows.MessageBox.Show(
            "Логи ошибок и диагностика устройств скопированы в буфер обмена (Ctrl+V).\nВ открывшейся странице GitHub просто вставьте их в описание баг-репорта или фидбека.",
            "Фидбек и логи TrayBatteryHUD",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private static void OpenLogsFolder()
    {
        try
        {
            System.IO.Directory.CreateDirectory(LogService.LogDir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = LogService.LogDir,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            LogService.WriteError("OpenLogsFolder", ex);
        }
    }

    private void ReleaseSingleInstanceMutex()
    {
        if (_singleInstanceMutex != null)
        {
            if (_ownsMutex)
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                _ownsMutex = false;
            }
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }
    }

    private async Task CheckForUpdatesAsync(bool silent)
    {
        if (!await _updateCheckLock.WaitAsync(0))
            return;

        try
        {
            var result = await UpdateService.CheckForUpdateAsync();
            if (_isExiting) return;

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
            _viewModel.SetAvailableUpdate(info);

            // В тихом режиме не мешаем всплывающим окном — показываем карточку обновления во Flyout и точку на капсуле
            if (silent)
                return;

            var ans = System.Windows.MessageBox.Show(
                $"Доступна новая версия TrayBatteryHUD {info.LatestVersion} (у вас {UpdateService.CurrentVersion}).\n\nСкачать и установить обновление автоматически?",
                "Доступно обновление",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (ans == MessageBoxResult.Yes)
                await InstallAvailableUpdateAsync();
        }
        finally
        {
            _updateCheckLock.Release();
        }
    }

    private async Task InstallAvailableUpdateAsync()
    {
        var info = _viewModel.AvailableUpdate;
        if (info == null) return;

        var (ok, err) = await UpdateService.DownloadAndInstallAsync(info, ReleaseSingleInstanceMutex);
        if (ok)
        {
            Shutdown();
        }
        else
        {
            System.Windows.MessageBox.Show(
                $"Не удалось скачать или запустить обновление.\nПричина: {err}",
                "Ошибка обновления",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void UpdateVisibilityAndZOrder()
    {
        if (_isExiting) return;

        bool shouldShow = _configService.Current.IsCapsuleVisible;
        if (shouldShow && _configService.Current.HideInFullscreen && FullscreenDetector.IsFullscreenActive(_capsuleWindow))
            shouldShow = false;

        if (shouldShow)
        {
            if (!_capsuleWindow.IsVisible)
                _capsuleWindow.Show();

            if (_configService.Current.DockMode == TrayDockMode.LeftOfTray)
            {
                _capsuleWindow.Reposition();
                bool popupActive = _flyoutWindow?.IsVisible == true
                                || _trayMenu?.Visible == true
                                || FullscreenDetector.IsSystemOverlayForeground();
                if (!popupActive)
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
        if (!_isExiting)
            Dispatcher.InvokeAsync(() => _capsuleWindow.Reposition());
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_isExiting || e.Category != UserPreferenceCategory.General) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (_viewModel.RefreshTheme())
                _capsuleWindow.Reposition();
        });
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (_isExiting || e.Mode != PowerModes.Resume) return;
        _ = Task.Delay(2000).ContinueWith(_ =>
        {
            if (!_isExiting)
                Dispatcher.InvokeAsync(() => SafeRunAsync(async () =>
                {
                    await _viewModel.RefreshDevicesAsync();
                    _capsuleWindow.Reposition();
                }));
        }, TaskScheduler.Default);
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (_isExiting || e.Reason != SessionSwitchReason.SessionUnlock) return;
        Dispatcher.InvokeAsync(() => SafeRunAsync(async () =>
        {
            await _viewModel.RefreshDevicesAsync();
            _capsuleWindow.Reposition();
            UpdateVisibilityAndZOrder();
        }));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _isExiting = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;

        _pollTimer?.Stop();
        _stateTimer?.Stop();

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        _trayMenu?.Dispose();
        _trayMenu = null;
        _trayIconObj?.Dispose();
        _trayIconObj = null;

        ReleaseSingleInstanceMutex();
        _updateCheckLock.Dispose();
        base.OnExit(e);
    }
}
