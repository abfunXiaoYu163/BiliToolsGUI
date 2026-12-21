using System.Runtime.InteropServices;

namespace BiliToolsGUI.Transcribe.Common;

/// <summary>
/// 自绘标题栏窗口的 WM_GETMINMAXINFO 处理：最大化时贴合当前显示器工作区，
/// 并显式按 DPI 写入最小跟踪尺寸。
/// </summary>
public static class WindowBoundsHelper
{
    public const int WM_GETMINMAXINFO = 0x0024;

    public static void Apply(IntPtr hwnd, IntPtr lParam, double minWidth, double minHeight)
    {
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero)
        {
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                RECT work = info.rcWork;
                RECT mon = info.rcMonitor;
                mmi.ptMaxPosition.X = work.Left - mon.Left;
                mmi.ptMaxPosition.Y = work.Top - mon.Top;
                mmi.ptMaxSize.X = work.Right - work.Left;
                mmi.ptMaxSize.Y = work.Bottom - work.Top;
            }
        }

        double scale = GetDpiForWindow(hwnd) / 96.0;
        if (!double.IsNaN(minWidth) && minWidth > 0)
        {
            mmi.ptMinTrackSize.X = (int)Math.Ceiling(minWidth * scale);
        }
        if (!double.IsNaN(minHeight) && minHeight > 0)
        {
            mmi.ptMinTrackSize.Y = (int)Math.Ceiling(minHeight * scale);
        }
        Marshal.StructureToPtr(mmi, lParam, true);
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }
}
