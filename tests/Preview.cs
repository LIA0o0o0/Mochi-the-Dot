using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace KittyCursor
{
    // Use the desktop app's movement and renderer without opening a window.
    internal static class Preview
    {
        static int W = 648, H = 452, Frames = 400, Size = 128;
        const int Dash = 67, FirstTap = 95, Grip = 133, Release = 184, Wake = 363;
        const int Slot = 67;
        const int Steps = 3;
        const double Dt = .04 / Steps;
        static readonly Color Laser = Color.FromArgb(255, 30, 39);
        static readonly Options Kitten = new Options { Simple = true, Pointer = 1, SleepSeconds = 6 };
        static Motion motion;
        static Chase chase;
        static PointF dot;
        static bool grooming, pets;
        static Pose galleryPose;
        static string lastActivity;

        // Only the mouse and buttons are scripted in the main demonstration.
        static PointF Move(PointF a, PointF b, double frame, int start, int end)
        {
            if (frame <= start) return a;
            if (frame >= end) return b;
            const double ramp = .16;
            double p = (frame - start) / (end - start);
            double d = Math.Min(p, 1 - p);
            double s = d < ramp ? d * d * d / (ramp * ramp) * (1 - .5 * d / ramp) : d - .5 * ramp;
            float t = (float)(s / (1 - ramp));
            if (p > .5) t = 1 - t;
            return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        static PointF Position(double frame)
        {
            var home = new PointF(232, 269);
            var prowl = new PointF(120, 269);
            var spot = new PointF(428, 320);
            var far = new PointF(552, 346);
            var rest = new PointF(390, 269);
            if (frame < Dash) return Move(home, prowl, frame, 3, 60);
            if (frame < 137) return Move(prowl, spot, frame, Dash, Dash + 5);
            if (frame < 160) return Move(spot, far, frame, 137, 156);
            if (frame <= Wake) return Move(far, rest, frame, 160, 181);
            // A single sharp stroke starts at full speed, even on the very first
            // input report. It ends before the regular dash has time to develop.
            float t = (float)Math.Min(1, (frame - Wake) / 2);
            return new PointF(rest.X + (home.X - rest.X) * t, home.Y);
        }

        static double Smooth(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        // This separate idle-only gallery shows every action in a known order.
        // Each runs for 60 frames and fades in and out over eight frames.
        static Pose GroomingPose(int frame)
        {
            int action = frame / Slot + 1;
            int age = frame % Slot - 4;
            double time = Math.Max(0, Math.Min(1, age / 59.0));
            double weight = Smooth(age / 8.0) * Smooth((59 - age) / 8.0);
            return new Pose
            {
                Time = 3.4 + frame * .04, Yaw = 2.15, GroundX = -45, GroundY = -10, Sit = 1,
                Groom = action, GroomSide = 1, GroomT = time, GroomWeight = weight,
                Blink = weight * (action <= 2 ? .94 : .80 + .09 * Math.Cos(4 * Math.PI * time))
            };
        }

        // Keep the four animals on the same mark so the viewer can compare
        // their silhouettes, gait and paw contact at the same moment.
        static void PetPose(int frame)
        {
            double front = Smooth((frame - 6) / 17.0);
            double lookLeft = Smooth((frame - 32) / 12.0);
            double turn = Smooth((frame - 49) / 13.0);
            double settle = Smooth((frame - 72) / 16.0);
            double yaw = 2.46 + (Math.PI - 2.46) * front + .96 * lookLeft
                         - (Math.PI + .96 - 1.76) * turn + .70 * settle;
            double leftStep = Smooth((frame - 37) / 11.0);
            double chaseStep = Smooth((frame - 60) / 22.0);
            double trot = Smooth((frame - 36) / 4.0) * Smooth((49 - frame) / 5.0);
            double run = Smooth((frame - 58) / 10.0) * Smooth((84 - frame) / 9.0);
            double distance = 53 + 18 * Smooth((frame - 53) / 11.0) * (1 - chaseStep);
            double x = -3 - 18 * leftStep + 18 * chaseStep;
            double y = 197 - 13 * leftStep + 13 * chaseStep;
            // Use the actual click timing for the lift, strike and release.
            if (frame >= 95)
                for (int tick = 0; tick < Steps; tick++)
                    motion.Step(Dt, 0, 0, frame < 101, false, false, 0, false, false, Kitten);
            galleryPose = new Pose
            {
                Time = frame * .04, Heading = yaw, Yaw = yaw,
                GroundX = -distance * Math.Sin(yaw), GroundY = distance * Chase.FloorScale * Math.Cos(yaw),
                Sit = 1 - Smooth((frame - 34) / 7.0) + Smooth((frame - 79) / 9.0),
                Gait = Math.PI * (1.6 * leftStep + 3.2 * chaseStep), Run = .38 * trot + .79 * run,
                HeadTilt = .54 * Smooth((frame - 18) / 7.0) * Smooth((36 - frame) / 7.0),
                Blink = Math.Max(0, 1 - Math.Abs(frame - 15) * .5),
                LiftLeft = motion.Pose.LiftLeft, LeftPaw = motion.Pose.LeftPaw
            };
            dot = new PointF((float)(x - galleryPose.GroundX * Size / 100),
                             (float)(y - galleryPose.GroundY * Size / 100));
        }

        static void ResetDemo()
        {
            if (pets) { motion = new Motion(44); return; }
            if (grooming)
            {
                dot = new PointF(W / 2 + 77, H / 2 + 100);
                return;
            }
            motion = new Motion(44);
            chase = new Chase();
            dot = Position(Wake);
            // Rehearse only the final stroke and hold, so the first frame is at
            // rest in the same place. Both palette and output see the same seed.
            for (int frame = Wake + 1; frame < Frames; frame++) Step(frame);
        }

        static void Step(int frame)
        {
            if (pets) { PetPose(frame); return; }
            if (grooming) { galleryPose = GroomingPose(frame); return; }
            // Simulate the desktop controller at 75 Hz and capture every third tick.
            for (int tick = 0; tick < Steps; tick++)
            {
                PointF next = Position(frame - 1 + (tick + 1.0) / Steps);
                double dx = next.X - dot.X, dy = next.Y - dot.Y;
                // Seven distinct clicks at 133 ms intervals, followed by a drag.
                int beat = (frame - FirstTap) * Steps + tick;
                bool left = (beat >= 0 && beat < 70 && beat % 10 < 3) ||
                            (frame >= Grip && frame < Release);
                motion.Step(Dt, dx, dy, left, false, false, 0, false, false, Kitten);
                chase.Step(Dt, dx, dy, Size, motion.Pose);
                dot = next;
            }
        }

        static void Report(int frame)
        {
            if (pets) return;
            Pose p = grooming ? galleryPose : motion.Pose;
            string activity = p.Startle > .1 ? "startle" : p.Alert > .1 ? "alert" :
                p.Sleep > .5 ? "sleep" : p.GroomWeight > .1 ? "grooming " + p.Groom :
                p.Flurry > .1 ? "rapid taps" : p.Push > .5 ? "push" : p.Pull > .5 ? "pull" :
                p.Leap > .1 ? "pounce" : p.Land > .1 ? "land" : p.Crouch > .1 ? "crouch" :
                p.Stalk > .5 ? "prowl" : "";
            if (activity != lastActivity && activity != "")
                Console.WriteLine("Frame {0,3}  {1}", frame, activity);
            lastActivity = activity;
        }

        static void Scene(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (pets)
            {
                g.Clear(Color.FromArgb(255, 249, 239));
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                float column = W / (float)Options.Pets.Length;
                using (var label = new Font("Microsoft JhengHei UI", 21, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var ink = new SolidBrush(Color.FromArgb(21, 90, 77)))
                using (var line = new Pen(Color.FromArgb(231, 220, 205)))
                using (var align = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    for (int i = 0; i < Options.Pets.Length; i++)
                    {
                        Kitten.Pet = i;
                        float center = (i + .5f) * column;
                        if (i > 0) g.DrawLine(line, i * column, 46, i * column, H - 38);
                        CatArt.AtPoint(g, center + dot.X, dot.Y, Size, Kitten, galleryPose);
                        DrawDot(g, center + dot.X, dot.Y);
                        g.DrawString(Options.Pets[i], label, ink, center, H - 38, align);
                    }
                }
                return;
            }
            g.Clear(Kitten.Coat>=4 ? Color.FromArgb(220,241,237) : Color.FromArgb(255,244,229));
            float x = dot.X, y = dot.Y;
            CatArt.AtPoint(g, x, y, Size, Kitten, grooming ? galleryPose : motion.Pose);
            DrawDot(g, x, y);
        }

        static void DrawDot(Graphics g, float x, float y)
        {
            using (var glow = new GraphicsPath())
            {
                glow.AddEllipse(x - 14, y - 14, 28, 28);
                using (var light = new PathGradientBrush(glow))
                {
                    light.CenterColor = Color.FromArgb(78, Laser);
                    light.SurroundColors = new[] { Color.FromArgb(0, Laser) };
                    g.FillPath(light, glow);
                }
            }
            g.FillEllipse(Brushes.White, x - 4.5f, y - 4.5f, 9, 9);
            using (var red = new SolidBrush(Laser)) g.FillEllipse(red, x - 3.5f, y - 3.5f, 7, 7);
        }

        static int[] Paint()
        {
            using (var hi = new Bitmap(W * 2, H * 2))
            using (var image = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(hi))
                {
                    g.ScaleTransform(2, 2);
                    Scene(g);
                }
                using (Graphics g = Graphics.FromImage(image))
                using (var attr = new ImageAttributes())
                {
                    attr.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(hi, new Rectangle(0, 0, W, H), 0, 0, 2 * W, 2 * H, GraphicsUnit.Pixel, attr);
                }
                var data = image.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, image.PixelFormat);
                var rgb = new int[W * H];
                Marshal.Copy(data.Scan0, rgb, 0, rgb.Length);
                image.UnlockBits(data);
                return rgb;
            }
        }

        static int Distance(int a, int b)
        {
            int r = ((a >> 16) & 255) - ((b >> 16) & 255);
            int g = ((a >> 8) & 255) - ((b >> 8) & 255);
            int d = (a & 255) - (b & 255);
            return r * r + g * g + d * d;
        }

        // Pick one palette for all poses. Keep index 255 for unchanged pixels.
        static int[] Colors(int[] sample)
        {
            var counts = new Dictionary<int, int>();
            foreach (int c in sample)
            {
                int n;
                counts.TryGetValue(c, out n);
                counts[c] = n + 1;
            }
            var colors = new List<int>(counts.Keys);
            colors.Sort((a, b) => counts[b].CompareTo(counts[a]));
            var selected = new List<int>();
            foreach (int spacing in new[] { 19, 11, 5, 1 })
            {
                foreach (int c in colors)
                {
                    if (!selected.Exists(c0 => Distance(c0, c) < spacing * spacing)) selected.Add(c);
                    if (selected.Count == 255) return selected.ToArray();
                }
            }
            return selected.ToArray();
        }

        static void Main(string[] args)
        {
            bool calico = Array.IndexOf(args, "--calico") >= 0;
            bool siamese = Array.IndexOf(args, "--siamese") >= 0;
            grooming = Array.IndexOf(args, "--grooming") >= 0;
            string filename = (grooming ? "Grooming" : "Mochi") + (calico ? "-Calico.gif" : siamese ? "-Siamese.gif" : ".gif");
            if (grooming) { W = 464; H = 360; Frames = 4 * Slot; Size = 180; }
            pets = Array.IndexOf(args, "--pets") >= 0;
            if (pets)
            {
                filename = "Mochi-Pets.gif";
                W = 1200; H = 304; Frames = 117; Size = 148;
                calico = siamese = grooming = false;
            }
            Kitten.Size = Size;
            if (calico) { Kitten.Coat=4; Kitten.Outline=true; }
            else if (siamese) { Kitten.Coat=5; Kitten.Outline=false; }
            // Include the tongue, the paw pads and the sleep and startle effects
            // in the shared palette instead of sampling only the neutral pose.
            var samples = new List<int>();
            ResetDemo();
            for (int frame = 0; frame < Frames; frame++)
            {
                Step(frame);
                bool sample = pets ?
                    frame == 0 || frame == 15 || frame == 25 || frame == 44 || frame == 63 ||
                    frame == 71 || frame == 76 || frame == 97 || frame == 100 :
                    grooming ?
                    frame == 0 || frame % Slot == 17 || frame % Slot == 32 || frame % Slot == 38 :
                    frame == 22 || frame == 77 || frame == 105 || frame == 146 ||
                    frame == 173 || frame == 272 || frame == 288 || frame == 350 || frame == Wake + 2;
                if (sample)
                    samples.AddRange(Paint());
            }
            int[] colors = Colors(samples.ToArray());
            ResetDemo();
            var indices = new Dictionary<int, byte>();
            var old = new byte[W * H];
            var pixels = new byte[W * H];
            using (var indexed = new Bitmap(W, H, PixelFormat.Format8bppIndexed))
            using (var output = new BinaryWriter(File.Create(filename)))
            {
                var palette = indexed.Palette;
                for (int i = 0; i < colors.Length; i++) palette.Entries[i] = Color.FromArgb(colors[i]);
                palette.Entries[255] = Color.Magenta;
                indexed.Palette = palette;
                for (int frame = 0; frame < Frames; frame++)
                {
                    Step(frame);
                    Report(frame);
                    int[] rgb = Paint();
                    for (int p = 0; p < rgb.Length; p++)
                    {
                        byte idx;
                        if (!indices.TryGetValue(rgb[p], out idx))
                        {
                            int best = int.MaxValue;
                            for (int i = 0; i < colors.Length; i++)
                            {
                                int d = Distance(rgb[p], colors[i]);
                                if (d < best) { idx = (byte)i; best = d; }
                            }
                            indices[rgb[p]] = idx;
                        }
                        pixels[p] = frame > 0 && idx == old[p] ? (byte)255 : idx;
                        old[p] = idx;
                    }
                    var data = indexed.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, indexed.PixelFormat);
                    Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
                    indexed.UnlockBits(data);
                    // GDI+ compresses each indexed frame. Share its palette, retain previous frame on disposal.
                    using (var stream = new MemoryStream())
                    {
                        indexed.Save(stream, ImageFormat.Gif);
                        byte[] src = stream.ToArray();
                        int pos = 13 + 3 * 256;
                        if ((src[10] & 135) != 135) throw new InvalidDataException("Expected 256-color GIF");
                        if (frame == 0)
                        {
                            output.Write(Encoding.ASCII.GetBytes("GIF89a"));
                            output.Write(src, 6, pos - 6);
                            output.Write(new byte[] { 33, 255, 11 });
                            output.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                            output.Write(new byte[] { 3, 1, 0, 0, 0 });
                        }
                        if (src[pos] == 33 && src[pos + 1] == 249) pos += 8;
                        if (src[pos] != 44) throw new InvalidDataException("Expected image block");
                        output.Write(new byte[] { 33, 249, 4, 5, 4, 0, 255, 0 });
                        output.Write(src, pos, src.Length - pos - 1);
                    }
                }
                output.Write((byte)59);
            }
            using (var gif = Image.FromFile(filename))
            {
                int count = gif.GetFrameCount(FrameDimension.Time);
                if (count != Frames) throw new InvalidDataException("Unexpected frame count");
                Console.WriteLine("{0} x {1}, {2} frames, {3} bytes", gif.Width, gif.Height, count, new FileInfo(filename).Length);
            }
        }
    }
}
