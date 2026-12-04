using System.Runtime.InteropServices;

namespace Spawntrap.Integrations
{
    public static class NvidiaTuning
    {
        private const string LOG_IDENT = "NvidiaTuning";

        private const string AppName = "robloxplayerbeta.exe";
        private const string ProfileName = "Spawntrap - Roblox";

        public sealed record Tweak(string Key, uint Id, uint Value);

        public static readonly Tweak Threaded = new("threaded", 0x20C1221E, 1);
        public static readonly Tweak LowLatency = new("lowlatency", 0x007BA09E, 1);
        public static readonly Tweak MaxPower = new("maxpower", 0x1057EB71, 1);

        public static readonly Tweak[] All = { Threaded, LowLatency, MaxPower };

        private const int NVAPI_OK = 0;
        private const int NVAPI_SETTING_NOT_FOUND = -160;
        private const int NVAPI_PROFILE_NOT_FOUND = -163;
        private const int NVAPI_EXECUTABLE_NOT_FOUND = -166;
        private const int NVAPI_INVALID_USER_PRIVILEGE = -137;

        private const int ProfileSize = 4116, AppSize = 16396, SettingSize = 12320, StringSize = 4096;

        private const int ProfileGpuSupport = 4100;
        private const int AppName_ = 8;
        private const int SettingId = 4100, SettingType = 4104, SettingCurrent = 8220;

        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr QueryInterface(uint id);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitializeFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateSessionFn(out IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SessionFn(IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FindAppFn(IntPtr session, IntPtr name, out IntPtr profile, IntPtr app);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FindProfileFn(IntPtr session, IntPtr name, out IntPtr profile);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateProfileFn(IntPtr session, IntPtr info, out IntPtr profile);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateAppFn(IntPtr session, IntPtr profile, IntPtr app);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetSettingFn(IntPtr session, IntPtr profile, IntPtr setting);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetSettingFn(IntPtr session, IntPtr profile, uint id, IntPtr setting);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DeleteSettingFn(IntPtr session, IntPtr profile, uint id);

        private static T Fn<T>(uint id) where T : Delegate
        {
            IntPtr p = QueryInterface(id);
            if (p == IntPtr.Zero)
                throw new InvalidOperationException($"NVAPI function {id:X8} missing");
            return Marshal.GetDelegateForFunctionPointer<T>(p);
        }

        public static bool Available
        {
            get
            {
                try
                {
                    return Fn<InitializeFn>(0x0150E828)() == NVAPI_OK;
                }
                catch
                {
                    return false;
                }
            }
        }

        private sealed class Session : IDisposable
        {
            public IntPtr Handle;
            private readonly List<IntPtr> _buffers = new();

            public Session()
            {
                Check(Fn<InitializeFn>(0x0150E828)(), "initialize");
                Check(Fn<CreateSessionFn>(0x0694D52E)(out Handle), "create session");
                Check(Fn<SessionFn>(0x375DBD6B)(Handle), "load settings");
            }

            public IntPtr Buffer(int size)
            {
                IntPtr p = Marshal.AllocHGlobal(size);
                Marshal.Copy(new byte[size], 0, p, size);
                _buffers.Add(p);
                return p;
            }

            public IntPtr Text(string s)
            {
                IntPtr p = Buffer(StringSize);
                var chars = s.ToCharArray();
                Marshal.Copy(chars, 0, p, Math.Min(chars.Length, StringSize / 2 - 1));
                return p;
            }

            public void Dispose()
            {
                if (Handle != IntPtr.Zero)
                    Fn<SessionFn>(0xDAD9CFF8)(Handle);
                foreach (var p in _buffers)
                    Marshal.FreeHGlobal(p);
            }
        }

        private static void Check(int status, string what)
        {
            if (status != NVAPI_OK)
                throw new NvapiException(status, what);
        }

        public class NvapiException : Exception
        {
            public int Status { get; }
            public NvapiException(int status, string what) : base($"NVAPI {what} failed ({status})") => Status = status;
        }

        private static IntPtr FindRobloxProfile(Session s)
        {
            IntPtr app = s.Buffer(AppSize);
            Marshal.WriteInt32(app, AppSize | (3 << 16));
            int status = Fn<FindAppFn>(0xEEE566B2)(s.Handle, s.Text(AppName), out IntPtr profile, app);
            if (status == NVAPI_EXECUTABLE_NOT_FOUND)
                return IntPtr.Zero;
            Check(status, "find application");
            return profile;
        }

        public static Tweak? FromKey(string key) => All.FirstOrDefault(t => t.Key == key);

        public static bool Get(Tweak tweak)
        {
            try
            {
                using var s = new Session();
                IntPtr profile = FindRobloxProfile(s);
                if (profile == IntPtr.Zero)
                    return false;

                IntPtr setting = s.Buffer(SettingSize);
                Marshal.WriteInt32(setting, SettingSize | (1 << 16));
                int status = Fn<GetSettingFn>(0x73BF8338)(s.Handle, profile, tweak.Id, setting);
                if (status == NVAPI_SETTING_NOT_FOUND)
                    return false;
                Check(status, "get setting");
                return (uint)Marshal.ReadInt32(setting, SettingCurrent) == tweak.Value;
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Could not read {tweak.Key}: {ex.Message}");
                return false;
            }
        }

        public static void SetHere(Tweak tweak, bool on)
        {
            using var s = new Session();
            IntPtr profile = FindRobloxProfile(s);

            if (profile == IntPtr.Zero)
            {
                if (!on)
                    return;

                int status = Fn<FindProfileFn>(0x7E4A9A0B)(s.Handle, s.Text(ProfileName), out profile);
                if (status == NVAPI_PROFILE_NOT_FOUND)
                {
                    IntPtr info = s.Buffer(ProfileSize);
                    Marshal.WriteInt32(info, ProfileSize | (1 << 16));
                    var name = ProfileName.ToCharArray();
                    Marshal.Copy(name, 0, info + 4, name.Length);
                    Marshal.WriteInt32(info, ProfileGpuSupport, 1);
                    Check(Fn<CreateProfileFn>(0xCC176068)(s.Handle, info, out profile), "create profile");
                }
                else
                {
                    Check(status, "find profile");
                }

                IntPtr app = s.Buffer(AppSize);
                Marshal.WriteInt32(app, AppSize | (3 << 16));
                var exe = AppName.ToCharArray();
                Marshal.Copy(exe, 0, app + AppName_, exe.Length);
                Check(Fn<CreateAppFn>(0x4347A9DE)(s.Handle, profile, app), "add Roblox");
            }

            if (on)
            {
                IntPtr setting = s.Buffer(SettingSize);
                Marshal.WriteInt32(setting, SettingSize | (1 << 16));
                Marshal.WriteInt32(setting, SettingId, (int)tweak.Id);
                Marshal.WriteInt32(setting, SettingType, 0);
                Marshal.WriteInt32(setting, SettingCurrent, (int)tweak.Value);
                Check(Fn<SetSettingFn>(0x577DD202)(s.Handle, profile, setting), "set setting");
            }
            else
            {
                int status = Fn<DeleteSettingFn>(0xE4A26362)(s.Handle, profile, tweak.Id);
                if (status != NVAPI_SETTING_NOT_FOUND)
                    Check(status, "reset setting");
            }

            Check(Fn<SessionFn>(0xFCBC7E14)(s.Handle), "save");
            App.Logger.WriteLine(LOG_IDENT, $"{tweak.Key} for Roblox: {(on ? "on" : "driver default")}");
        }

        public static bool Set(Tweak tweak, bool on)
        {
            try
            {
                SetHere(tweak, on);
                return true;
            }
            catch (NvapiException ex) when (ex.Status == NVAPI_INVALID_USER_PRIVILEGE)
            {
                App.Logger.WriteLine(LOG_IDENT, "Saving needs administrator rights, asking");
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Could not change {tweak.Key}: {ex.Message}");
                return false;
            }

            try
            {
                using var process = Process.Start(new ProcessStartInfo(Paths.Process, $"-nvtune {tweak.Key}:{(on ? "on" : "off")}")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                });
                process?.WaitForExit();
                return Get(tweak) == on;
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Elevated change didn't run: {ex.Message}");
                return false;
            }
        }
    }
}
