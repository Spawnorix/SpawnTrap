using System.Buffers.Binary;

namespace Spawntrap.Integrations.Skies
{
    public static partial class ColorGrade
    {
        private const int OpAdd = 0, OpDp3 = 16;
        private const float DetailMark = -7.25f;

        private static uint[] Numbers(float x, float y, float z, float w) => new[] { 0x00004002u, FloatBits(x), FloatBits(y), FloatBits(z), FloatBits(w) };

        private static uint Spread(int component) => (uint)(component * 0x55);

        private static int OperandType(uint[] words, int at) => (int)((words[at] >> 12) & 0xff);

        private static uint OperandMask(uint[] words, int at) => (words[at] >> 4) & 0xf;

        private static int FirstComponent(uint[] words, int at) => (int)((words[at] >> 4) & 0x3);

        private static int IndexAt(uint[] words, int at)
        {
            int spot = at + 1;
            if ((words[at] & 0x80000000u) != 0)
            {
                while ((words[spot] & 0x80000000u) != 0) spot++;
                spot++;
            }
            return (int)words[spot];
        }

        private static bool IsNegated(uint[] words, int at) => (words[at] & 0x80000000u) != 0 && ((words[at + 1] >> 6) & 0xff) == 1;

        private static uint[] Aligned(uint[] words, int at, uint mask)
        {
            uint swizzle = (words[at] >> 4) & 0xff, picked = 0;
            int place = 0;
            for (int c = 0; c < 4; c++)
                if ((mask & (1u << c)) != 0)
                    picked |= ((swizzle >> (c * 2)) & 3) << (place++ * 2);
            return TempIn(IndexAt(words, at), picked);
        }

        private static bool IsNumber(uint[] words, int at, float value) =>
            OperandType(words, at) == 4 && words[at + 1] == FloatBits(value);

