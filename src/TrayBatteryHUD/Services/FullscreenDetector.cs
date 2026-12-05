using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using TrayBatteryHUD.Interop;

namespace TrayBatteryHUD.Services;

public static class FullscreenDetector
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow",
        "XamlExplorerHostIslandWindow",
        "NotifyIconOverflowWindow",
        "#32768"
    };

    public static bool IsSystemOverlayForeground()
    {
        try
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            var cls = new StringBuilder(128);
            if (NativeMethods.GetClassName(fg, cls, cls.Capacity) > 0)
            {
                string name = cls.ToString();
                return name.Equals("Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("XamlExplorerHostIslandWindow", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("NotifyIconOverflowWindow", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("#32768", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { }
        return false;
    }

    public static bool IsFullscreenActive(Window? capsuleWindow = null)
    {
        try
        {
            if (NativeMethods.SHQueryUserNotificationState(out var state) == 0 &&
                (state == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN ||
                 state == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE))
            {
                return true;
            }

            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;

            var cls = new StringBuilder(128);
            if (NativeMethods.GetClassName(fg, cls, cls.Capacity) > 0 &&
                ShellClasses.Contains(cls.ToString()))
            {
                return false;
            }

            IntPtr fgMon = NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (fgMon == IntPtr.Zero) return false;

            // Проверяем, что полноэкранное окно находится на том же мониторе, что и наша капсула
            if (capsuleWindow != null)
            {
                IntPtr capHwnd = new WindowInteropHelper(capsuleWindow).Handle;
                if (capHwnd != IntPtr.Zero)
                {
                    IntPtr capMon = NativeMethods.MonitorFromWindow(capHwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
                    if (capMon != IntPtr.Zero && capMon != fgMon)
                        return false;
                }
            }

            // Используем DWMWA_EXTENDED_FRAME_BOUNDS, чтобы не учитывать невидимые 7px рамки Windows 11
            NativeMethods.RECT winRect;
            if (NativeMethods.DwmGetWindowAttribute(fg, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out winRect, Marshal.SizeOf<NativeMethods.RECT>()) != 0)
            {
                if (!NativeMethods.GetWindowRect(fg, out winRect))
                    return false;
            }

            var mi = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
            if (!NativeMethods.GetMonitorInfo(fgMon, ref mi))
                return false;

            bool coversFullMonitor =
                winRect.Left <= mi.rcMonitor.Left &&
                winRect.Top <= mi.rcMonitor.Top &&
                winRect.Right >= mi.rcMonitor.Right &&
                winRect.Bottom >= mi.rcMonitor.Bottom;

            if (!coversFullMonitor)
                return false;

            // Если включено автоскрытие панели задач, обычное максимизированное окно с заголовком (WS_CAPTION) не считается игрой
            if (TrayPositionService.IsTaskbarAutoHide())
            {
                long style = NativeMethods.GetWindowLongPtr(fg, NativeMethods.GWL_STYLE).ToInt64();
                bool hasCaption = (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
                if (hasCaption)
                    return false;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
