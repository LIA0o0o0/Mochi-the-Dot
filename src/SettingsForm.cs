using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace KittyCursor
{
    internal sealed class SettingsForm : Form
    {
        // Layout and artwork use the same 96-DPI coordinate system.
        const int Width96 = 674, Height96 = 466, Sidebar = 218, X0 = 242, Span = 408;
        static readonly Color Ink = Hex(0x282C2B), Muted = Hex(0x666C69), Leaf = Hex(0x146252),
            Pale = Hex(0xE3F2EB), Line = Hex(0xE8EBE9), Mist = Hex(0xF4F6F5), Peach = Hex(0xFFECD6);
#if LINUX
        internal Action ToggleDesktop, QuitDesktop;
#else
        const string Face = "Microsoft JhengHei UI";
#endif
        readonly Options config;
        readonly Action changed;
        readonly Panel preview, characters, appearance, behavior, rest, other;
        readonly Button[] pets = new Button[Options.Pets.Length];
        Panel catStyles;
        readonly Panel[] pages;
        Motion idleDemo;
        double demoTime;
        void ResetDemo()
        {
            idleDemo=pages[tab]==rest ? new Motion() : null;
            demoTime=clock.Elapsed.TotalSeconds;
        }
        readonly Timer animation = new Timer { Interval = 40 };
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly float zoom;
        int tab;
        RangeBar sleep, volume, sensitivity, interval;
        Panel placement;

        public SettingsForm(Options options, Action changed)
        {
            config = options;
            this.changed = changed;
            Text = "糯米貓設定";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = MinimizeBox = false;
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            using (Graphics screen = CreateGraphics())
                zoom = Math.Min(screen.DpiX / 96f,
                    Math.Min((area.Width - 28f) / Width96, (area.Height - 64f) / Height96));
            ClientSize = new Size(Px(Width96), Px(Height96));
            SuspendLayout();
            preview = Pane(this, 0, 0, Sidebar, Height96);
            preview.BackColor = Peach;
            preview.Paint += PaintPreview;
            string[] tabs = { "角色", "外觀", "滑鼠互動", "待機動作", "其他設定" };
            pages = new Panel[tabs.Length];
            for (int i=0; i<tabs.Length; i++) TabButton(i, tabs[i]);
            for (int i=0; i<pages.Length; i++)
            {
                pages[i]=Pane(this, X0, 69, Span, 320);
                pages[i].Visible=i==0;
            }
            characters=pages[0]; appearance=pages[1]; behavior=pages[2]; rest=pages[3]; other=pages[4];
            MakeCharacters();
            MakeAppearance();
            MakeBehavior();
            MakeIdle();
            MakeOther();
            UpdateRanges();
            Button finish = Command(this, X0 + Span - 98, 409, 98, 39, "完成", (g, hover) =>
            {
                Box(g, hover ? Hex(0x0D4C41) : Leaf, 0, 0, 98, 39, 11);
                Label(g, "完成", 0, 0, 98, 39, Color.White, 15, true);
            }, Close);
            CancelButton = finish;
#if LINUX
            Command(this, X0, 409, 121, 39, "暫停或繼續", (g, hover) =>
            {
                Box(g, hover ? Pale : Mist, 0, 0, 121, 39, 11);
                Label(g, "暫停或繼續", 0, 0, 121, 39, Leaf, 14, true);
            }, () => { if (ToggleDesktop != null) ToggleDesktop(); });
            Command(this, X0+128, 409, 105, 39, "結束程式", (g, hover) =>
            {
                Box(g, hover ? Peach : Mist, 0, 0, 105, 39, 11);
                Label(g, "結束程式", 0, 0, 105, 39, Ink, 14, true);
            }, () => { if (QuitDesktop != null) QuitDesktop(); });
#endif
            ResumeLayout(false);
            Rectangle scene = new Rectangle(0, Px(96), Px(Sidebar), Px(224));
            animation.Tick += delegate
            {
                if (idleDemo!=null)
                {
                    double now=clock.Elapsed.TotalSeconds;
                    idleDemo.Step(Math.Min(.1,now-demoTime),0,0,false,false,false,0,false,false,config);
                    demoTime=now;
                }
                preview.Invalidate(scene);
            };
            VisibleChanged += delegate { animation.Enabled = Visible; };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animation.Dispose();
            base.Dispose(disposing);
        }

        void MakeCharacters()
        {
            for (int n = 0; n < pets.Length; n++)
            {
                int i = n;
                pets[i] = Command(characters, i * 102, 3, 102, 110, Options.Pets[i],
                    (g, hover) => PaintPet(g, i, hover), () =>
                    {
                        if (config.Pet == i) return;
                        config.Pet = i;
                        ShowCharacter();
                        Apply();
                    });
            }
            characters.Paint += delegate(object sender, PaintEventArgs e)
            {
                Graphics g = Setup(e.Graphics, zoom);
                using (var pen = new Pen(Line)) g.DrawLine(pen, 0, 130, Span, 130);
                if (config.Pet != 0) PaintProfile(g);
            };
            catStyles = Pane(characters, 0, 140, Span, 180);
            catStyles.Paint += delegate(object sender, PaintEventArgs e)
            {
                GraphicsState state = e.Graphics.Save();
                Label(Setup(e.Graphics, zoom), "毛色", 4, 0, Span - 4, 25, Ink, 14, true, true);
                e.Graphics.Restore(state);
            };
            for (int n = 0; n < Options.Coats.Length; n++)
            {
                int i = n;
                Command(catStyles, i * 68, 30, 68, 78, Options.Coats[i],
                    (g, hover) => PaintCoat(g, i, hover, i == config.Coat),
                    () => { config.Coat = i; Apply(); });
            }
            Choices(126, "貓咪造型", new[] { "立體", "經典" },
                () => config.Simple ? 0 : 1, n => config.Simple = n == 0, catStyles);
            ShowCharacter();
        }

        void ShowCharacter()
        {
            catStyles.Visible = config.Pet == 0;
            for (int i = 0; i < pets.Length; i++)
                pets[i].AccessibleDescription = i == config.Pet ? "已選取" : "切換角色";
        }

        void PaintPet(Graphics g, int i, bool hover)
        {
            bool active = config.Pet == i;
            Box(g, active ? Leaf : hover ? Line : Mist, 3, 2, 96, 106, 14);
            if (active)
            {
                Box(g, Pale, 5, 4, 92, 102, 12);
                Dot(g, Leaf, 85, 16, 8);
                using (var pen = new Pen(Color.White, 1.7f))
                    g.DrawLines(pen, new[] { new Point(81, 16), new Point(84, 19), new Point(89, 13) });
            }
            using (Bitmap face = SimpleKitten.Portrait(Px(62), i, i == 0 ? config.Coat : 0))
                g.DrawImage(face, 20, 11, 62, 62);
            Label(g, Options.Pets[i], 0, 73, 102, 28, active ? Leaf : Ink, 14, active);
        }

        void PaintProfile(Graphics g)
        {
            string description = config.Pet == 1 ? "柴犬小跑時會搖著捲尾，還會吐出小舌頭。" :
                config.Pet == 2 ? "白兔用後腳蹬地，長耳朵跟著每一跳輕輕回彈。" :
                "小熊貓走路時左右搖擺，坐下就把環紋尾巴繞到身旁。";
            Label(g, description, 4, 142, Span - 8, 30, Ink, 14, true, true);
            // Separate poses keep this gallery independent from the desktop animation.
            for (int i = 0; i < 3; i++)
            {
                double angle = i == 0 ? Math.PI : i == 1 ? 1.58 : -2.15;
                var pose = new Pose { Yaw=angle, Heading=angle, GroundX=-53*Math.Sin(angle),
                    GroundY=53*Chase.FloorScale*Math.Cos(angle), Sit=i==0?1:0,
                    Run=i==1?1:0, Gait=.66, Sleep=i==2?1:0, Time=.4 };
                float x = 68 + 136*i;
                GraphicsState state = g.Save();
                g.ResetTransform();
                SimpleKitten.Draw(g, x*zoom, 229*zoom, 88*zoom, config, pose, false);
                g.Restore(state);
                Label(g, i == 0 ? "坐好" : i == 1 ? "追趕" : "打盹", x - 60, 281, 120, 28, Muted, 13);
            }
        }

        void MakeAppearance()
        {
            Range(appearance, 26, "貓咪大小", 28, 110, " px", () => config.Size, n => config.Size = n).Text = "角色大小";
            Switch(appearance, 0, 78, "角色描邊", () => config.Outline, v => config.Outline = v);
#if LINUX
            if (Environment.GetEnvironmentVariable("MOCHI_SESSION") == "wayland")
                Switch(appearance, 1, 78, "分享時嘗試隱藏", () => config.HideFromCapture, v => config.HideFromCapture = v);
#else
            Switch(appearance, 1, 78, "截圖時隱藏角色", () => config.HideFromCapture, v => config.HideFromCapture = v);
#endif
            Choices(180, "滑鼠游標", new[] { "原游標", "紅點", "貓掌" },
                () => config.Pointer, n => config.Pointer = n);
            placement = Pane(appearance, 0, 232, Span, 40);
            Choices(0, "跟隨位置", new[] { "左下方", "右下方" },
                () => config.LeftSide ? 0 : 1, n => config.LeftSide = n == 0, placement);
            placement.Visible = config.Pointer == 0;
            appearance.Paint += delegate(object sender, PaintEventArgs e)
            {
                Graphics g = Setup(e.Graphics, zoom);
                Label(g, "角色顯示", 4, 0, Span - 5, 26, Leaf, 13, true, true);
                using (var pen = new Pen(Line)) g.DrawLine(pen, 0, 135, Span, 135);
                Label(g, "游標與位置", 4, 144, Span - 5, 26, Leaf, 13, true, true);
                if (config.Pointer != 0)
                    Label(g, Options.Pets[config.Pet] + "會追著" + (config.Pointer == 1 ? "紅點" : "貓掌") +
                        "跑，正中央就是點擊位置。", 4, 232, Span - 4, 40, Muted, 13, false, true);
                Label(g, config.Pointer == 0 ? "保留系統游標，角色會跟在選定的一側。" :
                    "暫停或結束程式時，會自動還原系統游標。", 4, 276, Span - 4, 31, Muted, 13, false, true);
            };
        }

        void MakeBehavior()
        {
            Switch(behavior, 0, 0, "點擊拍爪", () => config.Swat, v => config.Swat = v);
            Switch(behavior, 1, 0, "快速連拍", () => config.RapidTaps, v => config.RapidTaps = v);
            Switch(behavior, 0, 46, "長按抓住", () => config.Holding, v => config.Holding = v);
            Switch(behavior, 1, 46, "拖曳推拉", () => config.Dragging, v => config.Dragging = v);
            Switch(behavior, 0, 92, "定向翻滾", () => config.Rolling, v => config.Rolling = v);
            Switch(behavior, 1, 92, "碰邊甩頭", () => config.EdgeBump, v => config.EdgeBump = v);
            Switch(behavior, 0, 138, "繞圈暈眩", () => config.Circling, v => config.Circling = v);
            Switch(behavior, 1, 138, "搖晃暈倒", () => config.Shaking, v => config.Shaking = v);
            Switch(behavior, 0, 184, "歪頭瞄準", () => config.Stalking, v => config.Stalking = v);
            Switch(behavior, 1, 184, "飛撲紅點", () => config.Pouncing, v => config.Pouncing = v);
            sensitivity = Range(behavior, 242, "飛撲靈敏度", 1, 100, "%",
                () => config.PounceSensitivity, n => config.PounceSensitivity = n);
            behavior.Paint += delegate(object sender, PaintEventArgs e)
            {
                Graphics g=Setup(e.Graphics,zoom);
                using (var pen=new Pen(Line)) g.DrawLine(pen,0,235,Span,235);
                Label(g, config.Pouncing ? "越往右越靈敏，滑鼠移動得慢一些也能觸發飛撲。" :
                    "開啟「飛撲紅點」即可調整靈敏度。",4,285,Span-5,31,Muted,13,false,true);
            };
        }
        void MakeIdle()
        {
            Switch(rest, 0, 0, "舔毛", () => config.Licking, v => config.Licking = v);
            Switch(rest, 1, 0, "洗臉", () => config.Washing, v => config.Washing = v);
            Switch(rest, 0, 46, "抓耳朵", () => config.Scratching, v => config.Scratching = v);
            Switch(rest, 1, 46, "伸懶腰", () => config.Stretching, v => config.Stretching = v);
            interval = Range(rest, 96, "待機間隔", 1, 30, " 秒",
                () => config.IdleSeconds, n => config.IdleSeconds = n);
            Switch(rest, 0, 180, "試探伸爪", () => config.Feint, v => config.Feint = v);
            Switch(rest, 1, 180, "驚醒豎耳", () => config.Startling, v => config.Startling = v);
            Switch(rest, 0, 226, "靜置入睡", () => config.Sleeping, v => config.Sleeping = v);
            sleep = Range(rest, 274, "入睡時間", 3, 120, " 秒",
                () => config.SleepSeconds, n => config.SleepSeconds = n);
            rest.Paint += delegate(object sender, PaintEventArgs e)
            {
                Graphics g=Setup(e.Graphics,zoom);
                bool conflict=config.Sleeping && config.GroomMask!=0 &&
                              config.SleepSeconds-config.IdleSeconds<3;
                string tip=config.GroomMask==0 ? "四種動作都已關閉，其他互動仍可單獨使用。" :
                           conflict ? "入睡前來不及做完動作。請縮短間隔或延後入睡。" :
                           (config.GroomMask & (config.GroomMask-1))==0 ?
                           "只會做已開啟的動作。間隔越短，出現越頻繁。" :
                           "隨機輪替已開啟的動作。間隔越短，出現越頻繁。";
                Label(g,tip,4,137,Span-6,30,conflict?Hex(0xA54E15):Muted,13,false,true);
                using (var pen=new Pen(Line)) g.DrawLine(pen,0,173,Span,173);
                Label(g,config.Sleeping?"睡著後會暫停待機動作":"關閉後會保持清醒",220,226,185,44,Muted,12,false,true);
            };
        }
        void MakeOther()
        {
            Switch(other, 0, 30, "忙碌動畫", () => config.Loading, v => config.Loading = v);
            Switch(other, 1, 30, "音量鍵叫聲", () => config.Meowing, v => config.Meowing = v);
            Switch(other, 0, 177, "播放音效", () => config.Sounds, v => config.Sounds = v);
            volume = Range(other, 229, "音效音量", 0, 100, "%",
                () => config.Volume, n => config.Volume = n);
            other.Paint += delegate(object sender, PaintEventArgs e)
            {
                Graphics g=Setup(e.Graphics,zoom);
                Label(g,"系統互動",4,0,Span-5,26,Leaf,13,true,true);
                Label(g,"偵測到忙碌游標或音量變化時，角色會做出反應。",4,80,Span-6,27,Muted,13,false,true);
                using (var pen=new Pen(Line)) g.DrawLine(pen,0,129,Span,129);
                Label(g,"聲音",4,143,Span-5,26,Leaf,13,true,true);
                Label(g,"只調整糯米貓的音效，不影響系統音量。",4,280,Span-6,27,Muted,13,false,true);
            };
        }
        void UpdateRanges()
        {
            sensitivity.Enabled=config.Pouncing;
            interval.Enabled=config.GroomMask!=0;
            sleep.Enabled=config.Sleeping;
            volume.Enabled=config.Sounds;
        }

        void Apply()
        {
            changed();
            placement.Visible = config.Pointer == 0;
            UpdateRanges();
            if(pages[tab]==rest) ResetDemo();
            pages[tab].Invalidate(true);
            preview.Invalidate();
        }

        int Px(int value) { return (int)Math.Round(value * zoom); }
        void Place(Control parent, Control c, int x, int y, int w, int h)
        {
            c.SetBounds(Px(x), Px(y), Px(x + w) - Px(x), Px(y + h) - Px(y));
            c.TabIndex = parent.Controls.Count;
            parent.Controls.Add(c);
        }

        sealed class Sheet : Panel
        {
            public Sheet() { DoubleBuffered = true; }
        }

        Panel Pane(Control parent, int x, int y, int w, int h)
        {
            Panel panel = new Sheet();
            Place(parent, panel, x, y, w, h);
            return panel;
        }

        // Retain native button focus, Space activation and accessibility names.
        sealed class PaintedButton : Button
        {
            public Action<Graphics, bool> PaintContent;
            public float Zoom;
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(BackColor);
                Graphics g = Setup(e.Graphics, Zoom);
                PaintContent(g, ClientRectangle.Contains(PointToClient(Cursor.Position)));
                FocusMark(this, g, ShowFocusCues);
            }
        }

        Button Command(Control parent, int x, int y, int w, int h, string name,
            Action<Graphics, bool> paint, Action click)
        {
            var key = new PaintedButton { AccessibleName = name, Text = name, Cursor = Cursors.Hand,
                Zoom = zoom, PaintContent = paint, BackColor = Color.White };
            key.Click += delegate { click(); };
            Place(parent, key, x, y, w, h);
            return key;
        }

        void TabButton(int index, string title)
        {
            int start = index < 2 ? index * 63 : 126 + (index - 2) * 94;
            int w = index < 2 ? 63 : 94;
            Command(this, X0+start, 9, w, 47, title, (g, hover) =>
            {
                bool active=tab==index;
                Label(g,title,0,0,w,42,active || hover ? Leaf : Muted,15,active);
                Box(g,active ? Leaf : Line,0,active ? 44 : 46,w,active ? 3 : 1,0);
            }, () =>
            {
                if(index==tab) return;
                pages[tab].Visible=false;
                tab=index;
                pages[tab].Visible=true;
                ResetDemo();
                Invalidate(true);
            });
        }

        void Choices(int y, string title, string[] names, Func<int> read, Action<int> write, Panel panel = null)
        {
            Panel host = panel ?? appearance;
            host.Paint += delegate(object sender, PaintEventArgs e)
            {
                GraphicsState state = e.Graphics.Save();
                Label(Setup(e.Graphics, zoom), title, 4, y, 84, 40, Ink, 14, true, true);
                e.Graphics.Restore(state);
            };
            int step = 318 / names.Length;
            for (int n = 0; n < names.Length; n++)
            {
                int i = n, w = step - 6;
                Command(host, 93 + i * step, y, w, 40, title + " " + names[i], (g, hover) =>
                {
                    bool on = i == read();
                    Box(g, on ? Pale : hover ? Line : Mist, 0, 1, w, 38, 10);
                    Label(g, names[i], 0, 1, w, 38, on ? Leaf : Muted, 14, on);
                    if (on)
                    {
                        using (var pen = new Pen(Leaf, 1.8f))
                            g.DrawLines(pen, new[] { new Point(11, 20), new Point(14, 23), new Point(20, 16) });
                    }
                }, () => { write(i); Apply(); });
            }
        }

        void Switch(Control parent, int column, int y, string name, Func<bool> read, Action<bool> write)
        {
            Button toggle = null;
            toggle = Command(parent, column * 216, y, 192, 44, name, (g, hover) =>
            {
                if (hover) Box(g, Mist, 0, 0, 192, 44, 9);
                Label(g, name, 4, 0, 143, 44, Ink, 14, true, true);
                bool on = read();
                Box(g, on ? Leaf : Hex(0xA2AAA6), 149, 11, 39, 22, 11);
                Dot(g, Color.White, on ? 177 : 160, 22, 8);
            }, () =>
            {
                write(!read());
                toggle.AccessibleDescription = read() ? "已開啟" : "已關閉";
                Apply();
            });
            toggle.AccessibleRole = AccessibleRole.CheckButton;
            toggle.AccessibleDescription = read() ? "已開啟" : "已關閉";
        }

        RangeBar Range(Control parent, int y, string name, int min, int max, string suffix,
            Func<int> read, Action<int> write)
        {
            RangeBar bar = new RangeBar(zoom, name, min, max, suffix, read, n => { write(n); Apply(); });
            Place(parent, bar, 0, y, Span, 44);
            return bar;
        }

        sealed class RangeBar : Control
        {
            const int From = 102, To = 326;
            readonly int min, max;
            readonly string suffix;
            readonly Func<int> read;
            readonly Action<int> write;
            readonly float zoom;
            public RangeBar(float scale, string name, int low, int high, string unit,
                Func<int> getter, Action<int> setter)
            {
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                AccessibleName = name;
                AccessibleRole = AccessibleRole.Slider;
                zoom = scale; min = low; max = high; suffix = unit; read = getter; write = setter;
                AccessibleDescription = read() + suffix;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = Setup(e.Graphics, zoom);
                int v = read();
                float t = From + (To - From) * (v - min) / (float)(max - min);
                Color fill = Enabled ? Leaf : Hex(0xB5BEBB);
                Label(g, Text.Length == 0 ? AccessibleName : Text, 4, 0, 89, 44, Enabled ? Ink : Muted, 14, true, true);
                Box(g, Line, From, 20, To - From, 4, 2);
                if (t > From) Box(g, fill, From, 20, t - From, 4, 0);
                Dot(g, fill, t, 22, 8);
                Dot(g, Color.White, t, 22, 3);
                Box(g, Mist, 343, 6, 62, 32, 9);
                Label(g, v + suffix, 343, 6, 62, 32, Enabled ? Ink : Muted, 13, true);
                FocusMark(this, g, ShowFocusCues);
            }

            void Set(int n)
            {
                n = Math.Max(min, Math.Min(max, n));
                if (n == read()) return;
                write(n);
                AccessibleDescription = read() + suffix;
            }
            void Slide(int x) { Set(min + (int)Math.Round((x / zoom - From) * (max - min) / (To - From))); }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || e.X / zoom < From - 12 || e.X / zoom > To + 12)
                { Capture = false; return; }
                Focus(); Capture = true; Slide(e.X);
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (Capture && e.Button == MouseButtons.Left) Slide(e.X);
            }
            protected override bool IsInputKey(Keys key)
            {
                return (key >= Keys.End && key <= Keys.Down) || base.IsInputKey(key);
            }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                switch (e.KeyCode)
                {
                    case Keys.Up: case Keys.Right: Set(read() + 1); break;
                    case Keys.Down: case Keys.Left: Set(read() - 1); break;
                    case Keys.Home: Set(min); break;
                    case Keys.End: Set(max); break;
                    default: base.OnKeyDown(e); return;
                }
                e.Handled = true;
            }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (zoom <= 0) return;
            Graphics g = Setup(e.Graphics, zoom);
            using (Pen p = new Pen(Line)) g.DrawLine(p, X0, 396, X0 + Span, 396);
