using TrayBatteryHUD.Interop;

namespace TrayBatteryHUD.Services;

public static class FullscreenDetector
{
    public static bool IsFullscreenActive()
    {
        try
        {
            if (NativeMethods.SHQueryUserNotificationState(out var state) == 0)
            {
                return state == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN ||
                       state == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE;
            }
        }
        catch
        {
            // Fallback
        }

        return false;
    }
}
