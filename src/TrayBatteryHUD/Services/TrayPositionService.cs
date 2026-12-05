using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using TrayBatteryHUD.Interop;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Services;

public static class TrayPositionService
{
    private const double MarginDip = 8.0;

    public static bool IsTaskbarAutoHide()
    {
        try
        {
            var abd = new NativeMethods.APPBARDATA { cbSize = Marshal.SizeOf<NativeMethods.APPBARDATA>() };
            IntPtr state = NativeMethods.SHAppBarMessage(NativeMethods.ABM_GETSTATE, ref abd);
            return (state.ToInt64() & NativeMethods.ABS_AUTOHIDE) != 0;
        }
        catch
        {
            return false;
        }
    }

    public static void PositionCapsule(Window window, AppConfig config)
    {
        double width = window.ActualWidth > 0 ? window.ActualWidth : 160;
        double height = window.ActualHeight > 0 ? window.ActualHeight : 32;

        if (config.DockMode == TrayDockMode.Custom &&
            config.CustomLeft is double customLeft &&
            config.CustomTop is double customTop &&
            double.IsFinite(customLeft) &&
            double.IsFinite(customTop))
        {
            var dpiWin = VisualTreeHelper.GetDpi(window);
            double sx = dpiWin.DpiScaleX > 0 ? dpiWin.DpiScaleX : 1.0;
            double sy = dpiWin.DpiScaleY > 0 ? dpiWin.DpiScaleY : 1.0;

            var pt = new NativeMethods.POINT { X = (int)(customLeft * sx), Y = (int)(customTop * sy) };
            IntPtr mon = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (mon != IntPtr.Zero && TryGetMonitorRectDip(mon, out var monRectDip, out _))
            {
                window.Left = Math.Max(monRectDip.Left, Math.Min(customLeft, monRectDip.Right - width));
                window.Top = Math.Max(monRectDip.Top, Math.Min(customTop, monRectDip.Bottom - height));
                return;
            }

            window.Left = customLeft;
            window.Top = customTop;
            return;
        }

        IntPtr taskbar = NativeMethods.FindWindow("Shell_TrayWnd", null);
        IntPtr trayNotify = taskbar != IntPtr.Zero
            ? NativeMethods.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null)
            : IntPtr.Zero;

        bool isHorizontalTaskbar = true;
        if (taskbar != IntPtr.Zero)
        {
            var abd = new NativeMethods.APPBARDATA
            {
                cbSize = Marshal.SizeOf<NativeMethods.APPBARDATA>(),
                hWnd = taskbar
            };
            if (NativeMethods.SHAppBarMessage(NativeMethods.ABM_GETTASKBARPOS, ref abd) != IntPtr.Zero)
            {
                isHorizontalTaskbar = abd.uEdge == NativeMethods.ABE_BOTTOM || abd.uEdge == NativeMethods.ABE_TOP;
            }
        }

        if (config.DockMode == TrayDockMode.LeftOfTray &&
            isHorizontalTaskbar &&
            !IsTaskbarAutoHide() &&
            taskbar != IntPtr.Zero &&
            NativeMethods.GetWindowRect(taskbar, out var tbRect) &&
            trayNotify != IntPtr.Zero &&
            NativeMethods.GetWindowRect(trayNotify, out var trayRect))
        {
            IntPtr tbMon = NativeMethods.MonitorFromWindow(taskbar, NativeMethods.MONITOR_DEFAULTTONEAREST);
            GetMonitorScale(tbMon, window, out double scaleX, out double scaleY);

            double trayLeftDip = trayRect.Left / scaleX;
            double tbTopDip = tbRect.Top / scaleY;
            double tbHeightDip = tbRect.Height / scaleY;

            var wa = SystemParameters.WorkArea;
            window.Left = Math.Max(wa.Left + 8, Math.Min(trayLeftDip - width - MarginDip, wa.Right - width - MarginDip));
            window.Top = tbTopDip + Math.Max(0, (tbHeightDip - height) / 2.0);
            return;
        }

        // AboveTray (или fallback при автоскрытии/вертикальной панели задач)
        var workArea = SystemParameters.WorkArea;
        window.Left = Math.Max(workArea.Left + 8, workArea.Right - width - MarginDip);
        window.Top = Math.Max(workArea.Top + 8, workArea.Bottom - height - MarginDip);
    }

    public static void PositionFlyoutAboveCapsule(Window flyout, Window capsule)
    {
        double flyWidth = flyout.ActualWidth > 0 ? flyout.ActualWidth : flyout.Width;
        double flyHeight = flyout.ActualHeight > 0 ? flyout.ActualHeight : 260;

        Rect workDip = SystemParameters.WorkArea;
        IntPtr capHwnd = new WindowInteropHelper(capsule).Handle;
        if (capHwnd != IntPtr.Zero)
        {
            IntPtr mon = NativeMethods.MonitorFromWindow(capHwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (mon != IntPtr.Zero && TryGetMonitorRectDip(mon, out _, out var monWorkDip))
                workDip = monWorkDip;
        }

        double left = capsule.Left + capsule.ActualWidth - flyWidth + 12;
        left = Math.Max(workDip.Left + 4, Math.Min(left, workDip.Right - flyWidth - 4));

        double top = capsule.Top - flyHeight + 4;
        if (top < workDip.Top + 4)
            top = Math.Min(workDip.Bottom - flyHeight - 4, capsule.Top + capsule.ActualHeight + 4);

        top = Math.Max(workDip.Top + 4, Math.Min(top, workDip.Bottom - flyHeight - 4));

        flyout.Left = left;
        flyout.Top = top;
    }

    private static void GetMonitorScale(IntPtr monitor, Window fallbackWindow, out double scaleX, out double scaleY)
    {
        if (monitor != IntPtr.Zero && NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY) == 0 && dpiX > 0 && dpiY > 0)
        {
            scaleX = dpiX / 96.0;
            scaleY = dpiY / 96.0;
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(fallbackWindow);
        scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
    }

    private static bool TryGetMonitorRectDip(IntPtr monitor, out Rect monitorDip, out Rect workDip)
    {
        monitorDip = Rect.Empty;
        workDip = Rect.Empty;

        var mi = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref mi))
            return false;

        double sx = 1.0, sy = 1.0;
        if (NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY) == 0 && dpiX > 0 && dpiY > 0)
        {
            sx = dpiX / 96.0;
            sy = dpiY / 96.0;
        }

        monitorDip = new Rect(
            mi.rcMonitor.Left / sx,
            mi.rcMonitor.Top / sy,
            mi.rcMonitor.Width / sx,
            mi.rcMonitor.Height / sy);

        workDip = new Rect(
            mi.rcWork.Left / sx,
            mi.rcWork.Top / sy,
            mi.rcWork.Width / sx,
            mi.rcWork.Height / sy);

        return true;
    }
}
