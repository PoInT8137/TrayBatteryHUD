using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using TrayBatteryHUD.Interop;
using TrayBatteryHUD.Models;
using TrayBatteryHUD.Services;
using TrayBatteryHUD.ViewModels;

namespace TrayBatteryHUD.Views;

public partial class CapsuleWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ConfigService _configService;
    private HwndSource? _hwndSource;
    private uint _taskbarCreatedMsg;
    private System.Windows.Point _dragStart;
    private bool _isDragging;
    private bool _didMove;
    private CancellationTokenSource? _deviceChangeCts;

    public event EventHandler? CapsuleClicked;

    public CapsuleWindow(MainViewModel viewModel, ConfigService configService)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _configService = configService;
        DataContext = _viewModel;

        SizeChanged += (_, _) => Reposition();
        LostMouseCapture += (_, _) => _isDragging = false;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        IntPtr exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        long newStyle = exStyle.ToInt64() | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(newStyle));

        _taskbarCreatedMsg = NativeMethods.RegisterWindowMessage("TaskbarCreated");
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);
    }

    protected override void OnClosed(EventArgs e)
    {
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
        _deviceChangeCts?.Cancel();
        _deviceChangeCts?.Dispose();
        _deviceChangeCts = null;
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_DEVICECHANGE)
        {
            _deviceChangeCts?.Cancel();
            _deviceChangeCts?.Dispose();
            _deviceChangeCts = new CancellationTokenSource();
            var token = _deviceChangeCts.Token;

            _ = Task.Delay(900, token).ContinueWith(t =>
            {
                if (!t.IsCanceled)
                    Dispatcher.InvokeAsync(async () =>
                    {
                        try { await _viewModel.RefreshDevicesAsync(); }
                        catch (Exception ex) { LogService.Write($"WM_DEVICECHANGE refresh error: {ex.Message}"); }
                    });
            }, TaskScheduler.Default);
        }
        else if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
        {
            Dispatcher.InvokeAsync(() =>
            {
                Reposition();
                EnsureTopMostIfNeeded();
            });
        }

        return IntPtr.Zero;
    }

    public void Reposition()
    {
        TrayPositionService.PositionCapsule(this, _configService.Current);
    }

    public void EnsureTopMostIfNeeded()
    {
        if (!IsVisible) return;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(
                hwnd,
                NativeMethods.HWND_TOPMOST,
                0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = PointToScreen(e.GetPosition(this));
        _isDragging = true;
        _didMove = false;
        CaptureMouse();
    }

    private void Root_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging || e.LeftButton != MouseButtonState.Pressed) return;
        if (_configService.Current.DockMode != TrayDockMode.Custom) return;

        var current = PointToScreen(e.GetPosition(this));
        double dx = current.X - _dragStart.X;
        double dy = current.Y - _dragStart.Y;

        if (!_didMove && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
            _didMove = true;

        if (_didMove)
        {
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            Left += dx / (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0);
            Top += dy / (dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);
            _dragStart = current;
        }
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        ReleaseMouseCapture();

        if (_didMove && _configService.Current.DockMode == TrayDockMode.Custom)
        {
            _configService.Current.CustomLeft = Left;
            _configService.Current.CustomTop = Top;
            _configService.Save();
        }
        else if (!_didMove)
        {
            CapsuleClicked?.Invoke(this, EventArgs.Empty);
        }
    }
}