#if !LINUX
            Label(g, "變更會立即套用並自動儲存", X0 + 4, 408, 270, 40, Muted, 13, false, true);
#endif
        }

        void PaintPreview(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var state = g.Save();
            Setup(g, zoom);
            if (e.ClipRectangle.Top < Px(92) || e.ClipRectangle.Bottom > Px(325))
                PaintBranding(g);

            Dot(g, Hex(0xFFF6EB), 109, 208, 89);
            Spark(g, 39, 145, 8, Hex(0xEBA551));
            Spark(g, 178, 262, 9, Hex(0xEBA551));
            Spark(g, 191, 248, 4, Hex(0xCE753E));
            Spark(g, 171, 135, 4, Color.White);
            Dot(g, Color.White, 30, 253, 3);
            Dot(g, Color.White, 189, 177, 3);
            g.Restore(state);
            int r = 51 + (config.Size - 28) * 36 / 82;
            CatArt.Preview(g, new Rectangle(Px(109 - r), Px(208 - r), Px(r * 2), Px(r * 2)),
                config, clock.Elapsed.TotalSeconds, idleDemo==null?null:idleDemo.Pose);
        }

        static void PaintBranding(Graphics g)
        {
            Color cocoa = Hex(0x583A30);
            Color amber = Hex(0xBF632A);
            Dot(g, amber, 59, 53, 8);
            Dot(g, amber, 52, 55, 4);
            Dot(g, amber, 66, 55, 4);
            Dot(g, amber, 47, 46, 3.4f);
            Dot(g, amber, 55, 40, 3.4f);
            Dot(g, amber, 63, 40, 3.4f);
            Dot(g, amber, 71, 46, 3.4f);
            Label(g, "糯米貓", 77, 25, 99, 44, cocoa, 27, true);
            Label(g, "M O C H I   C U R S O R", 0, 69, Sidebar, 20, cocoa, 11, true);
            Label(g, "暫停或繼續", 0, 329, Sidebar, 28, cocoa, 14, true);
            KeyCap(g, 33, 44, "Ctrl");
            KeyCap(g, 96, 37, "Alt");
            KeyCap(g, 152, 33, "M");
            Label(g, "+", 77, 363, 19, 32, cocoa, 14, true);
            Label(g, "+", 133, 363, 19, 32, cocoa, 14, true);
#if LINUX
            Label(g, "再次執行即可開啟設定", 0, 414, Sidebar, 30, cocoa, 12);
#else
            Label(g, "按兩下通知區圖示可開啟設定", 0, 414, Sidebar, 30, cocoa, 12);
#endif
        }

        static void KeyCap(Graphics g, int x, int w, string title)
        {
            Box(g, Hex(0xEDCEB0), x, 365, w, 32, 8);
            Box(g, Hex(0xFFFAF3), x, 362, w, 32, 8);
            Label(g, title, x, 362, w, 32, Hex(0x583A30), 13, true);
        }

        static void PaintCoat(Graphics g, int i, bool hover, bool active)
        {
            Color fur = Hex(new[] { 0x323035, 0xF4A75E, 0xFFF5DB, 0x959DAB, 0xFFF5E5, 0xE8C8A5 }[i]);
            if (hover) Box(g, Mist, 1, 0, 66, 78, 12);
            Dot(g, active ? Leaf : Line, 34, 27, 22);
            Dot(g, Color.White, 34, 27, 20);
            Dot(g, fur, 34, 27, 17);
            var state = g.Save();
            using (var circle = new GraphicsPath())
            {
                circle.AddEllipse(17, 10, 34, 34);
                g.SetClip(circle, CombineMode.Intersect);
                if (i == 1 || i == 3)
                {
                    Color stripe = i == 1 ? Hex(0xD97A37) : Hex(0x767F8D);
                    Box(g, stripe, 24, 4, 4, 16, 2);
                    Box(g, stripe, 32, 4, 4, 21, 2);
                    Box(g, stripe, 40, 4, 4, 16, 2);
                }
                if (i == 4)
                {
                    Dot(g, Hex(0xE78C44), 24, 14, 14);
                    Dot(g, Hex(0x373338), 49, 34, 13);
                }
                if (i == 5) Dot(g, Hex(0x71554A), 34, 34, 12);
            }
            g.Restore(state);
            Label(g, Options.Coats[i], 0, 51, 68, 24, active ? Leaf : Ink, 13, active);
        }

        static Graphics Setup(Graphics g, float scale)
        {
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            return g;
        }

        static void FocusMark(Control c, Graphics g, bool visible)
        {
            if (!c.Focused || !visible) return;
            g.ResetTransform();
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(c.ClientRectangle, -2, -2));
        }

        static Color Hex(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }
        static void Label(Graphics g, string text, float x, float y, float w, float h,
            Color color, float size, bool bold = false, bool left = false)
        {
#if LINUX
            LinuxLabel.Draw(g, text, x, y, w, h, color, size, bold, left);
#else
            using (var f = new Font(Face, size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(color))
            using (var format = new StringFormat(StringFormatFlags.NoWrap))
            {
                format.Alignment = left ? StringAlignment.Near : StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString(text, f, b, new RectangleF(x, y, w, h), format);
            }
#endif
        }

        static void Dot(Graphics g, Color c, float x, float y, float r)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
        }

        static void Spark(Graphics g, float x, float y, float r, Color c)
        {
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, new[] { new PointF(x, y - r * 1.3f), new PointF(x + r * .3f, y - r * .3f),
                    new PointF(x + r, y), new PointF(x + r * .3f, y + r * .3f),
                    new PointF(x, y + r * 1.3f), new PointF(x - r * .3f, y + r * .3f),
                    new PointF(x - r, y), new PointF(x - r * .3f, y - r * .3f) });
        }

        static void Box(Graphics g, Color c, float x, float y, float w, float h, float r)
        {
            using (var b = new SolidBrush(c))
            using (var path = new GraphicsPath())
            {
                if (r <= 0) { g.FillRectangle(b, x, y, w, h); return; }
                float d = 2 * r;
                path.AddArc(x, y, d, d, 180, 90);
                path.AddArc(x + w - d, y, d, d, 270, 90);
                path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                path.AddArc(x, y + h - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(b, path);
            }
        }
    }
}
