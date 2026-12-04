using System.Windows;
using System.Windows.Media;
using TrayBatteryHUD.Interop;
using TrayBatteryHUD.Models;

namespace TrayBatteryHUD.Services;

public static class TrayPositionService
{
    private const double MarginDip = 8.0;

    public static void PositionCapsule(Window window, AppConfig config)
    {
        double width = window.ActualWidth > 0 ? window.ActualWidth : 160;
        double height = window.ActualHeight > 0 ? window.ActualHeight : 34;

        if (config.DockMode == TrayDockMode.Custom &&
            config.CustomLeft is double customLeft &&
            config.CustomTop is double customTop &&
            !double.IsNaN(customLeft) &&
            !double.IsNaN(customTop))
        {
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;

            window.Left = Math.Max(vLeft, Math.Min(customLeft, vRight - width));
            window.Top = Math.Max(vTop, Math.Min(customTop, vBottom - height));
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(window);
        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        IntPtr taskbar = NativeMethods.FindWindow("Shell_TrayWnd", null);
        IntPtr trayNotify = taskbar != IntPtr.Zero
            ? NativeMethods.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null)
            : IntPtr.Zero;

        var wa = SystemParameters.WorkArea;

        if (config.DockMode == TrayDockMode.LeftOfTray &&
            taskbar != IntPtr.Zero &&
            NativeMethods.GetWindowRect(taskbar, out var tbRect) &&
            trayNotify != IntPtr.Zero &&
            NativeMethods.GetWindowRect(trayNotify, out var trayRect))
        {
            double trayLeftDip = trayRect.Left / scaleX;
            double tbTopDip = tbRect.Top / scaleY;
            double tbHeightDip = tbRect.Height / scaleY;

            window.Left = Math.Max(wa.Left + 8, Math.Min(trayLeftDip - width - MarginDip, wa.Right - width - MarginDip));
            window.Top = tbTopDip + Math.Max(0, (tbHeightDip - height) / 2.0);
            return;
        }

        // По умолчанию: AboveTray — вплотную над системным треем по правому краю WorkArea
        window.Left = Math.Max(wa.Left + 8, wa.Right - width - MarginDip);
        window.Top = Math.Max(wa.Top + 8, wa.Bottom - height - MarginDip);
    }

    public static void PositionFlyoutAboveCapsule(Window flyout, Window capsule)
    {
        double flyWidth = flyout.ActualWidth > 0 ? flyout.ActualWidth : flyout.Width;
        double flyHeight = flyout.ActualHeight > 0 ? flyout.ActualHeight : 240;
        var wa = SystemParameters.WorkArea;

        double left = capsule.Left + capsule.ActualWidth - flyWidth;
        left = Math.Max(wa.Left + 8, Math.Min(left, wa.Right - flyWidth - 8));

        double top = capsule.Top - flyHeight - 8;
        if (top < wa.Top + 8)
            top = capsule.Top + capsule.ActualHeight + 8;

        flyout.Left = left;
        flyout.Top = top;
    }
}
