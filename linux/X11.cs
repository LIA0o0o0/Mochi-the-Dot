using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace KittyCursor
{
    // Keep a private X connection. Closing it (even on process termination)
    // releases the passive shortcut, input subscription, overlay and cursor hide.
    internal sealed class X11 : IDisposable
    {
        const string X="libX11.so.6", Fix="libXfixes.so.3", Ext="libXext.so.6";
        const string Xi="libXi.so.6", Xinerama="libXinerama.so.1", Xcb="libxcb.so.1";
        const int ShapeBounding=0, ShapeInput=2, RawButtonPress=15, GenericEvent=35;
        const int Left=256, Middle=512, Right=1024;
        static readonly IntPtr None=IntPtr.Zero;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly List<Rectangle> monitors=new List<Rectangle>();
        readonly HashSet<IntPtr> busyNames=new HashSet<IntPtr>();
        IntPtr display,root,window,visual,gc,eventBuffer,selection;
        int screen,depth,xiOpcode=-1,cursorEvent=-1,px,py,width,height;
        bool mapped,hidden,busy,composited,keyDown;
        long refreshAt;
        Rectangle desktop;
        double scale=1;
        int[] pixels;
        XRect[] spans;
        internal bool Hotkey { get; private set; }

        internal X11()
        {
            display=XOpenDisplay(null);
            if(display==None) throw new InvalidOperationException("Cannot open X11 display.");
            try
            {
                int major,minor,error,first;
                screen=XDefaultScreen(display);
                root=XRootWindow(display,screen);
                if(XShapeQueryVersion(display,out major,out minor)==0 || (major==1 && minor<1))
                    throw new NotSupportedException("X11 Shape 1.1 is required for click-through.");
                if(XFixesQueryExtension(display,out first,out error)==0 ||
                    XFixesQueryVersion(display,out major,out minor)==0 || major<4)
                    throw new NotSupportedException("XFixes 4 or newer is required.");
                cursorEvent=first+1;
                XFixesSelectCursorInput(display,root,1);
                foreach(string name in new[]{"wait","watch","progress","left_ptr_watch","half-busy","busy"})
                    busyNames.Add(XInternAtom(display,name,0));

                VisualInfo info;
                if(XMatchVisualInfo(display,screen,32,4,out info)!=0)
                {
                    visual=info.Visual;
                    depth=32;
                }
                else
                {
                    visual=XDefaultVisual(display,screen);
                    depth=XDefaultDepth(display,screen);
                    if(depth!=24) throw new NotSupportedException("Requires TrueColor 24/32-bit X11.");
                }
                var attrs=new WindowAttributes {
                    OverrideRedirect=1, Colormap=XCreateColormap(display,root,visual,0) };
                // No border, transparent initial background, override-redirect.
                const int attributeMask=(1<<1)|(1<<3)|(1<<9)|(1<<13);
                window=XCreateWindow(display,root,0,0,1,1,0,depth,1,visual,attributeMask,ref attrs);
                if(window==None) throw new InvalidOperationException("X11 overlay creation failed.");
                XStoreName(display,window,"Mochi & the Dot");
                // Set the empty input shape before mapping. No input event
                // is redirected to the overlay, even above an opaque paw.
                XShapeCombineRectangles(display,window,ShapeInput,0,0,null,0,0,0);
                selection=XInternAtom(display,"_NET_WM_CM_S"+screen,0);
                gc=XCreateGC(display,window,0,None);
                eventBuffer=Marshal.AllocHGlobal(IntPtr.Size*24);
                RefreshMonitors();
                SubscribeButtons();
                Hotkey=GrabShortcut();
            }
            catch { Dispose(); throw; }
        }

        void SubscribeButtons()
        {
            int first,error;
            if(XQueryExtension(display,"XInputExtension",out xiOpcode,out first,out error)==0) return;
            int major=2,minor=1;
            if(XIQueryVersion(display,ref major,ref minor)!=0) return;
            // Raw button presses on master pointers catch quick clicks and
            // the four wheel directions without subscribing to keyboard events.
            var mask=new EventMask { Device=1, Length=2, Bits=Marshal.AllocHGlobal(2) };
            try
            {
                Marshal.WriteByte(mask.Bits,0,0);
                Marshal.WriteByte(mask.Bits,1,1<<(RawButtonPress-8));
                if(XISelectEvents(display,root,ref mask,1)!=0) xiOpcode=-1;
            }
            finally { Marshal.FreeHGlobal(mask.Bits); }
        }

        bool GrabShortcut()
        {
            // Use checked passive grabs so an occupied shortcut never changes
            // the process-wide Xlib error handler used by Mono's settings UI.
            byte code=XKeysymToKeycode(display,0x6d);
            if(code==0) return false;
            int supported;
            XkbSetDetectableAutoRepeat(display,1,out supported);
            XSync(display,0);
            IntPtr c;
            try { c=XGetXCBConnection(display); }
            catch(DllNotFoundException) { return false; }
            if(c==None) return false;
            bool plain=false;
            foreach(int locks in new[]{0,2,16,18})
            {
                // ControlMask + Mod1Mask, with optional Caps Lock and Num Lock.
                uint cookie=xcb_grab_key_checked(c,0,unchecked((uint)root.ToInt64()),(ushort)(12|locks),code,1,1);
                IntPtr error=xcb_request_check(c,cookie);
                if(error!=None) free(error);
                else if(locks==0) plain=true;
                if(!plain) break;
            }
            return plain;
        }

        void RefreshMonitors()
        {
            refreshAt=clock.ElapsedMilliseconds+1800;
            int x,y,w,h,b,d;
            IntPtr parent;
            XGetGeometry(display,root,out parent,out x,out y,out w,out h,out b,out d);
            desktop=new Rectangle(0,0,w,h);
            monitors.Clear();
            int n;
            IntPtr list=XineramaQueryScreens(display,out n);
            if(list!=None)
            {
                try
                {
                    int stride=Marshal.SizeOf(typeof(ScreenInfo));
                    for(int i=0;i<n;i++)
                    {
                        var s=(ScreenInfo)Marshal.PtrToStructure(IntPtr.Add(list,i*stride),typeof(ScreenInfo));
                        monitors.Add(new Rectangle(s.X,s.Y,s.Width,s.Height));
                    }
                }
                finally { XFree(list); }
            }
            // X11 coordinates use one scale across the entire root.
            double multiplier;
            if(double.TryParse(Environment.GetEnvironmentVariable("GDK_SCALE"),NumberStyles.Float,
                               CultureInfo.InvariantCulture,out multiplier) && multiplier>=1 && multiplier<=4)
                scale=multiplier;
            else
            {
                string resources=Marshal.PtrToStringAnsi(XResourceManagerString(display)) ?? "";
                foreach(string line in resources.Split('\n'))
                    if(line.StartsWith("Xft.dpi:",StringComparison.OrdinalIgnoreCase) &&
                       double.TryParse(line.Substring(8),NumberStyles.Float,CultureInfo.InvariantCulture,out multiplier) &&
                       multiplier>=96 && multiplier<=384) scale=multiplier/96;
            }

            bool available=depth==32 && XGetSelectionOwner(display,selection)!=None;
            if(available && !composited)
                XShapeCombineMask(display,window,ShapeBounding,0,0,None,0);
            composited=available;
        }

        internal bool Read(out DesktopInput input)
        {
            input=new DesktopInput();
            if(display==None) return false;
            if(clock.ElapsedMilliseconds>=refreshAt) RefreshMonitors();
            IntPtr rr,child;
            int x,y,wx,wy,keys;
            if(XQueryPointer(display,root,out rr,out child,out x,out y,out wx,out wy,out keys)==0)
            {
                Hide();
                return false;
            }
            input.X=x;
            input.Y=y;
            input.Scale=scale;
            input.Bounds=desktop;
            foreach(Rectangle r in monitors)
                if(r.Contains(x,y)) { input.Bounds=r; break; }
            while(XPending(display)>0)
            {
                XNextEvent(display,eventBuffer);
                int type=Marshal.ReadInt32(eventBuffer);
                if(type==2 && Hotkey)
                {
                    if(!keyDown) input.Toggle=true;
                    keyDown=true;
                }
                else if(type==3) keyDown=false;
                else if(type==cursorEvent)
                {
                    var ev=(CursorEvent)Marshal.PtrToStructure(eventBuffer,typeof(CursorEvent));
                    busy=busyNames.Contains(ev.Name);
                }
                else if(type==GenericEvent && XGetEventData(display,eventBuffer)!=0)
                {
                    try
                    {
                        var e=(Cookie)Marshal.PtrToStructure(eventBuffer,typeof(Cookie));
                        if(e.Extension!=xiOpcode || e.EventType!=RawButtonPress || e.Data==None) continue;
                        var raw=(RawEvent)Marshal.PtrToStructure(e.Data,typeof(RawEvent));
                        switch(raw.Detail)
                        {
                            case 1: keys|=Left; break;
                            case 2: keys|=Middle; break;
                            case 3: keys|=Right; break;
                            case 4: input.Wheel+=120; break;
                            case 5: input.Wheel-=120; break;
                            case 6: input.HorizontalWheel-=120; break;
                            case 7: input.HorizontalWheel+=120; break;
                        }
                    }
                    finally { XFreeEventData(display,eventBuffer); }
                }
            }
            input.Busy=busy;
            input.Left=(keys & Left)!=0;
            input.Middle=(keys & Middle)!=0;
            input.Right=(keys & Right)!=0;
            return true;
        }

        // Without an alpha compositor (including plain Xvfb), restrict the
        // window's bounding region to visible runs rather than a black square.
        void Shape(BitmapData data)
        {
            if(pixels==null || pixels.Length<width*height)
            {
                pixels=new int[width*height];
                spans=new XRect[((width+1)/2)*height+height];
            }
            for(int row=0;row<height;row++)
                Marshal.Copy(IntPtr.Add(data.Scan0,data.Stride*row),pixels,row*width,width);
            int count=0;
            for(int row=0;row<height;row++)
            {
                int i=0,start=row*width;
                while(i<width)
                {
                    while(i<width && pixels[start+i]>=0) i++;
                    int x=i;
                    while(i<width && pixels[start+i]<0) i++;
                    if(x<i) spans[count++]=new XRect { X=(short)x,Y=(short)row,Width=(ushort)(i-x),Height=1 };
                }
            }
            XShapeCombineRectangles(display,window,ShapeBounding,0,0,spans,count,0,0);
        }

        internal void Paint(Bitmap frame,int left,int top,int pointer)
        {
            if(display==None) return;
            int w=frame.Width,h=frame.Height;
            if(w!=width || h!=height || left!=px || top!=py)
            {
                XMoveResizeWindow(display,window,left,top,w,h);
                width=w; height=h; px=left; py=top;
            }
            var data=frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try
            {
                if(!composited) Shape(data);
                if(!mapped) { XMapRaised(display,window); mapped=true; }
                else XRaiseWindow(display,window);
                // XPutImage copies the pixels synchronously. Detach the bitmap
                // before destroying the XImage to keep ownership with GDI+.
                IntPtr image=XCreateImage(display,visual,depth,2,0,data.Scan0,w,h,32,data.Stride);
                if(image==None) throw new InvalidOperationException("Cannot create X11 image.");
                try { XPutImage(display,window,gc,image,0,0,0,0,w,h); }
                finally
                {
                    // XImage.data follows the width, height, xoffset and format ints.
                    Marshal.WriteIntPtr(image,4*sizeof(int),None);
                    XDestroyImage(image);
                }
                SetHidden(pointer!=0);
            }
            finally { frame.UnlockBits(data); }
            XFlush(display);
        }

        void SetHidden(bool hide)
        {
            if(hide==hidden) return;
            if(hide) XFixesHideCursor(display,root);
            else XFixesShowCursor(display,root);
            hidden=hide;
        }

        internal void Hide()
        {
            if(display==None) return;
            SetHidden(false);
            if(mapped) { XUnmapWindow(display,window); mapped=false; }
            XFlush(display);
        }

        public void Dispose()
        {
            if(display==None) return;
            Hide();
            if(eventBuffer!=None) Marshal.FreeHGlobal(eventBuffer);
            if(gc!=None) XFreeGC(display,gc);
            if(window!=None) XDestroyWindow(display,window);
            XCloseDisplay(display);
            display=None;
        }

        // Native long, XID, Atom, and Time are pointer-sized on Xlib; XCB
        // uses fixed-width wire IDs instead.
        [StructLayout(LayoutKind.Sequential)] struct VisualInfo
        {
            internal IntPtr Visual,Id;
            internal int Screen,Depth,Class;
            internal IntPtr R,G,B;
            internal int Size,Bits;
        }
        [StructLayout(LayoutKind.Sequential)] struct WindowAttributes
        {
            internal IntPtr BackgroundPixmap,BackgroundPixel,BorderPixmap,BorderPixel;
            internal int BitGravity,WinGravity,BackingStore;
            internal IntPtr BackingPlanes,BackingPixel;
            internal int SaveUnder;
            internal IntPtr EventMask,DoNotPropagateMask;
            internal int OverrideRedirect;
            internal IntPtr Colormap,Cursor;
        }
        [StructLayout(LayoutKind.Sequential)] struct ScreenInfo
        {
            internal int Screen;
            internal short X,Y,Width,Height;
        }
        [StructLayout(LayoutKind.Sequential)] struct XRect
        {
            internal short X,Y;
            internal ushort Width,Height;
        }
        [StructLayout(LayoutKind.Sequential)] struct EventMask
        {
            internal int Device,Length;
            internal IntPtr Bits;
        }
        [StructLayout(LayoutKind.Sequential)] struct EventHeader
        {
            internal int Type;
            internal IntPtr Serial;
            internal int Send;
            internal IntPtr Display;
        }
        [StructLayout(LayoutKind.Sequential)] struct CursorEvent
        {
            internal EventHeader Header;
            internal IntPtr Window;
            internal int Subtype;
            internal IntPtr CursorSerial,Timestamp,Name;
        }
        [StructLayout(LayoutKind.Sequential)] struct Cookie
        {
            internal EventHeader Header;
            internal int Extension,EventType,CookieId;
            internal IntPtr Data;
        }
        [StructLayout(LayoutKind.Sequential)] struct RawEvent
        {
            internal EventHeader Header;
            internal int Extension,EventType;
            internal IntPtr Time;
            internal int Device,Source,Detail;
        }

        [DllImport(X)] static extern IntPtr XOpenDisplay(string name);
        [DllImport(X)] static extern int XCloseDisplay(IntPtr d);
        [DllImport(X)] static extern int XDefaultScreen(IntPtr d);
        [DllImport(X)] static extern IntPtr XRootWindow(IntPtr d,int screen);
        [DllImport(X)] static extern IntPtr XDefaultVisual(IntPtr d,int screen);
        [DllImport(X)] static extern int XDefaultDepth(IntPtr d,int screen);
        [DllImport(X)] static extern int XMatchVisualInfo(IntPtr d,int screen,int depth,int cls,out VisualInfo info);
        [DllImport(X)] static extern IntPtr XCreateColormap(IntPtr d,IntPtr w,IntPtr visual,int alloc);
        [DllImport(X)] static extern IntPtr XCreateWindow(IntPtr d,IntPtr parent,int x,int y,int width,int height,
            int border,int depth,int cls,IntPtr visual,ulong mask,ref WindowAttributes attrs);
        [DllImport(X)] static extern int XStoreName(IntPtr d,IntPtr w,string name);
        [DllImport(X)] static extern int XMapRaised(IntPtr d,IntPtr w);
        [DllImport(X)] static extern int XRaiseWindow(IntPtr d,IntPtr w);
        [DllImport(X)] static extern int XMoveResizeWindow(IntPtr d,IntPtr w,int x,int y,int width,int height);
        [DllImport(X)] static extern int XUnmapWindow(IntPtr d,IntPtr w);
        [DllImport(X)] static extern int XDestroyWindow(IntPtr d,IntPtr w);
        [DllImport(X)] static extern int XGetGeometry(IntPtr d,IntPtr w,out IntPtr root,out int x,out int y,
            out int width,out int height,out int border,out int depth);
        [DllImport(X)] static extern IntPtr XCreateGC(IntPtr d,IntPtr w,ulong mask,IntPtr values);
        [DllImport(X)] static extern int XFreeGC(IntPtr d,IntPtr gc);
        [DllImport(X)] static extern IntPtr XCreateImage(IntPtr d,IntPtr v,int depth,int format,int offset,
            IntPtr data,int width,int height,int pad,int stride);
        [DllImport(X)] static extern int XPutImage(IntPtr d,IntPtr w,IntPtr gc,IntPtr image,
            int x,int y,int targetX,int targetY,int width,int height);
        [DllImport(X)] static extern int XDestroyImage(IntPtr image);
        [DllImport(X)] static extern IntPtr XInternAtom(IntPtr d,string name,int onlyIfExists);
        [DllImport(X)] static extern IntPtr XGetSelectionOwner(IntPtr d,IntPtr selection);
        [DllImport(X)] static extern IntPtr XResourceManagerString(IntPtr d);
        [DllImport(X)] static extern int XFree(IntPtr block);
        [DllImport(X)] static extern int XFlush(IntPtr d);
        [DllImport(X)] static extern int XSync(IntPtr d,int discard);
        [DllImport(X)] static extern int XQueryExtension(IntPtr d,string name,out int opcode,out int first,out int err);
        [DllImport(X)] static extern int XQueryPointer(IntPtr d,IntPtr w,out IntPtr root,out IntPtr child,
            out int x,out int y,out int winX,out int winY,out int mask);
        [DllImport(X)] static extern int XPending(IntPtr d);
        [DllImport(X)] static extern int XNextEvent(IntPtr d,IntPtr ev);
        [DllImport(X)] static extern int XGetEventData(IntPtr d,IntPtr cookie);
        [DllImport(X)] static extern void XFreeEventData(IntPtr d,IntPtr cookie);
        [DllImport(X)] static extern byte XKeysymToKeycode(IntPtr d,ulong key);
        [DllImport(X)] static extern int XkbSetDetectableAutoRepeat(IntPtr d,int detectable,out int supported);
        [DllImport("libX11-xcb.so.1")] static extern IntPtr XGetXCBConnection(IntPtr display);
        [DllImport(Xcb)] static extern uint xcb_grab_key_checked(IntPtr c,byte owner,uint root,
            ushort modifiers,byte key,byte pointerMode,byte keyboardMode);
        [DllImport(Xcb)] static extern IntPtr xcb_request_check(IntPtr c,uint cookie);
        [DllImport("libc.so.6")] static extern void free(IntPtr mem);
        [DllImport(Xi)] static extern int XIQueryVersion(IntPtr d,ref int major,ref int minor);
        [DllImport(Xi)] static extern int XISelectEvents(IntPtr d,IntPtr w,ref EventMask mask,int count);
        [DllImport(Xinerama)] static extern IntPtr XineramaQueryScreens(IntPtr d,out int count);
        [DllImport(Ext)] static extern int XShapeQueryVersion(IntPtr d,out int major,out int minor);
        [DllImport(Ext)] static extern void XShapeCombineRectangles(IntPtr d,IntPtr w,int kind,int x,int y,
            [In] XRect[] rects,int count,int op,int ordering);
        [DllImport(Ext)] static extern void XShapeCombineMask(IntPtr d,IntPtr w,int kind,int x,int y,IntPtr pixmap,int op);
        [DllImport(Fix)] static extern int XFixesQueryExtension(IntPtr d,out int first,out int error);
        [DllImport(Fix)] static extern int XFixesQueryVersion(IntPtr d,out int major,out int minor);
        [DllImport(Fix)] static extern void XFixesSelectCursorInput(IntPtr d,IntPtr w,ulong mask);
        [DllImport(Fix)] static extern void XFixesHideCursor(IntPtr d,IntPtr w);
        [DllImport(Fix)] static extern void XFixesShowCursor(IntPtr d,IntPtr w);
    }
}
