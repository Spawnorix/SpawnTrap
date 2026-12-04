using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Spawntrap.Integrations.Skies
{
    internal static class GifSky
    {
        private const int Limit = 4096;
        private const int MaxFrames = 600;
        private const int Frames = 6;
        private const int Width = 96;
        private const int Height = 48;

        public static SkyEffect Make(string path, string functions, string effect)
        {
            var (palette, indices) = Load(path);
            uint[] words = Table(palette, indices);
            int rows = words.Length / 4;

            var sb = new StringBuilder();
            for (int i = 0; i < rows; i++)
            {
                if (i > 0)
                    sb.Append(",\n");
                sb.Append($"    uint4({words[i * 4]}u, {words[i * 4 + 1]}u, {words[i * 4 + 2]}u, {words[i * 4 + 3]}u)");
            }

            return new SkyEffect
            {
                Key = "gif",
                Label = "GIF",
                Functions = functions.Replace("@ROWS@", rows.ToString()).Replace("@TABLE@", sb.ToString()),
                Pixel = effect,
                Defaults = new SortedDictionary<string, float>
                {
                    ["FRAMES"] = Frames, ["WIDE"] = Width, ["HIGH"] = Height, ["TOP"] = 62f, ["DIM"] = 0.10f, ["GLOW"] = 0.85f
                }
            };
        }

        private static byte[] Shrink(Image frame)
        {
            using var small = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(frame, 0, 0, Width, Height);
            }

            var rgb = new byte[Width * Height * 3];
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    var c = small.GetPixel(x, y);
                    float alpha = c.A / 255f;
                    int at = (y * Width + x) * 3;
                    rgb[at] = (byte)Math.Round(c.R * alpha);
                    rgb[at + 1] = (byte)Math.Round(c.G * alpha);
                    rgb[at + 2] = (byte)Math.Round(c.B * alpha);
                }
            }
            return rgb;
        }

        private static (byte[][] palette, byte[] indices) Load(string path)
        {
            using var gif = Image.FromFile(path);
            var dimension = new FrameDimension(gif.FrameDimensionsList[0]);
            int count = Math.Min(gif.GetFrameCount(dimension), MaxFrames);

            if (count < 2)
                throw new Exception("That GIF has only one frame");

            var sheet = new List<byte>(Width * Height * Frames * 3);
            for (int i = 0; i < Frames; i++)
            {
                int pick = (int)Math.Round(i * (count - 1) / (float)(Frames - 1));
                gif.SelectActiveFrame(dimension, pick);
                sheet.AddRange(Shrink(gif));
            }

            return Quantize(sheet.ToArray(), 256);
        }

        private static (byte[][] palette, byte[] indices) Quantize(byte[] rgb, int colours)
        {
            static ushort Key(byte r, byte g, byte b) => (ushort)(((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3));
            static int Part(ushort k, int c) => c switch { 0 => (k >> 10) & 31, 1 => (k >> 5) & 31, _ => k & 31 };

            var histogram = new Dictionary<ushort, uint>();
            for (int i = 0; i < rgb.Length; i += 3)
            {
                ushort k = Key(rgb[i], rgb[i + 1], rgb[i + 2]);
                histogram[k] = histogram.GetValueOrDefault(k) + 1;
            }

            var boxes = new List<List<KeyValuePair<ushort, uint>>> { histogram.ToList() };
            while (boxes.Count < colours)
            {
                (int at, int channel, long score)? best = null;
                for (int at = 0; at < boxes.Count; at++)
                {
                    var entries = boxes[at];
                    if (entries.Count < 2)
                        continue;
                    long weight = entries.Sum(e => (long)e.Value);
                    for (int c = 0; c < 3; c++)
                    {
                        int low = entries.Min(e => Part(e.Key, c));
                        int high = entries.Max(e => Part(e.Key, c));
                        long score = (long)(high - low) * weight;
                        if (high > low && (best is null || score > best.Value.score))
                            best = (at, c, score);
                    }
                }
                if (best is null)
                    break;

                var box = boxes[best.Value.at];
                boxes.RemoveAt(best.Value.at);
                int ch = best.Value.channel;
                box = box.OrderBy(e => Part(e.Key, ch)).ToList();
                ulong total = (ulong)box.Sum(e => (long)e.Value), running = 0;
                int cut = 1;
                for (int i = 0; i < box.Count; i++)
                {
                    running += box[i].Value;
                    if (running * 2 >= total)
                    {
                        cut = Math.Clamp(i + 1, 1, box.Count - 1);
                        break;
                    }
                }
                boxes.Add(box.Take(cut).ToList());
                boxes.Add(box.Skip(cut).ToList());
            }

            var palette = boxes.Select(entries =>
            {
                ulong total = Math.Max(1, (ulong)entries.Sum(e => (long)e.Value));
                var sum = new ulong[3];
                foreach (var e in entries)
                    for (int c = 0; c < 3; c++)
                        sum[c] += (ulong)Part(e.Key, c) * e.Value;
                return new[] { (byte)(sum[0] / total * 8 + 4), (byte)(sum[1] / total * 8 + 4), (byte)(sum[2] / total * 8 + 4) };
            }).ToList();
            while (palette.Count < colours)
                palette.Add(new byte[3]);

            var nearest = new Dictionary<ushort, byte>();
            var indices = new byte[rgb.Length / 3];
            for (int i = 0; i < indices.Length; i++)
            {
                byte r = rgb[i * 3], g = rgb[i * 3 + 1], b = rgb[i * 3 + 2];
                ushort k = Key(r, g, b);
                if (!nearest.TryGetValue(k, out byte idx))
                {
                    int bestDistance = int.MaxValue;
                    for (int p = 0; p < palette.Count; p++)
                    {
                        int dr = r - palette[p][0], dg = g - palette[p][1], db = b - palette[p][2];
                        int d = dr * dr + dg * dg + db * db;
                        if (d < bestDistance)
                        {
                            bestDistance = d;
                            idx = (byte)p;
                        }
                    }
                    nearest[k] = idx;
                }
                indices[i] = idx;
            }

            return (palette.ToArray(), indices);
        }

        private static uint[] Table(byte[][] palette, byte[] indices)
        {
            var words = new List<uint>(256 + indices.Length / 4 + 4);
            for (int i = 0; i < 256; i++)
            {
                var c = i < palette.Length ? palette[i] : new byte[3];
                words.Add(c[0] | ((uint)c[1] << 8) | ((uint)c[2] << 16));
            }

            for (int i = 0; i < indices.Length; i += 4)
            {
                uint w = 0;
                for (int k = 0; k < 4 && i + k < indices.Length; k++)
                    w |= (uint)indices[i + k] << (8 * k);
                words.Add(w);
            }

            while (words.Count % 4 != 0)
                words.Add(0);

            if (words.Count / 4 > Limit)
                throw new Exception("GIF table is too big for a shader");

            return words.ToArray();
        }
    }
}
