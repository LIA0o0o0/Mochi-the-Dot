using System;
using System.IO;
using System.Media;
using System.Threading;

namespace KittyCursor
{
    // One voice at a time. Generating a sound or opening a device must not stall the cursor.
    internal sealed class CatSound : IDisposable
    {
        private const int Rate = 22050;
        private const double Tau = Math.PI * 2;
        private readonly object gate = new object();
#if LINUX
        private readonly LinuxAudio audio = new LinuxAudio();
#else
        private SoundPlayer player;
#endif
        private int version, lastTick, cooldown;
        private string lastName;
        private bool disposed;

        // Only the call and sleep sounds depend on the animal. Resolve the
        // voice before queuing so switching pets also changes the cooldown key.
        private static string Voice(string name, int pet)
        {
            if (pet < 1 || pet > 3) return name;
            if (name == "purr") return "breath";
            if (name != "meow") return name;
            return pet == 1 ? "woof" : pet == 2 ? "snuffle" : "chirp";
        }

        public void Play(string name, int volume, int pet)
        {
            Play(Voice(name, pet), volume);
        }

        public void Play(string name, int volume)
        {
            if (volume <= 0) { Stop(); return; }
            int request;
            lock (gate)
            {
                if (disposed || Duration(name) == 0) return;
                int now = Environment.TickCount;
                // A burst of wheel ticks or key repeats should produce a single gesture.
                bool sleeping = lastName == "purr" || lastName == "breath";
                if (unchecked((uint)(now - lastTick)) < cooldown &&
                    (name == lastName || (!sleeping && (name == "tap" || name == "roll")))) return;
                lastName = name;
                lastTick = now;
                cooldown = name == "tap" ? 110 : Duration(name);
                request = ++version;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] sound = CreateWav(name, volume);
                lock (gate)
                {
                    if (disposed || version != request) return;
#if LINUX
                    audio.Play(sound);
#else
                    try
                    {
                        if (player == null) player = new SoundPlayer();
                        else player.Stop();
                        player.Stream = new MemoryStream(sound, false);
                        player.Play();
                    }
                    // Sound is optional, including on desktops without an audio endpoint.
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (TimeoutException) { }
#endif
                }
            });
        }

        public void Stop()
        {
            lock (gate)
            {
                ++version;
                cooldown = 0;
#if LINUX
                audio.Stop();
#else
                if (player != null)
                {
                    player.Stop();
                    player.Dispose();
                    player = null;
                }
#endif
            }
        }

        public void Dispose()
        {
            lock (gate) disposed = true;
            Stop();
        }

        private static int Duration(string name)
        {
            switch (name)
            {
                case "meow": return 615;
                case "woof": return 320;
                case "snuffle": return 360;
                case "chirp": return 295;
                case "breath": return 920;
                case "tap": return 65;
                case "roll": return 245;
                case "dizzy": return 375;
                case "purr": return 1050;
                default: return 0;
            }
        }

        private static double Smooth(double x)
        {
            return x <= 0 ? 0 : x >= 1 ? 1 : x * x * (3 - 2 * x);
        }

        private static double Resonance(double hz, double center, double width)
        {
            double d = (hz - center) / width;
            return 1 / (1 + d * d);
        }

        // A kitten's short call. The jaw opens, then the mouth rounds off.
        // Moving resonances colour the harmonics of one continuous vocal pulse.
        private static double Meow(double t, double breath, ref double phase)
        {
            double open = Smooth((t - .045) / .13);
            double round = Smooth((t - .20) / .29);
            double pitch = 492 + 255 * Smooth(t / .15) - 298 * Smooth((t - .16) / .37)
                         - 80 * Smooth((t - .48) / .135) + 6 * Math.Sin(96 * t) + 3 * Math.Sin(159 * t);
            phase += pitch * Tau / Rate;
            double f1 = 550 + 640 * open - 675 * round;
            double f2 = 2330 + 380 * open - 1510 * round;
            double s = Math.Sin(phase), twiceCos = 2 * Math.Cos(phase);
            double previous = 0, voice = 0;
            for (int h = 1; h <= 8; ++h)
            {
                double hz = h * pitch;
                double gain = (h == 1 ? .46 : 0) + (.65 * Resonance(hz, f1, 355)
                    + .66 * Resonance(hz, f2, 425) + .28 * Resonance(hz, 3580, 490)) / h;
                voice += gain * s;
                double next = twiceCos * s - previous;
                previous = s;
                s = next;
            }
            double envelope = Smooth(t / .052) * (1 - Smooth((t - .35) / .265));
            return .36 * envelope * (.58 + .42 * open) * (voice + .047 * breath);
        }

        private static double Puff(double t, double attack, double duration)
        {
            return Smooth(t / attack) * (1 - Smooth((t - attack) / (duration - attack)));
        }

        internal static byte[] CreateWav(string name, int volume, int pet)
        {
            return CreateWav(Voice(name, pet), volume);
        }

        internal static byte[] CreateWav(string name, int volume)
        {
            int count = Rate * Duration(name) / 1000;
            if (count == 0) throw new ArgumentException("Unknown sound", "name");
            double level = Math.Max(0, Math.Min(100, volume)) / 100.0;
            var noise = new Random(527);
            double phase = 0, air = 0, low = 0;
            using (var stream = new MemoryStream(44 + 2 * count))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(0x46464952); // RIFF
                writer.Write(36 + 2 * count);
                writer.Write(0x45564157); // WAVE
                writer.Write(0x20746D66); // fmt
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(Rate);
                writer.Write(Rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(0x61746164); // data
                writer.Write(2 * count);

                for (int i = 0; i < count; ++i)
                {
                    double t = i / (double)Rate;
                    air += .56 * (noise.NextDouble() * 2 - 1 - air);
                    low += .11 * (air - low);
                    double sample;
                    switch (name)
                    {
                        case "meow":
                            sample = Meow(t, air, ref phase);
                            break;
                        case "woof":
                            // Shiba: a rounded voiced onset and a breathy, falling tail.
                            phase += Tau / Rate * (225 + 155 * Smooth(t / .05)
                                - 205 * Smooth((t - .047) / .21) + 35 * low);
                            sample = Puff(t, .034, .32) * (.18 * Math.Sin(phase)
                                + .105 * Math.Sin(2 * phase) + .06 * Math.Sin(3 * phase)
                                + .04 * Math.Sin(.5 * phase) + .26 * low + .04 * air);
                            break;
                        case "snuffle":
                            // A rabbit's two short nasal breaths are mostly filtered air.
                            sample = (Puff(t, .052, .14) + .82 * Puff(t - .16, .07, .20))
                                * (.39 * low + .061 * air);
                            break;
                        case "chirp":
                            // Red panda: one short, lightly fluttering squeak.
                            phase += Tau / Rate * (840 + 460 * Smooth(t / .083)
                                - 565 * Smooth((t - .12) / .16) + 27 * Math.Sin(135 * t) + 20 * low);
                            sample = Puff(t, .065, .295) * (.86 + .14 * Math.Sin(115 * t))
                                * (.119 * Math.Sin(phase) + .024 * Math.Sin(2 * phase) + .09 * low);
                            break;
                        case "breath":
                            sample = (.77 * Puff(t, .18, .39) + Puff(t - .40, .16, .52))
                                * (.28 * low + .012 * air);
                            break;
                        case "tap":
                            sample = .33 * Math.Exp(-74 * t) *
                                (Math.Sin(Tau * t * (355 - 2050 * t)) + .65 * air);
                            break;
                        case "roll":
                            double bump = .55 + .45 * Math.Cos(Tau * t * (18 - 14 * t));
                            sample = bump * (.62 * low + .09 * air) * Math.Exp(-4 * t);
                            break;
                        case "dizzy":
                            phase += Tau / Rate * (360 + 590 * Math.Sin(t * 9) + 80 * Math.Sin(t * 44));
                            sample = (.13 * Math.Sin(phase) + .26 * low) * Math.Sin(Math.PI * t / .375);
                            break;
                        default: // purr
                            phase += Tau / Rate * (26 + 1.6 * Math.Sin(7 * t));
                            double pulse = .5 + .5 * Math.Sin(phase);
                            sample = (.18 + pulse * pulse) * (.52 * low + .068 * Math.Sin(phase * 5))
                                * Smooth(t / .12) * (1 - Smooth((t - .75) / .30));
                            break;
                    }
                    double fade = Smooth(i / 45.0) * Smooth((count - i - 1) / 265.0);
                    writer.Write((short)(32767 * level * fade * Math.Max(-1, Math.Min(1, sample))));
                }
                return stream.ToArray();
            }
        }
    }
}
