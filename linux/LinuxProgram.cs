using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

[assembly:System.Reflection.AssemblyTitle("Mochi & the Dot")]
[assembly:System.Reflection.AssemblyVersion("1.9.0.0")]

namespace KittyCursor
{
    internal static class LinuxProgram
    {
        [System.Runtime.InteropServices.DllImport("libfontconfig.so.1")]
        static extern int FcConfigAppFontAddFile(IntPtr config, string file);

        static void LoadFonts()
        {
            string root=Environment.GetEnvironmentVariable("APPDIR");
            if (String.IsNullOrEmpty(root)) return;
            foreach(string style in new [] {"Regular","Bold"})
            {
                string path=Path.Combine(root,"usr/share/mochi/fonts","MochiUI-"+style+".otf");
                if (FcConfigAppFontAddFile(IntPtr.Zero,path)==0)
                    Console.Error.WriteLine("Unable to register font: "+path);
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            string mode=args.Length>0?args[0]:"";
            try
            {
                if (mode=="--icon")
                {
                    using (var icon=SimpleKitten.Portrait(256)) icon.Save(args[1],ImageFormat.Png);
                    return 0;
                }
                if (mode=="--version")
                {
                    Console.WriteLine("Mochi Cursor 1.9.0 Linux");
                    return 0;
                }
                if (mode=="--x11-test") return TestX11();
                var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)) { AutoFlush=true };
                if (mode=="--shell-bridge") Console.SetOut(Console.Error);
                LoadFonts();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                if (mode=="--smoke") return Smoke(args.Length>1?args[1]:null);
                using (var app=new LinuxDesktop(mode=="--shell-bridge",output))
                {
                    app.Start();
                    Application.Run(app);
                }
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        static int Smoke(string path)
        {
            var o=new Options();
            using(var engine=new DesktopEngine(o))
            {
                int command;
                var sample=DesktopInput.Parse("420 280 0 0 1280 720 1 0 0 0 0 0 0",out command);
                for(int j=0;j<4;j++)
                {
                    o.Pet=j;
                    engine.Refresh(true);
                    for(int frame=0;frame<42;frame++)
                    {
                        sample.X+=frame<20?4:0;
                        sample.Left=frame>=25 && frame<=38;
                        engine.Step(sample,j+frame/60.0);
                        var dot=engine.Frame.GetPixel(sample.X-engine.X,sample.Y-engine.Y);
                        if (dot.R<215 || dot.G>75 || dot.A<200) throw new Exception("Incorrect click marker");
                    }
                    string packet=engine.Packet();
                    if (packet.Split(' ').Length!=7) throw new Exception("Invalid Shell frame");
                }
            }
            using(var f=new SettingsForm(o,delegate{}))
            {
                f.Show();
                Application.DoEvents();
                if(path!=null)
                    using(var bitmap=new Bitmap(f.Width,f.Height))
                    {
                        f.DrawToBitmap(bitmap,new Rectangle(Point.Empty,f.Size));
                        bitmap.Save(path,ImageFormat.Png);
                    }
                f.Close();
            }
            Console.WriteLine("PASS Linux settings, four animals, marker contact and bridge frames");
            return 0;
        }

        static int TestX11()
        {
            using (var desktop=new X11())
            using (var engine=new DesktopEngine(new Options()))
            {
                var clock=Stopwatch.StartNew();
                DesktopInput input;
                int mask=0;
                Point start=Point.Empty;
                while(clock.Elapsed.TotalSeconds<8)
                {
                    if (desktop.Read(out input))
                    {
                        if (mask==0)
                        {
                            start=new Point(input.X,input.Y);
                            Console.WriteLine("READY");
                            mask=1;
                        }
                        bool[] flags={input.X!=start.X || input.Y!=start.Y,input.Left,input.Right,
                                      input.Wheel!=0,input.HorizontalWheel!=0,input.Toggle};
                        string[] names={"MOVED","LEFT","RIGHT","WHEEL","HORIZONTAL","TOGGLED"};
                        for(int i=0;i<flags.Length;i++)
                        {
                            int flag=2<<i;
                            if(flags[i] && (mask&flag)==0) { mask|=flag; Console.WriteLine(names[i]); }
                        }
                        if(engine.Step(input,clock.Elapsed.TotalSeconds))
                            desktop.Paint(engine.Frame,engine.X,engine.Y,1);
                        if(mask==127) break;
                    }
                    Thread.Sleep(10);
                }
                desktop.Hide();
                Console.WriteLine("DONE");
                return mask==127?0:1;
            }
        }
    }

