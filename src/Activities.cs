using System;

namespace KittyCursor
{
    internal sealed partial class Motion
    {
        readonly Random random;
        readonly int[] choices={1,2,3,4};
        int choice, choiceCount, lastGroom, lastMask;
        double restFrom, groomStart, groomDuration;
        bool grooming;

        internal Motion() : this(Guid.NewGuid().GetHashCode()) {}
        internal Motion(int seed) { random=new Random(seed); }

        // Shuffle only enabled gestures. Keep the previous choice across
        // naps and changes so a new bag won't start by repeating it.
        int NextGesture(int mask)
        {
            if(choice>=choiceCount)
            {
                choice=choiceCount=0;
                for(int kind=1;kind<=4;kind++)
                    if((mask & (1<<(kind-1)))!=0) choices[choiceCount++]=kind;
                for(int i=choiceCount-1;i>0;i--)
                {
                    int j=random.Next(i+1), a=choices[i];
                    choices[i]=choices[j]; choices[j]=a;
                }
                if(choiceCount>1 && choices[0]==lastGroom)
                {
                    int swap=random.Next(1,choiceCount);
                    choices[0]=choices[swap]; choices[swap]=lastGroom;
                }
            }
            lastGroom=choices[choice++];
            return lastGroom;
        }
        void Rest(double dt,bool interrupt,Options options)
        {
            int mask=options.GroomMask;
            if(mask!=lastMask)
            {
                choice=choiceCount=0;
                lastMask=mask;
                if(pose.Groom>0 && (mask & (1<<(pose.Groom-1)))==0)
                {
                    pose.Groom=0; pose.GroomWeight=0;
                    grooming=false; restFrom=idle;
                }
            }
            if(interrupt || idle<=0 || sleeping || mask==0)
            {
                restFrom=0; grooming=false;
                pose.GroomWeight=Ease(pose.GroomWeight,0,interrupt?70:38,dt);
                if(pose.GroomWeight<.012) {pose.GroomWeight=0; pose.Groom=0;}
                return;
            }
            if(!grooming && pose.GroomWeight>0)
            {
                pose.GroomWeight=Ease(pose.GroomWeight,0,38,dt);
                if(pose.GroomWeight<.012) {pose.GroomWeight=0; pose.Groom=0;}
                return;
            }
            double until=options.Sleeping ? options.SleepSeconds : double.MaxValue;
            if(!grooming && idle-restFrom+1e-8>=options.IdleSeconds && until-idle>=2.17)
            {
                groomDuration=Math.Min(2.27+.19*random.NextDouble(),until-idle-.10);
                grooming=true;
                groomStart=pose.Time;
                pose.Groom=NextGesture(mask);
                pose.GroomSide=Math.Sin(pose.Yaw)<0?-1:1;
            }
            if(!grooming) {pose.Groom=0; pose.GroomWeight=0; return;}
            double age=pose.Time-groomStart;
            pose.GroomT=Math.Min(1,age/groomDuration);
            double fade=Smooth(age/.32)*Smooth((groomDuration-age)/.32);
            pose.GroomWeight=fade;
            pose.LiftLeft=pose.LiftRight=0;
            double t=pose.GroomT;
            double close=pose.Groom==1?.50+.5*Math.Cos((t-.23)*Tau/.22) :
                         pose.Groom==2?Smooth((t-.28)/.13) : pose.Groom==3?.92:1;
            pose.Blink=Math.Max(pose.Blink,fade*(.28+.72*close));
            if(age>=groomDuration) {grooming=false; pose.Groom=0; restFrom=idle;}
        }

        // Treat two clicks as two individual swats. A continued burst plays
        // alternating fast strikes without letting stale events accumulate.
        double lastTap=Never, burstStart=Never, burstEnd=Never, lastBeat=Never;
        bool rapidHold, firstLeft;
        int tapCount;
        bool RapidInput(double now,bool tapped,bool pressed,bool cancel)
        {
            if(cancel)
            {
                tapCount=0; lastTap=burstEnd=Never; rapidHold=false;
            }
            if(!pressed) rapidHold=false;
            if(!cancel && tapped)
            {
                tapCount=now-lastTap<.245?tapCount+1:1;
                lastTap=now;
                if(tapCount>=3)
                {
                    if(now>=burstEnd)
                    {
                        burstStart=now;
                        lastBeat=Never;
                        firstLeft=pose.LeftPaw<=pose.RightPaw;
                    }
                    burstEnd=now+.265;
                }
            }
            if(now<burstEnd && pressed && now-lastTap>.145)
            {
                rapidHold=true;
                burstEnd=Never; tapCount=0;
            }
            bool active=now<burstEnd;
            if(!active) pose.Flurry=0;
            return active;
        }
        void Alternate(double now)
        {
            const double step=.124;
            double age=now-burstStart, fade=Smooth((burstEnd-now)/.064);
            pose.Flurry=fade;
            int beat=(int)Math.Floor((age-.068)/step);
            if(beat>=0 && beat!=lastBeat && fade>.45) { Sound="tap"; lastBeat=beat; }
            for(int i=0;i<2;i++)
            {
                double a=(age-step*i)%(step*2);
                if(a<0) a+=step*2;
                double lift=Smooth(a/.032)*(1-Smooth((a-.038)/.034))*fade;
                double hit=Smooth((a-.038)/.030)*(1-Smooth((a-.110)/.081))*fade;
                if(age<i*step) lift=hit=0;
                if((i==0)==firstLeft) { pose.LiftLeft=lift; pose.LeftPaw=hit; }
                else { pose.LiftRight=lift; pose.RightPaw=hit; }
            }
        }

