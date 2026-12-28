using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace KittyCursor
{
    internal sealed class DesktopInput
    {
        internal int X,Y,Wheel,HorizontalWheel;
        internal bool Left,Right,Middle,Volume,Busy,Toggle;
        internal Rectangle Bounds;
        internal double Scale=1;

        internal static DesktopInput Parse(string line, out int command)
        {
            string[] fields=line.Split(' ');
            if (fields.Length!=13) throw new FormatException("Expected 13 fields");
            int[] n=Array.ConvertAll(fields,int.Parse);
            if(n[4]<=0 || n[5]<=0) throw new FormatException("Invalid output bounds");
            command=n[11];
            // The Shell stage already works in logical pixels.
            return new DesktopInput { X=n[0],Y=n[1],Bounds=new Rectangle(n[2],n[3],n[4],n[5]),
                Left=(n[7]&1)!=0,Right=(n[7]&2)!=0,Middle=(n[7]&4)!=0,Wheel=n[8],HorizontalWheel=n[9],
                Volume=n[10]!=0,Toggle=command==2,Busy=n[12]!=0 };
        }
    }

    // Both Linux backends use the Windows model, physics and paw targets.
    // The replacement marker and the animal are composited together, so there
    // is never an invisible, separately positioned click target.
    internal sealed class DesktopEngine : IDisposable
    {
        readonly Options options;
        readonly CatSound sounds=new CatSound();
        readonly Placement placement=new Placement();
        Motion motion=new Motion();
        Chase chase=new Chase();
        Point last;
        Rectangle screen;
        double previous, lastPaint, activeUntil;
        int pet=-1;
        bool positioned, muted=true;
        byte[] pixels;
        internal Bitmap Frame;
        internal int X,Y;

        internal DesktopEngine(Options settings)
        {
            options=settings;
            muted=!settings.Sounds || settings.Volume==0;
        }

        internal void Refresh(bool reset)
        {
            if (reset || pet!=options.Pet)
            {
                motion=new Motion(); chase=new Chase(); pet=options.Pet;
                sounds.Stop();
            }
            bool silence=!options.Sounds || options.Volume==0;
            if (silence) sounds.Stop();
            else if(muted) sounds.Play("meow",options.Volume,pet);
            muted=silence;
            positioned=false;
        }

        internal bool Step(DesktopInput input,double now)
        {
            Point pt=new Point(input.X,input.Y);
            double scale=Math.Min(3,Math.Max(1,input.Scale));
            double dt=Math.Min(.1,Math.Max(.001,now-previous));
            previous=now;
            if (pet!=options.Pet) Refresh(false);
            if (!positioned || input.Bounds!=screen)
            {
                positioned=true; screen=input.Bounds; last=pt;
                placement.Reset(screen,options.LeftSide);
                activeUntil=now+.55;
            }
            int dx=pt.X-last.X,dy=pt.Y-last.Y;
            last=pt;
            bool volume=input.Volume && options.Meowing;
            motion.Step(dt,dx/scale,dy/scale,input.Left,input.Right,input.Middle,input.Wheel,
                        volume,input.Busy,options,input.HorizontalWheel,placement.Edge(pt,scale));
            if (motion.Sound!=null && !muted) sounds.Play(motion.Sound,options.Volume,pet);
            if (dx!=0 || dy!=0 || input.Left || input.Right || input.Middle || input.Wheel!=0 ||
                input.HorizontalWheel!=0 || volume) activeUntil=now+1.8;
            Pose pose=motion.Pose;
            int size=(int)Math.Round(options.Size*scale);
            chase.Step(dt,dx,dy,size,pose);
            if (options.Use3D && options.Pointer!=0)
                placement.Fit(pt,size,pose,pet==2?118:105);
            if (Frame!=null && now>activeUntil && pose.GroomWeight==0 && pose.Blink==0 &&
                pose.Busy==0 && pose.LiftLeft==0 && pose.LiftRight==0 &&
                now-lastPaint < (pose.Sleep>.98?.085:.045)) return false;
            lastPaint=now;
            Point anchor=options.Pointer==0 ? placement.Get(pt,size,options.LeftSide,dt) : pt;
            Paint(pose,pt,anchor,size,scale);
            return true;
        }

        static int Clamp(int n,int min,int max) { return Math.Max(min,Math.Min(n,max)); }

        void Paint(Pose p,Point pt,Point anchor,int size,double scale)
        {
            bool chaseDot=options.Use3D && options.Pointer!=0;
            int cx=anchor.X,cy=anchor.Y;
            if (chaseDot)
            {
                // Bound the transmission when a mouse teleports across screens.
                int d=Math.Min(350,Math.Max(150,3*size));
                int ox=Clamp((int)Math.Round(size*p.GroundX/100),-d,d);
                int oy=Clamp((int)Math.Round(size*(p.GroundY-48)/100),-d,d);
                p.GroundX=ox*100.0/size; p.GroundY=oy*100.0/size+48;
                cx+=ox; cy+=oy;
            }
            else
            {
                anchor.Offset((int)Math.Round(size*p.RollX/100),(int)Math.Round(size*p.RollY/100));
                cx=anchor.X; cy=anchor.Y;
            }
            int half=(int)Math.Ceiling(size*(options.Use3D?1.03:options.Pointer==0?.88:1.45))+3;
            int mark=(int)Math.Ceiling(12*scale);
            int left=cx-half,top=cy-half,right=cx+half,bottom=cy+half;
            if (options.Pointer!=0)
            {
                left=Math.Min(left,pt.X-mark); top=Math.Min(top,pt.Y-mark);
                right=Math.Max(right,pt.X+mark); bottom=Math.Max(bottom,pt.Y+mark);
            }
            int w=(right-left+15)&~15,h=(bottom-top+15)&~15;
            X=left; Y=top;
            if (Frame==null || Frame.Width!=w || Frame.Height!=h)
            {
                if (Frame!=null) Frame.Dispose();
                Frame=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
                pixels=new byte[w*h*4];
            }
            // Release the Cairo drawing context before the X11 backend or
            // the Shell encoder locks the bitmap for reading.
            using (var g=Graphics.FromImage(Frame))
            {
                g.Clear(Color.Transparent);
                if (options.Pointer==0) CatArt.Draw(g,anchor.X-X,anchor.Y-Y,size,options,p);
                else
                {
                    CatArt.AtPoint(g,anchor.X-X,anchor.Y-Y,size,options,p);
                    Marker(g,pt.X-X,pt.Y-Y,(float)scale);
                }
                g.Flush();
            }
        }

        static void Marker(Graphics g,int x,int y,float scale)
        {
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(x+.5f,y+.5f);
            g.ScaleTransform(scale,scale);
            if (options.Pointer==1)
            {
                g.FillEllipse(Brushes.White,-4.2f,-4.2f,8.4f,8.4f);
                g.FillEllipse(Brushes.Red,-3.3f,-3.3f,6.6f,6.6f);
            }
            else
            {
                using (var pad=new SolidBrush(Color.FromArgb(250,125,146)))
                using (var outline=new Pen(Color.FromArgb(52,34,43),1.2f))
                {
                    g.FillEllipse(pad,-5,-3.5f,10,8);
                    g.DrawEllipse(outline,-5,-3.5f,10,8);
                    for(int i=0;i<4;i++)
                    {
                        float u=(i-1.5f)*4.4f, v=(i==0 || i==3)?-5:-8;
                        g.FillEllipse(pad,u-2,v-2,4,4.5f);
                        g.DrawEllipse(outline,u-2,v-2,4,4.5f);
                    }
                }
            }
            g.Restore(state);
        }

        internal string Packet()
        {
            int w=Frame.Width,h=Frame.Height;
            var data=Frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
            finally { Frame.UnlockBits(data); }
            return String.Format("{0} {1} {2} {3} {4} {5} {6}",options.HideFromCapture?"P":"F",X,Y,w,h,
                                 options.Pointer,Convert.ToBase64String(pixels));
        }

        public void Dispose()
        {
            sounds.Dispose();
            if (Frame!=null) Frame.Dispose();
        }
    }
}
