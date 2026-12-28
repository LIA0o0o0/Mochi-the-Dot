using System;
using System.IO;
using System.Text;

namespace KittyCursor
{
    // No mouse hooks, audio devices or personal settings are accessed by these tests.
    internal static class BehaviorTests
    {
        static void Check(bool pass, string what)
        {
            if (!pass) throw new InvalidOperationException("Failed: " + what);
        }

        sealed class Trace
        {
            public readonly Options Options = new Options();
            public readonly Motion Motion = new Motion();
            public readonly double Dt;
            public Trace(int hz) { Dt = 1.0 / hz; }

            public string Frame(double x = 0, double y = 0, bool left = false,
                                bool right = false, bool middle = false, int wheel = 0,
                                bool volume = false, bool busy = false, int horizontalWheel = 0)
            {
                Motion.Step(Dt, x, y, left, right, middle, wheel, volume, busy, Options, horizontalWheel);
                return Motion.Sound;
            }

            public void Wait(double seconds)
            {
                for (double t = 0; t < seconds; t += Dt) Frame();
            }
        }

        static void PawTiming(int hz, bool left, bool right, bool middle)
        {
            Trace s = new Trace(hz);
            Pose p = s.Motion.Pose;
            Check(s.Frame(left: left, right: right, middle: middle) == null, "no sound on lift");
            int contacts = 0;
            double high = 0;
            for (int i = 1; i <= hz / 2; ++i)
            {
                double t = i * s.Dt;
                string sound = s.Frame();
                double lift = Math.Max(p.LiftLeft, p.LiftRight);
                double reach = Math.Max(p.LeftPaw, p.RightPaw);
                if (!left && !middle) Check(p.LiftLeft == 0 && p.LeftPaw == 0, "right paw only");
                if (!right && !middle) Check(p.LiftRight == 0 && p.RightPaw == 0, "left paw only");
                if (middle) Check(p.LiftLeft == p.LiftRight && p.LeftPaw == p.RightPaw, "both paws");
                if (t <= .11)
                {
                    Check(reach == 0 && sound == null, "lift precedes strike");
                    high = Math.Max(high, lift);
                }
                if (t >= .16 && t <= .23) Check(lift == 0 && reach == 1, "contact window");
                if (sound == "tap")
                {
                    Check(reach == 1 && t >= .156 && t <= .158 + s.Dt, "contact sound sync");
                    contacts++;
                }
                if (t >= .4) Check(lift == 0 && reach == 0, "paw returned");
            }
            Check(contacts == 1 && high > .95 && p.Drag == 0, "single strike after windup");
        }

        static void Hold(int hz, bool left, bool right, bool middle)
        {
            Trace s = new Trace(hz);
            Pose p = s.Motion.Pose;
            int contacts = 0;
            for (int i = 0; i < 2 * hz; ++i)
            {
                if (s.Frame(left: left, right: right, middle: middle) == "tap") contacts++;
                Check(!p.Dragging && p.Drag == 0, "holding still is not a drag");
                if (i * s.Dt >= .16)
                    Check(p.LeftPaw == (left || middle ? 1 : 0) &&
                          p.RightPaw == (right || middle ? 1 : 0), "sustained paw contact");
            }
            Check(contacts == 1, "one tap for a sustained press");
            Check(s.Frame() == null && Math.Max(p.LeftPaw, p.RightPaw) > .8, "gentle release");
            s.Wait(.2);
            Check(p.LeftPaw == 0 && p.RightPaw == 0, "finish release");
        }

