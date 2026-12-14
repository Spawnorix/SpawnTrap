using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Security.Cryptography;

namespace Spawntrap.Integrations.Skies
{
    public static class GameSkies
    {
        private const string LOG_IDENT = "GameSkies";

        private const uint ChecksumSeed = 0x00C4E564;

        private const int N = 64;
        private const int ScanVersion = 2;
        private const long MinEntrySize = 20_000;
        private const int MinSide = 256;

        private static readonly string[] FaceNames = { "bk", "dn", "ft", "lf", "rt", "up" };

        private static string RobloxFolder => Path.Combine(Paths.LocalAppData, "Roblox");
        private static string StorageFolder => Path.Combine(RobloxFolder, "rbx-storage");
        private static string DatabasePath => Path.Combine(RobloxFolder, "rbx-storage.db");
        private static string StateFolder => Path.Combine(Paths.Base, "GameSkies");
        private static string ReplacedPath => Path.Combine(StateFolder, "replaced.json");
        private static string ScanPath => Path.Combine(StateFolder, "scan.bin");
        private static string RulesPath => Path.Combine(StateFolder, "rules.txt");
        private const int RulesVersion = 2;

        private class Thumb
        {
            public long Length;
            public long WriteTicks;
            public int Side;
            public float LowStd;
            public float[][] Edges = null!;
        }

        public static void Sync(string? skyFolder, Action<string>? status = null)
        {
            try
            {
                if (!File.Exists(DatabasePath))
                    return;

                if (skyFolder is null)
                    Restore();
                else
                    Replace(skyFolder, status);
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, "Failed to sync game skies");
                App.Logger.WriteException(LOG_IDENT, ex);
            }
        }

