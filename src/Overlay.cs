using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KittyCursor
{
#if !LINUX
    // A persistent premultiplied BGRA surface. No bitmap or HDC churn per frame.
    internal sealed class Surface : IDisposable
    {
        internal readonly IntPtr DC;
        internal readonly Bitmap Image;
        internal readonly Graphics G;
        readonly IntPtr handle, original;
        public Surface(int width)
        {
            DC=Native.CreateCompatibleDC(IntPtr.Zero);
            var info=new Native.BitmapInfo { Size=40, Width=width, Height=-width, Planes=1, Bits=32 };
            IntPtr pixels;
            handle=Native.CreateDIBSection(DC,ref info,0,out pixels,IntPtr.Zero,0);
            if (DC==IntPtr.Zero || handle==IntPtr.Zero) throw new InvalidOperationException("Windows 無法建立透明畫面。");
            original=Native.SelectObject(DC,handle);
            Image=new Bitmap(width,width,width*4,PixelFormat.Format32bppPArgb,pixels);
            G=Graphics.FromImage(Image);
        }
        public void Dispose()
        {
            G.Dispose(); Image.Dispose();
            Native.SelectObject(DC,original); Native.DeleteObject(handle); Native.DeleteDC(DC);
        }
    }

    internal sealed class Overlay : NativeWindow, IDisposable
    {
        internal const string WindowName="MochiCursor.Overlay.48D2B6A1";
        internal const int OpenSettings=0x8000+15;
        const int Transparent=0x20, NoActivate=0x08000000, TopMost=8, Layered=0x80000, Tool=0x80;
        internal event Action ToggleRequested, SettingsRequested, EndRequested;
        internal bool Hotkey, RawMouse;
        internal int Wheel, HorizontalWheel, Taps;
        internal bool MonitorDirty=true;
        internal bool Showing { get; private set; }
        internal bool Excluded { get; private set; }
        Surface surface;
        IntPtr buffer;
        readonly uint header=(uint)(8+2*IntPtr.Size);
        internal Overlay(bool listen)
        {
            CreateHandle(new CreateParams {
                Caption=listen ? WindowName : "MochiCursor.SmokeTest",
                Style=unchecked((int)0x80000000),
                ExStyle=Transparent|NoActivate|TopMost|Layered|Tool, Width=1, Height=1 });
            if (listen)
            {
                Hotkey=Native.RegisterHotKey(Handle,1,0x4003,0x4d); // Ctrl+Alt+M, no repeat
                buffer=Marshal.AllocHGlobal(128);
                Listen(true);
            }
        }
        internal void Listen(bool enabled)
        {
            if (enabled==RawMouse) return;
            if (enabled) RawMouse=RegisterMouse(Handle,0x100);
            else if (RegisterMouse(IntPtr.Zero,1)) RawMouse=false;
        }
        static bool RegisterMouse(IntPtr target,int flags)
        {
            var mouse=new Native.RawDevice { Page=1, Usage=2, Flags=flags, Target=target };
            return Native.RegisterRawInputDevices(ref mouse,1,Marshal.SizeOf(mouse));
        }
        void OnMouse(IntPtr data)
        {
            uint size=128;
            if (buffer==IntPtr.Zero || Native.GetRawInputData(data,0x10000003,buffer,ref size,header)!=header+24 ||
                Marshal.ReadInt32(buffer)!=0) return;
            // RAWMOUSE: button flags and signed wheel delta share one aligned DWORD.
            int buttons=Marshal.ReadInt16(buffer,(int)header+4);
            Taps |= buttons & 0x15;
            if ((buttons & 0x400)!=0) Wheel+=Marshal.ReadInt16(buffer,(int)header+6);
            if ((buttons & 0x800)!=0) HorizontalWheel+=Marshal.ReadInt16(buffer,(int)header+6);
        }
        internal void CapturePreference(bool hide)
        {
            Excluded=Native.SetWindowDisplayAffinity(Handle,hide?0x11u:0u) && hide;
        }
        internal void Hide()
        {
            if (Showing) Native.ShowWindow(Handle,0);
            Showing=false;
        }
        internal void Paint(Point center,int bodySize,Options o,Pose p)
        {
            bool chasing=o.Use3D && o.Pointer!=0;
            int side=2*(int)Math.Ceiling(bodySize*(o.Use3D?1.06:o.Pointer==0?.88:1.44))+4;
            Point offset=Point.Empty;
            if (chasing)
            {
                // Follow the cat with the transparent surface. The physical
                // pointer remains a hardware cursor even at high mouse speeds.
                offset=new Point((int)Math.Round(bodySize*p.GroundX/100.0),
                                 (int)Math.Round(bodySize*(p.GroundY-48)/100.0));
                center.Offset(offset);
            }
            else
            {
                center.Offset((int)Math.Round(bodySize*p.RollX/100.0),
                              (int)Math.Round(bodySize*p.RollY/100.0));
            }
            if (surface==null || surface.Image.Width!=side)
            {
                if (surface!=null) surface.Dispose();
                surface=new Surface(side);
            }
            surface.G.Clear(Color.Transparent);
            if (o.Pointer==0) CatArt.Draw(surface.G,side/2,side/2,bodySize,o,p);
            else CatArt.AtPoint(surface.G,side/2-offset.X,side/2-offset.Y,bodySize,o,p);
            surface.G.Flush();
            var blend=new Native.Blend { Alpha=255, AlphaFormat=1 };
            Point dest=new Point(center.X-side/2,center.Y-side/2), origin=Point.Empty;
            Size size=new Size(side,side);
            if (!Native.UpdateLayeredWindow(Handle,IntPtr.Zero,ref dest,ref size,surface.DC,ref origin,0,ref blend,2))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if (!Showing)
            {
                Native.SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x53);
                Showing=true;
            }
        }
        protected override void WndProc(ref Message msg)
        {
            switch(msg.Msg)
            {
                case 0x84: msg.Result=new IntPtr(-1); return; // HTTRANSPARENT
                case 0x21: msg.Result=new IntPtr(3); return; // MA_NOACTIVATE
                case 0xff: OnMouse(msg.LParam); break;
                case 0x312: if (ToggleRequested!=null) ToggleRequested(); return;
                case OpenSettings: if (SettingsRequested!=null) SettingsRequested(); return;
                case 0x7e: case 0x2e0: MonitorDirty=true; break;
                case 0x11: msg.Result=new IntPtr(1); return;
                case 0x16: if (msg.WParam==IntPtr.Zero) break; goto case 0x10;
                case 0x10: if (EndRequested!=null) EndRequested(); return;
            }
            base.WndProc(ref msg);
        }
        public void Dispose()
        {
            Hide();
            if (Hotkey) Native.UnregisterHotKey(Handle,1);
            Listen(false);
            if (buffer!=IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            buffer=IntPtr.Zero;
            if (surface!=null) surface.Dispose();
            DestroyHandle();
        }
    }

#endif
    internal sealed class Placement
    {
        Rectangle bounds;
        bool left, above;
        double x, y;
        bool ready;
        internal void Reset(Rectangle screen, bool preferLeft)
        {
            ready=false; bounds=screen; left=preferLeft; above=false;
        }
        internal int Edge(Point mouse,double scale)
        {
            int left=mouse.X-bounds.Left, right=bounds.Right-1-mouse.X;
            int top=mouse.Y-bounds.Top, bottom=bounds.Bottom-1-mouse.Y;
            if(left==0) return 1;
            if(right==0) return 2;
            if(top==0) return 3;
            if(bottom==0) return 4;
            return Math.Min(Math.Min(left,right),Math.Min(top,bottom))<18*scale ? -1 : 0;
        }
        // Keep the eyes and paws visible near the edge of the desktop. Only
        // move the body. The beam and the paw's landing point stay fixed.
        internal void Fit(Point mouse,int size,Pose pose,int topMargin=105)
        {
            double unit=100.0/size;
            double minX=(bounds.Left-mouse.X)*unit+40;
            double maxX=(bounds.Right-mouse.X)*unit-40;
            double minY=(bounds.Top-mouse.Y)*unit+topMargin;
            double maxY=(bounds.Bottom-mouse.Y)*unit-12;
            double footX=Math.Max(minX,Math.Min(maxX,pose.GroundX));
            double footY=Math.Max(minY,Math.Min(maxY,pose.GroundY));
            double touch=Math.Max(pose.LeftPaw,pose.RightPaw);
            if(minY>21 && touch>0 && footY==minY && Math.Abs(footX)<76)
            {
                pose.HighGrip=Math.Min(1,(minY-21)/84);
                double side=footX>0?1:-1;
                if (maxX<40) side=-1;
                if (minX> -40) side=1;
                double goal=side*Math.Max(40,Math.Min(52,Math.Abs(footX)));
                footX+=(goal-footX)*touch*Math.Min(1,pose.HighGrip*3);
            }
            if (footX==pose.GroundX && footY==pose.GroundY) return;
            // While seated, face the displaced marker. Running still follows
            // the direction of travel rather than reflecting off the boundary.
            double correction=Math.IEEERemainder(Math.Atan2(-footX,footY/Chase.FloorScale)-pose.Yaw,2*Math.PI);
            pose.Yaw+=pose.Sit*(1-pose.Curl)*correction;
            if (pose.HighGrip>0)
            {
                double face=Math.Atan2(-footX,19);
                pose.Yaw+=Math.IEEERemainder(face-pose.Yaw,2*Math.PI)*Math.Min(1,pose.HighGrip*2)*touch;
            }
            pose.GroundX=footX;
            pose.GroundY=footY;
        }
        // Hysteresis prevents bouncing when the pointer rests near a screen edge.
        static bool Flip(bool negative,bool preferNegative,int position,int min,int max,int size)
        {
            int before=position-min,after=max-position;
            if (before<1.24*size) return false;
            if (after<1.24*size) return true;
            if ((preferNegative?before:after)>1.57*size) return preferNegative;
            return negative;
        }
        internal Point Get(Point mouse,int size,bool preferLeft,double dt)
        {
            left=Flip(left,preferLeft,mouse.X,bounds.Left,bounds.Right,size);
            above=Flip(above,false,mouse.Y,bounds.Top,bounds.Bottom,size);
            int tx=mouse.X+(int)Math.Round((left?-.65:.59)*size);
            int ty=mouse.Y+(int)Math.Round((above?-.6:.63)*size);
            double lag=ready?Math.Exp(-44*dt):0;
            double maxLag=.13*size;
            x=tx+Math.Max(-maxLag,Math.Min(maxLag,(x-tx)*lag));
            y=ty+Math.Max(-maxLag,Math.Min(maxLag,(y-ty)*lag));
            ready=true;
            return new Point((int)Math.Round(x),(int)Math.Round(y));
        }
    }
}