        static void Gestures(int hz)
        {
            PawTiming(hz, true, false, false);
            PawTiming(hz, false, true, false);
            PawTiming(hz, false, false, true);
            Hold(hz, true, false, false);
            Hold(hz, false, true, false);
            Hold(hz, false, false, true);
            Trace s = new Trace(hz);
            Pose p = s.Motion.Pose;
            for (int i = 0; i < hz; ++i) s.Frame(left: true);
            for (int i = 0; i < hz; ++i)
            {
                s.Frame(right: true, middle: true);
                Check(p.LeftPaw == 1, "middle button does not re-tap an already held paw");
            }
            for (int i = 0; i < hz; ++i)
                Check(s.Frame(right: true) == null && p.RightPaw == 1, "hold one release the other");
            Check(p.LeftPaw == 0, "independent release");
            s.Wait(.4);
            int contacts = 0;
            for (int i = 0; i < hz; i++)
                if (s.Frame(left: i == 0 || i == hz / 10) == "tap") contacts++;
            Check(contacts == 2, "fast double click finishes both strikes");
            s.Frame(left: true);
            Check(s.Frame(20, left: true) == null && p.Dragging && p.LeftPaw == 1, "immediate grip");
            for (double t = 0; t < .4; t += s.Dt)
                Check(s.Frame(20, left: true) == null, "drag cancels pending tap");
            Check(p.Drag > .99 && p.LeftPaw > .99 && p.LiftLeft == 0, "grabbing");
            s.Frame();
            Check(!p.Dragging && p.Drag > 0 && p.LeftPaw > .8, "release drag without snapping");
            s.Wait(.4);
            Check(p.Drag == 0 && p.LeftPaw == 0, "drop");
            s.Frame(right: true);
            s.Frame(30, right: true);
            s.Options.Dragging = false;
            Check(s.Frame(30, right: true) == null && !p.Dragging && p.Drag == 0 &&
                  p.RightPaw == 0 && p.LiftRight == 0, "disable during drag");
            s.Frame();
            s.Options.Dragging = true;

            foreach (int direction in new int[] { 1, -1, 2, -2 })
            {
                int wheel = Math.Abs(direction) == 1 ? direction * 120 : 0;
                int horizontal = wheel == 0 ? Math.Sign(direction) : 0;
                Check(s.Frame(wheel: wheel, horizontalWheel: horizontal) == "roll" &&
                      p.Curl > 0 && p.Roll == 0 && p.RollDirection == direction, "curl before spin");
                bool spun = false, unfolded = false;
                for (double t = 0; t < .8; t += s.Dt)
                {
                    s.Frame();
                    if (p.Roll != 0)
                    {
                        Check(p.Roll * direction > 0 && p.Curl == 1 && p.RollDirection == direction,
                              "roll fully curled in wheel direction");
                        spun = true;
                    }
                    if (spun && p.Roll == 0 && p.Curl > 0 && p.Curl < 1) unfolded = true;
                }
                Check(spun && unfolded && p.Roll == 0 && p.Curl == 0, "unfold after one roll");
            }
            s.Frame(wheel: 120);
            for (double t = 0; t < 2; t += s.Dt)
            {
                Check(s.Frame(wheel: t < 1 ? 120 : 0, horizontalWheel: t < 1 ? 0 : -120) == null,
                      "continuous scroll sound");
                Check(p.RollDirection == (t < 1 ? 1 : -2), "switch axes while rolling");
                if (t >= .12) Check(p.Curl == 1, "remain curled across turns and reversal");
            }
            s.Wait(.8);
            Check(p.Roll == 0 && p.Curl == 0, "no long tail of queued spins");
            s.Frame(wheel: 120);
            s.Wait(.24);
            Check(p.Curl == 1 && p.Roll != 0, "rolling before interruption");
            s.Frame(right: true);
            s.Wait(.17);
            Check(p.Curl == 0 && p.Roll == 0 && p.RightPaw == 1, "upright before interrupted strike");
        }

        static void Loop(Trace s, double radius, int samples, int sign, bool trigger)
        {
            // Use actual integer pointer steps, including rounding noise at high rates.
            double start = .63, x = Math.Round(radius * Math.Cos(start)), y = Math.Round(radius * Math.Sin(start));
            int sounds = 0;
            for (int i = 1; i <= samples; i++)
            {
                double angle = start + sign * i * 2 * Math.PI / samples;
                double nextX = Math.Round(radius * Math.Cos(angle)), nextY = Math.Round(radius * Math.Sin(angle));
                if (s.Frame(nextX - x, nextY - y) == "dizzy") sounds++;
                Check(s.Motion.Pose.Fall == 0, "circles never cause a fall");
                if (!trigger || i < samples * .95) Check(s.Motion.Pose.Dizzy == 0, "no early dizziness");
                x = nextX;
                y = nextY;
            }
            Check(sounds == (trigger ? 1 : 0), "third complete circle");
        }

