using System.Buffers.Binary;
using System.Globalization;

namespace Spawntrap.Integrations.Skies
{
    public static class ColorGrade
    {
        public record Preset(string Key, string Label, float Saturation, float Vibrance, float Contrast,
            float[] Tint, float[] Shadows, float[] Highlights);

        private static readonly float[] None = { 0f, 0f, 0f };
        private static readonly float[] White = { 1f, 1f, 1f };

        public static readonly Preset[] Presets =
        {
            new("natural", "Natural", 0.86f, 0.16f, 0.2f, White,
                new[] { -0.006f, 0f, 0.008f }, new[] { 0.01f, 0.004f, -0.008f }),
            new("vivid", "Vivid", 1.12f, 0.35f, 0.35f, White, None, None),
            new("cinematic", "Cinematic", 1.0f, 0.15f, 0.5f, new[] { 1.02f, 1.0f, 0.97f },
                new[] { -0.02f, 0.008f, 0.03f }, new[] { 0.03f, 0.008f, -0.03f }),
            new("warm", "Warm", 1.08f, 0.2f, 0.25f, new[] { 1.06f, 1.0f, 0.9f }, None, None),
            new("cool", "Cool", 1.05f, 0.2f, 0.3f, new[] { 0.93f, 1.0f, 1.08f }, None, None),
        };

        public static Preset? Get(string? key) => Presets.FirstOrDefault(x => x.Key == key);

        private static string F(float f) => f.ToString("0.0#####", CultureInfo.InvariantCulture);
        private static string V(float[] v) => $"float3({F(v[0])}, {F(v[1])}, {F(v[2])})";

        public static string Source(Preset p) => $@"
float4 main(float4 c : TEXCOORD0) : SV_Target
{{
    float3 x = max(c.rgb, 0);
    float l = dot(x, float3(0.2126, 0.7152, 0.0722));

    // saturation, plus vibrance: dull colors get more of a boost than already-strong ones
    float s = max(x.r, max(x.g, x.b)) - min(x.r, min(x.g, x.b));
    x = lerp(l.xxx, x, {F(p.Saturation)} + {F(p.Vibrance)} * (1 - saturate(s)));

    // contrast as a soft S-curve, so blacks and whites don't clip
    float3 y = saturate(x);
    x = lerp(x, y * y * (3 - 2 * y) + (x - y), {F(p.Contrast)});

    // split toning: shadows and highlights tinted separately
    x += lerp({V(p.Shadows)}, {V(p.Highlights)}, saturate(l));
    x *= {V(p.Tint)};

    return float4(max(x, 0), c.a);
}}";

        private const int OpRet = 62, OpRetc = 63, OpCustomData = 53, OpDclTemps = 104;
        private const int TypeTemp = 0, TypeInput = 1, TypeOutput = 2;

        private static bool IsDeclaration(int op) => op == OpCustomData || (op >= 88 && op <= 106) || (op >= 143 && op <= 163) || op == 206;

        private static bool IsTarget(string name) => name.StartsWith("ImageProcess") || name.StartsWith("FXCompositing");

        public static byte[] Apply(byte[] pack, Preset preset, out int changed) =>
            GraftAll(pack, Source(preset), IsTarget, out changed);

