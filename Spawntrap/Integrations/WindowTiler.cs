using System.Runtime.InteropServices;

namespace Spawntrap.Integrations
{
    public static class WindowTiler
    {
        private const string LOG_IDENT = "WindowTiler";

        public const string HotkeyText = "Ctrl+Alt+T";
        private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;
        private const uint VK_T = 0x54;
        private const int WM_HOTKEY = 0x312;

        private const int SW_RESTORE = 9;
        private const uint GW_OWNER = 4;
        private const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;
        private const uint MONITOR_DEFAULTTOPRIMARY = 1;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT rect, int size);

        private static string _processName = App.RobloxPlayerAppName;

        public static void UseProcess(string name) => _processName = name;

        public static List<IntPtr> FindWindows(bool includeMinimized)
        {
            var pids = new Dictionary<uint, DateTime>();
            foreach (var p in Process.GetProcessesByName(_processName))
            {
                try { pids[(uint)p.Id] = p.StartTime; } catch { pids[(uint)p.Id] = DateTime.MaxValue; }
                p.Dispose();
            }

            var found = new List<(IntPtr Hwnd, DateTime Started)>();
            if (pids.Count == 0)
                return new();

            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (!pids.TryGetValue(pid, out var started))
                    return true;
                if (!IsWindowVisible(hwnd) || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero || GetWindowTextLength(hwnd) == 0)
                    return true;
                if (!includeMinimized && IsIconic(hwnd))
                    return true;

                found.Add((hwnd, started));
                return true;
            }, IntPtr.Zero);

            return found.OrderBy(w => w.Started).ThenBy(w => w.Hwnd.ToInt64()).Select(w => w.Hwnd).ToList();
        }

        public static int PickRows(int count, int width, int height)
        {
            int bestRows = 1;
            double bestScore = -1;

            for (int rows = 1; rows <= count; rows++)
            {
                int cols = (int)Math.Ceiling(count / (double)rows);
                if ((rows - 1) * cols >= count)
                    continue;

                double w = width / (double)cols, h = height / (double)rows;
                double fitW = Math.Min(w, h * 16 / 9), fitH = Math.Min(h, w * 9 / 16);
                double score = fitW * fitH;

                if (score > bestScore + 1)
                {
                    bestScore = score;
                    bestRows = rows;
                }
            }

            return bestRows;
        }

        public static void Tile(List<IntPtr> windows)
        {
            if (windows.Count == 0)
                return;

            SetProcessDpiAwarenessContext(new IntPtr(-4));

            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            GetMonitorInfo(MonitorFromWindow(windows[0], MONITOR_DEFAULTTOPRIMARY), ref info);
            RECT area = info.rcWork;
            int width = area.Right - area.Left, height = area.Bottom - area.Top;

            int rows = PickRows(windows.Count, width, height);
            int cols = (int)Math.Ceiling(windows.Count / (double)rows);

            for (int i = 0; i < windows.Count; i++)
            {
                int row = i / cols;
                int inRow = Math.Min(cols, windows.Count - row * cols);
                int col = i % cols;

                int x = area.Left + width * col / inRow;
                int y = area.Top + height * row / rows;
                int w = area.Left + width * (col + 1) / inRow - x;
                int h = area.Top + height * (row + 1) / rows - y;

                Place(windows[i], x, y, w, h);
            }

            App.Logger.WriteLine(LOG_IDENT, $"Tiled {windows.Count} window(s) as {rows} row(s) x {cols} on {width}x{height}");
        }

        private static void Place(IntPtr hwnd, int x, int y, int w, int h)
        {
            if (IsIconic(hwnd) || IsZoomed(hwnd))
                ShowWindow(hwnd, SW_RESTORE);

            int left = 0, top = 0, right = 0, bottom = 0;
            if (GetWindowRect(hwnd, out var outer)
                && DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var visible, Marshal.SizeOf<RECT>()) == 0)
            {
                left = visible.Left - outer.Left;
                top = visible.Top - outer.Top;
                right = outer.Right - visible.Right;
                bottom = outer.Bottom - visible.Bottom;
            }

            SetWindowPos(hwnd, IntPtr.Zero, x - left, y - top, w + left + right, h + top + bottom,
                SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }

        public static void TileAll() => Tile(FindWindows(includeMinimized: true));

        public static void Run(bool auto, CancellationToken stop)
        {
            var hotkeyThread = new Thread(() => HotkeyLoop(stop)) { IsBackground = true, Name = "TileHotkey" };
            hotkeyThread.Start();

            if (!auto)
            {
                stop.WaitHandle.WaitOne();
                return;
            }

            var last = new List<IntPtr>();
            List<IntPtr>? pending = null;
            int stableFor = 0;

            while (!stop.WaitHandle.WaitOne(1000))
            {
                var now = FindWindows(includeMinimized: false);

                if (now.SequenceEqual(last))
                {
                    pending = null;
                    continue;
                }

                if (pending is null || !now.SequenceEqual(pending))
                {
                    pending = now;
                    stableFor = 0;
                    continue;
                }

                if (++stableFor < 2)
                    continue;

                if (now.Count >= 2)
                    Tile(now);

                last = now;
                pending = null;
            }
        }

        private static void HotkeyLoop(CancellationToken stop)
        {
            const int id = 1;

            if (!RegisterHotKey(IntPtr.Zero, id, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_T))
            {
                App.Logger.WriteLine(LOG_IDENT, $"Couldn't register {HotkeyText} (another app has it)");
                return;
            }

            uint threadId = GetCurrentThreadId();
            using var _ = stop.Register(() => PostThreadMessage(threadId, 0x12 , IntPtr.Zero, IntPtr.Zero));

            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == WM_HOTKEY)
                {
                    try { TileAll(); }
                    catch (Exception ex) { App.Logger.WriteException(LOG_IDENT, ex); }
                }
            }

            UnregisterHotKey(IntPtr.Zero, id);
        }
    }
}