        static void Circles(int hz)
        {
            foreach (int sign in new int[] { -1, 1 })
            {
                Trace s = new Trace(hz);
                Pose p = s.Motion.Pose;
                int fast = Math.Max(9, (int)(.30 * hz));
                for (int i = 1; i <= 3; ++i) Loop(s, 68, fast, sign, i == 3);
                for (int i = 0; i < hz * 3 / 2; ++i)
                    Check(s.Frame() == null && p.Dizzy > 0 && p.Fall == 0, "dizzy without a stumble");
                s.Wait(.8);
                Check(p.Dizzy == 0 && p.Fall == 0, "recovery from circling");
                for (int i = 1; i <= 3; ++i) Loop(s, 28, hz, sign, i == 3);
                if (sign == 1) s.Frame(left: true);
                else s.Frame(horizontalWheel: -120);
                Check(p.Dizzy == 0, "interrupt dizziness");
            }

            Trace other = new Trace(hz);
            for (int i = 0; i < 4; ++i) Loop(other, 9, hz / 2, 1, false);
            other.Wait(.5);
            for (int i = 0; i < 2; ++i) Loop(other, 50, hz / 2, 1, false);
            for (int i = 0; i < 2; ++i) Loop(other, 50, hz / 2, -1, false);
            other.Wait(.5);
            Loop(other, 50, hz / 2, -1, false);
            other.Options.Circling = false;
            for (int i = 0; i < 4; ++i) Loop(other, 50, hz / 2, -1, false);

            Trace approach = new Trace(hz);
            for (int i = 0; i < 18; ++i) approach.Frame(7);
            for (int i = 1; i <= 3; ++i) Loop(approach, 55, hz, -1, i == 3);

            Trace line = new Trace(hz);
            for (int i = 0; i < 6; ++i)
            {
                int step = i % 2 == 0 ? 1 : -1;
                line.Frame(step * 60, step * 40);
                line.Wait(.05);
            }
            line.Wait(.8);
            Check(line.Motion.Pose.Fall > .99, "diagonal shake still tumbles");
        }

        static void Anticipation(int hz)
        {
            Trace s = new Trace(hz);
            Pose p = s.Motion.Pose;
            s.Options.SleepSeconds = 8;
            double maxLeft = 0, maxRight = 0;
            int purrs = 0;
            for (int i = 1; i <= 9 * hz; ++i)
            {
                string sound = s.Frame();
                if (sound == "purr") purrs++;
                else Check(sound == null, "idle reach is silent");
                Check(p.LeftPaw == 0 && p.RightPaw == 0, "no idle contact");
                Check(p.LiftLeft * p.LiftRight == 0, "one tentative paw");
                maxLeft = Math.Max(maxLeft, p.LiftLeft);
                maxRight = Math.Max(maxRight, p.LiftRight);
                if (p.Time < 1.6 || (p.Time > 2.61 && p.Time < 5) || p.Time > 6.2)
                    Check(p.LiftLeft == 0 && p.LiftRight == 0, "lower between gestures");
                if (p.Time > 1.95 && p.Time < 2.2) Check(p.LiftLeft > .6, "hover before lowering");
                if (p.Time < 8) Check(p.Sleep == 0, "respect idle delay");
            }
            Check(maxLeft > .5 && maxLeft <= .7 && maxRight > .5 && maxRight <= .7,
                  "alternate partial lifts");
            Check(purrs == 1 && p.Sleep > .98, "idle gesture never postpones sleep");
            s.Frame(10);
            s.Wait(2);
            Check(p.LiftLeft > .5, "restart idle timer on movement");
            s.Frame(10);
            Check(p.LiftLeft == 0 && p.LiftRight == 0, "stop idle reach on movement");
            for (int i = 0; i < 3 * hz; ++i)
            {
                s.Frame(busy: true);
                Check(p.LiftLeft == 0 && p.LiftRight == 0, "no idle gesture while busy");
            }
            s.Options.Feint = false;
            for (int i = 0; i < 3 * hz; ++i)
            {
                s.Frame();
                Check(p.LiftLeft == 0 && p.LiftRight == 0, "disable idle paw");
            }
        }

