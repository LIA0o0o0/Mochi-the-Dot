using System;
using System.Drawing;

namespace KittyCursor
{
    internal static class InstinctTests
    {
        static void Check(bool ok,string tag) { if(!ok) throw new Exception("Gesture: "+tag); }
        sealed class Play
        {
            internal Motion m;
            internal Options options=new Options { SleepSeconds=51 };
            internal Chase chase=new Chase();
            internal double dt;
            internal Play(int hz,int seed=602) { m=new Motion(seed); dt=1.0/hz; }
            internal Pose p { get{return m.Pose;} }
            internal void Step(double x=0,double y=0,bool press=false,int edge=0,int scroll=0)
            {
                m.Step(dt,x,y,press,false,false,scroll,false,false,options,0,edge);
                chase.Step(dt,x,y,48,p);
            }
            internal void Wait(double seconds)
            {
                for(int i=0;i<Math.Round(seconds/dt);i++) Step();
            }
        }
        static string Bag(int hz,int seed)
        {
            var t=new Play(hz,seed);
            t.options.Sleeping=false;
            string history="";
            int bits=0;
            bool active=false;
            for(int i=0;i<hz*100 && history.Length<12;i++)
            {
                t.Step();
                if(t.p.GroomWeight>.8 && !active)
                {
                    int kind=t.p.Groom;
                    Check(kind>0 && kind<=4,"unknown routine");
                    Check((bits & (1<<kind))==0, "duplicate inside a bag");
                    Check(!history.EndsWith(kind.ToString()),"repeated across bags");
                    bits|=1<<kind;
                    history+=kind.ToString();
                    if(history.Length%4==0) bits=0;
                    active=true;
                }
                if(t.p.Groom==0) active=false;
                Check(t.p.LeftPaw+t.p.RightPaw==0 && t.m.Sound==null,"silent idle, no clicks");
            }
            Check(history.Length==12,"all gestures played");
            return history;
        }
        static void Idle(int hz)
        {
            var t=new Play(hz);
            t.Wait(3.65);
            Check(t.p.GroomWeight>.9,"idle gesture");
            t.Step(0,0,true);
            t.Wait(.14);
            Check(t.p.GroomWeight<.01 && t.p.Groom==0,"click interrupts idle");
            t.options.SleepSeconds=6;
            t.Wait(6.7);
            Check(t.p.Groom==0 && t.p.Sleep>.9,"honour sleep deadline");
            t.Step(1500*t.dt);
            t.Wait(.096);
            Check(t.p.Startle>.85 && t.p.Alert>.85 && t.p.Sleep<.1,"perk up on wake");
            t.Wait(.45);
            Check(t.p.Alert==0 && t.p.Leap==0,"wake finishes before chasing");
        }
        static void Flurry(int hz)
        {
            var t=new Play(hz);
            int spacing=(int)Math.Round(hz*.13), prev=0, sides=0;
            for(int i=0;i<8*spacing;i++)
            {
                t.Step(0,0,i%spacing==0);
                if(i<2*spacing) Check(t.p.Flurry==0,"a double click stays a double click");
                if(t.p.Flurry>0 && t.m.Sound=="tap")
                {
                    int side=t.p.LeftPaw>t.p.RightPaw?1:-1;
                    Check(side!=prev,"rapid swats alternate");
                    Check(Math.Max(t.p.LeftPaw,t.p.RightPaw)>.9,"hit at sound");
                    sides++;prev=side;
                }
            }
            Check(sides>=4,"repeated paw beats");
            t.Step(0,0,true);
            t.Step(13,0,true);
            Check(t.p.Flurry==0 && t.p.Dragging && t.p.LeftPaw==1 && t.p.RightPaw==0,"drag wins over tapping");
            t.Wait(.65);
            Check(t.p.LeftPaw+t.p.RightPaw+t.p.Flurry==0,"no queued swats");
        }
        static void Hunting(int hz)
        {
            var t=new Play(hz);
            for(int i=0;i<hz*.75;i++) t.Step(80*t.dt);
            Check(t.p.Stalk>.88 && t.p.HeadTilt>.8,"slow stalking");
            for(int i=0;i<hz*.55;i++) t.Step(-80*t.dt);
            Check(t.p.HeadTilt<-.8,"tilt follows reversal");
            double wiggleL=0,wiggleR=0, air=0,land=0;
            for(int i=0;i<hz*.90;i++)
            {
                t.Step(i<hz*.16?1450*t.dt:0);
                wiggleL=Math.Min(wiggleL,t.p.Wiggle); wiggleR=Math.Max(wiggleR,t.p.Wiggle);
                if(t.p.Leap>.3) Check(wiggleR>.3 && wiggleL<-.3, "wiggle before flight");
                if(t.p.Land>.1) Check(air>.94,"flight before landing");
                air=Math.Max(air,t.p.Leap);land=Math.Max(land,t.p.Land);
            }
            Check(air>.94 && land>.96 && t.p.Leap+t.p.Land==0,"full pounce");
            var boundary=new Placement();
            boundary.Reset(new Rectangle(-900,-150,900,600),false);
            Point[] points={new Point(-900,0),new Point(-1,0),new Point(-400,-150),new Point(-400,449)};
            for(int i=0;i<4;i++)
            {
                t.Wait(.60);
                int edge=boundary.Edge(points[i],1.25);
                Check(edge==i+1,"monitor edge");
                t.Step(i<2?(i==0?-24:24):0, i<2?0:(i==2?-24:24),false,edge);
                double peak=0,shake=0;
                for(int j=0;j<hz*1.15;j++)
                {
                    t.Step(0,0,false,edge);
                    peak=Math.Max(peak,t.p.Recoil);
                    shake=Math.Max(shake,Math.Abs(t.p.ShakeHead));
                }
                Check(peak>.95 && shake>.74, "edge recoil and head shake");
                t.Step(0,36,false,edge);
                t.Wait(.17); Check(t.p.Recoil==0,"no repeat on border");
            }
            t.Step(0,0,true);
            t.Step(100,0,true,2);
            t.Wait(.16);
            Check(t.p.Recoil+t.p.Crouch+t.p.Leap==0,"no collision or pounce interrupting a drag");
        }
        internal static void Run()
        {
            foreach(int hz in new int[]{30,60,100,144})
            {
                string one=Bag(hz,17),two=Bag(hz,89);
                Check(one!=two,"different seeds");
                if(hz==60) Console.WriteLine("Random sequences {0} / {1}",one,two);
                Idle(hz); Flurry(hz); Hunting(hz);
            }
            Console.WriteLine("PASS shuffled idle gestures, interruption, wake, alternating paws, prowl, pounce and 4 monitor edges.");
        }
    }
}