using System.Buffers.Binary;

namespace Spawntrap.Integrations.Skies
{
    public static class WaterPatch
    {
        public record Option(int Value, string Label, float Waves, float GlintPower, float GlintStrength);

        public static readonly Option[] Levels =
        {
            new(0, "Off", 0.25f, 0f, 0f),
            new(1, "Realistic", 0.4f, 350f, 30f),
            new(2, "Wavy", 0.65f, 220f, 30f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldWater && x.Value > 0);

        private const float FresnelA = 1.0f, FresnelB = 1.5f, FresnelC = 0.05f;

        private const int OpDp3 = 16, OpExp = 25, OpLog = 47, OpMad = 50, OpMul = 56, OpSampleL = 72, OpDclTemps = 104;
        private const int TypeTemp = 0, TypeImmediate32 = 4, TypeResource = 7, TypeConstantBuffer = 8;
        private const uint Saturate = 1u << 13;
        private const int SkyTexture = 15, Lamp0Color = 15, Lamp0Dir = 16;

        private const uint ScalarImmediate = 1u | ((uint)TypeImmediate32 << 12);
        private const uint VectorImmediate = 2u | ((uint)TypeImmediate32 << 12);

        private static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f);

        public static bool IsTarget(string name) => name.StartsWith("SmoothWater") && name.Contains("FS");

        public static byte[] Apply(byte[] pack, Option option, out int changed) =>
            ShaderPack.Replace(pack, (name, dxbc) => IsTarget(name) ? Patch(dxbc, option) : null, out changed);

        private static uint Instruction(int op, int length, bool saturate = false) => (uint)op | ((uint)length << 24) | (saturate ? Saturate : 0);
        private static uint TempMask(int mask) => 2u | ((uint)mask << 4) | (1u << 20);
        private static uint TempSwizzle(int swizzle) => 2u | (1u << 2) | ((uint)swizzle << 4) | (1u << 20);
        private static uint ConstantSwizzle(int swizzle) => 2u | (1u << 2) | ((uint)swizzle << 4) | ((uint)TypeConstantBuffer << 12) | (2u << 20);

        private const int XXXX = 0x00, XYZW = 0xE4, XYZX = 0x24;

        internal static byte[]? Patch(byte[] dxbc, Option option)
        {
            uint[] words;
            int chunkOffset, chunkLength;
            try { words = ColorGrade.ShaderWords(dxbc, out chunkOffset, out chunkLength); }
            catch { return null; }

            if (!PatchConstants(words, option))
                return null;

            var reads = new List<(int at, List<int> operands)>();
            int temps = -1, tempsAt = -1;

            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = ColorGrade.InstructionLength(words, i);

                if (op == OpDclTemps && tempsAt < 0)
                {
                    temps = (int)words[i + 1];
                    tempsAt = i;
                }
                else if (op == OpSampleL)
                {
                    var operands = ColorGrade.OperandStarts(words, i, len);
                    if (operands.Count == 5 && IsSkyResource(words, operands[2]))
                        reads.Add((i, operands));
                }

                i += len;
            }

            if (reads.Count < 2 || tempsAt < 0)
                return null;

            var (readAt, readOperands) = reads[0];
            int destAt = readOperands[0];
            uint destToken = words[destAt];

            bool plain = (destToken & 0x80000000u) == 0 && ((destToken >> 12) & 0xff) == TypeTemp
                && ((destToken >> 20) & 0x3) == 1 && ((destToken >> 22) & 0x7) == 0 && ((destToken >> 2) & 0x3) == 0;
            if (!plain)
                return null;

            int mask = (int)((destToken >> 4) & 0xf);
            uint dest = words[destAt + 1];
            uint glint = (uint)temps;

            int colorSwizzle = 0;
            for (int c = 0, k = 0; c < 4; c++)
                if ((mask & (1 << c)) != 0)
                    colorSwizzle |= Math.Min(k++, 2) << (c * 2);

            var address = words.AsSpan(readOperands[1], readOperands[2] - readOperands[1]).ToArray();
            int readLength = ColorGrade.InstructionLength(words, readAt);

            var body = new List<uint> { words[0], 0 };

            for (int i = 2; i < words.Length;)
            {
                int len = ColorGrade.InstructionLength(words, i);
                var ins = words.AsSpan(i, len).ToArray();

                if (i == tempsAt)
                    ins[1] = (uint)(temps + 1);

                if (i == readAt)
                {
                    body.Add(Instruction(OpDp3, 1 + 2 + address.Length + 3));
                    body.AddRange(new[] { TempMask(1), glint });
                    body.AddRange(address);
                    body.AddRange(new[] { ConstantSwizzle(XYZX), 0u, (uint)Lamp0Dir });

                    body.AddRange(new[] { Instruction(OpMul, 7, true), TempMask(1), glint, TempSwizzle(XXXX), glint, ScalarImmediate, Bits(-1f) });

                    body.AddRange(new[] { Instruction(OpLog, 5), TempMask(1), glint, TempSwizzle(XXXX), glint });
                    body.AddRange(new[] { Instruction(OpMul, 7), TempMask(1), glint, TempSwizzle(XXXX), glint, ScalarImmediate, Bits(option.GlintPower) });
                    body.AddRange(new[] { Instruction(OpExp, 5), TempMask(1), glint, TempSwizzle(XXXX), glint });

                    body.AddRange(new[] { Instruction(OpMul, 8), TempMask(0xf), glint, TempSwizzle(XXXX), glint, ConstantSwizzle(colorSwizzle), 0u, (uint)Lamp0Color });

                    body.AddRange(ins);

                    uint s = Bits(option.GlintStrength);
                    body.AddRange(new[] { Instruction(OpMad, 12), destToken, dest, TempSwizzle(XYZW), glint, VectorImmediate, s, s, s, s, TempSwizzle(XYZW), dest });

                    i += len;
                    continue;
                }

                body.AddRange(ins);
                i += len;
            }

            body[1] = (uint)body.Count;

            byte[] code = new byte[body.Count * 4];
            for (int i = 0; i < body.Count; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan(i * 4), body[i]);

            return ColorGrade.ReplaceChunk(dxbc, chunkOffset, chunkLength, code);
        }

        private static bool PatchConstants(uint[] words, Option option)
        {
            uint quarter = Bits(0.25f), zero = 0;
            bool waves = false, fresnel = false;

            for (int i = 1; i + 3 < words.Length; i++)
            {
                if (!waves && words[i - 1] == VectorImmediate && words[i] == quarter && words[i + 1] == quarter && words[i + 2] == quarter && words[i + 3] == zero)
                {
                    uint w = Bits(option.Waves);
                    words[i] = words[i + 1] = words[i + 2] = w;
                    waves = true;
                }

                if (!fresnel && words[i - 1] == ScalarImmediate && words[i] == Bits(2.5f) && words[i + 1] == ScalarImmediate && words[i + 2] == Bits(0.78f))
                {
                    for (int j = i + 3; j < Math.Min(words.Length, i + 24); j++)
                    {
                        if (words[j - 1] == ScalarImmediate && words[j] == Bits(0.3f))
                        {
                            words[i] = Bits(FresnelB);
                            words[i + 2] = Bits(FresnelA);
                            words[j] = Bits(FresnelC);
                            fresnel = true;
                            break;
                        }
                    }
                }
            }

            return waves && fresnel;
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
