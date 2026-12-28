using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace KittyCursor
{
    internal static class LinuxLabel
    {
        [DllImport("libmochi-label.so")]
        static extern int mochi_label(IntPtr pixels, int width, int height, int stride,
            string text, double size, int rgb, int bold, int left);

        internal static void Draw(Graphics g, string text, float x, float y, float w, float h,
            Color color, float size, bool bold, bool left)
        {
            float scale;
            using(var transform=g.Transform) scale=transform.Elements[0];
            int width=Math.Max(1,(int)Math.Round(w*scale));
            int height=Math.Max(1,(int)Math.Round(h*scale));
            using(var bmp=new Bitmap(width,height,PixelFormat.Format32bppPArgb))
            {
                var area=new Rectangle(0,0,width,height);
                var data=bmp.LockBits(area,ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
                try
                {
                    int ok=mochi_label(data.Scan0,width,height,data.Stride,text,size*scale,
                        color.ToArgb(),bold?1:0,left?1:0);
                    if (ok==0 && Environment.GetEnvironmentVariable("MOCHI_TEST_FONTS")=="1")
                        throw new InvalidOperationException("Missing glyph in "+text);
                }
                finally { bmp.UnlockBits(data); }
                g.DrawImage(bmp,new RectangleF(x,y,w,h),area,GraphicsUnit.Pixel);
            }
        }
    }
}
