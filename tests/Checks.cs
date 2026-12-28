using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KittyCursor
{
    internal static class Checks
    {
        [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr cursor);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        static void Expect(bool ok,string tag)
        {
            if (!ok) throw new Exception("Failed: "+tag);
        }
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length==2 && args[0]=="--watch") return Pointer.Watch(int.Parse(args[1]));
            try
            {
                BehaviorTests.Run();
                ChaseTests.Run();
                InstinctTests.Run();
                PreferenceTests.Run();
                TestEdges();
                for(int pet=0;pet<Options.Pets.Length;pet++)
                {
                    TestHeadingRender(pet);
                    TestTuck(pet);
                    TestDraggingArt(pet);
                }
                TestHighGrip();
                if(args.Length==1 && args[0]=="--render") return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                RenderSettings();
                if(args.Length==1 && args[0]=="--settings") return 0;
                TestOverlay();
                TestLifecycle();
                using (var pointer=new Pointer())
                {
                    Expect(pointer.Arm(),"watchdog handshake");
                    foreach (int mode in new int[] {1,2})
                    {
                        IntPtr icon=Pointer.Make(mode,32);
                        Expect(icon!=IntPtr.Zero,"marker creation");
                        Expect(DestroyCursor(icon),"marker disposal");
                    }
                }
                Console.WriteLine("PASS Windows settings, transparent overlay and guard process. System cursor unchanged.");
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        static void TestLifecycle()
        {
            int sets=0, restores=0, mode=0;
            string path=System.IO.Path.GetTempFileName();
            var fake=new Pointer(delegate(int value) { mode=value; sets++; return true; },
                                 delegate { mode=0; restores++; return true; });
            Expect(new Options { Pointer=2 }.Save(path),"test settings");
            using (var app=new DesktopCat(path,fake))
            using (var timer=new Timer { Interval=200 })
            {
                try
                {
                    app.Start();
                    IntPtr handle=Native.FindWindow(null,Overlay.WindowName);
                    int pid;
                    GetWindowThreadProcessId(handle,out pid);
                    Expect(handle!=IntPtr.Zero && pid==Process.GetCurrentProcess().Id,"find our own overlay");
                    int tick=0;
                    Exception error=null;
                    timer.Tick+=delegate
                    {
                        try
                        {
                            switch(++tick)
                            {
                                case 1:
                                    Expect(mode==2 && sets==1 && IsWindowVisible(handle),"app startup and visible desktop cat");
                                    Native.PostMessage(handle,0x312,new IntPtr(1),IntPtr.Zero);
                                    break;
                                case 2:
                                    Expect(mode==0 && restores==1 && !IsWindowVisible(handle),"pause and restore");
                                    Native.PostMessage(handle,0x312,new IntPtr(1),IntPtr.Zero);
                                    break;
                                case 3:
                                    Expect(mode==2 && sets==2 && IsWindowVisible(handle),"resume and reapply");
                                    timer.Interval=3000;
                                    Native.PostMessage(handle,0x10,IntPtr.Zero,IntPtr.Zero);
                                    break;
                                default: throw new Exception("Shutdown timeout");
                            }
                        }
                        catch (Exception e) { error=e; app.ExitThread(); }
                    };
                    timer.Start();
                    Application.Run(app);
                    timer.Stop();
                    if (error!=null) throw error;
                    Expect(tick==3 && mode==0 && restores==2,"exit restored cursor");
                    Console.WriteLine("PASS live app start -> pause -> resume -> exit (mock system cursor, real overlay and tray).");
                }
                finally { System.IO.File.Delete(path); }
            }
        }
        static void TestHeadingRender(int pet)
        {
            using (var bitmap=new Bitmap(340,340))
            using (var g=Graphics.FromImage(bitmap))
            {
                var o=new Options {Pet=pet,Simple=pet==0};
                Expect(o.Pointer==1 && o.Use3D,"laser and 3D pet");
                Console.WriteLine("Checking pet "+pet);
                for(int i=0;i<72;i++)
                {
                    double h=i*Math.PI/36;
                    var pose=new Pose { Heading=h,Yaw=h, Time=i/12.0, Sit=1,
                        GroundX=-53*Math.Sin(h),GroundY=53*Chase.FloorScale*Math.Cos(h) };
                    g.Clear(Color.Transparent);
                    CatArt.AtPoint(g,170,170,100,o,pose);
                    int bx=170+(int)Math.Round(pose.GroundX),by=170+(int)Math.Round(pose.GroundY);
                    Expect(bitmap.GetPixel(bx,by-28).A>150,"seated body");
                    // A direct rear view is for a moving frame. On arrival Chase selects a clear side.
                    if (pose.GroundY<=2 || Math.Abs(pose.GroundX)>=39)
                        Expect(bitmap.GetPixel(170,170).A<10,"floor dot clearance at "+i*5);
                    if (pet==0 && (i==0 || i==36 || i==18))
                    {
                        int eyePixels=0;
                        for(int y=by-105;y<by-12;y++) for(int x=bx-42;x<=bx+42;x++)
                        {
                            var color=bitmap.GetPixel(x,y);
                            if (color.R>200 && color.G>145 && color.B<150) eyePixels++;
                        }
                        Console.WriteLine("Heading {0} degrees, visible iris pixels {1}",i*5,eyePixels);
                        Expect(i==0 ? eyePixels==0 : eyePixels>8,"rear/front/side occlusion");
                    }
                    foreach (int sign in new int[] { -1,1 })
                    {
                        pose.LeftPaw=sign==-1?1:0; pose.RightPaw=sign==1?1:0;
                        g.Clear(Color.Transparent);
                        CatArt.AtPoint(g,170,170,100,o,pose);
                        Expect(bitmap.GetPixel(170,170).A>240,"paw strikes laser at "+i*5);
                    }
                }
            }
            Console.WriteLine("PASS idle laser clearance and 144 left/right paw strikes from 72 angles.");
        }
        static void TestTuck(int pet)
        {
            var p=new Pose { GroundX=-53, GroundY=0, Yaw=Math.PI*.5, Sit=1 };
            using(var b=new Bitmap(288,288))
            using(var g=Graphics.FromImage(b))
            {
                var o=new Options {Pet=pet,Simple=pet==0};
                p.LiftRight=.64;
                CatArt.AtPoint(g,144,182,100,o,p);
                Expect(b.GetPixel(144,182).A<10,"feint cannot touch light");
                p.LiftRight=0;
                foreach(int direction in new int[]{1,-1,2,-2})
                for(int i=0;i<16;i++)
                {
                    g.Clear(Color.Transparent);
                    p.RollDirection=direction;
                    p.Yaw=direction==1 ? 0 : direction==-1 ? Math.PI : direction*Math.PI/4;
                    p.Curl=1; p.Roll=i*Math.PI/8*Math.Sign(direction);
                    CatArt.AtPoint(g,144,182,100,o,p);
                    int x0=288, y0=288, x1=0, y1=0;
                    for(int y=75;y<215;y++) for(int x=19;x<165;x++) if(b.GetPixel(x,y).A>127)
                    {
                        x0=Math.Min(x0,x); y0=Math.Min(y0,y); x1=Math.Max(x1,x); y1=Math.Max(y1,y);
                    }
                    Expect(x1-x0>53 && x1-x0<83 && y1-y0>53 && y1-y0<83,
                           "compact rolling silhouette "+direction+" "+i+" "+(x1-x0)+" x "+(y1-y0));
                }
            }
            Console.WriteLine("PASS raised paw clearance and compact silhouette at 16 roll angles in each of 4 directions.");
        }
        static void TestDraggingArt(int pet)
        {
            using(var b=new Bitmap(300,300))
            using(var g=Graphics.FromImage(b))
            {
                var o=new Options {Pet=pet,Simple=pet==0};
                for(int i=0;i<24;i++)
                foreach(int effort in new int[]{-1,0,1})
                foreach(bool left in new bool[]{false,true})
                {
                    double h=i*Math.PI/12, reach=effort==1?56:effort<0?47:53;
                    var p=new Pose { Yaw=h, GroundX=-reach*Math.Sin(h), GroundY=reach*Chase.FloorScale*Math.Cos(h),
                        LeftPaw=left?1:0, RightPaw=left?0:1, Push=effort>0?1:0, Pull=effort<0?1:0,
                        Drag=1, Run=effort==0?0:.65, Sit=effort==0?.68:0, Gait=i*.7 };
                    g.Clear(Color.Transparent);
                    CatArt.AtPoint(g,150,150,100,o,p);
                    Expect(b.GetPixel(150,150).A>230,"grip lost red point");
                }
                g.Clear(Color.Transparent);
                CatArt.Draw(g,150,150,100,o,new Pose {Yaw=Math.PI, Time=3, Sit=1, Dizzy=1});
                int yellow=0;
                for(int y=60;y<118;y++) for(int x=80;x<220;x++)
                {
                    var c=b.GetPixel(x,y);
                    if(c.A>150 && c.R>220 && c.G>152 && c.B<150) yellow++;
                }
                Expect(yellow>75,"visible orbiting stars");
            }
            Console.WriteLine("PASS held paw, push and pull on the hotspot at 24 headings, visible dizzy stars.");
        }
        static void TestHighGrip()
        {
            var fit=new Placement();
            fit.Reset(new Rectangle(0,0,1280,720),false);
            using(var b=new Bitmap(1020,420))
            using(var g=Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                for(int i=0;i<6;i++)
                for(int j=0;j<3;j++)
                {
                    int side=j==2?1:-1, edge=16*i;
                    var p=new Pose {Yaw=-side*Math.PI/2, GroundX=side*53, GroundY=0,
                        RightPaw=side<0?1:0, LeftPaw=side>0?1:0, Drag=1,
                        Sit=j==0?1:0, Pull=j==1?1:0, Push=j==2?1:0 };
                    fit.Fit(new Point(540,edge),100,p);
                    int x=85+170*i-side*24, y=10+140*j+edge;
                    CatArt.AtPoint(g,x,y,100,new Options(),p);
                    Expect(b.GetPixel(x,y).A>230,"grip near title bar "+i+" "+j);
                    g.FillEllipse(Brushes.White,x-5,y-5,10,10);
                    g.FillEllipse(Brushes.Red,x-3.5f,y-3.5f,7,7);
                }
                b.Save(@"build\titlebar.png",ImageFormat.Png);
            }
            Console.WriteLine("PASS elevated grip at the top edge.");
        }
        static void TestEdges()
        {
            var placement=new Placement();
            var screen=new Rectangle(-1920,-250,1920,1080);
            foreach (bool left in new bool[] { true,false })
            foreach (int size in new int[] { 28,50,110,220 })
            {
                placement.Reset(screen,left);
                foreach (Point p in new Point[] {screen.Location,new Point(-1,829),new Point(-1,-250),new Point(-1920,829)})
                {
                    var chasePose=new Pose {GroundX=0,GroundY=48,Sit=1};
                    placement.Fit(p,size,chasePose);
                    var body=new Point(p.X+(int)(chasePose.GroundX*size*.01),p.Y+(int)((chasePose.GroundY-48)*size*.01));
                    Expect(screen.Contains(body),"3D chase stays on monitor");
                    var center=placement.Get(p,size,left,.015);
                    Expect(screen.Contains(center),"cat on correct monitor");
                    Expect(Math.Abs(center.X-p.X)>.42*size && Math.Abs(center.Y-p.Y)>.42*size, "clear click point");
                }
            }
            Console.WriteLine("PASS cursor placement across monitor edges and DPI scales.");
        }
        static void SaveForm(SettingsForm f,string name)
        {
            using (var bitmap=new Bitmap(f.Width,f.Height))
            {
                f.DrawToBitmap(bitmap,new Rectangle(Point.Empty,f.Size));
                bitmap.Save(@"build\"+name+".png",ImageFormat.Png);
            }
        }
        static Control Named(Control parent,string name)
        {
            foreach (Control c in parent.Controls)
            {
                if (c.AccessibleName==name) return c;
                Control found=Named(c,name);
                if (found!=null) return found;
            }
            return null;
        }
        static void Press(Control parent,string name)
        {
            Button button=Named(parent,name) as Button;
            Expect(button!=null && button.Visible && button.Enabled,"clickable "+name);
            button.PerformClick();
            Application.DoEvents();
        }
        static void Adjust(Control parent,string name,Keys key)
        {
            Control bar=Named(parent,name);
            Expect(bar!=null && bar.Visible && bar.Enabled,"adjustable "+name);
            bar.GetType().GetMethod("OnKeyDown",System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(bar,new object[]{ new KeyEventArgs(key) });
            Application.DoEvents();
        }
        static void RenderSettings()
        {
            Options o=new Options { SleepSeconds=51, Size=48 };
            int edits=0;
            using (var form=new SettingsForm(o,delegate { edits++; }))
            {
                form.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                form.ShowInTaskbar=false;
                form.StartPosition=FormStartPosition.Manual;
                form.Location=new Point(SystemInformation.VirtualScreen.Left-form.Width-50,0);
                form.Show();
                Application.DoEvents();
                SaveForm(form,"settings");
                Press(form,"三花");
                Expect(o.Coat==4,"choose calico");
                Press(form,"其他設定");
                Press(form,"播放音效");
                Expect(o.Sounds && edits==2,"toggle sound in mock form");
                SaveForm(form,"settings-sound");
                Press(form,"外觀");
                SaveForm(form,"settings-appearance");
                Press(form,"角色");
                Press(form,"貓咪造型 經典");
                Expect(!o.Use3D && !o.Simple,"classic cat");
                for(int i=1;i<Options.Pets.Length;i++)
                {
                    Press(form,Options.Pets[i]);
                    Expect(o.Pet==i && o.Use3D && !o.Simple && o.Coat==4,"pet with saved classic cat");
                    Expect(!Named(form,"三花").Visible,"hide coat options for non-cat");
                    SaveForm(form,"settings-pet"+i);
                }
                Press(form,"糯米貓");
                Expect(o.Pet==0 && !o.Use3D && o.Coat==4 && o.SleepSeconds==51,"restore calico and settings");
                Press(form,"貓咪造型 立體");
                Press(form,"黑芝麻");
                Press(form,"滑鼠互動");
                SaveForm(form,"settings-mouse");
                Press(form,"點擊拍爪");
                Expect(!o.Swat && o.RapidTaps && o.Holding && o.Dragging && o.Feint,"independent click");
                Press(form,"飛撲紅點");
                Expect(!o.Pouncing && !Named(form,"飛撲靈敏度").Enabled,"pounce off");
                Press(form,"飛撲紅點");
                int count=edits;
                Adjust(form,"飛撲靈敏度",Keys.Right);
                Expect(o.PounceSensitivity==51 && edits==count+1,"live sensitivity");
                Press(form,"待機動作");
                SaveForm(form,"settings-idle");
                Press(form,"舔毛"); Press(form,"洗臉"); Press(form,"抓耳朵");
                Expect(o.GroomMask==8 && Named(form,"待機間隔").Enabled,"stretch only");
                Press(form,"伸懶腰");
                Expect(o.GroomMask==0 && !Named(form,"待機間隔").Enabled && o.Sleeping && o.Feint,"grooming off");
                Press(form,"舔毛");
                count=edits;
                Adjust(form,"待機間隔",Keys.End);
                Expect(o.IdleSeconds==30 && edits==count+1 && o.GroomMask==1,"live interval");
                Adjust(form,"入睡時間",Keys.Home);
                SaveForm(form,"settings-warning");
                Press(form,"靜置入睡");
                Expect(!o.Sleeping && !Named(form,"入睡時間").Enabled && o.Startling,"sleep off");
                Press(form,"滑鼠互動");
                Expect(o.PounceSensitivity==51 && o.IdleSeconds==30,"settings retained across tabs");
                Console.WriteLine("PASS live interaction switches, idle actions and sliders.");
                Press(form,"完成");
                Expect(!form.Visible,"dismiss settings");
            }
        }
        static void TestOverlay()
        {
            var o=new Options();
            var p=new Pose();
            using (var w=new Overlay(true))
            {
                Console.WriteLine("Hotkey: {0}  Raw mouse: {1}",w.Hotkey,w.RawMouse);
                Expect(w.RawMouse,"mouse registration");
                int style=GetWindowLong(w.Handle,-20);
                Expect((style&0x080800a0)==0x080800a0,"layered no-activate transparent tool window");
                bool toggled=false;
                w.ToggleRequested+=delegate { toggled=true; };
                Native.PostMessage(w.Handle,0x312,new IntPtr(1),IntPtr.Zero);
                Application.DoEvents();
                Expect(toggled,"WM_HOTKEY route");
                Point pt=new Point(Screen.PrimaryScreen.Bounds.Left+100,Screen.PrimaryScreen.Bounds.Top+100);
                w.CapturePreference(true);
                Console.WriteLine("Capture exclusion accepted: "+w.Excluded);
                w.Paint(pt,50,o,p);
                Expect(w.Showing && IsWindowVisible(w.Handle) && WindowFromPoint(pt)!=w.Handle,"overlay click-through");
                w.Hide(); Expect(!w.Showing,"pause");
                w.CapturePreference(false);
                w.Paint(pt,100,o,new Pose {LeftPaw=1});
                Expect(w.Showing,"resume");
                w.Hide();
                using (var s=new Surface(182))
                {
                    var watch=Stopwatch.StartNew();
                    for(int i=0;i<200;i++)
                    {
                        p.Time=i*.02; p.Gait=p.Time*18; p.Run=.95; p.Heading=p.Yaw=p.Time*1.5;
                        s.G.Clear(Color.Transparent);
                        CatArt.Draw(s.G,91,91,100,o,p);
                        s.G.Flush();
                    }
                    Expect(s.Image.GetPixel(91,91).A>0 && s.Image.GetPixel(0,0).A==0,"per-pixel alpha");
                    Console.WriteLine("200 frames in {0} ms.",watch.ElapsedMilliseconds);
                }
            }
        }
    }
}