    internal sealed class LinuxDesktop : ApplicationContext
    {
        readonly Timer tick=new Timer {Interval=16};
        readonly Timer save=new Timer {Interval=400};
        readonly Control dispatcher=new Control();
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly LinuxAudio volume=new LinuxAudio();
        readonly string settingsPath, runtime;
        readonly Options options;
        readonly DesktopEngine engine;
        readonly X11 desktop;
        readonly StreamWriter output;
        [System.Runtime.InteropServices.DllImport("libmochi-tray.so")]
        static extern int mochi_tray_poll(string iconPath, int paused);
        readonly string trayIcon=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Mochi.png");
        bool hasBus=!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"));
        double controlAt;
        SettingsForm form;
        bool paused, dirty, closed;
        internal LinuxDesktop(bool shell,StreamWriter output)
        {
            this.output=output;
            var config=Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if(String.IsNullOrEmpty(config)) config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".config");
            runtime=Environment.GetEnvironmentVariable("MOCHI_RUNTIME");
            settingsPath=Path.Combine(config,"mochi-cursor","preferences.ini");
            options=Options.Read(settingsPath);
            engine=new DesktopEngine(options);
            if (!shell) desktop=new X11();
        }

        internal void Start()
        {
            dispatcher.CreateControl();
            var handle=dispatcher.Handle;
            tick.Tick+=delegate { Tick(); };
            save.Tick+=delegate { Save(); };
            engine.Refresh(true);
            if (!File.Exists(settingsPath))
            {
                dirty=true;
                Save();
                Open();
            }
            if(desktop==null)
            {
                var read=new Thread(ReadShell) {IsBackground=true};
                read.Start();
            }
            else
            {
                if (!desktop.Hotkey) Console.Error.WriteLine("Ctrl+Alt+M is in use. Reopen the app for pause and exit.");
                tick.Start();
            }
        }

        void ReadShell()
        {
            try
            {
                string input;
                while ((input=Console.ReadLine())!=null)
                {
                    string line=input;
                    dispatcher.Invoke((MethodInvoker)delegate {
                        if (closed) return;
                        try
                        {
                            int command;
                            DesktopInput data=DesktopInput.Parse(line,out command);
                            if (command==3) { Quit(); return; }
                            if (command==1) Open();
                            if (data.Toggle) Toggle();
                            if (paused) output.WriteLine("H");
                            else output.WriteLine(engine.Step(data,clock.Elapsed.TotalSeconds)?engine.Packet():"K");
                        }
                        catch (Exception ex) { Console.Error.WriteLine(ex); Quit(); }
                    });
                    if (closed) return;
                }
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); }
            try { dispatcher.BeginInvoke((MethodInvoker)Quit); } catch (InvalidOperationException) { }
        }

        void Tick()
        {
            double now=clock.Elapsed.TotalSeconds;
            if (now>=controlAt)
            {
                controlAt=now+.12;
                if (hasBus)
                {
                    try
                    {
                        switch(mochi_tray_poll(trayIcon,paused?1:0))
                        {
                            case 1: Open(); break;
                            case 2: Toggle(); break;
                            case 3: Quit(); return;
                        }
                    }
                    catch (DllNotFoundException) { hasBus=false; }
                }
                if (!String.IsNullOrEmpty(runtime))
                    foreach(string key in new[]{"quit","settings","toggle"})
                    {
                        string file=Path.Combine(runtime,key);
                        if(!File.Exists(file)) continue;
                        File.Delete(file);
                        if(key=="quit") { Quit(); return; }
                        if(key=="settings") Open();
                        if(key=="toggle") Toggle();
                    }
            }
            DesktopInput input;
            if(!desktop.Read(out input)) { desktop.Hide(); return; }
            if(input.Toggle) Toggle();
            if(paused) return;
            if (options.Meowing) input.Volume=volume.Changed();
            if (engine.Step(input,now)) desktop.Paint(engine.Frame,engine.X,engine.Y,options.Pointer);
        }

        void Open()
        {
            if (form==null || form.IsDisposed)
            {
                form=new SettingsForm(options,delegate {
                    options.Normalize();
                    engine.Refresh(false);
                    dirty=true;
                    save.Stop(); save.Start();
                });
                form.ToggleDesktop=Toggle;
                form.QuitDesktop=Quit;
                form.FormClosed+=delegate { form=null; Save(); };
                form.Show();
            }
            if(form.WindowState==FormWindowState.Minimized) form.WindowState=FormWindowState.Normal;
            form.Activate();
        }

        void Toggle()
        {
            paused=!paused;
            tick.Interval=paused?80:16;
            if (paused && desktop!=null) desktop.Hide();
            engine.Refresh(true);
            if (form!=null) form.Text=paused?"糯米貓設定（已暫停）":"糯米貓設定";
        }

        void Save()
        {
            save.Stop();
            if(!dirty) return;
            if(options.Save(settingsPath)) dirty=false;
            else Console.Error.WriteLine("Could not save "+settingsPath);
        }

        void Quit()
        {
            if(closed) return;
            closed=true;
            tick.Stop();
            if(desktop!=null) desktop.Hide();
            else try { output.WriteLine("Q"); } catch(IOException) { }
            Save();
            if(form!=null) form.Close();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tick.Dispose(); save.Dispose();
                if(desktop!=null) desktop.Dispose();
                engine.Dispose();
                dispatcher.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
