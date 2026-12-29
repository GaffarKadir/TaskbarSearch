using System;
using System.Runtime.InteropServices;

namespace TaskbarSearch
{
    /// <summary>
    /// Docks a transparent WPF search bar strictly inside the Windows Taskbar (Shell_TrayWnd)
    /// bounds on both Windows 10 and Windows 11 without breaking WPF layered rendering,
    /// automatically hiding when fullscreen apps are active or when the taskbar auto-hides.
    /// </summary>
    internal sealed class TaskbarHost
    {
        private const int GWL_EXSTYLE = -20;

        private const uint WS_EX_TOOLWINDOW = 0x00000080;
        private const uint WS_EX_APPWINDOW = 0x00040000;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_HIDEWINDOW = 0x0080;
        private const uint SWP_NOOWNERZORDER = 0x0200;

        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int WM_DPICHANGED = 0x02E0;
        public const int MA_ACTIVATE = 1;

        private const int QUNS_BUSY = 2;
        private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;

        public uint TaskbarCreatedMessage { get; }

        private IntPtr _taskbarHwnd = IntPtr.Zero;
        private int _lastX = int.MinValue;
        private int _lastY = int.MinValue;
        private int _lastWidth = int.MinValue;
        private int _lastHeight = int.MinValue;
        private bool _temporarilyHidden = false;

        public TaskbarHost()
        {
            TaskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetFocus(IntPtr hWnd);

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);

        private static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex)
        {
            return IntPtr.Size == 8
                ? GetWindowLongPtr64(hWnd, nIndex)
                : new IntPtr(GetWindowLong32(hWnd, nIndex));
        }

        private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            return IntPtr.Size == 8
                ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong)
                : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
        }

        private static bool IsFullscreenAppActive()
        {
            try
            {
                if (SHQueryUserNotificationState(out int state) == 0)
                {
                    return state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_BUSY;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// Configures the window as a top-level tool window (hidden from Alt-Tab and taskbar buttons)
        /// and binds it to the current Shell_TrayWnd taskbar geometry.
        /// </summary>
        public bool Attach(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return false;

            IntPtr taskbarHwnd = FindWindow("Shell_TrayWnd", null);
            if (taskbarHwnd == IntPtr.Zero)
                return false;

            long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            exStyle &= ~(long)WS_EX_APPWINDOW;
            exStyle |= (long)WS_EX_TOOLWINDOW;
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));

            _taskbarHwnd = taskbarHwnd;
            _lastX = int.MinValue;
            _lastY = int.MinValue;
            _lastWidth = int.MinValue;
            _lastHeight = int.MinValue;
            _temporarilyHidden = false;

            return true;
        }

        /// <summary>
        /// Synchronizes the search bar's screen position and size strictly inside Shell_TrayWnd,
        /// immediately to the left of TrayNotifyWnd, and keeps it above the Windows 10/11 taskbar.
        /// </summary>
        public bool UpdatePosition(IntPtr hwnd, double dpiScaleX, double dpiScaleY, bool force, out double widthDip, out double heightDip)
        {
            widthDip = 0;
            heightDip = 0;

            if (hwnd == IntPtr.Zero)
                return false;

            if (dpiScaleX <= 0) dpiScaleX = 1.0;
            if (dpiScaleY <= 0) dpiScaleY = 1.0;

            if (_taskbarHwnd == IntPtr.Zero || !IsWindow(_taskbarHwnd))
            {
                if (!Attach(hwnd))
                    return false;
                force = true;
            }

            if (!GetWindowRect(_taskbarHwnd, out RECT trayRect))
                return false;

            int taskbarWidth = trayRect.Right - trayRect.Left;
            int taskbarHeight = trayRect.Bottom - trayRect.Top;
            if (taskbarWidth <= 0 || taskbarHeight <= 0)
                return false;

            // Hide cleanly when a fullscreen app is active or the taskbar itself is hidden
            bool shouldHide = !IsWindowVisible(_taskbarHwnd) || IsFullscreenAppActive();
            if (shouldHide)
            {
                if (!_temporarilyHidden)
                {
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_HIDEWINDOW);
                    _temporarilyHidden = true;
                }
                return false;
            }

            if (_temporarilyHidden)
            {
                _temporarilyHidden = false;
                force = true;
            }

            IntPtr notifyHwnd = FindWindowEx(_taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
            RECT notifyRect = default(RECT);
            bool hasNotify = notifyHwnd != IntPtr.Zero && GetWindowRect(notifyHwnd, out notifyRect);

            int screenX;
            int screenY;
            int widthPx;
            int heightPx;

            bool isHorizontal = taskbarWidth >= taskbarHeight;
            if (isHorizontal)
            {
                int verticalMarginPx = Math.Max(4, (int)Math.Round(8 * dpiScaleY));
                heightPx = Math.Max((int)Math.Round(26 * dpiScaleY), taskbarHeight - verticalMarginPx);
                if (heightPx > taskbarHeight - 2)
                    heightPx = Math.Max(20, taskbarHeight - 2);

                screenY = trayRect.Top + (taskbarHeight - heightPx) / 2;

                int gapPx = (int)Math.Round(8 * dpiScaleX);
                int desiredWidthPx = (int)Math.Round(290 * dpiScaleX);
                int minWidthPx = (int)Math.Round(150 * dpiScaleX);
                int leftSafeLimit = trayRect.Left + (int)Math.Round(80 * dpiScaleX);

                int rightLimit = (hasNotify && notifyRect.Left > trayRect.Left && notifyRect.Left < trayRect.Right)
                    ? notifyRect.Left - gapPx
                    : trayRect.Right - gapPx;

                int availableWidthPx = Math.Max(minWidthPx, rightLimit - leftSafeLimit);
                widthPx = Math.Min(desiredWidthPx, availableWidthPx);
                screenX = Math.Max(trayRect.Left + 4, rightLimit - widthPx);
            }
            else
            {
                int horizontalMarginPx = Math.Max(2, (int)Math.Round(4 * dpiScaleX));
                widthPx = Math.Max(40, taskbarWidth - horizontalMarginPx);
                heightPx = (int)Math.Round(34 * dpiScaleY);
                screenX = trayRect.Left + (taskbarWidth - widthPx) / 2;

                int gapPx = (int)Math.Round(8 * dpiScaleY);
                int bottomLimit = (hasNotify && notifyRect.Top > trayRect.Top && notifyRect.Top < trayRect.Bottom)
                    ? notifyRect.Top - gapPx
                    : trayRect.Bottom - gapPx;

                screenY = Math.Max(trayRect.Top + 4, bottomLimit - heightPx);
            }

            widthDip = widthPx / dpiScaleX;
            heightDip = heightPx / dpiScaleY;

            bool boundsChanged = screenX != _lastX || screenY != _lastY || widthPx != _lastWidth || heightPx != _lastHeight;
            if (force || boundsChanged)
            {
                uint flags = SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW;
                if (force)
                    flags |= SWP_FRAMECHANGED;

                SetWindowPos(hwnd, HWND_TOPMOST, screenX, screenY, widthPx, heightPx, flags);

                _lastX = screenX;
                _lastY = screenY;
                _lastWidth = widthPx;
                _lastHeight = heightPx;
                return true;
            }

            // Re-assert HWND_TOPMOST lightly so clicking the Windows 11 taskbar never buries the search bar
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            return false;
        }

        /// <summary>
        /// Activates and focuses the search bar window for immediate typing.
        /// </summary>
        public void FocusEmbeddedWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return;

            SetForegroundWindow(hwnd);
            SetFocus(hwnd);
        }
    }
}
