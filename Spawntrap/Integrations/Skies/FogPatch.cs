using System.Buffers.Binary;

namespace Spawntrap.Integrations.Skies
{
    public static class FogPatch
    {
        public record Option(int Value, string Label, float Amount);

        public static readonly Option[] Levels =
        {
            new(0, "Game", 1f),
            new(1, "Less", 0.55f),
            new(2, "Least", 0.25f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldFog && x.Value > 0);

        private const int OpDp3 = 16, OpMad = 50, OpMax = 52, OpMovc = 55, OpMul = 56, OpSampleL = 72, OpDclTemps = 104;

        private const float Bright = 5f;
        private const int TypeTemp = 0, TypeInput = 1, TypeImmediate32 = 4, TypeResource = 7, TypeConstantBuffer = 8;
        private const int SkyTexture = 15;

        public static byte[] Apply(byte[] pack, float amount, out int changed)
        {
            var (_, table, records) = ShaderPack.ReadLayout(pack);
            var output = new MemoryStream();
            output.Write(pack);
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

                byte[]? patched = Thin(pack.AsSpan(start, size - 12).ToArray(), amount);
                if (patched is null)
                    continue;

                var blob = new byte[12 + patched.Length];
                Array.Copy(pack, offset, blob, 0, 12);
                patched.CopyTo(blob, 12);
                moved[offset] = ((int)output.Length, blob.Length);
                output.Write(blob);
            }

            byte[] data = output.ToArray();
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

        private static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f);
        private static uint Instruction(int op, int length) => (uint)op | ((uint)length << 24);
        private static int Type(uint token) => (int)((token >> 12) & 0xff);

        private static bool Plain1D(uint token) =>
            (token & 0x80000000u) == 0 && ((token >> 20) & 0x3) == 1 && ((token >> 22) & 0x7) == 0;

        private static int SingleComponent(uint token)
        {
            if ((token & 0x3) != 2)
                return -1;

            int mode = (int)((token >> 2) & 0x3);
            if (mode == 2)
                return (int)((token >> 4) & 0x3);

            if (mode == 1)
            {
                int sw = (int)((token >> 4) & 0xff);
                int c = sw & 3;
                return sw == c * 0x55 ? c : -1;
            }

            return -1;
        }

        private static bool IsFogParams(uint[] w, int at)
        {
            uint token = w[at];
            return (token & 0x80000000u) == 0 && Type(token) == TypeConstantBuffer && ((token >> 20) & 0x3) == 2
                && ((token >> 22) & 0x7) == 0 && ((token >> 25) & 0x7) == 0 && w[at + 1] == 0 && w[at + 2] == 18;
        }

        private static byte[]? Thin(byte[] dxbc, float k)
        {
            uint[] words;
            int chunkOffset, chunkLength;
            try { words = ColorGrade.ShaderWords(dxbc, out chunkOffset, out chunkLength); }
            catch { return null; }

            var starts = new List<int>();
            int lastRead = -1, tempsAt = -1;
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = ColorGrade.InstructionLength(words, i);
                if (len <= 0)
                    return null;

                if (op == OpDclTemps && tempsAt < 0)
                    tempsAt = i;

                if (op == OpSampleL)
                {
                    var operands = ColorGrade.OperandStarts(words, i, len);
                    if (operands.Count == 5 && Type(words[operands[2]]) == TypeResource && words[operands[2] + 1] == SkyTexture)
                        lastRead = starts.Count;
                }

                starts.Add(i);
                i += len;
            }

            if (lastRead < 2 || lastRead + 2 >= starts.Count || tempsAt < 0)
                return null;

            int maxAt = starts[lastRead - 2];
            if ((words[maxAt] & 0x7ff) != OpMax || (words[maxAt] & 0x80000000u) != 0)
                return null;

            var maxOps = ColorGrade.OperandStarts(words, maxAt, ColorGrade.InstructionLength(words, maxAt));
            if (maxOps.Count != 3 || !IsFogParams(words, maxOps[2]))
                return null;

            uint t = words[maxOps[1]];
            int comp = SingleComponent(t);
            if (comp < 0 || !Plain1D(t) || (Type(t) != TypeTemp && Type(t) != TypeInput))
                return null;

