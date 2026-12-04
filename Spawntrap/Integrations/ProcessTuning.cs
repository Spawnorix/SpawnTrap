using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Spawntrap.Integrations
{
    public enum RobloxPriority
    {
        Normal,
        AboveNormal,
        High
    }

    public static class ProcessTuning
    {
        private const string LOG_IDENT = "ProcessTuning";

        private const int ProcessPowerThrottling = 4;
        private const uint PROCESS_POWER_THROTTLING_CURRENT_VERSION = 1;
        private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;
        private const uint PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION = 0x4;

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerThrottlingState
        {
            public uint Version;
            public uint ControlMask;
            public uint StateMask;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct LogicalProcessorInfo
        {
            public UIntPtr ProcessorMask;
            public int Relationship;
            private int _pad;
            private ulong _union1, _union2;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint length);

        public static bool AnyEnabled =>
            App.Settings.Prop.RobloxPriority != RobloxPriority.Normal
            || App.Settings.Prop.RobloxNoThrottle
            || App.Settings.Prop.RobloxSkipCore0;

        public static void Apply(Process process)
        {
            var settings = App.Settings.Prop;

            if (settings.RobloxPriority != RobloxPriority.Normal)
            {
                Try("priority", () => process.PriorityClass = settings.RobloxPriority == RobloxPriority.High
                    ? ProcessPriorityClass.High
                    : ProcessPriorityClass.AboveNormal);
            }

            if (settings.RobloxNoThrottle)
            {
                Try("no throttling", () =>
                {
                    var state = new PowerThrottlingState
                    {
                        Version = PROCESS_POWER_THROTTLING_CURRENT_VERSION,
                        ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED | PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION,
                        StateMask = 0
                    };
                    if (!SetProcessInformation(process.Handle, ProcessPowerThrottling, ref state, Marshal.SizeOf<PowerThrottlingState>()))
                        throw new Win32Exception();
                });
            }

            if (settings.RobloxSkipCore0)
            {
                Try("off core 0", () =>
                {
                    ulong all = Environment.ProcessorCount >= 64 ? ulong.MaxValue : (1UL << Environment.ProcessorCount) - 1;
                    ulong core0 = FirstCoreMask();
                    ulong mask = all & ~core0;

                    if (BitOperations.PopCount(mask) < 4)
                        throw new InvalidOperationException("too few cores, skipped");

                    process.ProcessorAffinity = (IntPtr)(long)mask;
                });
            }
        }

        private static ulong FirstCoreMask()
        {
            uint length = 0;
            GetLogicalProcessorInformation(IntPtr.Zero, ref length);
            IntPtr buffer = Marshal.AllocHGlobal((int)length);

            try
            {
                if (!GetLogicalProcessorInformation(buffer, ref length))
                    return 1;

                int size = Marshal.SizeOf<LogicalProcessorInfo>();
                for (int offset = 0; offset + size <= length; offset += size)
                {
                    var info = Marshal.PtrToStructure<LogicalProcessorInfo>(buffer + offset);
                    ulong mask = info.ProcessorMask.ToUInt64();
                    if (info.Relationship == 0 && (mask & 1) != 0)
                        return mask;
                }

                return 1;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void Try(string what, Action action)
        {
            try
            {
                action();
                App.Logger.WriteLine(LOG_IDENT, $"Applied {what}");
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Couldn't apply {what}: {ex.Message}");
            }
        }
    }
}
