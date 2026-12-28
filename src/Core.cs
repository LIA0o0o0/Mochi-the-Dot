using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace KittyCursor
{
    internal sealed class Options
    {
        // Keep the numeric IDs stable across upgrades. Coat and Simple always
        // describe the cat, even while another companion is selected.
        public static readonly string[] Pets = { "糯米貓", "柴犬", "白兔", "小熊貓" };
        public int Pet = 0;
        public bool Use3D { get { return Pet != 0 || Simple; } }
        public static readonly string[] Coats = { "黑芝麻", "橘子", "牛奶", "灰灰", "三花", "暹羅" };
        public int Coat = 0, Size = 50, Pointer = 1, Volume = 28, SleepSeconds = 8;
        public int PounceSensitivity = 50, IdleSeconds = 3;
        public bool Pouncing = true, Stalking = true, RapidTaps = true, Startling = true, EdgeBump = true,
            Licking = true, Washing = true, Scratching = true, Stretching = true,
            Feint = true, Dragging = true, Circling = true, Holding = true;
        public bool Simple = true, Outline = true, Sounds = false, Swat = true, Rolling = true,
            Shaking = true, Sleeping = true, Meowing = true, Loading = true,
            LeftSide = false, HideFromCapture = true;

        internal int GroomMask
        {
            get { return (Licking ? 1 : 0) | (Washing ? 2 : 0) | (Scratching ? 4 : 0) | (Stretching ? 8 : 0); }
        }
        internal double PounceSpeed
        {
            get { return 970 * Math.Pow(2, (50 - PounceSensitivity) / 50.0); }
        }
        public void Normalize()
        {
            if (Pet < 0 || Pet >= Pets.Length) Pet = 0;
            Coat = Math.Max(0, Math.Min(Coats.Length - 1, Coat));
            Size = Math.Max(28, Math.Min(110, Size));
            Pointer = Math.Max(0, Math.Min(2, Pointer));
            Volume = Math.Max(0, Math.Min(100, Volume));
            PounceSensitivity = Math.Max(1, Math.Min(100, PounceSensitivity));
            IdleSeconds = Math.Max(1, Math.Min(30, IdleSeconds));
            SleepSeconds = Math.Max(3, Math.Min(120, SleepSeconds));
        }

        static readonly FieldInfo[] Fields = typeof(Options).GetFields(BindingFlags.Public | BindingFlags.Instance);
        public static string FileName
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                      "MochiCursor", "preferences.ini"); }
        }
        public static Options Read(string path)
        {
            Options o = new Options();
            try
            {
                if (File.Exists(path))
                {
                    var saved = new System.Collections.Generic.HashSet<string>();
                    foreach (string line in File.ReadAllLines(path))
                    {
                        string[] pair = line.Split('=');
                        if (pair.Length != 2) continue;
                        foreach (FieldInfo f in Fields)
                        {
                            if (f.Name != pair[0]) continue;
                            int n;
                            bool b;
                            if (f.FieldType == typeof(int) && int.TryParse(pair[1], out n)) f.SetValue(o, n);
                            else if (f.FieldType == typeof(bool) && bool.TryParse(pair[1], out b))
                            {
                                f.SetValue(o, b);
                                saved.Add(f.Name);
                            }
                        }
                    }
                    // Older versions had one switch for each group. Only
                    // inherit that value when the individual key is missing.
                    if (!saved.Contains("RapidTaps")) o.RapidTaps = o.Swat;
                    if (!saved.Contains("Holding")) o.Holding = o.Swat;
                    if (!saved.Contains("Dragging")) o.Dragging = o.Swat;
                    if (!saved.Contains("Feint")) o.Feint = o.Swat;
                    if (!saved.Contains("Circling")) o.Circling = o.Shaking;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            o.Normalize();
            return o;
        }
        public bool Save(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                StringBuilder b = new StringBuilder();
                foreach (FieldInfo f in Fields) b.AppendLine(f.Name + "=" + f.GetValue(this));
                string temp = path + ".tmp";
                File.WriteAllText(temp, b.ToString(), Encoding.UTF8);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    internal sealed class Pose
    {
        public int RollDirection, Groom;
        public double GroomSide, GroomT, GroomWeight, Stalk, HeadTilt, Crouch, Wiggle, Leap, Flight, Land, Alert, Startle, Flurry;
        public double Recoil, ShakeHead, EdgeX, EdgeY;
        public bool Dragging;
        public double RollX, RollY, Push, Pull, HighGrip;
        public double LiftLeft, LiftRight, Curl;
        public double GroundX, GroundY, Yaw, Run, Gait, Sit;
        public double Heading, Time, Walk, Stride, Face, LookY, LeftPaw, RightPaw, Drag, Dizzy, Fall,
                      Meow, Sleep, Busy, Blink, Roll;
    }
}