        static void Movement(int hz)
        {
            Trace s = new Trace(hz);
            Pose p = s.Motion.Pose;
            for (double t = 0; t < .2; t += s.Dt) s.Frame(800 * s.Dt);
            Check(p.Face > .92 && p.Walk > .9 && p.Stride != 0, "moving right");
            for (double t = 0; t < .2; t += s.Dt) s.Frame(y: -800 * s.Dt);
            Check(p.LookY < -.9 && Math.Abs(p.Face) < .08, "turning up");

            Check(s.Frame(volume: true) == "meow" && p.Meow > 0, "volume key");
            for (double t = 0; t < 3; t += s.Dt)
                Check(s.Frame(volume: true) == null, "held volume key");
            for (double t = 0; t < .4; t += s.Dt) s.Frame(busy: true);
            Check(p.Busy > .98, "loading");

            for (int axis = 0; axis < 2; axis++)
            {
                int sounds = 0;
                for (int i = 0; i < 6; i++)
                {
                    double delta = i % 2 == 0 ? 75 : -75;
                    if (s.Frame(axis == 0 ? delta : 0, axis == 1 ? delta : 0) == "dizzy") sounds++;
                    s.Wait(.05);
                }
                Check(p.Dizzy > 0 && sounds == 1, "rapid reversals");
                s.Wait(.75);
                Check(p.Fall > .99, "fall over");
                s.Wait(1.25);
                Check(p.Dizzy == 0 && p.Fall == 0, "recover");
            }
            for (int i = 0; i < hz; i++)
            {
                s.Frame(i % 2 == 0 ? 2 : -2);
                Check(p.Dizzy == 0, "ordinary jitter");
            }

            s.Options.SleepSeconds = 3;
            s.Wait(2.5);
            Check(p.Sleep == 0, "respect sleep delay");
            int purrs = 0;
            for (double t = 0; t < 5; t += s.Dt) if (s.Frame() == "purr") purrs++;
            Check(p.Sleep > .99 && purrs == 1, "sleep once");
            for (double t = 0; t < .25; t += s.Dt) s.Frame(1);
            Check(p.Sleep == 0, "wake on motion");

            Options o = s.Options;
            o.Holding = o.RapidTaps = o.Dragging = o.Feint = o.Circling = false;
            o.Sleeping = o.Swat = o.Shaking = o.Rolling = o.Meowing = o.Loading = false;
            for (int i = 0; i < 10; i++)
                Check(s.Frame(i % 2 == 0 ? 80 : -80) == null && p.Dizzy == 0, "disabled shake");
            for (int i = 0; i < 10; i++)
            {
                Check(s.Frame(wheel: 120, busy: true, volume: true) == null &&
                      p.Roll == 0 && p.Curl == 0 && p.Meow == 0 && p.Busy == 0, "disabled effects");
                Check(s.Frame(left: true) == null && p.LeftPaw == 0 && p.LiftLeft == 0, "disabled swat");
            }
            s.Wait(5);
            Check(p.Sleep == 0, "disabled sleep");
        }

        static void Heading(int hz)
        {
            Trace s = new Trace(hz);
            Pose p = s.Motion.Pose;
            Check(p.Heading == 0, "start facing up");
            for (int i = 0; i < 2 * hz; ++i)
                s.Frame(i % 2 == 0 ? 2 : -2, 2 * s.Dt);
            Check(p.Heading == 0, "ignore jitter and drift");

            // Each sample is under one pixel. Net travel still has a direction.
            for (double t = 0; t < .75; t += s.Dt) s.Frame(12 * s.Dt, 12 * s.Dt);
            Check(Math.Abs(p.Heading - .75 * Math.PI) < .001, "slow diagonal");
            s.Wait(.5);
            double start = p.Heading, progress = 0;
            for (double t = 0; t < .55; t += s.Dt)
            {
                s.Frame(-1200 * s.Dt, -1200 * s.Dt);
                double arc = Math.Abs(p.Heading - start);
                Check(arc >= progress - 1e-8 && arc <= Math.PI + 1e-8 &&
                      arc - progress <= 32 * s.Dt, "smooth U-turn without overshoot");
                progress = arc;
            }
            Check(Math.Abs(progress - Math.PI) < .001, "complete fast reversal");

            // Cross the atan2 seam in both directions without taking the long route.
            for (double t = 0; t < .5; t += s.Dt) s.Frame(20 * s.Dt, 500 * s.Dt);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                start = p.Heading;
                for (double t = 0; t < .5; t += s.Dt)
                {
                    s.Frame(sign * 20 * s.Dt, 500 * s.Dt);
                    Check(Math.Abs(p.Heading - start) < .09, "heading seam continuity");
                }
                Check(Math.Abs(p.Heading - start + sign * 2 * Math.Atan(.04)) < .001,
                      "shortest turn across seam");
            }

