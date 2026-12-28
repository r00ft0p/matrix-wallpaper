using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MatrixWallpaper
{
    public static class DesktopHost
    {
        private const uint SMTO_NORMAL = 0x0000;
        private const int SW_SHOW = 5;
        private const int SW_SHOWNA = 8;
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const uint WS_CHILD = 0x40000000;
        private const uint WS_POPUP = 0x80000000;
        private const uint WS_VISIBLE = 0x10000000;
        private const uint WS_CLIPSIBLINGS = 0x04000000;
        private const uint WS_EX_TOOLWINDOW = 0x00000080;
        private const uint WS_EX_NOACTIVATE = 0x08000000;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SPI_SETDESKWALLPAPER = 0x0014;
        private const uint SPIF_SENDCHANGE = 0x0002;
        private const int DWMWA_CLOAKED = 14;
        private const int MONITOR_DEFAULTTONEAREST = 2;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll")]
        public static extern IntPtr GetParent(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, int dwFlags);

        [DllImport("user32.dll")]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

        [DllImport("user32.dll")]
        public static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        public static void EnablePerMonitorDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = (IntPtr)(-4)
                if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
        }

        private static long GetWindowLongAuto(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8)
                return GetWindowLongPtr64(hWnd, nIndex).ToInt64();
            return GetWindowLong32(hWnd, nIndex);
        }

        private static void SetWindowLongAuto(IntPtr hWnd, int nIndex, long value)
        {
            if (IntPtr.Size == 8)
                SetWindowLongPtr64(hWnd, nIndex, new IntPtr(value));
            else
                SetWindowLong32(hWnd, nIndex, (int)value);
        }

        public static IntPtr GetWallpaperWorkerW(out bool isRaisedDesktop, out IntPtr defViewOut)
        {
            isRaisedDesktop = false;
            defViewOut = IntPtr.Zero;

            IntPtr progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero)
                return IntPtr.Zero;

            IntPtr result;
            // Send 0x052C to Progman to spawn the WorkerW behind desktop icons
            SendMessageTimeout(progman, 0x052C, new IntPtr(0x0D), new IntPtr(0x01), SMTO_NORMAL, 1000, out result);

            IntPtr workerW = FindWorkerWBehindDefView(progman, out isRaisedDesktop, out defViewOut);
            if (workerW == IntPtr.Zero)
            {
                // Fallback for older builds expecting wParam=0, lParam=0
                SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, SMTO_NORMAL, 1000, out result);
                workerW = FindWorkerWBehindDefView(progman, out isRaisedDesktop, out defViewOut);
            }

            return workerW;
        }

        private static IntPtr FindWorkerWBehindDefView(IntPtr progman, out bool isRaisedDesktop, out IntPtr defViewOut)
        {
            isRaisedDesktop = false;
            defViewOut = IntPtr.Zero;

            // 1) Classic Windows 10 / Windows 11 23H2 layout:
            //    Top-level WorkerW hosts SHELLDLL_DefView; the next WorkerW sibling behind it is the wallpaper surface.
            IntPtr foundWorkerW = IntPtr.Zero;
            IntPtr foundDefView = IntPtr.Zero;
            EnumWindows(delegate(IntPtr topHandle, IntPtr lParam)
            {
                IntPtr shellDefView = FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (shellDefView != IntPtr.Zero)
                {
                    foundDefView = shellDefView;
                    foundWorkerW = FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            if (foundWorkerW != IntPtr.Zero)
            {
                defViewOut = foundDefView;
                return foundWorkerW;
            }

            // 2) Windows 11 24H2+ raised desktop layout:
            //    SHELLDLL_DefView remains a child of Progman, and a child WorkerW sits behind it inside Progman.
            IntPtr progmanDefView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (progmanDefView != IntPtr.Zero)
            {
                IntPtr childWorker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
                if (childWorker != IntPtr.Zero)
                {
                    isRaisedDesktop = true;
                    defViewOut = progmanDefView;
                    return childWorker;
                }
            }

            return IntPtr.Zero;
        }

        public static IntPtr AttachToDesktop(IntPtr formHandle, Rectangle virtualScreen)
        {
            bool isRaised;
            IntPtr defView;
            IntPtr workerW = GetWallpaperWorkerW(out isRaised, out defView);
            if (workerW == IntPtr.Zero)
                return IntPtr.Zero;

            // Make sure target WorkerW is visible
            ShowWindow(workerW, SW_SHOW);

            // Parent directly to the wallpaper WorkerW behind desktop icons
            SetParent(formHandle, workerW);

            // Ensure no taskbar / Alt-Tab presence and clean child clipping
            long style = GetWindowLongAuto(formHandle, GWL_STYLE);
            style = (style & ~(long)WS_POPUP) | (long)WS_CHILD | (long)WS_VISIBLE | (long)WS_CLIPSIBLINGS;
            SetWindowLongAuto(formHandle, GWL_STYLE, style);

            long exStyle = GetWindowLongAuto(formHandle, GWL_EXSTYLE);
            exStyle |= (long)(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            SetWindowLongAuto(formHandle, GWL_EXSTYLE, exStyle);

            // Map virtual screen top-left to parent client coordinates
            POINT origin = new POINT { X = virtualScreen.Left, Y = virtualScreen.Top };
            ScreenToClient(workerW, ref origin);

            SetWindowPos(
                formHandle,
                IntPtr.Zero,
                origin.X,
                origin.Y,
                virtualScreen.Width,
                virtualScreen.Height,
                SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED | SWP_SHOWWINDOW);

            ShowWindow(formHandle, SW_SHOWNA);
            return workerW;
        }

        public static void DetachAndRestoreWallpaper(IntPtr formHandle, IntPtr workerW)
        {
            try
            {
                if (formHandle != IntPtr.Zero)
                {
                    SetParent(formHandle, IntPtr.Zero);
                }

                if (workerW != IntPtr.Zero)
                {
                    InvalidateRect(workerW, IntPtr.Zero, true);
                }

                // Restore Windows static wallpaper cleanly so no frozen frame remains
                string wallpaperPath = null;
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                {
                    if (key != null)
                    {
                        wallpaperPath = key.GetValue("WallPaper") as string;
                    }
                }

                if (!string.IsNullOrEmpty(wallpaperPath))
                {
                    SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, wallpaperPath, SPIF_SENDCHANGE);
                }
            }
            catch
            {
                // Best-effort restore
            }
        }

        public static bool IsFullscreenAppActive(IntPtr ownHandle)
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == ownHandle)
                return false;

            if (!IsWindowVisible(fg) || IsIconic(fg))
                return false;

            // Ignore desktop shell windows
            var sb = new StringBuilder(128);
            GetClassName(fg, sb, sb.Capacity);
            string cls = sb.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                cls == "Shell_SecondaryTrayWnd" || cls == "Windows.UI.Core.CoreWindow")
                return false;

            // Ignore DWM-cloaked UWP background windows
            int cloaked = 0;
            if (DwmGetWindowAttribute(fg, DWMWA_CLOAKED, out cloaked, Marshal.SizeOf(typeof(int))) == 0 && cloaked != 0)
                return false;

            RECT winRect;
            if (!GetWindowRect(fg, out winRect))
                return false;

            IntPtr monitor = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
                return false;

            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfo(monitor, ref mi))
                return false;

            // True fullscreen check: covers full monitor rect (including taskbar area)
            int monW = mi.rcMonitor.Right - mi.rcMonitor.Left;
            int monH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
            int winW = winRect.Right - winRect.Left;
            int winH = winRect.Bottom - winRect.Top;

            return (winRect.Left <= mi.rcMonitor.Left + 2 &&
                    winRect.Top <= mi.rcMonitor.Top + 2 &&
                    winW >= monW - 4 &&
                    winH >= monH - 4);
        }

        public static bool IsDesktopForeground()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return true;
            var sb = new StringBuilder(128);
            GetClassName(fg, sb, sb.Capacity);
            string cls = sb.ToString();
            return cls == "Progman" || cls == "WorkerW";
        }

        public static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (key == null) return false;
                    object val = key.GetValue("MatrixWallpaper");
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetStartupEnabled(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string exePath = Application.ExecutablePath;
                        key.SetValue("MatrixWallpaper", "\"" + exePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue("MatrixWallpaper", false);
                    }
                }
            }
            catch
            {
                // Ignore registry failures
            }
        }
    }
}
