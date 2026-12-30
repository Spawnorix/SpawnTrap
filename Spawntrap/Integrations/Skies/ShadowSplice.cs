using System.Buffers.Binary;

namespace Spawntrap.Integrations.Skies
{
    public static partial class ColorGrade
    {
        private const int OpDp2 = 15, OpDp4 = 17, OpMov = 54, OpSampleL = 72;
        private const int ShadowSlot = 1, ShadowBuffer = 8, LampBuffer = 7, ShadowGlobals = 54;

        internal static byte[] SpliceShadows(byte[] pack, string sunSource, string lampSource, out int changed)
        {
            var sun = LoadShadow(sunSource, 5);
            var lamp = LoadShadow(lampSource, 7);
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
                if (pack[pos + 28] != (byte)'p' || size <= 12 + 32 || !seen.Add(offset) || Encoding.ASCII.GetString(pack, offset + 12, 4) != "DXBC")
                    continue;

                byte[]? result = SpliceShadow(pack.AsSpan(offset + 12, size - 12).ToArray(), sun, lamp);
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

        private static int CascadeRow(uint[] words, int at)
        {
            uint token = words[at];
            if (((token >> 12) & 0xff) != TypeConstantBuffer || ((token >> 20) & 0x3) != 2 || ((token >> 22) & 0x7) != 0 || words[at + 1] != ShadowBuffer)
                return -1;
            return ((token >> 25) & 0x7) switch
            {
                2 => 0,
                3 => (int)words[at + 2],
                _ => -1
            };
        }

        private sealed record ShadowSnippet(SnippetCode Code, int[] Inputs);

        private static ShadowSnippet LoadShadow(string source, int inputs)
        {
            byte[] code = D3DCompiler.Compile(source, "ps_5_0");
            return new ShadowSnippet(Snippet(code), Enumerable.Range(0, inputs).Select(x => SignatureRegister(code, "TEXCOORD", x)).ToArray());
        }

        private static uint[] LampRow(uint[] operand, uint row)
        {
            var copy = (uint[])operand.Clone();
            copy[0] = (copy[0] & ~0xff0u) | 0xe40u;
            copy[2] = row;
            return copy;
        }

        private static byte[]? SpliceShadow(byte[] dxbc, ShadowSnippet sun, ShadowSnippet lamp)
        {
            var words = ShaderWords(dxbc, out int chunkOffset, out int chunkLength);
            if (!HasResources(words, sun.Code.Resources!) || !HasResources(words, lamp.Code.Resources!))
                return null;

            int hostTemps = 0;
            uint globals = 0;
            var starts = new List<int>();
            for (int i = 2; i < words.Length; i += InstructionLength(words, i))
            {
                int op = (int)(words[i] & 0x7ff);
                if (op == OpDclTemps)
                    hostTemps = (int)words[i + 1];
                else if (op == OpDclConstantBuffer && words[i + 2] == 0)
                    globals = words[i + 3];
                if (!IsDeclaration(op))
                    starts.Add(i);
            }
            if (hostTemps == 0 || globals < ShadowGlobals)
                return null;

            int place = hostTemps, result = hostTemps + 6, scratch = hostTemps + 7;
            var before = new Dictionary<int, List<uint>>();
            var after = new Dictionary<int, List<uint>>();
            var rows = new Dictionary<int, int>();

            for (int k = 0; k < starts.Count; k++)
            {
                int at = starts[k], op = (int)(words[at] & 0x7ff), len = InstructionLength(words, at);
                if (op != OpDp4 && op != OpSampleL)
                    continue;

                var o = OperandStarts(words, at, len);
                if (op == OpDp4)
                {
                    int row = o.Count == 3 ? CascadeRow(words, o[1]) : -1;
                    if (row == 0)
                        rows.Clear();
                    if (row is >= 0 and <= 3)
                        rows[row] = at;
                    continue;
                }

                if (((words[o[2]] >> 12) & 0xff) != TypeResource || words[o[2] + 1] != ShadowSlot)
                    continue;

                bool isSun = rows.Count == 3 && rows.ContainsKey(0) && rows.ContainsKey(1) && rows.ContainsKey(2);
                bool isLamp = rows.Count == 3 && rows.ContainsKey(0) && rows.ContainsKey(1) && rows.ContainsKey(3);
                var found = new Dictionary<int, int>(rows);
                rows.Clear();
                if ((!isSun && !isLamp) || ((words[o[0]] >> 12) & 0xff) != TypeTemp || ((words[o[0]] >> 4) & 0xf) != 0xf)
                    continue;

                int looked = (int)words[o[0] + 1];
                var tail = new List<uint>();
                if (isLamp)
                {
                    int next = k + 1 < starts.Count ? starts[k + 1] : -1;
                    if (next < 0 || (words[next] & 0x7ff) != OpDp2)
                        continue;
                    int end = next + InstructionLength(words, next);
                    var p = OperandStarts(words, next, end - next);
                    uint token = words[p[2]];
                    if (((token >> 12) & 0xff) != TypeConstantBuffer || ((token >> 22) & 0x7) != 0 || ((token >> 25) & 0x7) != 3 || words[p[2] + 1] != LampBuffer || words[p[2] + 2] != 1)
                        continue;
                    var operand = words[p[2]..end];
                    tail.AddRange(Make(OpMov, TempOut(place + 4, 0xf), LampRow(operand, 1)));
                    tail.AddRange(Make(OpMov, TempOut(place + 5, 0xf), LampRow(operand, 0)));
                }

                foreach (var (row, dp) in found)
                {
                    int end = dp + InstructionLength(words, dp);
                    var p = OperandStarts(words, dp, end - dp);
                    var head = new List<uint>(Make(OpMov, TempOut(place + 1 + Math.Min(row, 2), 0xf), words[p[1]..p[2]]));
                    if (row == 0)
                        head.AddRange(Make(OpMov, TempOut(place, 0xf), words[p[2]..end]));
                    before[dp] = head;
                }

                var use = isSun ? sun : lamp;
                int[] slots = { place, place + 1, place + 2, place + 3, looked, place + 4, place + 5 };
                var graft = (uint[])use.Code.Code.Clone();
                for (int i = 0; i < graft.Length;)
                {
                    int n = InstructionLength(graft, i);
                    RewriteOperands(graft, i, n, (type, index) => type switch
                    {
                        TypeInput => (TypeTemp, slots[Array.IndexOf(use.Inputs, index)]),
                        TypeOutput => (TypeTemp, result),
                        TypeTemp => (TypeTemp, scratch + index),
                        _ => (type, index)
                    });
                    i += n;
                }
                tail.AddRange(graft);
                tail.AddRange(Make(OpMov, TempOut(looked, 0xf), TempIn(result)));
                after[at] = tail;
            }

            if (after.Count == 0)
                return null;

            var body = new List<uint> { words[0], 0 };
            for (int i = 2; i < words.Length;)
            {
                int len = InstructionLength(words, i);
                var ins = words.AsSpan(i, len).ToArray();
                if ((words[i] & 0x7ff) == OpDclTemps)
                    ins[1] = (uint)(scratch + Math.Max(sun.Code.Temps, lamp.Code.Temps));
                if (before.TryGetValue(i, out var head))
                    body.AddRange(head);
                body.AddRange(ins);
                if (after.TryGetValue(i, out var tail))
                    body.AddRange(tail);
                i += len;
            }

            body[1] = (uint)body.Count;
            var bytes = new byte[body.Count * 4];
            for (int i = 0; i < body.Count; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), body[i]);
            return ReplaceChunk(dxbc, chunkOffset, chunkLength, bytes);
        }
    }
}
