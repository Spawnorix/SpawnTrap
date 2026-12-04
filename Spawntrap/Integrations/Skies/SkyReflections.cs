using System.Buffers.Binary;

namespace Spawntrap.Integrations.Skies
{
    public static class SkyReflections
    {
        public enum Mode { Full = 0, NoMoon = 1, ColorsOnly = 2 }

        public record Option(Mode Value, string Label);

        public static readonly Option[] Options =
        {
            new(Mode.Full, "Full"),
            new(Mode.NoMoon, "No glare"),
            new(Mode.ColorsOnly, "Colors only"),
        };

        private const int OpSampleL = 72, OpMin = 51, OpMul = 56, OpDclTemps = 104;
        private const int TypeTemp = 0, TypeImmediate32 = 4, TypeResource = 7;
        private const int SkyTexture = 15;

        private const float BlurLevel = 6f;

        private const float Cap = 1.6f;

        public static byte[] Apply(byte[] pack, Mode mode, out int changed)
        {
            changed = 0;
            if (mode == Mode.Full)
                return pack;

            var (_, table, records) = ShaderPack.ReadLayout(pack);
            var output = mode == Mode.NoMoon ? new MemoryStream() : null;
            output?.Write(pack);
            var moved = new Dictionary<int, (int offset, int size)>();
            var seen = new HashSet<int>();

            for (int r = 0; r < records; r++)
            {
                int pos = table + r * 64;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 16));
                int size = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 20));

                if (pack[pos + 28] != (byte)'p' || offset <= 0 || size <= 12 + 32 || (long)offset + size > pack.Length || !seen.Add(offset))
                    continue;

                int start = offset + 12;
                if (pack[start] != 'D' || pack[start + 1] != 'X' || pack[start + 2] != 'B' || pack[start + 3] != 'C')
                    continue;

                var dxbc = pack.AsSpan(start, size - 12).ToArray();

                if (mode == Mode.ColorsOnly)
                {
                    if (Blur(dxbc))
                    {
                        dxbc.CopyTo(pack, start);
                        changed++;
                    }
                }
                else
                {
                    byte[]? capped = CapBright(dxbc);
                    if (capped is null)
                        continue;

                    var blob = new byte[12 + capped.Length];
                    Array.Copy(pack, offset, blob, 0, 12);
                    capped.CopyTo(blob, 12);
                    moved[offset] = ((int)output!.Length, blob.Length);
                    output.Write(blob);
                }
            }

            if (mode == Mode.ColorsOnly)
                return pack;

            byte[] data = output!.ToArray();
            for (int r = 0; r < records; r++)
            {
                int pos = table + r * 64;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos + 16));
                if (!moved.TryGetValue(offset, out var m))
                    continue;

                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 16), m.offset);
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 20), m.size);
            }

            changed = moved.Count;
            return data;
        }

        private static List<(int at, List<int> operands)> Reflections(uint[] words)
        {
            var reads = new List<(int, List<int>)>();

            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = ColorGrade.InstructionLength(words, i);

                if (op == OpSampleL)
                {
                    var operands = ColorGrade.OperandStarts(words, i, len);
                    if (operands.Count == 5 && IsSkyResource(words, operands[2]))
                        reads.Add((i, operands));
                }

                i += len;
            }

            return reads.Count < 2 ? new() : reads.Take(reads.Count - 1).ToList();
        }

        private static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f);

        private static bool SetBlurry(uint[] words, int at)
        {
            uint token = words[at];
            if ((token & 0x80000000u) != 0)
                return false;

            int type = (int)((token >> 12) & 0xff);

            if (type == TypeTemp && ((token >> 20) & 0x3) == 1 && ((token >> 22) & 0x7) == 0)
            {
                words[at] = 1u | ((uint)TypeImmediate32 << 12);
                words[at + 1] = Bits(BlurLevel);
                return true;
            }

            if (type == TypeImmediate32 && (token & 0x3) == 1)
            {
                words[at + 1] = Bits(BlurLevel);
                return true;
            }

            return false;
        }

        private static bool Blur(byte[] dxbc)
        {
            uint[] words;
            int chunkOffset;
            try { words = ColorGrade.ShaderWords(dxbc, out chunkOffset, out _); }
            catch { return false; }

            bool any = false;
            foreach (var (_, operands) in Reflections(words))
                any |= SetBlurry(words, operands[4]);

            if (!any)
                return false;

            for (int i = 0; i < words.Length; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(dxbc.AsSpan(chunkOffset + 8 + i * 4), words[i]);

            var hash = GlossPatch.Checksum(dxbc.AsSpan(20));
            for (int k = 0; k < 4; k++)
                BinaryPrimitives.WriteUInt32LittleEndian(dxbc.AsSpan(4 + k * 4), hash[k]);

            return true;
        }

        private static uint TempMask(int mask) => 2u | ((uint)mask << 4) | (1u << 20);
        private static uint TempSwizzleXyzw() => 2u | (1u << 2) | (0xE4u << 4) | (1u << 20);
        private static uint Instruction(int op, int length) => (uint)op | ((uint)length << 24);

        private static byte[]? CapBright(byte[] dxbc)
        {
            uint[] words;
            int chunkOffset, chunkLength;
            try { words = ColorGrade.ShaderWords(dxbc, out chunkOffset, out chunkLength); }
            catch { return null; }

            var reads = Reflections(words);
            if (reads.Count == 0)
                return null;

            int temps = -1, tempsAt = -1;
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                if (op == OpDclTemps) { temps = (int)words[i + 1]; tempsAt = i; break; }
                i += ColorGrade.InstructionLength(words, i);
            }
            if (tempsAt < 0)
                return null;

            uint average = (uint)temps;
            var readAt = reads.ToDictionary(x => x.at, x => x.operands);
            var body = new List<uint> { words[0], 0 };
            bool any = false;

            for (int i = 2; i < words.Length;)
            {
                int len = ColorGrade.InstructionLength(words, i);
                var ins = words.AsSpan(i, len).ToArray();

                if (i == tempsAt)
                    ins[1] = (uint)(temps + 1);

                if (readAt.TryGetValue(i, out var operands))
                {
                    int dest = operands[0] - i, lod = operands[4] - i;
                    uint destToken = ins[dest];

                    bool plain = (destToken & 0x80000000u) == 0 && ((destToken >> 12) & 0xff) == TypeTemp
                        && ((destToken >> 20) & 0x3) == 1 && ((destToken >> 22) & 0x7) == 0 && ((destToken >> 2) & 0x3) == 0;

                    var copy = (uint[])ins.Clone();
                    if (plain && SetBlurry(copy, lod))
                    {
                        int mask = (int)((destToken >> 4) & 0xf);
                        uint target = ins[dest + 1];
                        copy[dest + 1] = average;

                        body.AddRange(copy);
                        body.AddRange(ins);

                        uint cap = Bits(Cap);
                        body.AddRange(new[] { Instruction(OpMul, 10), TempMask(mask), average, TempSwizzleXyzw(), average,
                            2u | ((uint)TypeImmediate32 << 12), cap, cap, cap, cap });

                        body.AddRange(new[] { Instruction(OpMin, 7), TempMask(mask), target, TempSwizzleXyzw(), target, TempSwizzleXyzw(), average });

                        any = true;
                        i += len;
                        continue;
                    }
                }

                body.AddRange(ins);
                i += len;
            }

            if (!any)
                return null;

            body[1] = (uint)body.Count;

            byte[] code = new byte[body.Count * 4];
            for (int i = 0; i < body.Count; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan(i * 4), body[i]);

            return ColorGrade.ReplaceChunk(dxbc, chunkOffset, chunkLength, code);
        }

        private static bool IsSkyResource(uint[] words, int at)
        {
            uint token = words[at];
            if ((token & 0x80000000u) != 0)
                return false;
            return (int)((token >> 12) & 0xff) == TypeResource && ((token >> 20) & 0x3) == 1 && words[at + 1] == SkyTexture;
        }
    }
}
