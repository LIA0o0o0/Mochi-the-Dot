using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace KittyCursor
{
    internal struct V
    {
        public double X, Y, Z;
        public V(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V operator +(V a, V b) { return new V(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static V operator -(V a, V b) { return new V(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static V operator *(V a, double k) { return new V(a.X * k, a.Y * k, a.Z * k); }
    }

    // Orthographic ray/ellipsoid intersections at four samples per output pixel.
    // X points right, Y down and Z out of the screen.
    internal sealed class Raster : IDisposable
    {
        int side, left, top, right, bottom;
        int[] pixels, output;
        double[] depth;
        double scale;
        float zoom;
        Bitmap image;

        internal void Begin(float size)
        {
            // Keep the work bounded at very high desktop DPI. Grow in blocks, so
            // neighbouring preview sizes can share their backing storage.
            float body = Math.Max(1f, Math.Min(160f, size));
            scale = body * .02;
            zoom = size / body;
            int needed = (int)Math.Ceiling((body * 6 + 16) / 64) * 64;
            if (side < needed || image == null)
            {
                Dispose();
                side = needed;
                pixels = new int[side * side];
                depth = new double[side * side];
                output = new int[side * side / 4];
                image = new Bitmap(side / 2, side / 2, PixelFormat.Format32bppPArgb);
            }
            else if (top < bottom)
                Array.Clear(pixels, top * side, (bottom - top) * side);
            left = top = side;
            right = bottom = 0;
        }

        internal void Egg(V center, V u, V v, V w, Color c, bool flat = false)
        {
            if (c.A == 0) return;
            // Project the three radius vectors onto the image plane. Completing
            // the square gives a horizontal span at y, then a front depth at x.
            double k = scale * scale;
            double xx = k * (u.X * u.X + v.X * v.X + w.X * w.X);
            double xy = k * (u.X * u.Y + v.X * v.Y + w.X * w.Y);
            double yy = k * (u.Y * u.Y + v.Y * v.Y + w.Y * w.Y);
            double xz = k * (u.X * u.Z + v.X * v.Z + w.X * w.Z);
            double yz = k * (u.Y * u.Z + v.Y * v.Z + w.Y * w.Z);
            double zz = k * (u.Z * u.Z + v.Z * v.Z + w.Z * w.Z);
            double det = xx * yy - xy * xy;
            if (det <= 1e-12) return;
            double p = (xz * yy - yz * xy) / det, q = (yz * xx - xz * xy) / det;
            double rz = Math.Sqrt(Math.Max(0, zz - p * xz - q * yz));
            double shear = xy / yy, span2 = det / yy, inv = 1 / span2;
            double cx = side * .5 - .5 + center.X * scale;
            double cy = side * .5 - .5 + center.Y * scale, cz = center.Z * scale;
            double ry = Math.Sqrt(yy);
            int y0 = Math.Max(0, (int)Math.Ceiling(cy - ry));
            int y1 = Math.Min(side, (int)Math.Floor(cy + ry) + 1);
            if (y0 >= y1) return;
            top = Math.Min(top, y0);
            bottom = Math.Max(bottom, y1);
            const int opaque = -16777216;
            int rgb = c.ToArgb() | opaque;
            double r = c.R, g = c.G, b = c.B;
            double dark = 1 - Math.Max(r, Math.Max(g, b)) / 255;
            for (int y = y0; y < y1; ++y)
            {
                double dy = y - cy, line = cx + shear * dy, h = 1 - dy * dy / yy;
                double half = Math.Sqrt(Math.Max(0, span2 * h));
                int x0 = Math.Max(0, (int)Math.Ceiling(line - half));
                int x1 = Math.Min(side, (int)Math.Floor(line + half) + 1);
                if (x0 >= x1) continue;
                left = Math.Min(left, x0);
                right = Math.Max(right, x1);
                double z0 = cz + q * dy, rowNormal = rz * dy / yy;
                int index = y * side + x0;
                for (int x = x0; x < x1; ++x, ++index)
                {
                    double dx = x - line;
                    double nz = Math.Sqrt(Math.Max(0, h - dx * dx * inv));
                    double z = z0 + p * (x - cx) + rz * nz;
                    if (pixels[index] != 0 && depth[index] > z) continue;
                    depth[index] = z;
                    if (flat) { pixels[index] = rgb; continue; }

                    // Analytic surface normal. Broad diffuse light from upper
                    // left, plus a little cool grazing light on dark coats.
                    double grad = rz * dx * inv;
                    double nx = grad - p * nz, ny = rowNormal - shear * grad - q * nz;
                    double length = Math.Sqrt(nx * nx + ny * ny + nz * nz + 1e-20);
                    double light = .5 + (-.26 * nx - .35 * ny + .245 * nz) / length;
                    double rim = 1 - nz / length;
                    double tone = .42 + .58 * light;
                    double lift = dark * (16 * light * light * light + 9 * rim * rim);
                    pixels[index] = opaque | ((int)(r * tone + lift + .5) << 16)
                        | ((int)(g * tone + lift + .5) << 8) | (int)(b * tone + lift * 1.2 + .5);
                }
            }
        }

        // Mark only outside samples near the visible silhouette. Positive
        // markers never propagate as new geometry or draw seams between parts.
        void Outline(int radius, Color color)
        {
            int mark = 0x1000000 | (color.ToArgb() & 0xffffff);
            for (int y = top; y < bottom; ++y)
            {
                int i = y * side + left;
                for (int x = left; x < right; ++x, ++i)
                {
                    if (pixels[i] >= 0) continue;
                    if (x > 0 && x + 1 < side && y > 0 && y + 1 < side &&
                        pixels[i - 1] < 0 && pixels[i + 1] < 0 &&
                        pixels[i - side] < 0 && pixels[i + side] < 0) continue;
                    for (int dy = -radius; dy <= radius; ++dy)
                    {
                        if (y + dy < 0 || y + dy >= side) continue;
                        int extent = (int)Math.Sqrt(radius * radius + radius / 2 - dy * dy);
                        int row = (y + dy) * side, end = row + Math.Min(side - 1, x + extent);
                        for (int j = row + Math.Max(0, x - extent); j <= end; ++j)
                            if (pixels[j] == 0) pixels[j] = mark;
                    }
                }
            }
        }

        internal void Finish(Graphics g, float originX, float originY, bool outline, Color outlineColor)
        {
            if (left >= right || top >= bottom) return;
            int pad = 0;
            if (outline && outlineColor.A > 0)
            {
                pad = Math.Max(1, (int)Math.Round(2 * scale));
                Outline(pad, outlineColor);
            }
            int x0 = Math.Max(0, left - pad - 2) & ~1;
            int x1 = Math.Min(side, right + pad + 3) & ~1;
            top = Math.Max(0, top - pad - 2) & ~1;
            bottom = Math.Min(side, bottom + pad + 3) & ~1;
            int width = (x1 - x0) / 2, height = (bottom - top) / 2;
            // A scaled or translated GDI+ draw can also sample just outside
            // its source rectangle. Clear those texels from previous frames.
            var area = new Rectangle(0, 0, image.Width, Math.Min(image.Height, height + 2));
            int count = area.Width * area.Height;
            Array.Clear(output, 0, count);
            // Box-filter premultiplied channels, keeping fully transparent
            // samples black so that desktop composition has no colour fringes.
            const int rb = 0xff00ff, green = 0xff00;
            for (int y = top; y < bottom; y += 2)
            {
                int dest = (y - top) / 2 * image.Width;
                int end = y * side + x1;
                for (int i = y * side + x0; i < end; i += 2)
                {
                    int a = pixels[i], b = pixels[i + 1], c = pixels[i + side], d = pixels[i + side + 1];
                    if ((a | b | c | d) == 0) { ++dest; continue; }
                    int n = (a != 0 ? 1 : 0) + (b != 0 ? 1 : 0) + (c != 0 ? 1 : 0) + (d != 0 ? 1 : 0);
                    int redBlue = ((a & rb) + (b & rb) + (c & rb) + (d & rb) + 0x20002) >> 2;
                    int gr = ((a & green) + (b & green) + (c & green) + (d & green) + 0x200) >> 2;
                    output[dest++] = (((n * 255 + 2) >> 2) << 24) | (redBlue & rb) | (gr & green);
                }
            }
            var data = image.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(output, 0, data.Scan0, count); }
            finally { image.UnlockBits(data); }
            float xPos = originX + (x0 / 2 - side / 4) * zoom;
            float yPos = originY + (top / 2 - side / 4) * zoom;
            g.DrawImage(image, new RectangleF(xPos, yPos, width * zoom, height * zoom),
                        new RectangleF(0, 0, width, height), GraphicsUnit.Pixel);
        }

        public void Dispose()
        {
            if (image != null) image.Dispose();
            image = null;
            pixels = output = null;
            depth = null;
        }
    }
}