        double waking=Never, wokeAt=Never, leapAt=Never, readyAt;
        double slowTime, noMove, sideGaze, dashX, dashY;
        double lastImpact=Never, edgeTime=Never, lastSpeed, prevSleep;
        bool armed=true, edgeReady=true;

        void Activities(double dt,double dx,double dy,double distance,bool interrupt,int boundary,Options options)
        {
            double now=pose.Time, speed=distance/Math.Max(dt,.001);
            Rest(dt,interrupt,options);
            noMove=distance>.01?0:noMove+dt;
            if(!options.Startling || !options.Sleeping) waking=wokeAt=Never;
            else if(prevSleep>.55 && distance>0) wokeAt=now;
            if(!options.Pouncing) {leapAt=Never; dashX=dashY=0; armed=true;}
            if(!options.EdgeBump) {edgeTime=Never; edgeReady=true;}
            if(!options.Stalking) {slowTime=sideGaze=pose.Stalk=0;}
            prevSleep=pose.Sleep;
            if(!interrupt && now-wokeAt<.105 && speed>370 && now-waking>.6)
            {
                waking=now; readyAt=now+.75;
            }
            if(interrupt || sleeping || grooming)
            {
                waking=wokeAt=leapAt=edgeTime=Never;
                slowTime=dashX=dashY=lastSpeed=0;
                armed=true;
            }
            else
            {
                if(noMove>.15 || speed<200 && distance>0) armed=true;
                double threshold=options.PounceSpeed;
                if(options.Pouncing && speed>threshold)
                {
                    dashX+=dx; dashY+=dy;
                    if(armed && now>=readyAt && dashX*dashX+dashY*dashY>=48*48*(threshold/970) && now-waking>.63)
                    {
                        leapAt=now; readyAt=now+1.02; armed=false;
                    }
                }
                else if(distance>0 || noMove>.035)
                    dashX=dashY=0;
                if(options.Stalking && speed>0 && speed<248 && Math.Abs(dx)>1.3*Math.Abs(dy))
                {
                    slowTime=Math.Min(.45,slowTime+Math.Min(.048,Math.Max(dt,distance/145)));
                    sideGaze=Ease(sideGaze,Math.Sign(dx),9,dt);
                }
                else if(speed>285 || noMove>.085 || Math.Abs(dy)>Math.Abs(dx))
                    slowTime=Math.Max(0,slowTime-dt*3);

                // An actual arrival, not resting on a border, starts a head
                // shake. A negative code is the hysteresis strip just inside.
                if(boundary==0) edgeReady=true;
                bool incoming=boundary==1?dx<0:boundary==2?dx>0:boundary==3?dy<0:boundary==4 && dy>0;
                if(options.EdgeBump && incoming)
                {
                    if(edgeReady && Math.Max(lastSpeed,speed)>210 && now-lastImpact>.85)
                    {
                        lastImpact=now; edgeTime=now+.055;
                        pose.EdgeX=boundary==1?1:boundary==2?-1:0;
                        pose.EdgeY=boundary==3?1:boundary==4?-1:0;
                        leapAt=Never; readyAt=now+.60;
                    }
                    edgeReady=false;
                }
                lastSpeed=Math.Max(speed,lastSpeed*Math.Exp(-dt*20));
            }
            double start=now-waking;
            pose.Startle=Smooth((start+.025)/.09)*(1-Smooth((start-.12)/.11));
            pose.Alert=Smooth((start+.02)/.075)*(1-Smooth((start-.24)/.24));
            double a=now-leapAt;
            pose.Crouch=Smooth((a+.025)/.075)*(1-Smooth((a-.18)/.063));
            pose.Wiggle=pose.Crouch*Math.Sin(a*Tau*9.6);
            double air=Math.Max(0,Math.Min(1,(a-.208)/.244));
            pose.Flight=air;
            pose.Leap=4*air*(1-air);
            pose.Land=Smooth((a-.398)/.066)*(1-Smooth((a-.48)/.16));
            double e=now-edgeTime;
            pose.Recoil=Smooth(e/.075)*(1-Smooth((e-.11)/.22));
            pose.ShakeHead=Math.Sin((e-.075)*Tau*5.5)*Smooth((e-.075)/.055)*(1-Smooth((e-.24)/.24));
            if(e>=0 && e<.12) pose.Blink=Math.Max(pose.Blink,pose.Recoil);
            double prowl=(!interrupt && !sleeping && a>.68 && e>.5 && start>.5)?Smooth((slowTime-.09)/.2):0;
            pose.Stalk=Ease(pose.Stalk,prowl,prowl>0?9:24,dt);
            pose.HeadTilt=pose.Stalk*sideGaze;
        }
    }
}