        private static Dictionary<string, string> LoadReplaced()
        {
            try
            {
                if (File.Exists(ReplacedPath))
                    return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ReplacedPath)) ?? new();
            }
            catch { }
            return new();
        }

        private static void SaveReplaced(Dictionary<string, string> replaced)
        {
            Directory.CreateDirectory(StateFolder);
            File.WriteAllText(ReplacedPath, JsonSerializer.Serialize(replaced));
        }

        private static void Restore()
        {
            var replaced = LoadReplaced();
            if (replaced.Count == 0)
                return;

            using var db = new WinSqlite(DatabasePath);
            foreach (string hex in replaced.Keys)
            {
                try
                {
                    db.Delete(Convert.FromHexString(hex));
                    string path = EntryPath(hex);
                    if (File.Exists(path))
                        File.Delete(path);
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"Could not remove {hex[..8]}: {ex.Message}");
                }
            }

            App.Logger.WriteLine(LOG_IDENT, $"Removed {replaced.Count} replaced sky faces; games get their own sky back");
            SaveReplaced(new());
        }

        private static void Replace(string skyFolder, Action<string>? status)
        {
            var faces = new Dictionary<string, byte[]>();
            foreach (string face in FaceNames)
            {
                string file = Path.Combine(skyFolder, $"sky512_{face}.tex");
                if (!File.Exists(file))
                    return;
                faces[face] = File.ReadAllBytes(file);
            }

            status?.Invoke("Finding game skies...");

            if (!File.Exists(RulesPath) || File.ReadAllText(RulesPath).Trim() != RulesVersion.ToString())
            {
                Restore();
                Directory.CreateDirectory(StateFolder);
                File.WriteAllText(RulesPath, RulesVersion.ToString());
            }

            using var db = new WinSqlite(DatabasePath);
            var entries = db.FileEntries().Where(x => x.size >= MinEntrySize).ToList();
            var thumbs = Scan(entries.Select(x => Convert.ToHexString(x.id).ToLowerInvariant()).ToList());
            var skies = FindSkies(thumbs);

            var replaced = LoadReplaced();
            int written = 0;

            foreach (var (hex, face) in replaced.ToList())
            {
                if (!File.Exists(EntryPath(hex)) || !faces.ContainsKey(face))
                {
                    replaced.Remove(hex);
                    continue;
                }
                if (WriteBody(hex, faces[face], db))
                    written++;
            }

            foreach (var sky in skies)
            {
                foreach (var (hex, face) in sky)
                {
                    if (WriteBody(hex, faces[face], db))
                        written++;
                    replaced[hex] = face;
                }
            }

            SaveReplaced(replaced);
            App.Logger.WriteLine(LOG_IDENT, $"Found {skies.Count} game skies, rewrote {written} faces");
        }

        private static string EntryPath(string hex) => Path.Combine(StorageFolder, hex[..2], hex);

        private static int BodyOffset(byte[] data)
        {
            if (data.Length < 12 || data[0] != 'R' || data[1] != 'B' || data[2] != 'X' || data[3] != 'H')
                return 0;
            int urlLen = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8));
            int o = 12 + urlLen;
            if (urlLen < 0 || o + 25 > data.Length)
                return -1;
            int headerLen = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(o + 5));
            int start = o + 25 + headerLen;
            return headerLen < 0 || start > data.Length ? -1 : start;
        }

        private static bool WriteBody(string hex, byte[] body, WinSqlite db)
        {
            try
            {
                return WriteBodyUnsafe(hex, body, db);
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Could not rewrite {hex[..8]}: {ex.Message}");
                return false;
            }
        }

        private static bool WriteBodyUnsafe(string hex, byte[] body, WinSqlite db)
        {
            string path = EntryPath(hex);
            byte[] data = File.ReadAllBytes(path);
            int start = BodyOffset(data);
            if (start < 0)
                return false;

            if (data.AsSpan(start).SequenceEqual(body))
                return false;

            var output = new byte[start + body.Length];
            Array.Copy(data, output, start);
            Array.Copy(body, 0, output, start, body.Length);

            if (start > 0)
            {
                int o = 12 + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8));
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(o + 13), (uint)body.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(o + 17), body.Length == 0 ? 0 : XxHash32(body, ChecksumSeed));
            }

            string partial = path + ".tmp";
            File.WriteAllBytes(partial, output);
            File.Move(partial, path, true);
            db.SetSize(Convert.FromHexString(hex), output.Length);
            return true;
        }

        private static Dictionary<string, Thumb> Scan(List<string> ids)
        {
            var known = LoadScan();
            var result = new Dictionary<string, Thumb>();
            var todo = new List<(string hex, FileInfo info)>();

            foreach (string hex in ids)
            {
                var info = new FileInfo(EntryPath(hex));
                if (!info.Exists)
                    continue;
                if (known.TryGetValue(hex, out var t) && t.Length == info.Length && t.WriteTicks == info.LastWriteTimeUtc.Ticks)
                    result[hex] = t;
                else
                    todo.Add((hex, info));
            }

            var fresh = new System.Collections.Concurrent.ConcurrentDictionary<string, Thumb>();
            Parallel.ForEach(todo, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, item =>
            {
                fresh[item.hex] = MakeThumb(item.info);
            });

            foreach (var pair in fresh)
                result[pair.Key] = pair.Value;

            if (todo.Count > 0)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Looked at {todo.Count} new cache entries");
                SaveScan(result);
            }

            return result;
        }

        private static Thumb MakeThumb(FileInfo info)
        {
            var thumb = new Thumb { Length = info.Length, WriteTicks = info.LastWriteTimeUtc.Ticks };
            try
            {
                var head = new byte[4096];
                int got;
                using (var file = info.OpenRead())
                    got = file.Read(head, 0, head.Length);
                head = head[..got];

                int headStart = BodyOffset(head);
                if (headStart < 0 || head.Length - headStart < 32)
                    return thumb;

                var peek = head.AsSpan(headStart);
                bool isPng = peek[0] == 0x89 && peek[1] == 'P' && peek[2] == 'N' && peek[3] == 'G';
                bool isJpeg = peek[0] == 0xFF && peek[1] == 0xD8;
                if (!isPng && !isJpeg)
                    return thumb;

                byte[] data = File.ReadAllBytes(info.FullName);
                int start = BodyOffset(data);
                if (start < 0 || data.Length - start < 32)
                    return thumb;

                var body = data.AsSpan(start);
                bool png = body[0] == 0x89 && body[1] == 'P' && body[2] == 'N' && body[3] == 'G';
                bool jpeg = body[0] == 0xFF && body[1] == 0xD8;
                if (!png && !jpeg)
                    return thumb;

                if (png)
                {
                    int w = BinaryPrimitives.ReadInt32BigEndian(body[16..]), h = BinaryPrimitives.ReadInt32BigEndian(body[20..]);
                    if (w != h || w < MinSide)
                        return thumb;
                }

                using var stream = new MemoryStream(data, start, data.Length - start);
                using var image = Image.FromStream(stream, false, false);
                if (image.Width != image.Height || image.Width < MinSide)
                    return thumb;

                using var small = new Bitmap(N, N, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using var attributes = new ImageAttributes();
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(image, new Rectangle(0, 0, N, N), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
                }

                var rect = new Rectangle(0, 0, N, N);
                var bits = small.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                var raw = new byte[bits.Stride * N];
                System.Runtime.InteropServices.Marshal.Copy(bits.Scan0, raw, 0, raw.Length);
                int stride = bits.Stride;
                small.UnlockBits(bits);

                float[] Pixel(int x, int y) => new float[] { raw[y * stride + x * 3 + 2], raw[y * stride + x * 3 + 1], raw[y * stride + x * 3] };
                float[] Edge(Func<int, (int x, int y)> at) => Enumerable.Range(0, N).SelectMany(k => { var p = at(k); return Pixel(p.x, p.y); }).ToArray();

                var blocks = new List<float>(8 * 8 * 3);
                for (int by = 0; by < 8; by++)
                    for (int bx = 0; bx < 8; bx++)
                        for (int c = 0; c < 3; c++)
                        {
                            float sum = 0;
                            for (int y = by * 8; y < by * 8 + 8; y++)
                                for (int x = bx * 8; x < bx * 8 + 8; x++)
                                    sum += Pixel(x, y)[c];
                            blocks.Add(sum / 64);
                        }
                float blockMean = blocks.Average();
                thumb.LowStd = (float)Math.Sqrt(blocks.Select(v => (v - blockMean) * (v - blockMean)).Average());

                thumb.Side = image.Width;
                thumb.Edges = new[]
                {
                    Edge(k => (k, 0)),
                    Edge(k => (N - 1, k)),
                    Edge(k => (k, N - 1)),
                    Edge(k => (0, k)),
                };
            }
            catch
            {
                thumb.Side = 0;
            }
            return thumb;
        }

        private static Dictionary<string, Thumb> LoadScan()
        {
            var map = new Dictionary<string, Thumb>();
            try
            {
                if (!File.Exists(ScanPath))
                    return map;

                using var reader = new BinaryReader(File.OpenRead(ScanPath));
                if (reader.ReadInt32() != ScanVersion)
                    return map;
                int count = reader.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    var t = new Thumb { Length = reader.ReadInt64(), WriteTicks = reader.ReadInt64(), Side = reader.ReadInt32(), LowStd = reader.ReadSingle() };
                    string hex = reader.ReadString();
                    if (t.Side > 0)
                        t.Edges = Enumerable.Range(0, 4).Select(_ => reader.ReadBytes(N * 3).Select(b => (float)b).ToArray()).ToArray();
                    map[hex] = t;
                }
            }
            catch
            {
                map.Clear();
            }
            return map;
        }

        private static void SaveScan(Dictionary<string, Thumb> map)
        {
            Directory.CreateDirectory(StateFolder);
            using var writer = new BinaryWriter(File.Create(ScanPath));
            writer.Write(ScanVersion);
            writer.Write(map.Count);
            foreach (var (hex, t) in map)
            {
                writer.Write(t.Length);
                writer.Write(t.WriteTicks);
                writer.Write(t.Side);
                writer.Write(t.LowStd);
                writer.Write(hex);
                if (t.Side > 0)
                    foreach (var edge in t.Edges)
                        writer.Write(edge.Select(v => (byte)Math.Clamp(Math.Round(v), 0, 255)).ToArray());
            }
        }

        private const int Top = 0, Right = 1, Bottom = 2, Left = 3;

        private static float Diff(float[] a, float[] b, bool reversed)
        {
            float sum = 0;
            if (!reversed)
            {
                for (int i = 0; i < a.Length; i++)
                    sum += Math.Abs(a[i] - b[i]);
            }
            else
            {
                for (int k = 0; k < N; k++)
                    for (int c = 0; c < 3; c++)
                        sum += Math.Abs(a[k * 3 + c] - b[(N - 1 - k) * 3 + c]);
            }
            return sum / a.Length;
        }

        private static float[] MeanColour(float[] e)
        {
            var m = new float[3];
            for (int k = 0; k < N; k++)
                for (int c = 0; c < 3; c++)
                    m[c] += e[k * 3 + c];
            return m.Select(v => v / N).ToArray();
        }

        private static float Detail(float[] e)
        {
            float steps = 0;
            for (int k = 1; k < N; k++)
                for (int c = 0; c < 3; c++)
                    steps += Math.Abs(e[k * 3 + c] - e[(k - 1) * 3 + c]);
            steps /= (N - 1) * 3;

            float mean = e.Average();
            float std = (float)Math.Sqrt(e.Select(v => (v - mean) * (v - mean)).Average());
            return steps + std;
        }

        private static List<List<(string hex, string face)>> FindSkies(Dictionary<string, Thumb> thumbs)
        {
            var items = thumbs.Where(x => x.Value.Side > 0 && x.Value.LowStd >= 3).Select(x => (hex: x.Key, t: x.Value)).ToList();
            var details = items.Select(x => x.t.Edges.Select(Detail).ToArray()).ToArray();

            float Cost(int i, int a, int j, int b, bool rev) => Diff(items[i].t.Edges[a], items[j].t.Edges[b], rev);

            var right = new Dictionary<int, List<(float d, int j)>>();
            Parallel.For(0, items.Count, i =>
            {
                if (details[i][Right] < 3)
                    return;
                var list = new List<(float, int)>();
                for (int j = 0; j < items.Count; j++)
                    if (j != i && items[j].t.Side == items[i].t.Side)
                        list.Add((Cost(i, Right, j, Left, false), j));
                var top = list.OrderBy(x => x.Item1).Take(3).Where(x => x.Item1 < 16).ToList();
                lock (right)
                    right[i] = top;
            });

            var rings = new Dictionary<string, (int[] ring, float avg)>();
            foreach (var (a, fromA) in right)
                foreach (var (d1, b) in fromA)
                    foreach (var (d2, c) in right.GetValueOrDefault(b) ?? new())
                        foreach (var (d3, e) in right.GetValueOrDefault(c) ?? new())
                            foreach (var (d4, back) in right.GetValueOrDefault(e) ?? new())
                            {
                                if (back != a || new[] { a, b, c, e }.Distinct().Count() != 4 || Math.Max(Math.Max(d1, d2), Math.Max(d3, d4)) >= 14)
                                    continue;
                                var ring = new[] { a, b, c, e };
                                int k = Array.IndexOf(ring, ring.Min());
                                ring = ring.Skip(k).Concat(ring.Take(k)).ToArray();
                                rings.TryAdd(String.Join(",", ring), (ring, (d1 + d2 + d3 + d4) / 4));
                            }

            var perms = Permutations(new[] { 0, 1, 2, 3 }).ToList();

            bool Twin(int a, int b) => Enumerable.Range(0, 4).Average(k => Diff(items[a].t.Edges[k], items[b].t.Edges[k], false)) < 2;

            (float avg, float worst, int u, int[] perm)? Cap(int[] ring, int edge, int skip = -1)
            {
                var all = new List<(float avg, float worst, int u, int[] perm)>();
                for (int u = 0; u < items.Count; u++)
                {
                    if (u == skip || ring.Contains(u) || items[u].t.Side != items[ring[0]].t.Side)
                        continue;
                    var c = new float[4, 4];
                    for (int k = 0; k < 4; k++)
                        for (int e = 0; e < 4; e++)
                            c[k, e] = Math.Min(Cost(ring[k], edge, u, e, false), Cost(ring[k], edge, u, e, true));
                    (float avg, float worst, int u, int[] perm)? mine = null;
                    foreach (var perm in perms)
                    {
                        float total = 0, worst = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            total += c[k, perm[k]];
                            worst = Math.Max(worst, c[k, perm[k]]);
                        }
                        if (mine is null || total / 4 < mine.Value.avg)
                            mine = (total / 4, worst, u, perm);
                    }
                    all.Add(mine!.Value);
                }
                if (all.Count == 0)
                    return null;
                var best = all.MinBy(x => x.avg);
                float runnerUp = all.Where(x => x.u != best.u && !Twin(x.u, best.u)).Select(x => x.avg).DefaultIfEmpty(float.MaxValue).Min();
                if (runnerUp - best.avg < 3)
                    return null;
                return best;
            }

            var used = new HashSet<int>();
            var skies = new List<List<(string, string)>>();

            foreach (var (ring, _) in rings.Values.OrderBy(x => x.avg))
            {
                if (ring.Any(used.Contains))
                    continue;

                var up = Cap(ring, Top);
                var dn = up is null ? null : Cap(ring, Bottom, up.Value.u);
                if (up is null || dn is null || up.Value.u == dn.Value.u || used.Contains(up.Value.u) || used.Contains(dn.Value.u))
                    continue;
                if (!CapFits(up.Value.avg, up.Value.worst) || !CapFits(dn.Value.avg, dn.Value.worst))
                    continue;

                var six = new[] { up.Value.u, dn.Value.u }.Concat(ring).ToArray();

                float edgeDetail = six.SelectMany(k => details[k]).Average();
                float lowStd = six.Average(k => items[k].t.LowStd);
                if (edgeDetail < 12 || lowStd < 12)
                    continue;

                int rtAt = Array.IndexOf(up.Value.perm, Bottom);
                var names = new Dictionary<int, string> { [up.Value.u] = "up", [dn.Value.u] = "dn" };
                string[] order = { "rt", "ft", "lf", "bk" };
                for (int k = 0; k < 4; k++)
                    names[ring[(rtAt + k) % 4]] = order[k];

                used.UnionWith(six);
                skies.Add(names.Select(x => (items[x.Key].hex, x.Value)).ToList());
            }

            return skies;
        }

        private static bool CapFits(float avg, float worst)
        {
            if (avg >= 9)
                return false;
            if (worst < 16)
                return true;
            float rest = (avg * 4 - worst) / 3;
            return worst < 28 && rest < 6;
        }

        private static IEnumerable<int[]> Permutations(int[] values)
        {
            if (values.Length <= 1)
            {
                yield return values;
                yield break;
            }
            for (int i = 0; i < values.Length; i++)
                foreach (var rest in Permutations(values.Where((_, k) => k != i).ToArray()))
                    yield return new[] { values[i] }.Concat(rest).ToArray();
        }

        private static uint XxHash32(byte[] data, uint seed)
        {
            const uint P1 = 2654435761, P2 = 2246822519, P3 = 3266489917, P4 = 668265263, P5 = 374761393;
            static uint Rotl(uint x, int r) => (x << r) | (x >> (32 - r));

            int n = data.Length, i = 0;
            uint h;

            if (n >= 16)
            {
                uint v1 = seed + P1 + P2, v2 = seed + P2, v3 = seed, v4 = seed - P1;
                while (i <= n - 16)
                {
                    v1 = Rotl(v1 + BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i)) * P2, 13) * P1;
                    v2 = Rotl(v2 + BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i + 4)) * P2, 13) * P1;
                    v3 = Rotl(v3 + BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i + 8)) * P2, 13) * P1;
                    v4 = Rotl(v4 + BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i + 12)) * P2, 13) * P1;
                    i += 16;
                }
                h = Rotl(v1, 1) + Rotl(v2, 7) + Rotl(v3, 12) + Rotl(v4, 18);
            }
            else
            {
                h = seed + P5;
            }

            h += (uint)n;
            while (i <= n - 4)
            {
                h = Rotl(h + BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i)) * P3, 17) * P4;
                i += 4;
            }
            while (i < n)
            {
                h = Rotl(h + data[i] * P5, 11) * P1;
                i++;
            }

            h ^= h >> 15;
            h *= P2;
            h ^= h >> 13;
            h *= P3;
            h ^= h >> 16;
            return h;
        }

        internal static (int ok, int bad) VerifyChecksums(int max = 200)
        {
            int ok = 0, bad = 0;
            foreach (string file in Directory.EnumerateFiles(StorageFolder, "*", SearchOption.AllDirectories).Take(max))
            {
                byte[] d = File.ReadAllBytes(file);
                int start = BodyOffset(d);
                if (start <= 0)
                    continue;
                int o = 12 + BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8));
                uint stored = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o + 17));
                byte[] body = d[start..];
                uint sum = body.Length == 0 ? 0 : XxHash32(body, ChecksumSeed);
                if (sum == stored) ok++; else bad++;
            }
            return (ok, bad);
        }
    }
}
