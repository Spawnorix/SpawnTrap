using System.Buffers.Binary;
using System.Numerics;

namespace Spawntrap.Integrations.Skies
{
    public static class DepthMaps
    {
        private const int Size = 512, Version = 1;

        public static string Cached(string normal, string folder)
        {
            var info = new FileInfo(normal);
            string material = Path.GetFileName(Path.GetDirectoryName(normal)) ?? "material";
            string target = Path.Combine(folder, $"{material}-{info.Length}-{info.LastWriteTimeUtc.Ticks}-v{Version}.dds");
            if (File.Exists(target))
                return target;

            Directory.CreateDirectory(folder);
            byte[]? built = Build(File.ReadAllBytes(normal));
            if (built is null)
                return "";

            File.WriteAllBytes(target + ".part", built);
            File.Move(target + ".part", target, true);
            return target;
        }

        public static byte[]? Build(byte[] dds)
        {
            if (dds.Length < 256 || Encoding.ASCII.GetString(dds, 84, 4) != "DXT5")
                return null;

            int height = BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(12)), width = BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(16));
            int mips = Math.Max(1, BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(28)));
            if (width != height || width < 64 || !BitOperations.IsPow2(width))
                return null;

            int at = 128, size = width;
            while (size > Size && mips > 1)
            {
                at += Math.Max(1, size / 4) * Math.Max(1, size / 4) * 16;
                size /= 2;
                mips--;
            }
            if (size > Size || at + (size / 4 * (size / 4) * 16) > dds.Length)
                return null;

            return Encode(Integrate(Slopes(dds, at, size), size), size);
        }

        private static (float[] x, float[] y) Slopes(byte[] dds, int at, int size)
        {
            var sx = new float[size * size];
            var sy = new float[size * size];
            Span<int> alpha = stackalloc int[8];
            Span<int> green = stackalloc int[4];

            for (int by = 0; by < size / 4; by++)
                for (int bx = 0; bx < size / 4; bx++, at += 16)
                {
                    int a0 = dds[at], a1 = dds[at + 1];
                    alpha[0] = a0;
                    alpha[1] = a1;
                    for (int i = 2; i < 8; i++)
                        alpha[i] = a0 > a1 ? (((8 - i) * a0) + ((i - 1) * a1)) / 7 : i == 6 ? 0 : i == 7 ? 255 : (((6 - i) * a0) + ((i - 1) * a1)) / 5;
                    ulong alphaBits = BinaryPrimitives.ReadUInt64LittleEndian(dds.AsSpan(at)) >> 16;

                    int g0 = (BinaryPrimitives.ReadUInt16LittleEndian(dds.AsSpan(at + 8)) >> 5) & 63, g1 = (BinaryPrimitives.ReadUInt16LittleEndian(dds.AsSpan(at + 10)) >> 5) & 63;
                    green[0] = g0 * 255 / 63;
                    green[1] = g1 * 255 / 63;
                    green[2] = ((2 * green[0]) + green[1]) / 3;
                    green[3] = (green[0] + (2 * green[1])) / 3;
                    uint colorBits = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(at + 12));

                    for (int p = 0; p < 16; p++)
                    {
                        float nx = (alpha[(int)((alphaBits >> (p * 3)) & 7)] / 127.5f) - 1f;
                        float ny = (green[(int)((colorBits >> (p * 2)) & 3)] / 127.5f) - 1f;
                        float nz = MathF.Sqrt(MathF.Max(0.05f, 1f - (nx * nx) - (ny * ny)));
                        int spot = (((by * 4) + (p / 4)) * size) + (bx * 4) + (p % 4);
                        sx[spot] = -nx / nz;
                        sy[spot] = -ny / nz;
                    }
                }

            double same = 0, flipped = 0;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int here = (y * size) + x;
                    float across = sx[(((y + 1) % size) * size) + x] - sx[here];
                    float down = sy[(y * size) + ((x + 1) % size)] - sy[here];
                    same += Math.Abs(across - down);
                    flipped += Math.Abs(across + down);
                }
            if (flipped < same)
                for (int i = 0; i < sy.Length; i++)
                    sy[i] = -sy[i];

            return (sx, sy);
        }

        private static float[] Integrate((float[] x, float[] y) slopes, int size)
        {
            var field = new Complex[size * size];
            for (int i = 0; i < field.Length; i++)
                field[i] = new Complex(slopes.x[i], slopes.y[i]);
            Transform2D(field, size, false);

            var result = new Complex[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int kx = x < size / 2 ? x : x - size, ky = y < size / 2 ? y : y - size;
                    double k2 = ((double)kx * kx) + ((double)ky * ky);
                    if (k2 == 0)
                        continue;

                    Complex a = field[(y * size) + x], b = Complex.Conjugate(field[((size - y) % size * size) + ((size - x) % size)]);
                    Complex p = (a + b) * 0.5, q = (a - b) * new Complex(0, -0.5);
                    double keep = k2 / (k2 + 6.0) * Math.Exp(-k2 / (80.0 * 80.0));
                    result[(y * size) + x] = ((p * kx) + (q * ky)) * new Complex(0, -1) * (keep * size / (2.0 * Math.PI * k2));
                }
            Transform2D(result, size, true);

            var flat = result.Select(c => (float)c.Real).ToArray();
            var order = (float[])flat.Clone();
            Array.Sort(order);
            float low = order[(int)(order.Length * 0.02)], high = order[(int)(order.Length * 0.9)];
            float range = MathF.Max(high - low, 1e-6f);
            float strength = Math.Clamp(range / size / 0.012f, 0f, 1f);
            for (int i = 0; i < flat.Length; i++)
                flat[i] = 1f - ((1f - Math.Clamp((flat[i] - low) / range, 0f, 1f)) * strength);
            return flat;
        }

        private static void Transform2D(Complex[] data, int size, bool inverse)
        {
            for (int pass = 0; pass < 2; pass++)
                Parallel.For(0, size, line =>
                {
                    var row = new Complex[size];
                    for (int i = 0; i < size; i++)
                        row[i] = data[pass == 0 ? (line * size) + i : (i * size) + line];
                    Transform(row, inverse);
                    for (int i = 0; i < size; i++)
                        data[pass == 0 ? (line * size) + i : (i * size) + line] = inverse ? row[i] / size : row[i];
                });
        }

        private static void Transform(Complex[] row, bool inverse)
        {
            int n = row.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1)
                    j ^= bit;
                j ^= bit;
                if (i < j)
                    (row[i], row[j]) = (row[j], row[i]);
            }

            for (int span = 2; span <= n; span <<= 1)
            {
                Complex turn = Complex.FromPolarCoordinates(1, (inverse ? 2 : -2) * Math.PI / span);
                for (int i = 0; i < n; i += span)
                {
                    Complex w = Complex.One;
                    for (int j = 0; j < span / 2; j++)
                    {
                        Complex u = row[i + j], v = row[i + j + (span / 2)] * w;
                        row[i + j] = u + v;
                        row[i + j + (span / 2)] = u - v;
                        w *= turn;
                    }
                }
            }
        }

        private static byte[] Encode(float[] level, int size)
        {
            var output = new MemoryStream();
            int mips = BitOperations.Log2((uint)size) + 1;
            var header = new byte[128];
            Encoding.ASCII.GetBytes("DDS ").CopyTo(header, 0);
            foreach (var (spot, value) in new[] { (4, 124), (8, 0xA1007), (12, size), (16, size), (20, size / 4 * (size / 4) * 16), (28, mips), (76, 32), (80, 4), (108, 0x401008) })
                BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(spot), value);
            Encoding.ASCII.GetBytes("DXT5").CopyTo(header, 84);
            output.Write(header);

            Span<byte> block = stackalloc byte[16];
            for (int now = size; ; now /= 2)
            {
                for (int by = 0; by < Math.Max(1, now / 4); by++)
                    for (int bx = 0; bx < Math.Max(1, now / 4); bx++)
                    {
                        float low = 1f, high = 0f;
                        for (int p = 0; p < 16; p++)
                        {
                            float v = At(level, now, (bx * 4) + (p % 4), (by * 4) + (p / 4));
                            low = MathF.Min(low, v);
                            high = MathF.Max(high, v);
                        }

                        block.Clear();
                        block[0] = block[1] = 128;
                        ushort c0 = Pack(high), c1 = Pack(low);
                        BinaryPrimitives.WriteUInt16LittleEndian(block[8..], c0);
                        BinaryPrimitives.WriteUInt16LittleEndian(block[10..], c1);
                        uint bits = 0;
                        for (int p = 0; p < 16; p++)
                        {
                            float v = At(level, now, (bx * 4) + (p % 4), (by * 4) + (p / 4));
                            int step = high > low ? (int)MathF.Round((high - v) / (high - low) * 3f) : 0;
                            bits |= (step switch { 0 => 0u, 1 => 2u, 2 => 3u, _ => 1u }) << (p * 2);
                        }
                        BinaryPrimitives.WriteUInt32LittleEndian(block[12..], bits);
                        output.Write(block);
                    }

                if (now == 1)
                    break;

                var next = new float[now / 2 * (now / 2)];
                for (int y = 0; y < now / 2; y++)
                    for (int x = 0; x < now / 2; x++)
                        next[(y * (now / 2)) + x] = (level[(y * 2 * now) + (x * 2)] + level[(y * 2 * now) + (x * 2) + 1] + level[(((y * 2) + 1) * now) + (x * 2)] + level[(((y * 2) + 1) * now) + (x * 2) + 1]) / 4f;
                level = next;
            }

            return output.ToArray();
        }

        private static float At(float[] level, int size, int x, int y) => level[(Math.Min(y, size - 1) * size) + Math.Min(x, size - 1)];

        private static ushort Pack(float v)
        {
            float steps = Math.Clamp(v, 0f, 1f) * 31f;
            int whole = (int)steps, rest = (int)MathF.Round((steps - whole) * 31f);
            return (ushort)((whole << 11) | (32 << 5) | rest);
        }
    }
}