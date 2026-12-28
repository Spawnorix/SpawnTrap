using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Spawntrap.Integrations.Skies
{
    internal static class D3DCompiler
    {
        [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int D3DCompile(
            byte[] srcData, IntPtr srcDataSize,
            [MarshalAs(UnmanagedType.LPStr)] string sourceName,
            IntPtr defines, IntPtr include,
            [MarshalAs(UnmanagedType.LPStr)] string entryPoint,
            [MarshalAs(UnmanagedType.LPStr)] string target,
            uint flags1, uint flags2,
            out IntPtr code, out IntPtr errorMsgs);

        private delegate IntPtr GetBufferPointerFn(IntPtr self);
        private delegate IntPtr GetBufferSizeFn(IntPtr self);
        private delegate uint ReleaseFn(IntPtr self);

        private static byte[] BlobBytes(IntPtr blob)
        {
            if (blob == IntPtr.Zero)
                return Array.Empty<byte>();

            IntPtr vtable = Marshal.ReadIntPtr(blob);
            var getPointer = Marshal.GetDelegateForFunctionPointer<GetBufferPointerFn>(Marshal.ReadIntPtr(vtable, 3 * IntPtr.Size));
            var getSize = Marshal.GetDelegateForFunctionPointer<GetBufferSizeFn>(Marshal.ReadIntPtr(vtable, 4 * IntPtr.Size));
            var release = Marshal.GetDelegateForFunctionPointer<ReleaseFn>(Marshal.ReadIntPtr(vtable, 2 * IntPtr.Size));

            IntPtr ptr = getPointer(blob);
            int size = (int)getSize(blob);
            var data = new byte[size];
            if (ptr != IntPtr.Zero && size > 0)
                Marshal.Copy(ptr, data, 0, size);
            release(blob);
            return data;
        }

        private static readonly ConcurrentDictionary<(string, string), byte[]> _compiled = new();

        public static void Warm(IEnumerable<string> sources) =>
            Parallel.ForEach(sources.Distinct(), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, x => Compile(x, "ps_5_0"));

        public static byte[] Compile(string source, string target) =>
            (byte[])_compiled.GetOrAdd((source, target), key => CompileNew(key.Item1, key.Item2)).Clone();

        private static byte[] CompileNew(string source, string target)
        {
            byte[] src = Encoding.ASCII.GetBytes(source);
            int hr = D3DCompile(src, (IntPtr)src.Length, "sky", IntPtr.Zero, IntPtr.Zero, "main", target, 0, 0, out IntPtr code, out IntPtr errors);
            string message = Encoding.ASCII.GetString(BlobBytes(errors)).Trim('\0', ' ', '\r', '\n');

            if (hr != 0)
            {
                BlobBytes(code);
                throw new Exception($"D3DCompile failed ({target}): {message}");
            }

            return BlobBytes(code);
        }
    }
}
