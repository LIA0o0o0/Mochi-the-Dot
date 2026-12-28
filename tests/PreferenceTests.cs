using System;
using System.IO;

namespace KittyCursor
{
    internal static class PreferenceTests
    {
        const int Hz=60;
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException("Preferences: "+message);
        }

        sealed class Trial
        {
            internal readonly Motion motion=new Motion(53);
            internal readonly Options o=new Options();
            internal Pose P { get { return motion.Pose; } }
            internal void Step(double x=0,double y=0,bool press=false,int edge=0)
            {
                motion.Step(1.0/Hz,x,y,press,false,false,0,false,false,o,0,edge);
            }
            internal void Frames(int count,double dx=0,bool press=false)
            {
                for(int i=0;i<count;i++) Step(dx,0,press);
            }
        }

        static void Buttons(bool on)
        {
            var t=new Trial();
            t.o.Swat=on;
            t.o.Holding=t.o.Dragging=t.o.RapidTaps=!on;
            t.Step(press:true); t.Frames(11);
            Check((t.P.LeftPaw>.9)==on,"single tap separate from hold");
            t.o.Dragging=t.o.RapidTaps=on;
            t.Frames(30); t.Frames(48,0,true);
            Check((t.P.LeftPaw>.9)==!on && !t.P.Dragging,"stationary hold");
            t.Frames(30);
            t.o.Swat=t.o.Holding=t.o.RapidTaps=!on;
            t.Step(press:true); t.Frames(25,8,true);
            Check(t.P.Dragging==on && (!on || t.P.LeftPaw>.9),"drag separate from tap and hold");
            t.Frames(30);
            t.o.Swat=t.o.Holding=on;
            bool burst=false;
            for(int i=0;i<50;i++) { t.Step(press:i%8==0); burst|=t.P.Flurry>.1; }
            Check(burst==!on,"rapid taps independent of single taps");

            t=new Trial();
            t.o.Swat=!on; t.o.Feint=on; t.o.Sleeping=false;
            t.o.Licking=t.o.Washing=t.o.Scratching=t.o.Stretching=false;
            bool feint=false;
            for(int i=0;i<6*Hz;i++) { t.Step(); feint|=t.P.LiftLeft+t.P.LiftRight>.2; }
            Check(feint==on,"tentative idle reach independent of single taps");

            t=new Trial();
            t.o.Swat=false; t.o.Holding=true;
            t.Frames(10,0,true); t.Step(press:true);
            Check(t.P.LeftPaw>0 && t.P.LeftPaw<1,"soft contact without a swat");
            t.Frames(15,0,true); t.Step();
            Check(t.P.LeftPaw>0 && t.P.LeftPaw<1,"soft release without a swat");
            t.Frames(30);
            Check(t.P.LeftPaw==0,"released the dot");
            t.o.Loading=false;
            for(int i=0;i<90;i++) t.motion.Step(1.0/Hz,0,0,false,false,false,0,false,true,t.o);
            Check(t.P.Busy==0 && t.P.LiftLeft+t.P.LiftRight>.2,"idle feint with busy animation disabled");
        }

        static void Movement(bool on)
        {
            var t=new Trial();
            t.o.Pouncing=false;
            t.o.Stalking=on; t.o.Startling=t.o.EdgeBump=!on;
            t.Frames(50,80.0/Hz);
            Check((t.P.Stalk>.8)==on,"slow prowl");
            t.o.Stalking=!on; t.o.EdgeBump=on;
            t.Step(16,edge:2); t.Frames(9);
            Check((t.P.Recoil>.8)==on,"monitor edge");
            t.o.Startling=on; t.o.EdgeBump=!on;
            t.o.SleepSeconds=3; t.o.IdleSeconds=30;
            t.Frames(4*Hz);
            Check(t.P.Sleep>.9 && t.P.Groom==0,"long idle interval never delays sleep");
            t.Step(22); t.Frames(6);
            Check((t.P.Startle>.8)==on && (t.P.Alert>.8)==on,"wake reaction");

            t=new Trial();
            t.o.Shaking=on; t.o.Circling=!on;
            for(int i=0;i<6;i++) t.Step(i%2==0?65:-65);
            t.Frames(50);
            Check((t.P.Fall>.9)==on,"linear shake");
            t.Frames(90);
            double a=0;
            for(int i=1;i<=120;i++)
            {
                double b=i*Math.PI/20;
                t.Step(55*(Math.Cos(b)-Math.Cos(a)),55*(Math.Sin(b)-Math.Sin(a)));
                a=b;
            }
            Check((t.P.Dizzy>0)==!on && t.P.Fall==0,"circles independent of straight shaking");
        }

