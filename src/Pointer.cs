using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;

namespace KittyCursor
{
    internal sealed class Pointer : IDisposable
    {
        // Arrow, text, hand, working, busy, cross, selection, resize, move, unavailable, help.
        internal static readonly uint[] CursorIds={32512,32513,32649,32650,32514,32515,32516,
                                                  32642,32643,32644,32645,32646,32648,32651};
        internal int Mode { get; private set; }
        Process guard;
        EventWaitHandle released;
        // The system draws the marker at the real mouse position, independently
        // of the animation timer. All replacements have the same center hotspot.
        internal static IntPtr Make(int mode,int side)
        {
            using (var image=new Bitmap(side,side,PixelFormat.Format32bppArgb))
            {
                using (Graphics g=Graphics.FromImage(image))
                using (var ink=new SolidBrush(Color.FromArgb(37,34,50)))
                using (var rose=new SolidBrush(Color.FromArgb(255,150,143)))
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    g.ScaleTransform(side/32f,side/32f);
                    if (mode==1)
                    {
                        using (var halo=new SolidBrush(Color.FromArgb(63,255,45,41)))
                            g.FillEllipse(halo,11.75f,11.75f,8.5f,8.5f);
                        g.FillEllipse(Brushes.White,12.6f,12.6f,6.8f,6.8f);
                        using (var red=new SolidBrush(Color.FromArgb(255,28,39)))
                            g.FillEllipse(red,13.35f,13.35f,5.3f,5.3f);
                    }
                    else
                    {
                        for (int pass=0;pass<3;pass++)
                        {
                            Brush brush=pass==0 ? Brushes.White : pass==1 ? ink : rose;
                            float r=pass==0?3.25f:pass==1?1.9f:0;
                            g.FillEllipse(brush,10-r,13-r,12+2*r,8+2*r);
                            for (int j=0;j<4;j++)
                            {
                                float x=5.5f+j*5.7f,y=(j==0||j==3)?9.7f:6.3f;
                                g.FillEllipse(brush,x-r,y-r,3.8f+2*r,4.4f+2*r);
                            }
                        }
                    }
                }
                var info=new Native.IconInfo { X=side/2, Y=side/2 };
                try
                {
                    // Preserve alpha in the soft rim. A compatible bitmap can flatten
                    // partially transparent red pixels to black on some desktops.
                    var spec=new Native.BitmapInfo { Size=40, Width=side, Height=-side, Planes=1, Bits=32 };
                    IntPtr pixels;
                    info.Color=Native.CreateDIBSection(IntPtr.Zero,ref spec,0,out pixels,IntPtr.Zero,0);
                    if (info.Color==IntPtr.Zero) return IntPtr.Zero;
                    var data=image.LockBits(new Rectangle(0,0,side,side),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                    try
                    {
                        var bits=new int[side*side];
                        System.Runtime.InteropServices.Marshal.Copy(data.Scan0,bits,0,bits.Length);
                        System.Runtime.InteropServices.Marshal.Copy(bits,0,pixels,bits.Length);
                    }
                    finally { image.UnlockBits(data); }
                    info.Mask=Native.CreateBitmap(side,side,1,1,new byte[((side+15)/16)*2*side]);
                    return Native.CreateIconIndirect(ref info);
                }
                finally
                {
                    Native.DeleteObject(info.Color); Native.DeleteObject(info.Mask);
                }
            }
        }
        // The watchdog waits without polling. Do not change the cursor unless
        // we have a second process ready to restore it if this process crashes.
        static string Name(int pid) { return @"Local\MochiCursor-" + pid; }
        internal static int Watch(int owner)
        {
            try
            {
                using (var parent=Process.GetProcessById(owner))
                using (var ready=EventWaitHandle.OpenExisting(Name(owner)+"-ready"))
                using (var done=EventWaitHandle.OpenExisting(Name(owner)+"-done"))
                using (var exited=new ManualResetEvent(false))
                {
                    exited.SafeWaitHandle=new Microsoft.Win32.SafeHandles.SafeWaitHandle(parent.Handle,false);
                    ready.Set();
                    if (WaitHandle.WaitAny(new WaitHandle[] { done,exited })==1) RestoreSystem();
                }
                return 0;
            }
            catch (Exception) { return 1; }
        }
        internal bool Arm()
        {
            if (guard!=null && !guard.HasExited) return true;
            ReleaseGuard();
            int pid;
            using (var current=Process.GetCurrentProcess()) pid=current.Id;
            try
            {
                using (var ready=new EventWaitHandle(false,EventResetMode.AutoReset,Name(pid)+"-ready"))
                {
                    released=new EventWaitHandle(false,EventResetMode.ManualReset,Name(pid)+"-done");
                    released.Reset();
                    guard=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--watch "+pid)
                        { CreateNoWindow=true, UseShellExecute=false, WindowStyle=ProcessWindowStyle.Hidden });
                    if (guard!=null && ready.WaitOne(2500) && !guard.HasExited) return true;
                }
            }
            catch (Exception) { }
            ReleaseGuard();
            return false;
        }
        void ReleaseGuard()
        {
            if (released!=null) released.Set();
            if (guard!=null) { guard.WaitForExit(750); guard.Dispose(); guard=null; }
            if (released!=null) { released.Dispose(); released=null; }
        }
        static bool RestoreSystem() { return Native.SystemParametersInfo(0x57,0,IntPtr.Zero,0); }
        readonly Func<int,bool> setMarker;
        readonly Func<bool> restore;
        internal Pointer() : this(SetMarker,RestoreSystem) { }
        internal Pointer(Func<int,bool> set,Func<bool> reset)
        {
            setMarker=set; restore=reset;
        }
        static bool SetMarker(int mode)
        {
            int side=Math.Max(32,SystemInformation.CursorSize.Width);
            for (int i=0;i<CursorIds.Length;i++)
            {
                // A successful SetSystemCursor consumes its handle. Each slot needs its own copy.
                IntPtr marker=Make(mode,side);
                if (marker!=IntPtr.Zero && Native.SetSystemCursor(marker,CursorIds[i])) continue;
                if (marker!=IntPtr.Zero) Native.DestroyCursor(marker);
                if (i==0) return false;
            }
            return true;
        }
        internal bool Apply(int mode)
        {
            if (mode==Mode && (mode==0 || (guard!=null && !guard.HasExited))) return true;
            if (mode==0)
            {
                if (Mode!=0 && !restore()) return false;
                Mode=0;
                ReleaseGuard();
                return true;
            }
            if (!Arm()) return false;
            if (!setMarker(mode))
            {
                if (Mode==0) ReleaseGuard();
                return false;
            }
            Mode=mode;
            return true;
        }
        public void Dispose()
        {
            if (Apply(0)) ReleaseGuard(); // On failure, let the guard retry when the parent exits.
        }
    }
}