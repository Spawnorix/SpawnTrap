using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Spawntrap.Integrations.Skies
{
    internal static unsafe class ShaderGuard
    {
        private const string LOG_IDENT = "ShaderGuard";

        private const int RecordSize = 64;

        public sealed record Broken(string Effect, string Why);

        public sealed class Report
        {
            public string Version { get; set; } = "";
            public string Key { get; set; } = "";
            public List<Broken> Broken { get; set; } = new();
            public bool Shown { get; set; }
        }

        public static byte[] Step(string effect, byte[] pack, Func<byte[], (byte[] pack, int count)> apply, List<Broken> broken)
        {
            byte[] work = (byte[])pack.Clone();
            try
            {
                var (result, count) = apply(work);

                if (count == 0)
                    return Fail("Roblox changed the shaders it needs");

                var changed = Changed(pack, result);
                int bad = changed.Count(i => !Loads(result, i));
                if (bad > 0)
                    return Fail($"{bad} shader{(bad == 1 ? "" : "s")} wouldn't load");

                return result;
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                return Fail("couldn't be built");
            }

            byte[] Fail(string why)
            {
                App.Logger.WriteLine(LOG_IDENT, $"{effect} left out: {why}");
                broken.Add(new Broken(effect, why));
                return pack;
            }
        }

        private static (int offset, int size, byte kind) Entry(byte[] pack, int table, int i)
        {
            int pos = table + i * RecordSize;
            return (BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 16)),
                    BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 20)),
                    pack[pos + 28]);
        }

        private static ReadOnlySpan<byte> Code(byte[] pack, int offset, int size) =>
            offset > 0 && size > 12 && (long)offset + size <= pack.Length ? pack.AsSpan(offset + 12, size - 12) : ReadOnlySpan<byte>.Empty;

        private static List<(int record, int table)> Changed(byte[] before, byte[] after)
        {
            var a = ShaderPack.ReadLayout(before);
            var b = ShaderPack.ReadLayout(after);
            var list = new List<(int, int)>();
            var seen = new HashSet<int>();

            for (int i = 0; i < Math.Min(a.Records, b.Records); i++)
            {
                var (oa, sa, _) = Entry(before, a.Table, i);
                var (ob, sb, kind) = Entry(after, b.Table, i);
                if (kind != (byte)'p' && kind != (byte)'v')
                    continue;
                if (!Code(before, oa, sa).SequenceEqual(Code(after, ob, sb)) && seen.Add(ob))
                    list.Add((i, b.Table));
            }

            return list;
        }

        [DllImport("d3d11.dll")]
        private static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags,
            IntPtr featureLevels, uint levels, uint sdkVersion, out IntPtr device, IntPtr level, IntPtr context);

        private static IntPtr _device;
        private static readonly object _deviceLock = new();

        private static IntPtr Device
        {
            get
            {
                lock (_deviceLock)
                {
                    if (_device == IntPtr.Zero)
                    {
                        foreach (int driver in new[] { 1 , 5  })
                            if (D3D11CreateDevice(IntPtr.Zero, driver, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, out _device, IntPtr.Zero, IntPtr.Zero) >= 0)
                                break;
                    }
                    return _device;
                }
            }
        }

        private static bool Loads(byte[] pack, (int record, int table) entry)
        {
            var (offset, size, kind) = Entry(pack, entry.table, entry.record);
            var code = Code(pack, offset, size);
            if (code.Length == 0)
                return false;

            IntPtr device = Device;
            if (device == IntPtr.Zero)
                return true;

            var vtable = *(IntPtr**)device;
            var create = (delegate* unmanaged[Stdcall]<IntPtr, byte*, nuint, IntPtr, IntPtr*, int>)vtable[kind == (byte)'v' ? 12 : 15];

            IntPtr shader = IntPtr.Zero;
            int hr;
            fixed (byte* p = code)
                hr = create(device, p, (nuint)code.Length, IntPtr.Zero, &shader);

            if (shader != IntPtr.Zero)
            {
                var release = (delegate* unmanaged[Stdcall]<IntPtr, uint>)(*(IntPtr**)shader)[2];
                release(shader);
            }

            return hr >= 0;
        }
    }
}
