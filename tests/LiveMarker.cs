using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.IO;

namespace KittyCursor
{
    internal static class LiveMarker
    {
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon,out Native.IconInfo info);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc,int x,int y,IntPtr icon,int width,int height,uint step,IntPtr brush,uint flags);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        static int[] Read(IntPtr cursor, int side, string preview)
        {
            Check(cursor!=IntPtr.Zero,"null handle");
            Native.IconInfo info;
            Check(GetIconInfo(cursor,out info),"unable to read cursor");
            Native.DeleteObject(info.Color); Native.DeleteObject(info.Mask);
            int[] pixels=new int[side*side+2];
            using(var bmp=new Bitmap(side,side,PixelFormat.Format32bppRgb))
            using(var g=Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(160,169,170));
                IntPtr hdc=g.GetHdc();
                try { Check(DrawIconEx(hdc,0,0,cursor,side,side,0,IntPtr.Zero,3),"unable to draw cursor"); }
                finally { g.ReleaseHdc(hdc); }
                for (int y=0;y<side;y++) for(int x=0;x<side;x++) pixels[x+y*side]=bmp.GetPixel(x,y).ToArgb();
                if (preview!=null) bmp.Save(preview,ImageFormat.Png);
            }
            pixels[side*side]=info.X; pixels[side*side+1]=info.Y;
            return pixels;
        }
        static int[] GetSlot(uint slot,int side)
        {
            return Read(Native.LoadCursor(IntPtr.Zero,new IntPtr(slot)),side,null);
        }
        static bool Equal(int[] a,int[] b)
        {
            for(int i=0;i<a.Length;i++) if (a[i]!=b[i]) return false;
            return true;
        }
        static void VerifyDot(int[] a,int size)
        {
            int center=size/2,area=0,xMin=size,xMax=0,yMin=size,yMax=0;
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
                if (a[y*size+x]!=Color.FromArgb(160,169,170).ToArgb())
                {
                    area++; xMin=Math.Min(x,xMin); xMax=Math.Max(x,xMax);
                    yMin=Math.Min(y,yMin); yMax=Math.Max(y,yMax);
                }
            Console.WriteLine("Dot {0}x{1} in {2}px, ink={3}px, hotspot={4},{5}",xMax-xMin+1,yMax-yMin+1,size,area,a[size*size],a[size*size+1]);
            Check(a[size*size]==center && a[size*size+1]==center,"cursor hotspot");
            Check(area>=14 && area<size*size*.09 && Math.Abs(xMin+xMax-size)<3 && Math.Abs(yMin+yMax-size)<3,"dot bounds");
            Color spot=Color.FromArgb(a[center*size+center]);
            Check(spot.R>230 && spot.G<65 && spot.B<75,"center should be laser red");
        }
        static void CloseOld()
        {
            IntPtr hwnd=Native.FindWindow(null,Overlay.WindowName);
            if (hwnd==IntPtr.Zero) return;
            int pid;
            GetWindowThreadProcessId(hwnd,out pid);
            using (var process=Process.GetProcessById(pid))
            {
                string expected=Path.GetFullPath("MochiCursor.exe");
                Check(String.Equals(process.MainModule.FileName,expected,StringComparison.OrdinalIgnoreCase),"unexpected process path");
                Check(Native.PostMessage(hwnd,0x10,IntPtr.Zero,IntPtr.Zero) && process.WaitForExit(5000),"normal shutdown of previous copy failed");
                Console.WriteLine("Previous build exited normally.");
            }
        }
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length==2 && args[0]=="--watch") return Pointer.Watch(int.Parse(args[1]));
            try
            {
                int size=Math.Max(32,SystemInformation.CursorSize.Width);
                var marker=Pointer.Make(1,size);
                int[] dot;
                try
                {
                    dot=Read(marker,size,@"build\dot.png");
                    VerifyDot(dot,size);
                }
                finally { Native.DestroyCursor(marker); }
                if (args.Length==0) return 0;
                if (args[0]=="--upgrade") CloseOld();
                else if (args[0]!="--verify-active") throw new ArgumentException();
                var before=GetSlot(32512,size);
                if (args[0]=="--upgrade")
                {
                    using (var pointer=new Pointer())
                    {
                        Check(pointer.Apply(1),"unable to install dot");
                        VerifyDot(GetSlot(32512,size),size);
                        foreach (uint slot in Pointer.CursorIds)
                            Check(Equal(GetSlot(slot,size),dot),"not replaced: "+slot);
                        Check(pointer.Apply(0),"unable to restore arrow");
                    }
                    Check(Equal(GetSlot(32512,size),before),"arrow differs after restore");
                    Console.WriteLine("PASS native cursor set, every standard slot, original arrow restored.");
                }
                else
                {
                    VerifyDot(before,size);
                    foreach(uint slot in Pointer.CursorIds)
                        Check(Equal(GetSlot(slot,size),dot),"inactive: "+slot);
                    Console.WriteLine("PASS running desktop cursor has dot enabled.");
                }
                return 0;
            }
            catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        }
    }
}