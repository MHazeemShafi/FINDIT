using System.Runtime.InteropServices;
using System.Windows;

namespace FindIt.Windows;

public static class MonitorPositioner
{
    public static void PositionOnActiveMonitor(Window window, IntPtr ownHwnd)
    {
        var fg = NativeMethods.GetForegroundWindow();
        IntPtr hMonitor = fg != IntPtr.Zero && fg != ownHwnd
            ? NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONEAREST)
            : IntPtr.Zero;

        if (hMonitor == IntPtr.Zero && NativeMethods.GetCursorPos(out var pt))
        {
            hMonitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
        }

        var mi = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (hMonitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(hMonitor, ref mi))
        {
            return;
        }

        double scaleX = 1.0, scaleY = 1.0;
        if (NativeMethods.GetDpiForMonitor(hMonitor, 0, out uint dpiX, out uint dpiY) == 0)
        {
            scaleX = dpiX / 96.0;
            scaleY = dpiY / 96.0;
        }

        double workLeft = mi.rcWork.Left / scaleX;
        double workTop = mi.rcWork.Top / scaleY;
        double workWidth = (mi.rcWork.Right - mi.rcWork.Left) / scaleX;
        double workHeight = (mi.rcWork.Bottom - mi.rcWork.Top) / scaleY;

        window.Left = Math.Max(workLeft + 24.0, workLeft + (workWidth - window.Width) / 2.0);
        window.Top = Math.Min(
            workTop + Math.Min(140.0, workHeight * 0.16),
            workTop + workHeight - window.Height - 24.0);
    }

    public static void ActivateWindow(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(hwnd);
        }
    }
}
