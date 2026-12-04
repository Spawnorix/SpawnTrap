using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Spawntrap.UI.Utility
{
    public static class BackdropSnapshot
    {
        public static BitmapSource Capture(Rectangle bounds, int downscale = 4, int radius = 5)
        {
            using var full = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

            using (var g = Graphics.FromImage(full))
                g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);

            int w = Math.Max(1, bounds.Width / downscale);
            int h = Math.Max(1, bounds.Height / downscale);

            using var small = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(full, new Rectangle(0, 0, w, h));
            }

            var data = small.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            var pixels = new byte[stride * h];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            small.UnlockBits(data);

            var temp = new byte[pixels.Length];

            for (int pass = 0; pass < 3; pass++)
            {
                BlurHorizontal(pixels, temp, w, h, stride, radius);
                BlurVertical(temp, pixels, w, h, stride, radius);
            }

            var source = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            source.Freeze();

            return source;
        }

        private static void BlurHorizontal(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            int div = r * 2 + 1;

            for (int y = 0; y < h; y++)
            {
                int row = y * stride;

                for (int c = 0; c < 4; c++)
                {
                    int sum = 0;

                    for (int i = -r; i <= r; i++)
                        sum += src[row + Math.Clamp(i, 0, w - 1) * 4 + c];

                    for (int x = 0; x < w; x++)
                    {
                        dst[row + x * 4 + c] = (byte)(sum / div);
                        sum += src[row + Math.Min(x + r + 1, w - 1) * 4 + c] - src[row + Math.Max(x - r, 0) * 4 + c];
                    }
                }
            }
        }

        private static void BlurVertical(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            int div = r * 2 + 1;

            for (int x = 0; x < w; x++)
            {
                for (int c = 0; c < 4; c++)
                {
                    int col = x * 4 + c;
                    int sum = 0;

                    for (int i = -r; i <= r; i++)
                        sum += src[Math.Clamp(i, 0, h - 1) * stride + col];

                    for (int y = 0; y < h; y++)
                    {
                        dst[y * stride + col] = (byte)(sum / div);
                        sum += src[Math.Min(y + r + 1, h - 1) * stride + col] - src[Math.Max(y - r, 0) * stride + col];
                    }
                }
            }
        }
    }
}