            start = p.Heading;
            s.Options.SleepSeconds = 3;
            s.Wait(5);
            Check(p.Heading == start && p.Sleep > .99, "retain heading while sleeping");
            s.Frame(28);
            Check(p.Heading < start && p.Heading > start - 1.5, "wake and start turning");
            s.Wait(.5);
            Check(p.Sleep == 0 && Math.Abs(Math.IEEERemainder(p.Heading - Math.PI / 2, 2 * Math.PI)) < .001,
                  "single flick settles facing right");
        }

        static void Settings()
        {
            string path = Path.Combine(Path.GetTempPath(), "mochi-" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                Options o = new Options { Coat = 2, Size = 74, Volume = 80, Pointer = 1,
                    Sounds = true, LeftSide = true, Rolling = false, SleepSeconds = 21 };
                Check(o.Save(path), "first save");
                o.Size = 69;
                Check(o.Save(path), "replace settings");
                Options loaded = Options.Read(path);
                Check(loaded.Coat == 2 && loaded.Size == 69 && loaded.Volume == 80 &&
                      loaded.Pointer == 1 && loaded.Sounds && loaded.LeftSide &&
                      !loaded.Rolling && loaded.SleepSeconds == 21, "settings round trip");
                File.WriteAllLines(path, new string[] { "no key", "Unknown=2", "Coat=-1", "Size=999",
                    "Volume=NaN", "SleepSeconds=0", "Sounds=broken", "Pointer=9", "Swat=false" });
                loaded = Options.Read(path);
                Options defaults = new Options();
                Check(loaded.Coat == 0 && loaded.Size == 110 && loaded.SleepSeconds == 3 &&
                      loaded.Pointer == 2 && loaded.Volume == defaults.Volume &&
                      loaded.Sounds == defaults.Sounds && !loaded.Swat, "malformed settings");
            }
            finally
            {
                File.Delete(path);
                File.Delete(path + ".tmp");
            }
        }

        static void Audio(string name)
        {
            byte[] wav = CatSound.CreateWav(name, 100);
            Check(wav.Length > 44 && wav.Length % 2 == 0 &&
                  Encoding.ASCII.GetString(wav, 0, 4) == "RIFF" &&
                  Encoding.ASCII.GetString(wav, 8, 8) == "WAVEfmt " &&
                  Encoding.ASCII.GetString(wav, 36, 4) == "data" &&
                  BitConverter.ToInt32(wav, 4) == wav.Length - 8 &&
                  BitConverter.ToInt32(wav, 40) == wav.Length - 44, name + " RIFF layout");
            Check(BitConverter.ToInt32(wav, 16) == 16 && BitConverter.ToInt16(wav, 20) == 1 &&
                  BitConverter.ToInt16(wav, 22) == 1 && BitConverter.ToInt32(wav, 24) == 22050 &&
                  BitConverter.ToInt32(wav, 28) == 44100 && BitConverter.ToInt16(wav, 32) == 2 &&
                  BitConverter.ToInt16(wav, 34) == 16, name + " PCM format");
            byte[] muted = CatSound.CreateWav(name, 0);
            Check(muted.Length == wav.Length, name + " muted duration");
            int peak = 0;
            string muteLabel = name + " muted";
            for (int i = 44; i < wav.Length; i += 2)
            {
                peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(wav, i)));
                Check(BitConverter.ToInt16(muted, i) == 0, muteLabel);
            }
            Check(peak > 0 && BitConverter.ToInt16(wav, 44) == 0 &&
                  BitConverter.ToInt16(wav, wav.Length - 2) == 0, name + " signal and fades");
        }

        public static void Run()
        {
            foreach (int hz in new int[] { 30, 60, 100, 144 })
            {
                Movement(hz);
                Heading(hz);
                Gestures(hz);
                Circles(hz);
                Anticipation(hz);
            }
            Settings();
            foreach (string name in new string[] { "meow", "tap", "roll", "dizzy", "purr" })
                Audio(name);
            Console.WriteLine("PASS: motion, holds, drag, four wheel directions and circles at 30/60/100/144 Hz, settings, 5 PCM sounds.");
        }
    }
}
