namespace Spawntrap.Integrations
{
    public static class MultiInstance
    {
        public const string RobloxMutexName = "ROBLOX_singletonMutex";

        private const string HolderLockName = "MultiInstanceHolder";

        public static bool IsHolderRunning => Utilities.DoesMutexExist("Spawntrap-" + HolderLockName);

        public static bool IsRobloxRunning => Process.GetProcessesByName(App.RobloxPlayerAppName).Any();

        private const int ProcessCommandLineInformation = 60;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [System.Runtime.InteropServices.DllImport("ntdll.dll")]
        private static extern int NtQueryInformationProcess(IntPtr process, int infoClass, IntPtr info, int size, out int returned);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        private static readonly Dictionary<int, bool> _isTray = new();

        private static bool IsTrayCopy(int pid)
        {
            lock (_isTray)
            {
                if (_isTray.TryGetValue(pid, out bool cached))
                    return cached;

                bool tray = CommandLine(pid)?.Contains("--launch-to-tray", StringComparison.OrdinalIgnoreCase) ?? false;
                _isTray[pid] = tray;
                return tray;
            }
        }

        public static bool IsBackgroundHelper(int pid)
        {
            string? cmd = CommandLine(pid);
            return cmd is not null && (cmd.Contains("-multiinstance") || cmd.Contains("-watcher"));
        }

        private static string? CommandLine(int pid)
        {
            IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (handle == IntPtr.Zero)
                return null;

            const int size = 0x10000;
            IntPtr buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);

            try
            {
                if (NtQueryInformationProcess(handle, ProcessCommandLineInformation, buffer, size, out _) != 0)
                    return null;

                int length = (ushort)System.Runtime.InteropServices.Marshal.ReadInt16(buffer);
                IntPtr text = System.Runtime.InteropServices.Marshal.ReadIntPtr(buffer, IntPtr.Size);
                return System.Runtime.InteropServices.Marshal.PtrToStringUni(text, length / 2);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);
                CloseHandle(handle);
            }
        }

        public static bool IsGameRunning => Process.GetProcessesByName(App.RobloxPlayerAppName).Any(p => !IsTrayCopy(p.Id));

        public static void CloseTrayCopies(bool keepNewest)
        {
            const string LOG_IDENT = "MultiInstance::CloseTrayCopies";

            var trays = Process.GetProcessesByName(App.RobloxPlayerAppName)
                .Where(p => IsTrayCopy(p.Id))
                .OrderByDescending(p => { try { return p.StartTime; } catch { return DateTime.MinValue; } })
                .Skip(keepNewest ? 1 : 0)
                .ToList();

            foreach (var p in trays)
            {
                try
                {
                    p.Kill();
                    App.Logger.WriteLine(LOG_IDENT, $"Closed tray copy {p.Id}");
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"Couldn't close tray copy {p.Id}: {ex.Message}");
                }
            }
        }

        public static void EnsureHolder()
        {
            const string LOG_IDENT = "MultiInstance::EnsureHolder";

            if (!App.Settings.Prop.MultiInstance)
                return;

            if (IsHolderRunning)
            {
                App.Logger.WriteLine(LOG_IDENT, "Holder already running");
                return;
            }

            if (IsRobloxRunning && !IsGameRunning)
            {
                App.Logger.WriteLine(LOG_IDENT, "Only Roblox tray copies running, closing them first");
                CloseTrayCopies(keepNewest: false);
                Thread.Sleep(500);
            }

            if (IsRobloxRunning)
            {
                App.Logger.WriteLine(LOG_IDENT, "Roblox is already running without the holder, multi-instance unavailable for this session");

                if (!App.LaunchSettings.QuietFlag.Active && !App.State.Prop.MultiInstanceTipShown)
                {
                    Frontend.ShowBalloonTip("Multi-instance", "Close all Roblox windows once to turn multi-instance on.", System.Windows.Forms.ToolTipIcon.Info);
                    App.State.Prop.MultiInstanceTipShown = true;
                    App.State.Save();
                }

                return;
            }

            App.Logger.WriteLine(LOG_IDENT, "Starting holder");

            Process.Start(Paths.Process, "-multiinstance");

            for (int i = 0; i < 40; i++)
            {
                if (Mutex.TryOpenExisting(RobloxMutexName, out var existing))
                {
                    existing.Dispose();
                    App.Logger.WriteLine(LOG_IDENT, "Holder owns the singleton mutex");
                    return;
                }

                Thread.Sleep(100);
            }

            App.Logger.WriteLine(LOG_IDENT, "Holder did not take the mutex in time");
        }

        public static void RunHolder()
        {
            const string LOG_IDENT = "MultiInstance::RunHolder";

            using var ipl = new InterProcessLock(HolderLockName);

            if (!ipl.IsAcquired)
            {
                App.Logger.WriteLine(LOG_IDENT, "Another holder is already running");
                return;
            }

            using var mutex = new Mutex(true, RobloxMutexName, out bool createdNew);

            if (!createdNew)
            {
                App.Logger.WriteLine(LOG_IDENT, "Singleton mutex already exists (Roblox is running), giving up");
                return;
            }

            App.Logger.WriteLine(LOG_IDENT, "Holding singleton mutex");

            using var tilerStop = new CancellationTokenSource();
            new Thread(() =>
            {
                try { WindowTiler.Run(App.Settings.Prop.TileWindows, tilerStop.Token); }
                catch (Exception ex) { App.Logger.WriteException(LOG_IDENT, ex); }
            }) { IsBackground = true, Name = "WindowTiler" }.Start();

            var started = DateTime.Now;
            bool seenRoblox = false;
            int emptySeconds = 0;

            while (true)
            {
                Thread.Sleep(1000);

                if (IsGameRunning)
                {
                    seenRoblox = true;
                    emptySeconds = 0;
                }
                else if (seenRoblox)
                {
                    if (++emptySeconds >= 8)
                        break;
                }
                else if ((DateTime.Now - started).TotalMinutes >= 3)
                {
                    App.Logger.WriteLine(LOG_IDENT, "Roblox never started");
                    break;
                }
            }

            App.Logger.WriteLine(LOG_IDENT, "All clients closed, releasing");
            tilerStop.Cancel();

            CloseTrayCopies(keepNewest: !App.Settings.Prop.CloseRobloxTray);
            mutex.ReleaseMutex();
        }
    }
}