        private static int DetailRegister(uint[] words)
        {
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff), len = InstructionLength(words, i);
                if (op == OpMov && len == 8 && words[i + 3] == 0x00004002u && words[i + 7] == FloatBits(DetailMark))
                    return (int)words[i + 2];
                i += len;
            }
            return -1;
        }

        internal static byte[] SpliceMaterials(byte[] pack, string[] sources, out int changed)
        {
            var snippets = sources.Select(x => LoadShadow(x, 6)).ToArray();
            var (names, table, records) = ShaderPack.ReadLayout(pack);
            var output = new MemoryStream();
            output.Write(pack);
            var moved = new Dictionary<int, (int offset, int size)>();
            var seen = new HashSet<int>();

            for (int i = 0; i < records; i++)
            {
                int pos = table + i * 64;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 16));
                int size = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 20));
                int nameIndex = BinaryPrimitives.ReadUInt16LittleEndian(pack.AsSpan(pos + 30));
                if (pack[pos + 28] != (byte)'p' || nameIndex >= names.Count || size <= 12 + 32 || !RainPatch.IsSurface(names[nameIndex]) || !seen.Add(offset) || Encoding.ASCII.GetString(pack, offset + 12, 4) != "DXBC")
                    continue;

                byte[]? result = SpliceMaterial(pack.AsSpan(offset + 12, size - 12).ToArray(), names[nameIndex], snippets);
                if (result is null)
                    continue;

                var blob = new byte[12 + result.Length];
                Array.Copy(pack, offset, blob, 0, 12);
                result.CopyTo(blob, 12);
                moved[offset] = ((int)output.Length, blob.Length);
                output.Write(blob);
            }

            byte[] data = output.ToArray();
            for (int i = 0; i < records; i++)
            {
                int pos = table + i * 64;
                if (!moved.TryGetValue(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos + 16)), out var m))
                    continue;
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 16), m.offset);
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 20), m.size);
            }

            changed = moved.Count;
            return data;
        }

        private static byte[]? SpliceMaterial(byte[] dxbc, string name, ShadowSnippet[] snippets)
        {
            var words = ShaderWords(dxbc, out int chunkOffset, out int chunkLength);
            int hostTemps = 0;
            bool tiling = false;
            var starts = new List<int>();
            for (int i = 2; i < words.Length; i += InstructionLength(words, i))
            {
                int op = (int)(words[i] & 0x7ff);
                if (op == OpDclTemps)
                    hostTemps = (int)words[i + 1];
                else if (op == OpDclConstantBuffer && words[i + 2] == 2)
                    tiling = words[i + 3] >= 1;
                if (!IsDeclaration(op))
                    starts.Add(i);
            }
            if (hostTemps == 0)
                return null;

            int roughAt = -1, roughReg = -1, roughPart = 0;
            int bounceAt = -1;
            uint[]? normalFrom = null, viewFrom = null;
            var doubled = new HashSet<(int, int)>();
            for (int k = 0; k < starts.Count && (roughAt < 0 || bounceAt < 0); k++)
            {
                int at = starts[k], op = (int)(words[at] & 0x7ff), len = InstructionLength(words, at);
                if (op != OpAdd && op != OpMadF)
                    continue;

                var o = OperandStarts(words, at, len);
                if (OperandType(words, o[0]) != TypeTemp)
                    continue;

                if (op == OpAdd)
                {
                    if (System.Numerics.BitOperations.PopCount(OperandMask(words, o[0])) == 1 && OperandType(words, o[1]) == TypeTemp && OperandType(words, o[2]) == TypeTemp
                        && words[o[1]] == words[o[2]] && words[o[1] + 1] == words[o[2] + 1])
                        doubled.Add((IndexAt(words, o[0]), System.Numerics.BitOperations.TrailingZeroCount(OperandMask(words, o[0]))));
                    continue;
                }

                if (roughAt < 0 && IsNumber(words, o[2], 0.911f) && IsNumber(words, o[3], 0.089f) && System.Numerics.BitOperations.PopCount(OperandMask(words, o[0])) == 1)
                {
                    roughAt = at;
                    roughReg = IndexAt(words, o[0]);
                    roughPart = System.Numerics.BitOperations.TrailingZeroCount(OperandMask(words, o[0]));
                }
                else if (bounceAt < 0 && System.Numerics.BitOperations.PopCount(OperandMask(words, o[0])) == 3 && OperandType(words, o[1]) == TypeTemp && OperandType(words, o[2]) == TypeTemp && OperandType(words, o[3]) == TypeTemp
                    && IsNegated(words, o[2]) && IsNegated(words, o[3]) && doubled.Contains((IndexAt(words, o[2]), FirstComponent(words, o[2]))))
                {
                    bounceAt = at;
                    normalFrom = Aligned(words, o[1], OperandMask(words, o[0]));
                    viewFrom = Aligned(words, o[3], OperandMask(words, o[0]));
                }
            }
            if (roughAt < 0 || bounceAt < 0)
                return null;

            int point = Math.Max(roughAt, bounceAt);
            foreach (int at in starts.Where(x => x > roughAt && x <= point))
            {
                var o = OperandStarts(words, at, InstructionLength(words, at));
                if (o.Count > 0 && OperandType(words, o[0]) == TypeTemp && IndexAt(words, o[0]) == roughReg && (OperandMask(words, o[0]) & (1u << roughPart)) != 0)
                    return null;
            }
            bool isMixed = name.StartsWith("DefaultUnifiedDetiled"), isTiled = name.StartsWith("DefaultUnifiedTiled");
            int first = hostTemps, second = hostTemps + 1, normal = hostTemps + 2, view = hostTemps + 3, rough = hostTemps + 4;
            int detail = hostTemps + 5, light = hostTemps + 6, scratch = hostTemps + 7;

            var before = new Dictionary<int, List<uint>>();
            var after = new Dictionary<int, List<uint>>();
            List<uint> Spot(Dictionary<int, List<uint>> map, int at) => map.TryGetValue(at, out var list) ? list : map[at] = new List<uint>();

            int slotWanted = isMixed || isTiled ? 4 : 5, caught = 0, colours = 0;
            bool weighed = false;
            var levels = new HashSet<(int, int)>();
            bool Is2D(int slot) => HasFlatTexture(words, slot);

            for (int k = 0; k < starts.Count; k++)
            {
                int at = starts[k], op = (int)(words[at] & 0x7ff), len = InstructionLength(words, at);
                if (op != OpSample && op != OpSampleD && op != OpSampleL && op != OpMadF && op != OpMulF)
                    continue;

                var o = OperandStarts(words, at, len);
                if (op == OpMadF)
                {
                    if (isMixed && colours == 2 && !weighed && at < point && OperandMask(words, o[0]) == 0xf && OperandType(words, o[1]) == TypeTemp)
                    {
                        Spot(before, at).AddRange(Make(OpMov, TempOut(second, 8), words[o[1]..o[2]]));
                        weighed = true;
                    }
                    continue;
                }

                if (op == OpMulF)
                {
                    if (at > point && OperandType(words, o[0]) == TypeTemp && OperandType(words, o[1]) == TypeTemp && IndexAt(words, o[1]) == roughReg
                        && FirstComponent(words, o[1]) == roughPart && IsNumber(words, o[2], 5f))
                        levels.Add((IndexAt(words, o[0]), System.Numerics.BitOperations.TrailingZeroCount(OperandMask(words, o[0]))));
                    continue;
                }

                if (OperandType(words, o[2]) != TypeResource)
                    continue;
                int slot = (int)words[o[2] + 1];
                if (slot == 3 && at < point)
                    colours++;

                if (slot == slotWanted && at < point && caught < (isMixed ? 2 : 1) && Is2D(slot))
                {
                    Spot(before, at).AddRange(Make(OpMov, TempOut(caught == 0 ? first : second, 3), words[o[1]..o[2]]));
                    caught++;
                }

                if (slot == 10 && op == OpSample && Is2D(10) && OperandType(words, o[0]) == TypeTemp && System.Numerics.BitOperations.PopCount(OperandMask(words, o[0])) == 1)
                    Spot(after, at).AddRange(Make(OpMov, TempOut(light, 4), TempIn(IndexAt(words, o[0]), Spread(System.Numerics.BitOperations.TrailingZeroCount(OperandMask(words, o[0]))))));

                if (at > point && op == OpSampleL && (slot is 2 or 14 or 15) && OperandType(words, o[4]) == TypeTemp && OperandType(words, o[0]) == TypeTemp
                    && levels.Contains((IndexAt(words, o[4]), FirstComponent(words, o[4]))))
                {
                    int target = IndexAt(words, o[0]);
                    uint mask = OperandMask(words, o[0]);
                    Spot(after, at).AddRange(Make(OpMulF, TempOut(target, mask), TempIn(target), TempIn(light, Spread(1))));
                    Spot(after, at).AddRange(Make(OpMulF, TempOut(target, mask), TempIn(target), TempIn(light, Spread(2))));
                }
            }

            int base2 = SignatureRegister(dxbc, "TEXCOORD", 0);
            var kind = MaterialPatch.Kind.Plain;
            if (isMixed && caught == 2 && weighed && base2 >= 0 && HasResources(words, snippets[1].Code.Resources!))
                kind = MaterialPatch.Kind.Mixed;
            else if (isTiled && caught == 1 && tiling && base2 >= 0 && HasResources(words, snippets[0].Code.Resources!))
                kind = MaterialPatch.Kind.Tiled;
            else if (!isMixed && !isTiled && caught == 1 && HasResources(words, snippets[2].Code.Resources!))
                kind = MaterialPatch.Kind.Mapped;

            var use = snippets[(int)kind];
            int[] slots = { first, second, normal, view, rough, -1 };
            var graft = (uint[])use.Code.Code.Clone();
            for (int i = 0; i < graft.Length;)
            {
                int n = InstructionLength(graft, i);
                RewriteOperands(graft, i, n, (type, index) => type switch
                {
                    TypeInput => Array.IndexOf(use.Inputs, index) is var which && which == 5 ? (TypeInput, base2) : (TypeTemp, slots[which]),
                    TypeOutput => (TypeTemp, index == 0 ? detail : scratch),
                    TypeTemp => (TypeTemp, scratch + 1 + index),
                    _ => (type, index)
                });
                i += n;
            }

            Spot(before, bounceAt).AddRange(Make(OpMov, TempOut(normal, 7), normalFrom!));
            Spot(before, bounceAt).AddRange(Make(OpMov, TempOut(view, 7), viewFrom!));
            var tail = Spot(after, point);
            tail.AddRange(Make(OpMov, TempOut(rough, 1), TempIn(roughReg, Spread(roughPart))));
            tail.AddRange(graft);
            tail.AddRange(Make(OpMov, TempOut(roughReg, 1u << roughPart), TempIn(scratch, Spread(0))));
            tail.AddRange(Make(OpMov, TempOut(light, 2), TempIn(scratch, Spread(1))));

            var body = new List<uint> { words[0], 0 };
            bool begun = false;
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff), len = InstructionLength(words, i);
                var ins = words.AsSpan(i, len).ToArray();
                if (op == OpDclTemps)
                    ins[1] = (uint)(scratch + 1 + use.Code.Temps);
                if (!begun && !IsDeclaration(op))
                {
                    body.AddRange(Make(OpMov, TempOut(detail, 0xf), Numbers(0f, 0f, 0f, DetailMark)));
                    body.AddRange(Make(OpMov, TempOut(light, 0xf), Numbers(1f, 1f, 1f, 1f)));
                    begun = true;
                }
                if (before.TryGetValue(i, out var head))
                    body.AddRange(head);
                body.AddRange(ins);
                if (after.TryGetValue(i, out var rest))
                    body.AddRange(rest);
                i += len;
            }

            body[1] = (uint)body.Count;
            var bytes = new byte[body.Count * 4];
            for (int i = 0; i < body.Count; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), body[i]);
            return ReplaceChunk(dxbc, chunkOffset, chunkLength, bytes);
        }

        private static bool HasFlatTexture(uint[] words, int slot)
        {
            for (int i = 2; i < words.Length; i += InstructionLength(words, i))
            {
                int op = (int)(words[i] & 0x7ff);
                if (!IsDeclaration(op))
                    break;
                if (op == OpDclResource && words[i + 2] == slot)
                    return ((words[i] >> 11) & 0x1f) == 3;
            }
            return false;
        }
    }
}