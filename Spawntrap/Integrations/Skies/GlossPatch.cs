using System.Buffers.Binary;

namespace Spawntrap.Integrations.Skies
{
    public static class GlossPatch
    {
        public record Level(int Value, string Label, float Scale);

        public static readonly Level[] Levels =
        {
            new(0, "Off", 1f),
            new(1, "Low", 0.65f),
            new(2, "Medium", 0.4f),
            new(3, "High", 0.2f),
            new(OilPatch.GlossValue, "Oiled", 0.2f),
            new(MirrorPatch.GlossValue, "Realistic", 0.2f),
        };

        public static readonly Level[] ReflectionLevels =
        {
            new(0, "Off", 0.04f),
            new(1, "Low", 0.07f),
            new(2, "Medium", 0.12f),
            new(3, "High", 0.2f),
        };

        public static Level? Get(int value) => Levels.FirstOrDefault(x => x.Value == value && x.Value > 0);

        public static Level? GetReflection(int value) => ReflectionLevels.FirstOrDefault(x => x.Value == value && x.Value > 0);

        private static readonly uint Rough = Bits(0.911f);
        private static readonly uint Base = Bits(0.089f);
        private static readonly uint F0 = Bits(0.04f);
        private static readonly uint NegF0 = Bits(-0.04f);
        private const int Window = 6;

        private static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f);

        public static int Apply(byte[] pack, Level? gloss, Level? reflections)
        {
            float scale = gloss?.Scale ?? 1f;
            float f0 = reflections?.Scale ?? 0.04f;
            var patch = new Patch(Bits(0.911f * scale), Bits(0.089f * scale), Bits(f0), Bits(-f0), gloss is not null, reflections is not null);

            if (!patch.Gloss && !patch.Reflections)
                return 0;

            int changed = 0;

            foreach (var (offset, size) in Blobs(pack))
            {
                int start = offset + 12;
                int length = size - 12;
                if (length < 32 || pack[start] != 'D' || pack[start + 1] != 'X' || pack[start + 2] != 'B' || pack[start + 3] != 'C')
                    continue;

                if (PatchContainer(pack, start, length, patch))
                {
                    WriteChecksum(pack.AsSpan(start, length));
                    changed++;
                }
            }

            return changed;
        }

        private record Patch(uint Rough, uint Base, uint F0, uint NegF0, bool Gloss, bool Reflections);

        private static IEnumerable<(int offset, int size)> Blobs(byte[] pack)
        {
            var (_, table, records) = ShaderPack.ReadLayout(pack);

            var seen = new HashSet<int>();
            for (int i = 0; i < records; i++)
            {
                int pos = table + i * 64;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 16));
                int size = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 20));
                if (offset > 0 && size > 12 && (long)offset + size <= pack.Length && seen.Add(offset))
                    yield return (offset, size);
            }
        }

        private static bool PatchContainer(byte[] pack, int start, int length, Patch patch)
        {
            int chunks = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(start + 28));
            bool any = false;

            for (int c = 0; c < chunks; c++)
            {
                int at = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(start + 32 + c * 4));
                if (at < 0 || at + 8 > length)
                    continue;

                string tag = Encoding.ASCII.GetString(pack, start + at, 4);
                if (tag != "SHEX" && tag != "SHDR")
                    continue;

                int len = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(start + at + 4));
                int words = start + at + 8;
                int count = Math.Min(len, length - at - 8) / 4;

                uint W(int i) => BinaryPrimitives.ReadUInt32LittleEndian(pack.AsSpan(words + i * 4));
                void Set(int i, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(pack.AsSpan(words + i * 4), v);

                bool surface = false;

                for (int i = 0; i < count; i++)
                {
                    if (W(i) != Rough)
                        continue;

                    int j = -1;
                    for (int k = i + 1; k < Math.Min(count, i + 1 + Window); k++)
                        if (W(k) == Base) { j = k; break; }

                    if (j < 0)
                        continue;

                    surface = true;

                    if (patch.Gloss)
                    {
                        for (int k = i; k < j; k++)
                            if (W(k) == Rough) Set(k, patch.Rough);
                        for (int k = j; k < Math.Min(count, j + 4) && W(k) == Base; k++)
                            Set(k, patch.Base);
                        any = true;
                    }

                    i = j;
                }

                if (surface && patch.Reflections)
                {
                    for (int i = 0; i < count; i++)
                    {
                        uint w = W(i);
                        if (w == F0) { Set(i, patch.F0); any = true; }
                        else if (w == NegF0) { Set(i, patch.NegF0); any = true; }
                    }
                }
            }

            return any;
        }
        #region DXBC checksum (MD5 with a DXBC-specific final block)

        private static void WriteChecksum(Span<byte> dxbc)
        {
            var hash = Checksum(dxbc[20..]);
            for (int i = 0; i < 4; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(dxbc[(4 + i * 4)..], hash[i]);
        }

        public static uint[] Checksum(ReadOnlySpan<byte> data)
        {
            uint[] st = { 0x67452301, 0xefcdab89, 0x98badcfe, 0x10325476 };
            uint bits = (uint)data.Length * 8;
            int full = data.Length / 64;

            for (int i = 0; i < full; i++)
                Transform(st, data.Slice(i * 64, 64));

            var last = data[(full * 64)..];
            Span<byte> block = stackalloc byte[64];
            block.Clear();

            if (last.Length >= 56)
            {
                last.CopyTo(block);
                block[last.Length] = 0x80;
                Transform(st, block);

                block.Clear();
                BinaryPrimitives.WriteUInt32LittleEndian(block, bits);
                BinaryPrimitives.WriteUInt32LittleEndian(block[60..], (bits >> 2) | 1);
                Transform(st, block);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(block, bits);
                last.CopyTo(block[4..]);
                block[4 + last.Length] = 0x80;
                BinaryPrimitives.WriteUInt32LittleEndian(block[60..], (bits >> 2) | 1);
                Transform(st, block);
            }

            return st;
        }

        private static readonly int[] S =
        {
            7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22,
            5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20,
            4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23,
            6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21,
        };

        private static readonly uint[] K = Enumerable.Range(0, 64)
            .Select(i => (uint)(long)Math.Floor(Math.Abs(Math.Sin(i + 1)) * 4294967296.0))
            .ToArray();

        private static void Transform(uint[] st, ReadOnlySpan<byte> block)
        {
            Span<uint> m = stackalloc uint[16];
            for (int i = 0; i < 16; i++)
                m[i] = BinaryPrimitives.ReadUInt32LittleEndian(block[(i * 4)..]);

            uint a = st[0], b = st[1], c = st[2], d = st[3];
            for (int i = 0; i < 64; i++)
            {
                uint f;
                int g;
                if (i < 16) { f = (b & c) | (~b & d); g = i; }
                else if (i < 32) { f = (d & b) | (~d & c); g = (5 * i + 1) % 16; }
                else if (i < 48) { f = b ^ c ^ d; g = (3 * i + 5) % 16; }
                else { f = c ^ (b | ~d); g = (7 * i) % 16; }

                f = f + a + K[i] + m[g];
                a = d; d = c; c = b;
                b += (f << S[i]) | (f >> (32 - S[i]));
            }

            st[0] += a; st[1] += b; st[2] += c; st[3] += d;
        }

        #endregion
    }
}