        public static byte[] GraftAll(byte[] pack, string source, Func<string, bool> isTarget, out int changed, bool keepInputs = false)
        {
            var snippet = Snippet(D3DCompiler.Compile(source, "ps_5_0"));

            var (nameList, table, records) = ShaderPack.ReadLayout(pack);

            var output = new MemoryStream();
            output.Write(pack);
            var moved = new Dictionary<int, (int offset, int size)>();

            for (int i = 0; i < records; i++)
            {
                int pos = table + i * 64;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 16));
                int size = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 20));
                int nameIndex = BinaryPrimitives.ReadUInt16LittleEndian(pack.AsSpan(pos + 30));
                byte stage = pack[pos + 28];

                if (stage != (byte)'p' || nameIndex >= nameList.Count || !isTarget(nameList[nameIndex]) || moved.ContainsKey(offset))
                    continue;

                if (size <= 12 + 32 || Encoding.ASCII.GetString(pack, offset + 12, 4) != "DXBC")
                    continue;

                byte[]? grafted = Graft(pack.AsSpan(offset + 12, size - 12).ToArray(), snippet, keepInputs);
                if (grafted is null)
                    continue;

                var blob = new byte[12 + grafted.Length];
                Array.Copy(pack, offset, blob, 0, 12);
                grafted.CopyTo(blob, 12);

                moved[offset] = ((int)output.Length, blob.Length);
                output.Write(blob);
            }

            byte[] data = output.ToArray();

            for (int i = 0; i < records; i++)
            {
                int pos = table + i * 64;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos + 16));
                if (!moved.TryGetValue(offset, out var m))
                    continue;

                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 16), m.offset);
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 20), m.size);
            }

            changed = moved.Count;
            return data;
        }

        public static byte[]? GraftShader(byte[] dxbc, Preset preset) =>
            Graft(dxbc, Snippet(D3DCompiler.Compile(Source(preset), "ps_5_0")));

        private record SnippetCode(uint[] Code, int Temps);

        private static SnippetCode Snippet(byte[] dxbc)
        {
            var words = ShaderWords(dxbc, out _, out _);
            var code = new List<uint>();
            int temps = 0;

            int i = 2;
            while (i < words.Length)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = InstructionLength(words, i);

                if (op == OpDclTemps)
                    temps = (int)words[i + 1];
                else if (op == OpRet || op == OpRetc)
                    break;
                else if (!IsDeclaration(op))
                    code.AddRange(words.AsSpan(i, len).ToArray());

                i += len;
            }

            return new SnippetCode(code.ToArray(), temps);
        }

        private static byte[]? Graft(byte[] dxbc, SnippetCode snippet, bool keepInputs = false)
        {
            var words = ShaderWords(dxbc, out int chunkOffset, out int chunkLength);

            int hostTemps = 0, tempsAt = -1, lastDecl = 2;
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = InstructionLength(words, i);
                if (op == OpDclTemps) { hostTemps = (int)words[i + 1]; tempsAt = i; }
                if (IsDeclaration(op)) lastDecl = i + len;
                else break;
                i += len;
            }

            int result = hostTemps;
            int snippetBase = hostTemps + 1;

            var graft = (uint[])snippet.Code.Clone();
            for (int i = 0; i < graft.Length;)
            {
                int len = InstructionLength(graft, i);
                RewriteOperands(graft, i, len, (type, index) => type switch
                {
                    TypeInput => keepInputs && index != 0 ? (type, index) : (TypeTemp, result),
                    TypeTemp => (TypeTemp, snippetBase + index),
                    _ => (type, index)
                });
                i += len;
            }

            var body = new List<uint>();
            bool wroteOutput = false;

            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = InstructionLength(words, i);
                var ins = words.AsSpan(i, len).ToArray();

                if (!IsDeclaration(op))
                {
                    if (op == OpRet || op == OpRetc)
                    {
                        body.AddRange(graft);
                    }
                    else
                    {
                        RewriteOperands(ins, 0, len, (type, index) =>
                        {
                            if (type == TypeOutput && index == 0)
                            {
                                wroteOutput = true;
                                return (TypeTemp, result);
                            }
                            return (type, index);
                        });
                    }
                }

                body.AddRange(ins);
                i += len;
            }

            if (!wroteOutput)
                return null;

            int newTemps = snippetBase + snippet.Temps;
            var head = new List<uint> { words[0], 0 };

            var all = body;
            if (tempsAt >= 0)
            {
                for (int i = 0; i < all.Count;)
                {
                    int op = (int)(all[i] & 0x7ff);
                    int len = InstructionLength(all, i);
                    if (op == OpDclTemps) { all[i + 1] = (uint)newTemps; break; }
                    i += len;
                }
            }
            else
            {
                int at = lastDecl - 2;
                all.InsertRange(at, new uint[] { (uint)OpDclTemps | (2u << 24), (uint)newTemps });
            }

            head.AddRange(all);
            head[1] = (uint)head.Count;

            byte[] code = new byte[head.Count * 4];
            for (int i = 0; i < head.Count; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan(i * 4), head[i]);

            return ReplaceChunk(dxbc, chunkOffset, chunkLength, code);
        }

        #region DXBC plumbing

        internal static uint[] ShaderWords(byte[] dxbc, out int chunkOffset, out int chunkLength)
        {
            int chunks = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(28));
            for (int c = 0; c < chunks; c++)
            {
                int at = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(32 + c * 4));
                string tag = Encoding.ASCII.GetString(dxbc, at, 4);
                if (tag != "SHEX" && tag != "SHDR")
                    continue;

                chunkOffset = at;
                chunkLength = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(at + 4));
                int count = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(at + 8 + 4));
                var words = new uint[count];
                for (int i = 0; i < count; i++)
                    words[i] = BinaryPrimitives.ReadUInt32LittleEndian(dxbc.AsSpan(at + 8 + i * 4));
                return words;
            }

            throw new Exception("no shader code chunk");
        }

        internal static int InstructionLength(IReadOnlyList<uint> words, int i)
        {
            uint token = words[i];
            int op = (int)(token & 0x7ff);
            if (op == OpCustomData)
                return (int)words[i + 1];
            int len = (int)((token >> 24) & 0x7f);
            if (len == 0)
                throw new Exception($"zero-length instruction (opcode {op})");
            return len;
        }

        private static void RewriteOperands(uint[] w, int start, int len, Func<int, int, (int type, int index)> map)
        {
            int end = start + len;
            int i = start + 1;

            if ((w[start] & 0x80000000u) != 0)
            {
                while (i < end && (w[i] & 0x80000000u) != 0) i++;
                i++;
            }

            while (i < end)
                i = Operand(w, i, map);
        }

        internal static List<int> OperandStarts(uint[] w, int start, int len)
        {
            var starts = new List<int>();
            int end = start + len;
            int i = start + 1;

            if ((w[start] & 0x80000000u) != 0)
            {
                while (i < end && (w[i] & 0x80000000u) != 0) i++;
                i++;
            }

            while (i < end)
            {
                starts.Add(i);
                i = Operand(w, i, (t, x) => (t, x));
            }

            return starts;
        }

        private static int Operand(uint[] w, int i, Func<int, int, (int type, int index)> map)
        {
            uint token = w[i];
            int type = (int)((token >> 12) & 0xff);
            int dims = (int)((token >> 20) & 0x3);
            int comps = (int)(token & 0x3);
            int at = i + 1;

            if ((token & 0x80000000u) != 0)
            {
                while ((w[at] & 0x80000000u) != 0) at++;
                at++;
            }

            if (type == 4)
                return at + (comps == 2 ? 4 : 1);
            if (type == 5)
                return at + (comps == 2 ? 8 : 2);

            for (int d = 0; d < dims; d++)
            {
                int repr = (int)((token >> (22 + d * 3)) & 0x7);

                if (d == 0 && dims == 1 && repr == 0)
                {
                    var (newType, newIndex) = map(type, (int)w[at]);
                    if (newType != type)
                        w[i] = (w[i] & ~(0xffu << 12)) | ((uint)newType << 12);
                    w[at] = (uint)newIndex;
                }

                at += repr switch
                {
                    0 => 1,
                    1 => 2,
                    _ => 0
                };

                if (repr == 3) at += 1;
                if (repr == 4) at += 2;
                if (repr >= 2) at = Operand(w, at, (t, x) => (t, x));
            }

            return at;
        }

        internal static byte[] ReplaceChunk(byte[] dxbc, int chunkOffset, int chunkLength, byte[] code)
        {
            int chunks = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(28));
            int delta = code.Length - chunkLength;

            var output = new byte[dxbc.Length + delta];
            int headerEnd = 32 + chunks * 4;
            Array.Copy(dxbc, 0, output, 0, chunkOffset + 4);
            BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(chunkOffset + 4), code.Length);
            code.CopyTo(output, chunkOffset + 8);
            int after = chunkOffset + 8 + chunkLength;
            Array.Copy(dxbc, after, output, after + delta, dxbc.Length - after);

            BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(24), output.Length);
            for (int c = 0; c < chunks; c++)
            {
                int at = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(32 + c * 4));
                if (at > chunkOffset)
                    BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(32 + c * 4), at + delta);
            }

            var hash = GlossPatch.Checksum(output.AsSpan(20));
            for (int k = 0; k < 4; k++)
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(4 + k * 4), hash[k]);

            return output;
        }

        #endregion
    }
}