        static bool Leap(int sensitivity,double speed,bool enabled=true)
        {
            var t=new Trial();
            t.o.PounceSensitivity=sensitivity; t.o.Pouncing=enabled; t.o.Stalking=false;
            t.Frames(10,speed/Hz); t.Frames(14);
            return t.P.Leap>.45;
        }

        // Each bit corresponds to one of the four Pose.Groom values.
        static int Idle(int mask,int seconds)
        {
            var t=new Trial();
            t.o.Sleeping=t.o.Feint=false; t.o.IdleSeconds=seconds;
            t.o.Licking=(mask&1)!=0; t.o.Washing=(mask&2)!=0;
            t.o.Scratching=(mask&4)!=0; t.o.Stretching=(mask&8)!=0;
            int seen=0, count=0, last=0, ended=0, active=0;
            for(int frame=1;frame<=36*Hz;frame++)
            {
                t.Step();
                int kind=t.P.Groom;
                if(kind!=0 && active==0)
                {
                    Check((mask&(1<<(kind-1)))!=0,"disabled grooming action selected");
                    Check(kind!=last || (mask&(mask-1))==0,"consecutive grooming repeat");
                    Check(Math.Abs(frame-ended-seconds*Hz)<=3,"first idle delay or inter-action gap");
                    seen|=1<<(kind-1); count++; last=kind;
                }
                if(active!=0 && kind==0) ended=frame;
                active=kind;
            }
            Check(seen==mask && (mask==0 ? count==0 : count>=2),"grooming selection coverage");
            return count;
        }

        static void Persistence()
        {
            string path=Path.Combine(Path.GetTempPath(),"mochi-prefs-"+Guid.NewGuid().ToString("N")+".ini");
            try
            {
                File.WriteAllLines(path,new[]{"Size=68","Swat=False","Shaking=False"});
                Options o=Options.Read(path);
                Check(o.Pet==0 && o.Simple && o.Use3D && o.Size==68 && o.PounceSensitivity==50 && o.IdleSeconds==3,"legacy defaults");
                Check(!o.Feint && !o.Holding && !o.RapidTaps && !o.Dragging && !o.Circling,"legacy groups");
                File.AppendAllLines(path,new[]{"Holding=True","Circling=True","IdleSeconds=80","PounceSensitivity=-2"});
                o=Options.Read(path);
                Check(o.Holding && o.Circling && !o.Dragging && !o.Swat && !o.Shaking,"explicit overrides");
                Check(o.IdleSeconds==30 && o.PounceSensitivity==1,"range limits");
                o.IdleSeconds=7; o.PounceSensitivity=84; o.Feint=o.RapidTaps=o.Dragging=true;
                o.Licking=o.Washing=o.Scratching=o.Stretching=false;
                o.Pouncing=o.Stalking=o.Startling=o.EdgeBump=false;
                o.Pet=2; o.Simple=false; o.Coat=4;
                Check(o.Save(path),"save");
                o=Options.Read(path);
                Check(o.Pet==2 && o.Use3D && !o.Simple && o.Coat==4,"persist pet independently of cat");
                o.Pet=0;
                Check(!o.Use3D && o.Coat==4,"classic calico retained");
                o.Pet=Options.Pets.Length; o.Normalize();
                Check(o.Pet==0,"unknown pet fallback");
                Check(o.IdleSeconds==7 && o.PounceSensitivity==84 && o.Circling && !o.Shaking &&
                      o.RapidTaps && o.Feint && o.Holding && o.Dragging && !o.Swat &&
                      !o.Licking && !o.Washing && !o.Scratching && !o.Stretching &&
                      !o.Pouncing && !o.Stalking && !o.Startling && !o.EdgeBump,"independent settings round trip");
            }
            finally { File.Delete(path); File.Delete(path+".tmp"); }
        }

        internal static void Run()
        {
            Buttons(false); Buttons(true); Movement(false); Movement(true);
            Check(!Leap(100,2400,false) && !Leap(1,1500) && Leap(1,2400),"pounce off and low sensitivity");
            Check(!Leap(50,900) && Leap(50,1050) && Leap(100,650),"pounce threshold and sensitivity");
            for(int mask=0;mask<16;mask++) Idle(mask,3);
            Check(Idle(1,1)>Idle(1,7),"changing idle frequency changes action count");
            Persistence();
            var calls=new System.Collections.Generic.HashSet<int>();
            for(int i=0;i<Options.Pets.Length;i++)
            {
                byte[] wav=CatSound.CreateWav("meow",40,i);
                Check(wav.Length>44 && calls.Add(wav.Length),"unique voice "+i);
                byte[] sleep=CatSound.CreateWav("purr",40,i);
                Check(sleep.Length>44,"sleep sound "+i);
            }
            Console.WriteLine("PASS independent interactions, pounce thresholds, all 16 idle subsets, timing and migration.");
        }
    }
}
