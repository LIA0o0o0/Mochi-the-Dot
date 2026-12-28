using System;
namespace KittyCursor
{
    internal static class ChaseTests
    {
        static void Check(bool ok,string message) { if(!ok) throw new InvalidOperationException("Chase: "+message); }
        static double Length(double x,double y) { return Math.Sqrt(x*x+y*y); }
        static double Arc(double a) { return Math.IEEERemainder(a,Math.PI*2); }
        sealed class Trace
        {
            readonly Motion motion=new Motion();
            readonly Chase chase=new Chase();
            readonly Options o=new Options {Shaking=false};
            internal readonly double dt;
            internal double x,y,cycles;
            internal Pose P { get {return motion.Pose;} }
            internal double FootX { get {return x+P.GroundX;} }
            internal double FootY { get {return y+P.GroundY;} }
            internal double Range { get {return Length(P.GroundX,P.GroundY/Chase.FloorScale);} }
            internal Trace(int hz) {dt=1.0/hz;Step(0,0);}
            internal void Step(double dx,double dy,bool left=false,bool right=false)
            {
                double old=P.Gait;
                double h=P.Yaw;
                x+=dx; y+=dy;
                motion.Step(dt,dx,dy,left,right,false,0,false,false,o);
                chase.Step(dt,dx,dy,100,P);
                cycles+=Arc(P.Gait-old)/(Math.PI*2);
                Check(P.Run>=0 && P.Run<=1 && P.Sit>=0 && P.Sit<=1,"pose range");
                Check(Math.Abs(Arc(P.Yaw-h))<=29*dt+.0001 || P.Time<=dt,"angular speed");
                Check(!double.IsNaN(Range),"finite position");
            }
            internal void Move(double duration,double vx=0,double vy=0)
            {
                int n=(int)Math.Round(duration/dt);
                for(int i=0;i<n;i++) Step(vx*dt,vy*dt);
            }
        }
        static void Arrival(int hz,double vx,double vy,double yaw)
        {
            var t=new Trace(hz);
            t.Move(1.1,vx,vy);
            Check(Math.Abs(Arc(t.P.Yaw-yaw))<.12,"turn into travel direction "+yaw+" actual "+t.P.Yaw);
            Check(t.P.Run>.35 && t.P.Sit<.05,"stand and run");
            Check(t.Range>63,"lag moving marker");
            double before=t.Range;
            t.Move(.12);
            Check(t.Range<before && t.P.Run>.06,"take final steps");
            t.Move(1.1);
            Check(t.Range>38 && t.Range<60 && t.P.Run<.01 && t.P.Sit>.98,"rest on floor radius "+t.Range);
            Check(Math.Abs(t.P.GroundY)<24,"rest at ground level");
        }
        static void Pivot(int hz)
        {
            var t=new Trace(hz);
            t.Move(.95,440,0); t.Move(1);
            double px=t.FootX,py=t.FootY,angle=t.P.Yaw;
            t.Step(-205,0);
            Check(Length(t.FootX-px,t.FootY-py)<.001,"feet moved with reversing laser");
            t.Move(.065);
            Check(Math.Abs(t.P.Yaw-angle)>.6,"turn in place");
            Check(Length(t.FootX-px,t.FootY-py)<.1,"pivot must not orbit the dot");
            for(int i=0;i<hz;i++)
            {
                t.Step(0,0);
                Check(Math.Abs(t.FootY-py)<1.25,"straight reverse path, no sideways orbit");
                Check(t.FootX>=t.x,"do not overshoot after reversal");
            }
            Check(t.FootX<px-75 && t.P.Sit>.98,"arrive after pivot");
        }
        static void Pace(int hz)
        {
            var slow=new Trace(hz);
            var medium=new Trace(hz);
            var fast=new Trace(hz);
            slow.Move(1.2,70);medium.Move(1.2,310);fast.Move(1.2,910);
            Check(slow.P.Run<medium.P.Run && medium.P.Run<fast.P.Run,"faster mouse increases stride");
            Check(slow.cycles<medium.cycles && medium.cycles<fast.cycles,"faster mouse increases cadence");
            if(hz==60) Console.WriteLine("Stride cycles over 1.2s, slow {0:F2} / medium {1:F2} / fast {2:F2}", slow.cycles,medium.cycles,fast.cycles);
        }
        static void Strike(int hz,bool left)
        {
            var t=new Trace(hz);
            t.Move(.85,680);
            t.Step(0,0,left,!left);
            t.Move(.095);
            Check((left?t.P.LiftLeft:t.P.LiftRight)>.87 && Math.Max(t.P.LeftPaw,t.P.RightPaw)<.1,"lift before hit");
            t.Move(.09);
            Check((left?t.P.LeftPaw:t.P.RightPaw)>.95 && t.Range<60,"caught up for contact: "+t.Range);
            t.Move(1.8);
            Check(t.P.LeftPaw==0 && t.P.RightPaw==0 && Math.Max(t.P.LiftLeft,t.P.LiftRight)>.3,"idle anticipation, no contact");
        }
        static void Grip(int hz,double vx,double vy,bool right)
        {
            var t=new Trace(hz);
            t.Move(.8,vx,vy); t.Move(.85);
            for(int i=0;i<hz;i++) t.Step(0,0,!right,right);
            Check((right?t.P.RightPaw:t.P.LeftPaw)==1 && !t.P.Dragging,"stationary grip");
            for(int leg=0;leg<4;leg++)
            {
                int sign=leg%2==0?1:-1;
                double h=t.P.Yaw;
                for(int i=0;i<hz*.38;i++)
                {
                    t.Step(sign*vx*t.dt,sign*vy*t.dt,!right,right);
                    Check(t.Range<68 && (right?t.P.RightPaw:t.P.LeftPaw)==1,"drag lost target");
                }
                Check(Math.Abs(Arc(h-t.P.Yaw))<.35,"flipped across the object");
                Check(t.P.Dragging && (sign>0?t.P.Push:t.P.Pull)>.93,"wrong drag effort");
            }
            for(int i=0;i<hz*.5;i++) t.Step(0,0,!right,right);
            Check(t.P.Dragging && t.P.Pull+t.P.Push<.01 && (right?t.P.RightPaw:t.P.LeftPaw)==1,"pause during drag");
            t.Move(.5);
            Check(!t.P.Dragging && t.P.Pull+t.P.Push==0 && t.P.LeftPaw+t.P.RightPaw==0,"drag release");
        }
        static void Wheel(int hz,int direction)
        {
            var o=new Options();
            var motion=new Motion();
            var chase=new Chase();
            Pose p=motion.Pose;
            double dt=1.0/hz;
            chase.Step(dt,0,0,100,p);
            double x=p.GroundX,y=p.GroundY;
            int sx=Math.Abs(direction)==2?Math.Sign(direction):0;
            int sy=sx==0?-Math.Sign(direction):0;
            double heading=Math.Atan2(sx,-sy);
            double farthest=0;
            for(int i=0;i<2*hz;i++)
            {
                motion.Step(dt,0,0,false,false,false,i==0?-sy*120:0,false,false,o,i==0?sx*120:0);
                chase.Step(dt,0,0,100,p);
                if(p.Curl>.98 && p.Roll!=0)
                {
                    Check(Math.Abs(Arc(p.Yaw-heading))<.13,"wrong wheel heading");
                    double travel=(p.GroundX-x)*sx+(p.GroundY-y)*sy;
                    Check(travel>=farthest-.05,"wheel moved opposite to input");
                    farthest=Math.Max(farthest,travel);
                }
            }
            Check(farthest>55 && farthest<104,"insufficient or excessive roll travel "+farthest);
            Check(p.Sit>.9 && p.Curl==0 && Length(p.GroundX,p.GroundY/Chase.FloorScale)<59,"return from roll");
        }
        internal static void Run()
        {
            foreach(int hz in new int[] {30,60,100,144})
            {
                Arrival(hz,0,-450,0); Arrival(hz,450,0,Math.PI/2);
                Arrival(hz,0,450,Math.PI); Arrival(hz,-450,0,-Math.PI/2);
                foreach(int dir in new int[]{1,-1,2,-2}) Wheel(hz,dir);
                Grip(hz,360,0,false); Grip(hz,-330,0,true);
                Grip(hz,0,280,false); Grip(hz,0,-300,true);
                Grip(hz,320,160,true); Grip(hz,-320,-160,false);
                Pivot(hz); Pace(hz); Strike(hz,true); Strike(hz,false);
            }
            Console.WriteLine("PASS 4 roll directions, hold, push/pull reversal, fixed-foot pivots, direct pursuit, variable speed, lift/strike/feint at 30/60/100/144 Hz.");
        }
    }
}