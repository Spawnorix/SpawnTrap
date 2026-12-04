using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Spawntrap.Integrations.Skies
{
    internal static class ShaderPack
    {
        private const int NameTable = 84;
        private const int NameSize = 68;
        private const int RecordSize = 64;
        private const int FeatureSize = 65;

        private record Record(int Pos, string Name, byte Kind, int Offset, bool IsSky, bool Classic);

        private static bool? SkyFamily(string name)
        {
            if (name.StartsWith("AdvSky"))
                return false;
            if (name == "SkyVS" || (name.StartsWith("Sky") && name.EndsWith("FS")))
                return true;
            return null;
        }

        public record Layout(List<string> Names, int Table, int Records);

        public static Layout ReadLayout(byte[] data)
        {
            if (data.Length < NameTable)
                throw new Exception("shader pack is too small");

            ushort variants = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6));
            int flags = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8));
            int features = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(10));
            int names = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(12));
            int records = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(14));

            if (data[0] != 'R' || data[1] != 'B' || data[2] != 'X' || data[3] != 'S' || variants != 1)
                throw new Exception("not a shader pack this version knows");

            if (NameTable + (long)names * NameSize > data.Length)
                throw new Exception("the shader pack is shorter than its tables say");

            var nameList = new List<string>(names);
            for (int i = 0; i < names; i++)
            {
                var raw = data.AsSpan(NameTable + i * NameSize, 64);
                int end = raw.IndexOf((byte)0);
                nameList.Add(Encoding.ASCII.GetString(end < 0 ? raw : raw[..end]));
            }

            int table = NameTable + names * NameSize + flags * 64 + features * FeatureSize;
            if (table + (long)records * RecordSize > data.Length)
                throw new Exception("the shader pack is shorter than its tables say");

            return new Layout(nameList, table, records);
        }

        public static byte[] Replace(byte[] pack, Func<string, byte[], byte[]?> build, out int changed)
        {
            var (names, table, records) = ReadLayout(pack);

            var output = new MemoryStream();
            output.Write(pack);
            var moved = new Dictionary<int, (int offset, int size)>();
            var tried = new HashSet<int>();

            for (int i = 0; i < records; i++)
            {
                int pos = table + i * RecordSize;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 16));
                int size = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 20));
                int nameIndex = BinaryPrimitives.ReadUInt16LittleEndian(pack.AsSpan(pos + 30));

                if (pack[pos + 28] != (byte)'p' || nameIndex >= names.Count || offset <= 0 || size <= 12 + 32
                    || (long)offset + size > pack.Length || !tried.Add(offset))
                    continue;

                if (Encoding.ASCII.GetString(pack, offset + 12, 4) != "DXBC")
                    continue;

                byte[]? code = build(names[nameIndex], pack.AsSpan(offset + 12, size - 12).ToArray());
                if (code is null)
                    continue;

                var blob = new byte[12 + code.Length];
                Array.Copy(pack, offset, blob, 0, 12);
                code.CopyTo(blob, 12);

                moved[offset] = ((int)output.Length, blob.Length);
                output.Write(blob);
            }

            byte[] data = output.ToArray();

            for (int i = 0; i < records; i++)
            {
                int pos = table + i * RecordSize;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos + 16));
                if (!moved.TryGetValue(offset, out var m))
                    continue;

                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 16), m.offset);
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 20), m.size);
            }

            changed = moved.Count;
            return data;
        }

        private static List<Record> Records(byte[] data)
        {
            var (nameList, table, records) = ReadLayout(data);

            int firstBlob = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(table + 16));
            if (firstBlob != table + records * RecordSize)
                throw new Exception("the shader record table is not where it's expected");

            var list = new List<Record>(records);
            for (int i = 0; i < records; i++)
            {
                int pos = table + i * RecordSize;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos + 16));
                int size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos + 20));
                if (offset < 0 || (long)offset + Math.Max(size, 12) > data.Length)
                    throw new Exception($"shader record {i} points past the end of the pack");

                int nameIndex = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 30));
                string name = nameIndex < nameList.Count ? nameList[nameIndex] : "";
                bool? family = SkyFamily(name);
                list.Add(new Record(pos, name, data[pos + 28], offset, family is not null, family == true));
            }

            return list;
        }

        public static bool IsRebuilt(byte[] data)
        {
            var records = Records(data);
            int othersEnd = records.Where(r => !r.IsSky).Select(r => r.Offset).DefaultIfEmpty(0).Max();
            return records.Any(r => r.IsSky && r.Offset > othersEnd);
        }

        public static byte[] Rebuild(byte[] original, SkyEffect effect, Action<string>? progress = null)
        {
            var records = Records(original).Where(r => r.IsSky).ToList();

            var jobs = records.GroupBy(r => (r.Offset, r.Name)).Select(g => g.First()).ToList();
            var compiled = new byte[]?[jobs.Count];
            int done = 0;

            Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 2, 1, 8) }, i =>
            {
                var job = jobs[i];
                compiled[i] = SkyShaderCache.Compile(job.Name, job.Kind == (byte)'v', job.Classic, effect);
                progress?.Invoke($"Building sky {Interlocked.Increment(ref done)}/{jobs.Count}");
            });

            var output = new MemoryStream();
            output.Write(original);

            var placed = new Dictionary<(int, string), (int offset, int size, byte[] digest)>();
            for (int i = 0; i < jobs.Count; i++)
            {
                byte[]? code = compiled[i];
                if (code is null)
                    continue;

                var job = jobs[i];
                var blob = new byte[12 + code.Length];
                Array.Copy(original, job.Offset, blob, 0, 12);
                blob[0] |= 1;
                Array.Copy(code, 0, blob, 12, code.Length);

                int offset = (int)output.Length;
                output.Write(blob);
                placed[(job.Offset, job.Name)] = (offset, blob.Length, MD5.HashData(blob));
            }

            byte[] data = output.ToArray();
            int changed = 0;

            foreach (var record in records)
            {
                if (!placed.TryGetValue((record.Offset, record.Name), out var p))
                    continue;

                p.digest.CopyTo(data, record.Pos);
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(record.Pos + 16), p.offset);
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(record.Pos + 20), p.size);
                changed++;
            }

            if (changed == 0)
                throw new Exception("found no sky shader to change");

            return data;
        }
    }
}