            uint reg = words[maxOps[1] + 1];
            bool input = Type(t) == TypeInput;

            int movcAt = starts[lastRead + 2];
            if ((words[movcAt] & 0x7ff) != OpMovc || (words[movcAt] & 0x80000000u) != 0)
                return null;

            var movcOps = ColorGrade.OperandStarts(words, movcAt, ColorGrade.InstructionLength(words, movcAt));
            if (movcOps.Count != 4)
                return null;
            uint fogDest = words[movcOps[0]];
            if (Type(fogDest) != TypeTemp || !Plain1D(fogDest) || ((fogDest >> 2) & 0x3) != 0)
                return null;
            uint fog = words[movcOps[0] + 1];

            var channels = Enumerable.Range(0, 4).Where(c => ((fogDest >> (4 + c)) & 1) != 0).Take(3).ToArray();
            if (channels.Length != 3)
                return null;
            uint fogSwizzle = (uint)(channels[0] | channels[1] << 2 | channels[2] << 4 | channels[0] << 6);

            uint temps = words[tempsAt + 1];
            uint scratch = temps;
            var free = Enumerable.Range(0, 4).Where(c => c != comp).ToArray();
            int a = free[0], b = free[1];
            uint target = input ? scratch : reg;

            uint Dest(int c) => 2u | ((1u << c) << 4) | ((uint)TypeTemp << 12) | (1u << 20);
            uint Src(int c, int type) => 2u | (2u << 2) | ((uint)c << 4) | ((uint)type << 12) | (1u << 20);
            uint scalar = 1u | ((uint)TypeImmediate32 << 12);
            uint vector = 2u | ((uint)TypeImmediate32 << 12);
            uint fogXyzx = 2u | (1u << 2) | (fogSwizzle << 4) | ((uint)TypeTemp << 12) | (1u << 20);
            const uint Saturate = 1u << 13;

            var thin = new List<uint>
            {
                Instruction(OpDp3, 10), Dest(a), scratch, fogXyzx, fog, vector, Bits(0.2126f), Bits(0.7152f), Bits(0.0722f), 0,
                Instruction(OpMul, 7), Dest(a), scratch, Src(a, TypeTemp), scratch, Src(a, TypeTemp), scratch,
                Instruction(OpMul, 7) | Saturate, Dest(a), scratch, Src(a, TypeTemp), scratch, scalar, Bits(Bright * Bright),
                Instruction(OpMul, 7), Dest(a), scratch, Src(a, TypeTemp), scratch, scalar, Bits(1f - k),
                Instruction(OpMad, 9), Dest(b), scratch, Src(a, TypeTemp), scratch, scalar, Bits(-1f), scalar, Bits(1f),
                Instruction(OpMad, 9), Dest(comp), target, Src(comp, Type(t)), reg, Src(b, TypeTemp), scratch, Src(a, TypeTemp), scratch,
            };

            var body = new List<uint> { words[0], 0 };
            for (int n = 0; n < starts.Count; n++)
            {
                int i = starts[n];
                int len = ColorGrade.InstructionLength(words, i);
                var ins = words.AsSpan(i, len).ToArray();

                if (i == tempsAt)
                    ins[1] = temps + 1;

                if (input && i > movcAt)
                {
                    foreach (int at in ColorGrade.OperandStarts(words, i, len))
                    {
                        uint token = words[at];
                        if (Type(token) != TypeInput || ((token >> 20) & 0x3) != 1 || ((token >> 22) & 0x7) != 0)
                            continue;

                        int index = at + 1 + ((token & 0x80000000u) != 0 ? 1 : 0);
                        if (words[index] != reg)
                            continue;

                        if (SingleComponent(token) != comp)
                            return null;

                        ins[at - i] = (token & ~(0xffu << 12)) | ((uint)TypeTemp << 12);
                        ins[index - i] = target;
                    }
                }

                body.AddRange(ins);

                if (i == movcAt)
                    body.AddRange(thin);
            }

            body[1] = (uint)body.Count;

            byte[] code = new byte[body.Count * 4];
            for (int i = 0; i < body.Count; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan(i * 4), body[i]);

            return ColorGrade.ReplaceChunk(dxbc, chunkOffset, chunkLength, code);
        }
    }
}
