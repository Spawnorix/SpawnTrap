using System.Buffers.Binary;

namespace Spawntrap.Integrations.Skies
{
    public static partial class ColorGrade
    {
        private const int OpMadF = 50, OpMulF = 56, OpSample = 69, OpSampleD = 73;
        private const int TypeResource = 7;

        private static uint FloatBits(float f) => (uint)BitConverter.SingleToInt32Bits(f);
        private static uint[] TempOut(int index, uint mask) => new uint[] { 0x00100002 | (mask << 4), (uint)index };
        private static uint[] TempIn(int index, uint swizzle = 0xe4) => new uint[] { 0x00100006 | (swizzle << 4), (uint)index };
        private static uint[] Number(float f) => new[] { 0x00004001u, FloatBits(f) };

        private static uint[] Make(int op, params uint[][] operands)
        {
            int length = 1 + operands.Sum(x => x.Length);
            return new[] { (uint)op | ((uint)length << 24) }.Concat(operands.SelectMany(x => x)).ToArray();
        }

        private static bool IsDerivative(int op) => op is 11 or 12 or (>= 122 and <= 125);

        internal static byte[] SpliceRelief(byte[] pack, string tiled, string mixed, float bumps, out int changed, out int deep)
        {
            byte[] tiledCode = D3DCompiler.Compile(tiled, "ps_5_0"), mixedCode = D3DCompiler.Compile(mixed, "ps_5_0");
            var (names, table, records) = ShaderPack.ReadLayout(pack);
            var output = new MemoryStream();
            output.Write(pack);
            var moved = new Dictionary<int, (int offset, int size)>();
            var seen = new HashSet<int>();
            deep = 0;

            for (int i = 0; i < records; i++)
            {
                int pos = table + i * 64;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 16));
                int size = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 20));
                int nameIndex = BinaryPrimitives.ReadUInt16LittleEndian(pack.AsSpan(pos + 30));
                if (pack[pos + 28] != (byte)'p' || nameIndex >= names.Count || size <= 12 + 32 || !RainPatch.IsSurface(names[nameIndex]) || !seen.Add(offset))
                    continue;

                string name = names[nameIndex];
                bool isTiled = name.StartsWith("DefaultUnifiedTiled"), isMixed = name.StartsWith("DefaultUnifiedDetiled");
                if ((!isTiled && !isMixed && !name.StartsWith("SmoothCluster")) || Encoding.ASCII.GetString(pack, offset + 12, 4) != "DXBC")
                    continue;

                byte[] host = pack.AsSpan(offset + 12, size - 12).ToArray();
                byte[]? result = SpliceDepth(host, isTiled ? tiledCode : isMixed ? mixedCode : null, isTiled && !name.Contains("Hide"), bumps, out bool withDepth);
                if (result is null)
                    continue;

                if (withDepth)
                    deep++;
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

        private static Dictionary<int, int>? MatchInputs(byte[] host, uint[] words, byte[] snippet)
        {
            var map = new Dictionary<int, int>();
            foreach (var (index, need) in new[] { (0, 3u), (2, 7u), (3, 7u), (4, 7u) })
            {
                int from = SignatureRegister(snippet, "TEXCOORD", index), to = SignatureRegister(host, "TEXCOORD", index);
                if (from < 0 || to < 0 || map.ContainsKey(from))
                    return null;

                uint mask = 0;
                for (int i = 2; i < words.Length;)
                {
                    int op = (int)(words[i] & 0x7ff);
                    if (!IsDeclaration(op))
                        break;
                    if (op == OpDclInputPs && ((words[i + 1] >> 12) & 0xff) == TypeInput && words[i + 2] == to)
                        mask |= (words[i + 1] >> 4) & 0xf;
                    i += InstructionLength(words, i);
                }
                if ((mask & need) != need)
                    return null;
                map[from] = to;
            }
            return map;
        }

        private static bool HasTexture(uint[] words, int slot)
        {
            for (int i = 2; i < words.Length; i += InstructionLength(words, i))
            {
                int op = (int)(words[i] & 0x7ff);
                if (!IsDeclaration(op))
                    break;
                if (op == 88 && words[i + 2] == slot)
                    return true;
            }
            return false;
        }

        private static byte[]? SpliceDepth(byte[] dxbc, byte[]? depthCode, bool gradients, float bumps, out bool withDepth)
        {
            withDepth = false;
            var words = ShaderWords(dxbc, out int chunkOffset, out int chunkLength);
            if (!HasTexture(words, 8))
                depthCode = null;

            int hostTemps = 0;
            var buffers = new Dictionary<uint, uint>();
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                if (!IsDeclaration(op))
                    break;
                if (op == OpDclTemps)
                    hostTemps = (int)words[i + 1];
                else if (op == OpDclConstantBuffer)
                    buffers[words[i + 2]] = words[i + 3];
                i += InstructionLength(words, i);
            }
            if (hostTemps == 0)
                return null;

            var snippet = depthCode is null ? null : Snippet(depthCode);
            var inputs = depthCode is null ? null : MatchInputs(dxbc, words, depthCode);
            if (inputs is null || !HasResources(words, snippet!.Resources!) || buffers.GetValueOrDefault(0u) < 25 || buffers.GetValueOrDefault(2u) < 3)
                snippet = null;

            int spot = hostTemps, slopes = hostTemps + 1, scratch = hostTemps + 2;
            int uv = snippet is null ? -1 : SignatureRegister(dxbc, "TEXCOORD", 0);
            var body = new List<uint> { words[0], 0 };
            bool begun = false, any = false;

            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = InstructionLength(words, i);
                var ins = words.AsSpan(i, len).ToArray();
                i += len;

                if (IsDeclaration(op))
                {
                    if (op == OpDclTemps && snippet is not null)
                        ins[1] = (uint)(scratch + snippet.Temps);
                    body.AddRange(ins);
                    continue;
                }

                if (!begun && snippet is not null)
                {
                    var copy = (uint[])snippet.Code.Clone();
                    for (int c = 0; c < copy.Length;)
                    {
                        int n = InstructionLength(copy, c);
                        RewriteOperands(copy, c, n, (type, index) => type switch
                        {
                            TypeInput => (TypeInput, inputs![index]),
                            TypeOutput => (TypeTemp, spot + index),
                            TypeTemp => (TypeTemp, scratch + index),
                            _ => (type, index)
                        });
                        c += n;
                    }
                    body.AddRange(copy);
                    any = withDepth = true;
                }
                begun = true;

                if (snippet is not null && !IsDerivative(op))
                    RewriteOperands(ins, 0, len, (type, index) => type == TypeInput && index == uv ? (TypeTemp, spot) : (type, index));

                if (op != OpSample && op != OpSampleD)
                {
                    body.AddRange(ins);
                    continue;
                }

                var o = OperandStarts(ins, 0, len);
                uint slot = ((ins[o[2]] >> 12) & 0xff) == TypeResource ? ins[o[2] + 1] : 99;
                bool toTemp = ((ins[o[0]] >> 12) & 0xff) == TypeTemp;
                int target = (int)ins[o[0] + 1];
                uint mask = (ins[o[0]] >> 4) & 0xf;

                if (snippet is not null && gradients && op == OpSample && slot is 0 or 3 or 4 or 5)
                {
                    ins = ins.Concat(TempIn(slopes, 0x04)).Concat(TempIn(slopes, 0x0e)).ToArray();
                    ins[0] = (ins[0] & ~0x7f0007ffu) | OpSampleD | ((uint)ins.Length << 24);
                }
                body.AddRange(ins);

                if (toTemp && slot == 3 && snippet is not null && (mask & 7) == 7)
                    body.AddRange(Make(OpMulF, TempOut(target, 7), TempIn(target), TempIn(spot, 0xaa)));

                if (toTemp && slot == 4 && System.Numerics.BitOperations.PopCount(mask) == 2)
                {
                    body.AddRange(Make(OpMadF, TempOut(target, mask), TempIn(target), Number(bumps), Number(0.5f - (0.5f * bumps))));
                    any = true;
                }
            }

            if (!any)
                return null;

            body[1] = (uint)body.Count;
            var bytes = new byte[body.Count * 4];
            for (int i = 0; i < body.Count; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), body[i]);
            return ReplaceChunk(dxbc, chunkOffset, chunkLength, bytes);
        }
    }
}