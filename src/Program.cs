using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly:System.Reflection.AssemblyTitle("糯米貓")]
[assembly:System.Reflection.AssemblyProduct("Mochi Cursor")]
[assembly:System.Reflection.AssemblyVersion("1.9.0.0")]

namespace KittyCursor
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            int pid;
            if (args.Length==2 && args[0]=="--watch" && int.TryParse(args[1],out pid)) return Pointer.Watch(pid);
            bool created;
            using (var mutex=new System.Threading.Mutex(true,@"Local\MochiCursor.48D2B6A1",out created))
            {
                if (!created)
                {
                    IntPtr other=Native.FindWindow(null,Overlay.WindowName);
                    if (other!=IntPtr.Zero) Native.PostMessage(other,Overlay.OpenSettings,IntPtr.Zero,IntPtr.Zero);
                    return 0;
                }
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                    using (var app=new DesktopCat())
                    {
                        app.Start(args.Length==1 && args[0]=="--dot");
                        Application.Run(app);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show("糯米貓無法繼續執行。\n\n"+ex.Message,"糯米貓",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    return 1;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }

    internal sealed class DesktopCat : ApplicationContext
    {
        readonly Timer tick=new Timer { Interval=15 };
        readonly Timer saveTimer=new Timer { Interval=400 };
        readonly Overlay overlay=new Overlay(true);
        readonly CatSound sounds=new CatSound();
        readonly Pointer pointer;
        readonly Placement placement=new Placement();
        readonly Options options;
        readonly string path;
        readonly NotifyIcon tray=new NotifyIcon();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly Icon icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly IntPtr wait=Native.LoadCursor(IntPtr.Zero,new IntPtr(32514));
        readonly IntPtr starting=Native.LoadCursor(IntPtr.Zero,new IntPtr(32650));
        readonly ToolStripMenuItem toggle=new ToolStripMenuItem();
        SettingsForm settings;
        static readonly int CursorInfoBytes=Marshal.SizeOf(typeof(Native.CursorInfo));
        int activePet=-1;
        double hiddenSince=-1;
        Motion motion=new Motion();
        Chase chase=new Chase();
        bool paused, disposed, positioned, muted, dirty, ending;
        IntPtr monitor;
        double previous, lastPaint, scale, activeUntil;
        Point lastPoint;
        internal DesktopCat() : this(Options.FileName,new Pointer()) { }
        internal DesktopCat(string settingsPath,Pointer cursorController)
        {
            path=settingsPath;
            options=Options.Read(path);
            pointer=cursorController;
        }
        internal void Start(bool useDot=false)
        {
            if (useDot) { options.Pointer=1; options.Simple=true; options.Coat=0; options.Pet=0; }
            tray.Icon=icon;
            tray.ContextMenuStrip=menu;
            tray.DoubleClick+=delegate { Open(); };
            menu.Items.Add("開啟糯米貓設定",null,delegate { Open(); });
            menu.Items.Add(toggle);
            toggle.Click+=delegate { Toggle(); };
            if (overlay.Hotkey) toggle.ShortcutKeyDisplayString="Ctrl+Alt+M";
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("結束糯米貓",null,delegate { Quit(); });
            overlay.ToggleRequested+=Toggle;
            overlay.SettingsRequested+=Open;
            overlay.EndRequested+=Quit;
            tick.Tick+=Frame;
            saveTimer.Tick+=delegate { Save(); };
            tray.Visible=true;
            bool first=!File.Exists(path);
            Apply();
            if (first) Open();
            if (!overlay.Hotkey) Notice("Ctrl + Alt + M 已被占用，請用通知區選單暫停。");
            else if (!overlay.RawMouse) Notice("無法接收滾輪訊號，其他動作仍可使用。");
        }
        void Notice(string msg)
        {
            tray.ShowBalloonTip(3500,"糯米貓",msg,ToolTipIcon.Info);
        }
        void Open()
        {
            if (settings==null || settings.IsDisposed)
            {
                settings=new SettingsForm(options,Apply) { Icon=icon };
                settings.FormClosed+=delegate { settings=null; Save(); };
                settings.Show();
            }
            settings.Activate();
        }
        void Save()
        {
            saveTimer.Stop();
            if (dirty && !options.Save(path) && !ending)
                Notice("無法儲存偏好設定，本次調整仍會生效。");
            dirty=false;
        }
        void Toggle()
        {
            paused=!paused;
            motion=new Motion();
            chase=new Chase();
            hiddenSince=-1;
            overlay.Listen(!paused);
            overlay.HorizontalWheel=overlay.Wheel=overlay.Taps=0;
            Apply();
        }
        void Apply()
        {
            options.Normalize();
            if (activePet!=options.Pet)
            {
                activePet=options.Pet;
                sounds.Stop();
                // Clear the previous animal's idle pose, keep the current
                // position and direction relative to the hardware pointer.
                motion=new Motion();
            }
            toggle.Text=paused?"繼續陪伴":"暫停";
            tray.Text=Options.Pets[activePet]+(paused?"（已暫停）":" · 按兩下開啟設定");
            if (paused) { tick.Stop(); overlay.Hide(); }
            if (!pointer.Apply(paused?0:options.Pointer))
            {
                if (!paused) options.Pointer=pointer.Mode;
                Notice("無法切換游標。若箭頭未恢復，可到 Windows 滑鼠內容重新套用指標配置。");
            }
            if (paused || !options.Sounds || options.Volume==0) sounds.Stop();
            else if (muted) sounds.Play("meow",options.Volume,activePet);
            muted=!options.Sounds || options.Volume==0;
            if (!paused)
            {
                overlay.CapturePreference(options.HideFromCapture);
                overlay.MonitorDirty=true;
                positioned=false;
                previous=clock.Elapsed.TotalSeconds;
                activeUntil=previous+.6;
                Frame(this,EventArgs.Empty);
                tick.Start();
            }
            dirty=true;
            saveTimer.Stop(); saveTimer.Start();
        }
        // Windows can hide the pointer while typing. Keep the sleeping cat on the
        // desktop, but avoid covering a full-screen application using relative input.
        static bool HiddenInFullScreen(Point pt)
        {
            IntPtr foreground=Native.GetForegroundWindow();
            if (foreground==IntPtr.Zero || foreground==Native.GetShellWindow()) return false;
            Native.Rect window;
            if (!Native.GetWindowRect(foreground,out window)) return false;
            Rectangle bounds=Screen.FromPoint(pt).Bounds;
            if (window.Left>bounds.Left || window.Top>bounds.Top || window.Right<bounds.Right || window.Bottom<bounds.Bottom)
                return false;
            var title=new System.Text.StringBuilder(64);
            Native.GetClassName(foreground,title,title.Capacity);
            return title.ToString()!="WorkerW" && title.ToString()!="Progman";
        }
        static bool Down(int key) { return Native.GetAsyncKeyState(key)<0; }
        void Frame(object sender, EventArgs e)
        {
            double now=clock.Elapsed.TotalSeconds;
            double dt=Math.Min(.10,Math.Max(.001,now-previous));
            previous=now;
            int taps=overlay.Taps, wheel=overlay.Wheel, horizontalWheel=overlay.HorizontalWheel;
            overlay.Taps=overlay.Wheel=overlay.HorizontalWheel=0;
            Point pt;
            bool ok=Native.GetCursorPos(out pt);
            // cbSize is an input for every call. Never reuse a buffer returned by Windows.
            var cursor=new Native.CursorInfo { Size=CursorInfoBytes };
            bool info=Native.GetCursorInfo(ref cursor);
            bool hidden=info && (cursor.Flags&1)==0;
            if (!hidden) hiddenSince=-1;
            else if (hiddenSince<0) hiddenSince=now;
            if (!ok || (hidden && now-hiddenSince>.4 && ((cursor.Flags&2)!=0 || HiddenInFullScreen(pt))))
            {
                overlay.Hide(); positioned=false; return;
            }

            IntPtr m=Native.MonitorFromPoint(pt,2);
            if (m!=monitor || overlay.MonitorDirty || !positioned)
            {
                uint dpiX,dpiY;
                scale=Native.GetDpiForMonitor(m,0,out dpiX,out dpiY)==0 && dpiX>0 ? dpiX/96.0 : 1;
                placement.Reset(Screen.FromPoint(pt).Bounds,options.LeftSide);
                lastPoint=pt;
                monitor=m; overlay.MonitorDirty=false; positioned=true;
            }
            int dx=pt.X-lastPoint.X, dy=pt.Y-lastPoint.Y;
            lastPoint=pt;
            bool left=Down(1)||(taps&1)!=0, right=Down(2)||(taps&4)!=0, middle=Down(4)||(taps&16)!=0;
            bool vol=options.Meowing && (Native.GetAsyncKeyState(0xad)!=0 |
                Native.GetAsyncKeyState(0xae)!=0 | Native.GetAsyncKeyState(0xaf)!=0);
            bool busy=info && cursor.Cursor!=IntPtr.Zero && (cursor.Cursor==wait || cursor.Cursor==starting);
            motion.Step(dt,dx/scale,dy/scale,left,right,middle,wheel,vol,busy,options,horizontalWheel,placement.Edge(pt,scale));
            if (motion.Sound!=null && !muted) sounds.Play(motion.Sound,options.Volume,activePet);
            if (dx!=0 || dy!=0 || left || right || middle || wheel!=0 || horizontalWheel!=0 || vol) activeUntil=now+1.8;
            Pose pose=motion.Pose;
            int size=(int)Math.Round(options.Size*scale);
            chase.Step(dt,dx,dy,size,pose);
            if (options.Use3D && options.Pointer!=0) placement.Fit(pt,size,pose,activePet==2?118:105);
            if (overlay.Showing && now>activeUntil && pose.GroomWeight==0 && pose.Blink==0 && pose.Busy==0 && pose.LiftLeft==0 && pose.LiftRight==0 &&
                now-lastPaint < (pose.Sleep>.98?.085:.045)) return;
            lastPaint=now;
            Point anchor=options.Pointer==0 ? placement.Get(pt,size,options.LeftSide,dt) : pt;
            overlay.Paint(anchor,size,options,pose);
        }
        void Quit()
        {
            if (ending) return;
            ending=true;
            tick.Stop(); overlay.Hide();
            pointer.Apply(0);
            if (settings!=null) settings.Close();
            Save();
            ExitThread();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed=true; ending=true;
                tick.Dispose();
                pointer.Dispose();
                sounds.Dispose();
                if (settings!=null) settings.Dispose();
                saveTimer.Dispose();
                tray.Visible=false;
                tray.Dispose(); menu.Dispose(); icon.Dispose();
                overlay.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
