using System.Buffers.Binary;
using System.Globalization;

namespace Spawntrap.Integrations.Skies
{
    public static partial class ColorGrade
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

    float s = max(x.r, max(x.g, x.b)) - min(x.r, min(x.g, x.b));
    x = lerp(l.xxx, x, {F(p.Saturation)} + {F(p.Vibrance)} * (1 - saturate(s)));

    float3 y = saturate(x);
    x = lerp(x, y * y * (3 - 2 * y) + (x - y), {F(p.Contrast)});

    x += lerp({V(p.Shadows)}, {V(p.Highlights)}, saturate(l));
    x *= {V(p.Tint)};

    return float4(max(x, 0), c.a);
}}";

        private const int OpRet = 62, OpRetc = 63, OpCustomData = 53, OpDclTemps = 104;
        private const int TypeTemp = 0, TypeInput = 1, TypeOutput = 2, TypeConstantBuffer = 8;

        private static bool IsDeclaration(int op) => op == OpCustomData || (op >= 88 && op <= 106) || (op >= 143 && op <= 163) || op == 206;

        private static bool IsTarget(string name) => name.StartsWith("ImageProcess") || name.StartsWith("FXCompositing");

        public static byte[] Apply(byte[] pack, Preset preset, out int changed) =>
            GraftAll(pack, Source(preset), IsTarget, out changed);

        public static byte[] GraftAll(byte[] pack, string source, Func<string, bool> isTarget, out int changed, bool keepInputs = false) =>
            GraftAll(pack, new[] { source }, isTarget, out changed, keepInputs);

        public static byte[] GraftAll(byte[] pack, IReadOnlyList<string> sources, Func<string, bool> isTarget, out int changed, bool keepInputs = false, IReadOnlyList<string>? linearSources = null)
        {
            var snippets = sources.Select(x => Snippet(D3DCompiler.Compile(x, "ps_5_0"))).ToList();
            var linearSnippets = linearSources?.Select(x => Snippet(D3DCompiler.Compile(x, "ps_5_0"))).ToList();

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

                byte[] host = pack.AsSpan(offset + 12, size - 12).ToArray();
                byte[]? grafted = null;
                foreach (var snippet in linearSnippets is null || OutputsDisplayColour(host) ? snippets : linearSnippets)
                {
                    grafted = Graft(host, snippet, keepInputs);
                    if (grafted is not null)
                        break;
                }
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

        private record SnippetCode(uint[] Code, int Temps, int ColourReg = 0, int PosReg = -1, uint[]? PosDecl = null, uint CbSize = 0, List<uint[]>? Resources = null, int GridReg = -1, int ViewReg = -1, int DetailReg = -1);

        private const int OpDclInputPs = 98, OpDclInputPsSiv = 100, OpDclOutput = 101, OpDclConstantBuffer = 89, OpDclResource = 88, OpDclSampler = 90;

        private static SnippetCode Snippet(byte[] dxbc)
        {
            var words = ShaderWords(dxbc, out _, out _);
            var code = new List<uint>();
            int temps = 0, colourReg = 0, posReg = -1;
            int gridReg = SignatureRegister(dxbc, "TEXCOORD", 1);
            int viewReg = SignatureRegister(dxbc, "TEXCOORD", 2);
            int detailReg = SignatureRegister(dxbc, "TEXCOORD", 3);
            uint[]? posDecl = null;
            uint cbSize = 0;
            var resources = new List<uint[]>();

            int i = 2, depth = 0;
            while (i < words.Length)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = InstructionLength(words, i);

                if (op == 31 || op == 48 || op == 76) depth++;
                else if (op == 21 || op == 22 || op == 23) depth--;
                else if ((op == OpRet || op == OpRetc) && depth != 0)
                    throw new InvalidOperationException("Grafted snippets can't return early");

                if (op == OpDclInputPs && ((words[i + 1] >> 12) & 0xff) == TypeInput)
                {
                    if ((int)words[i + 2] != gridReg && (int)words[i + 2] != viewReg && (int)words[i + 2] != detailReg)
                        colourReg = (int)words[i + 2];
                }
                else if (op == OpDclInputPsSiv && ((words[i + 1] >> 12) & 0xff) == TypeInput && words[i + 3] == 1)
                {
                    posReg = (int)words[i + 2];
                    posDecl = words.AsSpan(i, len).ToArray();
                }
                else if (op == OpDclConstantBuffer && words[i + 2] == 0)
                    cbSize = words[i + 3];
                else if (op == OpDclResource || op == OpDclSampler)
                    resources.Add(words.AsSpan(i, len).ToArray());

                if (op == OpDclTemps)
                    temps = (int)words[i + 1];
                else if (op == OpRet || op == OpRetc)
                    break;
                else if (!IsDeclaration(op))
                    code.AddRange(words.AsSpan(i, len).ToArray());

                i += len;
            }

            return new SnippetCode(code.ToArray(), temps, colourReg, posReg, posDecl, cbSize, resources, gridReg, viewReg, detailReg);
        }

        private static byte[]? Graft(byte[] dxbc, SnippetCode snippet, bool keepInputs = false)
        {
            bool positioned = snippet.PosReg >= 0;
            if (positioned)
            {
                dxbc = (byte[])dxbc.Clone();
                if (!MarkPositionUsed(dxbc, (int)((snippet.PosDecl![1] >> 4) & 0xf)))
                    return null;
            }

            var words = ShaderWords(dxbc, out int chunkOffset, out int chunkLength);
            if (snippet.Resources is { Count: > 0 } && !HasResources(words, snippet.Resources))
                return null;
            if (positioned)
                words = PrepareForPosition(words, snippet);

            int hostGrid = -1;
            if (positioned && snippet.GridReg >= 0)
            {
                hostGrid = HostGridRegister(words);
                if (hostGrid < 0)
                    return null;
            }

            int hostView = -1, hostWorld = -1;
            if (positioned && snippet.ViewReg >= 0)
            {
                if (hostGrid < 0)
                    return null;
                if (HostSelfDot(words, hostGrid + 1))
                    hostView = hostGrid + 1;
                else if (SignatureRegister(dxbc, "TEXCOORD", 3) == hostGrid && SignatureRegister(dxbc, "TEXCOORD", 4) == hostGrid + 1
                    && ReadWorldInput(dxbc, words, hostGrid + 1))
                    hostWorld = hostGrid + 1;
                else
                    return null;
            }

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
            int worldView = snippetBase + snippet.Temps;
            int detail = snippet.DetailReg >= 0 ? DetailRegister(words) : -1;
            bool blank = snippet.DetailReg >= 0 && detail < 0;
            if (blank)
                detail = worldView + 1;

            var graft = (uint[])snippet.Code.Clone();
            for (int i = 0; i < graft.Length;)
            {
                int len = InstructionLength(graft, i);
                RewriteOperands(graft, i, len, (type, index) => type switch
                {
                    TypeInput when positioned => index == snippet.PosReg ? (TypeInput, 0)
                        : hostGrid >= 0 && index == snippet.GridReg ? (TypeInput, hostGrid)
                        : hostView >= 0 && index == snippet.ViewReg ? (TypeInput, hostView)
                        : hostWorld >= 0 && index == snippet.ViewReg ? (TypeTemp, worldView)
                        : detail >= 0 && index == snippet.DetailReg ? (TypeTemp, detail)
                        : (TypeTemp, result),
                    TypeInput => keepInputs && index != 0 ? (type, index) : (TypeTemp, result),
                    TypeTemp => (TypeTemp, snippetBase + index),
                    _ => (type, index)
                });
                i += len;
            }

            if (hostWorld >= 0)
                graft = new uint[] { 0x09000000, 0x00100072, (uint)worldView, 0x80101246, 0x00000041, (uint)hostWorld, 0x00208246, 0, 11 }.Concat(graft).ToArray();

            if (blank)
                graft = Make(OpMov, TempOut(detail, 0xf), Numbers(0f, 0f, 0f, 0f)).Concat(graft).ToArray();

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

            int newTemps = blank ? detail + 1 : worldView + (hostWorld >= 0 ? 1 : 0);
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

        internal static bool OutputsDisplayColour(byte[] dxbc)
        {
            const int OpMul = 56, OpSqrt = 75;
            var words = ShaderWords(dxbc, out _, out _);
            int since = int.MaxValue;
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = InstructionLength(words, i);
                if (op == OpSqrt && since <= 6)
                    return true;
                if (since < int.MaxValue)
                    since++;
                if (op == OpMul && (words[i] & 0x2000) != 0)
                {
                    foreach (int s in OperandStarts(words, i, len))
                    {
                        uint token = words[s];
                        if (((token >> 12) & 0xff) == TypeConstantBuffer && ((token >> 20) & 0x3) == 2 && ((token >> 4) & 0xff) == 0x55 && words[s + 1] == 0 && words[s + 2] == 20)
                            since = 0;
                    }
                }
                i += len;
            }
            return false;
        }

        private static bool HasResources(uint[] words, List<uint[]> wanted)
        {
            var have = new List<uint[]>();
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = InstructionLength(words, i);
                if (!IsDeclaration(op))
                    break;
                if (op == OpDclResource || op == OpDclSampler)
                    have.Add(words.AsSpan(i, len).ToArray());
                i += len;
            }
            return wanted.All(w => have.Any(h => h.AsSpan().SequenceEqual(w)));
        }

        private static int SignatureRegister(byte[] dxbc, string semantic, int semanticIndex)
        {
            int chunks = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(28));
            for (int c = 0; c < chunks; c++)
            {
                int at = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(32 + c * 4));
                string tag = Encoding.ASCII.GetString(dxbc, at, 4);
                if (tag != "ISGN" && tag != "ISG1")
                    continue;

                int body = at + 8;
                int count = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(body));
                int size = tag == "ISG1" ? 32 : 24;
                int first = tag == "ISG1" ? 4 : 0;
                for (int e = 0; e < count; e++)
                {
                    int el = body + 8 + e * size + first;
                    int nameAt = body + BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(el));
                    int end = nameAt;
                    while (end < dxbc.Length && dxbc[end] != 0) end++;
                    string name = Encoding.ASCII.GetString(dxbc, nameAt, end - nameAt);
                    int index = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(el + 4));
                    if (string.Equals(name, semantic, StringComparison.OrdinalIgnoreCase) && index == semanticIndex)
                        return BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(el + 16));
                }
                return -1;
            }
            return -1;
        }

        private static int HostGridRegister(uint[] words)
        {
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = InstructionLength(words, i);
                if (!IsDeclaration(op) && op != OpCustomData)
                {
                    int input = -1;
                    bool bounds = false;
                    foreach (int s in OperandStarts(words, i, len))
                    {
                        uint token = words[s];
                        int type = (int)((token >> 12) & 0xff);
                        int dims = (int)((token >> 20) & 0x3);
                        int at = s + 1;
                        if ((token & 0x80000000u) != 0)
                        {
                            while ((words[at] & 0x80000000u) != 0) at++;
                            at++;
                        }
                        int repr0 = (int)((token >> 22) & 0x7), repr1 = (int)((token >> 25) & 0x7);
                        if (type == TypeInput && dims == 1 && repr0 == 0)
                            input = (int)words[at];
                        else if (type == TypeConstantBuffer && dims == 2 && repr0 == 0 && repr1 == 0 && words[at] == 0 && words[at + 1] == 23)
                            bounds = true;
                    }
                    if (bounds && input > 0)
                        return input;
                }
                i += len;
            }
            return -1;
        }

        private static bool HostSelfDot(uint[] words, int reg)
        {
            const int OpDp3 = 16;
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = InstructionLength(words, i);
                if (op == OpDp3)
                {
                    var inputs = new List<int>();
                    foreach (int s in OperandStarts(words, i, len))
                    {
                        uint token = words[s];
                        int type = (int)((token >> 12) & 0xff);
                        int dims = (int)((token >> 20) & 0x3);
                        int at = s + 1;
                        if ((token & 0x80000000u) != 0)
                        {
                            while ((words[at] & 0x80000000u) != 0) at++;
                            at++;
                        }
                        if (type == TypeInput && dims == 1 && ((token >> 22) & 0x7) == 0)
                            inputs.Add((int)words[at]);
                    }
                    if (inputs.Count == 2 && inputs[0] == reg && inputs[1] == reg)
                        return true;
                }
                i += len;
            }
            return false;
        }

        private static bool ReadWorldInput(byte[] dxbc, uint[] words, int register)
        {
            const uint Xyz = 0x7;
            int declared = -1;
            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                if (!IsDeclaration(op))
                    break;
                if (op == OpDclInputPs && ((words[i + 1] >> 12) & 0xff) == TypeInput && words[i + 2] == register)
                {
                    if (declared >= 0)
                        return false;
                    declared = i;
                }
                i += InstructionLength(words, i);
            }

            if (declared < 0)
                return false;

            int chunks = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(28));
            for (int c = 0; c < chunks; c++)
            {
                int at = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(32 + c * 4));
                string tag = Encoding.ASCII.GetString(dxbc, at, 4);
                if (tag != "ISGN" && tag != "ISG1")
                    continue;

                int body = at + 8;
                int count = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(body));
                int size = tag == "ISG1" ? 32 : 24;
                int first = tag == "ISG1" ? 4 : 0;
                for (int e = 0; e < count; e++)
                {
                    int el = body + 8 + e * size + first;
                    if (BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(el + 16)) != register)
                        continue;
                    if ((dxbc[el + 20] & Xyz) != Xyz)
                        return false;
                    dxbc[el + 21] |= (byte)Xyz;
                    words[declared + 1] |= Xyz << 4;
                    return true;
                }
            }
            return false;
        }

        private static bool MarkPositionUsed(byte[] dxbc, int mask)
        {
            int chunks = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(28));
            for (int c = 0; c < chunks; c++)
            {
                int at = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(32 + c * 4));
                string tag = Encoding.ASCII.GetString(dxbc, at, 4);
                if (tag != "ISGN" && tag != "ISG1")
                    continue;

                int body = at + 8;
                int count = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(body));
                int size = tag == "ISG1" ? 32 : 24;
                int first = tag == "ISG1" ? 4 : 0;
                for (int e = 0; e < count; e++)
                {
                    int el = body + 8 + e * size + first;
                    int sysValue = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(el + 8));
                    int register = BinaryPrimitives.ReadInt32LittleEndian(dxbc.AsSpan(el + 16));
                    if (sysValue == 1 && register == 0)
                    {
                        dxbc[el + 21] |= (byte)mask;
                        return true;
                    }
                }
                return false;
            }
            return false;
        }

        private static uint[] PrepareForPosition(uint[] words, SnippetCode snippet)
        {
            var list = words.ToList();
            uint mask = (snippet.PosDecl![1] >> 4) & 0xf;
            bool haveInput = false, haveCb = false;
            int firstOutput = -1, firstDecl = -1;

            for (int i = 2; i < list.Count;)
            {
                int op = (int)(list[i] & 0x7ff);
                int len = InstructionLength(list, i);
                if (!IsDeclaration(op))
                    break;
                if (firstDecl < 0 && op != 106)
                    firstDecl = i;

                if ((op == OpDclInputPs || op == OpDclInputPsSiv || op == 99) && ((list[i + 1] >> 12) & 0xff) == TypeInput && list[i + 2] == 0)
                {
                    list[i + 1] |= mask << 4;
                    haveInput = true;
                }
                else if (op == OpDclConstantBuffer && list[i + 2] == 0)
                {
                    if (list[i + 3] < snippet.CbSize)
                        list[i + 3] = snippet.CbSize;
                    haveCb = true;
                }
                else if (op == OpDclOutput && firstOutput < 0)
                    firstOutput = i;

                i += len;
            }

            if (!haveInput)
            {
                var decl = (uint[])snippet.PosDecl.Clone();
                decl[2] = 0;
                list.InsertRange(firstOutput >= 0 ? firstOutput : firstDecl, decl);
            }

            if (!haveCb && snippet.CbSize > 0)
                list.InsertRange(firstDecl >= 0 ? firstDecl : 2, new uint[] { (uint)OpDclConstantBuffer | (4u << 24), 0x208e46, 0, snippet.CbSize });

            return list.ToArray();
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
