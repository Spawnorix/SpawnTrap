using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Spawntrap.Integrations
{
    public static class Crosshairs
    {
        public record Design(string Key, string Name, Action<Shape> Draw);

        public record Swatch(string Name, Color Color);

        public class Shape
        {
            public readonly List<GraphicsPath> Strokes = new();
            public readonly List<GraphicsPath> Fills = new();

            public Shape Line(float x1, float y1, float x2, float y2)
            {
                var p = new GraphicsPath();
                p.AddLine(x1, y1, x2, y2);
                Strokes.Add(p);
                return this;
            }

            public Shape Circle(float r, float cx = 0, float cy = 0)
            {
                var p = new GraphicsPath();
                p.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                Strokes.Add(p);
                return this;
            }

            public Shape Arc(float r, float start, float sweep)
            {
                var p = new GraphicsPath();
                p.AddArc(-r, -r, r * 2, r * 2, start, sweep);
                Strokes.Add(p);
                return this;
            }

            public Shape Dot(float r, float cx = 0, float cy = 0)
            {
                var p = new GraphicsPath();
                p.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                Fills.Add(p);
                return this;
            }

            public Shape Poly(bool closed, params float[] xy)
            {
                var points = new PointF[xy.Length / 2];
                for (int i = 0; i < points.Length; i++)
                    points[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);

                var p = new GraphicsPath();
                p.AddLines(points);
                if (closed)
                    p.CloseFigure();
                Strokes.Add(p);
                return this;
            }

            public Shape FillPoly(params float[] xy)
            {
                var points = new PointF[xy.Length / 2];
                for (int i = 0; i < points.Length; i++)
                    points[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);

                var p = new GraphicsPath();
                p.AddPolygon(points);
                Fills.Add(p);
                return this;
            }

            public Shape Arms(float from, float to, bool top = true)
            {
                if (top) Line(0, -from, 0, -to);
                Line(0, from, 0, to);
                Line(-from, 0, -to, 0);
                return Line(from, 0, to, 0);
            }

            public Shape Diagonals(float from, float to)
            {
                float a = from * 0.7071f, b = to * 0.7071f;
                Line(-a, -a, -b, -b);
                Line(a, -a, b, -b);
                Line(-a, a, -b, b);
                return Line(a, a, b, b);
            }
        }

        public static readonly Design[] Designs =
        {
            new("dot", "Dot", s => s.Dot(0.2f)),
            new("tinydot", "Tiny dot", s => s.Dot(0.11f)),
            new("plus", "Cross", s => s.Arms(0, 0.75f)),
            new("gapcross", "Cross with gap", s => s.Arms(0.3f, 0.85f)),
            new("crossdot", "Cross and dot", s => s.Arms(0.35f, 0.85f).Dot(0.12f)),
            new("tcross", "T cross", s => s.Arms(0.3f, 0.85f, top: false)),
            new("x", "X", s => s.Diagonals(0, 0.8f)),
            new("gapx", "X with gap", s => s.Diagonals(0.3f, 0.9f).Dot(0.1f)),
            new("circle", "Circle", s => s.Circle(0.55f)),
            new("circledot", "Circle and dot", s => s.Circle(0.6f).Dot(0.12f)),
            new("ring", "Ring with ticks", s => s.Circle(0.5f).Arms(0.5f, 0.9f)),
            new("scope", "Scope", s => s.Circle(0.7f).Arms(0.18f, 0.95f)),
            new("doublering", "Double ring", s => s.Circle(0.75f).Circle(0.35f)),
            new("dashring", "Dashed ring", s => { for (int i = 0; i < 4; i++) s.Arc(0.62f, i * 90 + 20, 50); s.Dot(0.1f); }),
            new("chevron", "Chevron", s => s.Poly(false, -0.55f, 0.3f, 0, -0.25f, 0.55f, 0.3f)),
            new("triangle", "Triangle", s => s.Poly(true, 0, -0.6f, 0.55f, 0.4f, -0.55f, 0.4f)),
            new("brackets", "Brackets", s => s.Poly(false, -0.35f, -0.6f, -0.7f, -0.6f, -0.7f, 0.6f, -0.35f, 0.6f).Poly(false, 0.35f, -0.6f, 0.7f, -0.6f, 0.7f, 0.6f, 0.35f, 0.6f).Dot(0.1f)),
            new("corners", "Corners", s =>
            {
                foreach (var (x, y) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
                    s.Poly(false, x * 0.7f, y * 0.3f, x * 0.7f, y * 0.7f, x * 0.3f, y * 0.7f);
                s.Dot(0.1f);
            }),
            new("diamond", "Diamond", s => s.Poly(true, 0, -0.6f, 0.6f, 0, 0, 0.6f, -0.6f, 0)),
            new("square", "Square", s => s.Poly(true, -0.5f, -0.5f, 0.5f, -0.5f, 0.5f, 0.5f, -0.5f, 0.5f)),
            new("arrow", "Arrow", s => s.FillPoly(0, 0.35f, -0.4f, -0.35f, 0, -0.15f, 0.4f, -0.35f)),
            new("star", "Star", s =>
            {
                var xy = new float[20];
                for (int i = 0; i < 10; i++)
                {
                    double a = -Math.PI / 2 + i * Math.PI / 5;
                    float r = i % 2 == 0 ? 0.7f : 0.3f;
                    xy[i * 2] = (float)(Math.Cos(a) * r);
                    xy[i * 2 + 1] = (float)(Math.Sin(a) * r);
                }
                s.FillPoly(xy);
            }),
            new("heart", "Heart", s =>
            {
                var p = new GraphicsPath();
                p.AddBezier(0, 0.6f, -0.9f, -0.05f, -0.45f, -0.75f, 0, -0.3f);
                p.AddBezier(0, -0.3f, 0.45f, -0.75f, 0.9f, -0.05f, 0, 0.6f);
                p.CloseFigure();
                s.Fills.Add(p);
            }),
        };

        public static readonly Swatch[] Colors =
        {
            new("White", Color.White),
            new("Red", Color.FromArgb(0xFF, 0x2E, 0x3B)),
            new("Green", Color.FromArgb(0x3B, 0xFF, 0x5C)),
            new("Cyan", Color.FromArgb(0x2E, 0xE6, 0xFF)),
            new("Yellow", Color.FromArgb(0xFF, 0xE1, 0x4D)),
            new("Orange", Color.FromArgb(0xFF, 0x8A, 0x2E)),
            new("Pink", Color.FromArgb(0xFF, 0x5C, 0xC8)),
            new("Purple", Color.FromArgb(0xA3, 0x5C, 0xFF)),
            new("Black", Color.Black),
        };

        public static readonly (int Size, string Name)[] Sizes = { (24, "Small"), (32, "Normal"), (48, "Large"), (64, "Huge") };

        public static string PackFolder => Path.Combine(Paths.Base, "Packs", "crosshairs");

        public static IReadOnlyList<(string Key, string Name, string File)> PackDesigns
        {
            get
            {
                if (!Directory.Exists(PackFolder))
                    return Array.Empty<(string, string, string)>();

                return Directory.GetFiles(PackFolder, "crosshair-*.png")
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select((f, i) => ("pack-" + Path.GetFileNameWithoutExtension(f).Replace("crosshair-", ""), $"Style {i + 1}", f))
                    .ToList();
            }
        }

        public static byte[]? RenderPng(string key, string colorName, int size)
        {
            var color = Colors.FirstOrDefault(c => c.Name == colorName)?.Color ?? Color.White;
            size = Math.Clamp(size, 16, 128);

            Bitmap? bitmap = null;

            if (Designs.FirstOrDefault(d => d.Key == key) is { } design)
                bitmap = Render(design, color, size);
            else if (PackDesigns.FirstOrDefault(d => d.Key == key) is { File: not null } pack)
                bitmap = RenderPack(pack.File, color, size);

            if (bitmap is null)
                return null;

            using (bitmap)
            using (var stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }

        private static Bitmap RenderPack(string file, Color color, int size)
        {
            using var source = new Bitmap(file);
            using var argb = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(argb))
                g.DrawImage(source, 0, 0, source.Width, source.Height);

            bool dark = color.GetBrightness() < 0.25f;
            var data = argb.LockBits(new Rectangle(0, 0, argb.Width, argb.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            var px = new byte[data.Stride * data.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);

            for (int i = 0; i < px.Length; i += 4)
            {
                float l = (px[i] + px[i + 1] + px[i + 2]) / 765f;
                float edge = dark ? 255 : 0;
                px[i] = (byte)(color.B * l + edge * (1 - l));
                px[i + 1] = (byte)(color.G * l + edge * (1 - l));
                px[i + 2] = (byte)(color.R * l + edge * (1 - l));
            }

            System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
            argb.UnlockBits(data);

            var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(argb, new Rectangle(0, 0, size, size));
            }
            return result;
        }

        private static Bitmap Render(Design design, Color color, int size)
        {
            const int SS = 4;
            int big = size * SS;

            var shape = new Shape();
            design.Draw(shape);

            float half = big / 2f;
            using var transform = new Matrix();
            transform.Translate(half, half);
            transform.Scale(half * 0.9f, half * 0.9f);

            float width = Math.Max(2f, size / 14f) * SS;
            float outline = Math.Max(1f, size / 28f) * SS;
            var outlineColor = color.GetBrightness() < 0.25f ? Color.FromArgb(200, 255, 255, 255) : Color.FromArgb(190, 0, 0, 0);

            using var large = new Bitmap(big, big, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(large))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                foreach (var p in shape.Strokes.Concat(shape.Fills))
                    p.Transform(transform);

                using var outlinePen = new Pen(outlineColor, width + outline * 2) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                using var outlineFillPen = new Pen(outlineColor, outline * 2) { LineJoin = LineJoin.Round };
                using var pen = new Pen(color, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                using var brush = new SolidBrush(color);
                using var outlineBrush = new SolidBrush(outlineColor);

                foreach (var p in shape.Strokes) g.DrawPath(outlinePen, p);
                foreach (var p in shape.Fills) g.DrawPath(outlineFillPen, p);
                foreach (var p in shape.Fills) g.FillPath(outlineBrush, p);
                foreach (var p in shape.Strokes) g.DrawPath(pen, p);
                foreach (var p in shape.Fills) g.FillPath(brush, p);
            }

            foreach (var p in shape.Strokes.Concat(shape.Fills))
                p.Dispose();

            var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(large, new Rectangle(0, 0, size, size));
            }

            return result;
        }
    }
}
