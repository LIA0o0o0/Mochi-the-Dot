using System;

namespace KittyCursor
{
    // Positions are measured at the feet, not at the centre of the sprite.
    // beamX/beamY is the vector from those feet to the native cursor.
    internal sealed class Chase
    {
        const double Tau=2*Math.PI;
        internal const double FloorScale=.38;
        const double Stop=53;
        double yaw=2.05, beamX=Stop*Math.Sin(2.05), beamY=-Stop*FloorScale*Math.Cos(2.05);
        double previousSize, quiet=1, settle=1, sit=1, run, gait, speed, pointerSpeed, turn, north;
        double jitterX, jitterY, lane=-1;
        bool running, adjusting, wasDragging;
        double gripHeading, dxGrip, dyGrip, gripStill, previousRoll, tumble;
        int effort;
        bool rolling;

        static double Length(double x,double y) { return Math.Sqrt(x*x+y*y); }
        static double Limit(double x,double low,double high) { return Math.Max(low,Math.Min(x,high)); }
        static double Ease(double a,double b,double rate,double dt)
        {
            double diff=(a-b)*Math.Exp(-rate*dt);
            return Math.Abs(diff)<.0001?b:b+diff;
        }
        static double Arc(double angle) { return Math.IEEERemainder(angle,Tau); }

        // A paw in contact defines the front of the cat. Project movement onto
        // that axis before changing the stance, so reversing the mouse makes
        // the cat back up instead of turning around and crossing the object.
        void Drag(double dt,double dx,double dy,Pose pose)
        {
            if(!wasDragging)
            {
                gripHeading=Length(beamX,beamY)>5 ? Math.Atan2(beamX,-beamY/FloorScale) : yaw;
                dxGrip=dyGrip=gripStill=0;
                effort=0;
            }
            wasDragging=true;
            dxGrip=Ease(dxGrip,dx/dt,39,dt);
            dyGrip=Ease(dyGrip,dy/dt,39,dt);
            gripStill=dx==0 && dy==0 ? gripStill+dt : 0;
            double rate=Length(dxGrip,dyGrip);
            if(rate>5 && gripStill<.048)
            {
                double ax=Math.Sin(gripHeading), ay=-Math.Cos(gripHeading)*FloorScale;
                double along=(dxGrip*ax+dyGrip*ay)/(rate*Length(ax,ay));
                if(Math.Abs(along)>.21 || effort==0)
                    effort=along<-.10 ? -1 : 1;
                // A sideways drag steers gradually. Keep the dot beside the
                // head on an uphill drag so that the active paw stays visible.
                double aim=Math.Atan2(effort*dxGrip,-effort*dyGrip/FloorScale);
                gripHeading+=Limit(Arc(aim-gripHeading),-6*dt,6*dt);
            }
            double working=gripStill<.09 ? 1 : 0;
            pose.Push=Ease(pose.Push,effort==1?working:0,21,dt);
            pose.Pull=Ease(pose.Pull,effort==-1?working:0,21,dt);
            double angle=Arc(gripHeading);
            // Don't let the tiny left/right noise of an upward stroke
            // move the cat from one side of the held object to the other.
            if(Math.Abs(angle)<.86)
                angle=.86*(Math.Abs(angle)<.36 ? lane : Math.Sign(angle));
            yaw+=Limit(Arc(angle-yaw),-15*dt,15*dt);
            double reach=Stop+3*pose.Push-6*pose.Pull;
            beamX=Math.Sin(yaw)*reach;
            beamY=-Math.Cos(yaw)*FloorScale*reach;
            if(Math.Abs(beamX)>12) lane=Math.Sign(beamX);
            double pace=rate/(rate+330);
            run=Ease(run,pace,25,dt);
            sit=Ease(sit,working>0?0:.68,21,dt);
            gait=(gait+effort*Tau*dt*Math.Min(5.5,rate/(60+83*pace)))%Tau;
            quiet=settle=gripStill;
            turn=north=speed=pointerSpeed=jitterX=jitterY=0;
            running=adjusting=false;
            pose.GroundX=-beamX; pose.GroundY=-beamY;
            pose.Yaw=yaw; pose.Run=run; pose.Gait=gait; pose.Sit=sit;
        }

        // Travel comes from the change of physical angle, including crossing
        // a full revolution. Keep a long scroll near the real mouse position.
        void Roll(double dt,Pose pose)
        {
            double delta=Arc(pose.Roll-previousRoll);
            previousRoll=pose.Roll;
            bool horizontal=Math.Abs(pose.RollDirection)==2;
            if(pose.Curl>0 && pose.RollDirection!=0)
            {
                double orientation=horizontal ? Math.Sign(pose.RollDirection)*Math.PI/2 :
                    pose.RollDirection>0 ? 0 : Math.PI;
                if(!rolling) tumble=yaw;
                tumble+=Arc(orientation-tumble)*(1-Math.Exp(-34*dt));
                if(delta!=0)
                {
                    double rx=horizontal ? 16*delta : 0;
                    double ry=horizontal ? 0 : -11*delta;
                    // Soft limits reduce forward travel near the leash but
                    // let the first reverse notch move at full speed.
                    rx*=Limit((139+beamX*Math.Sign(rx))/58,0,1);
                    ry*=Limit((108+beamY*Math.Sign(ry))/45,0,1);
                    beamX-=rx; beamY-=ry;
                    pose.RollX=Limit(pose.RollX+rx,-59,59);
                    pose.RollY=Limit(pose.RollY+ry,-49,49);
                }
                rolling=true;
            }
            else
            {
                pose.RollX=Ease(pose.RollX,0,12,dt);
                pose.RollY=Ease(pose.RollY,0,12,dt);
                rolling=false;
            }
        }

        internal void Step(double dt, double dx, double dy, double size, Pose pose)
        {
            pose.HighGrip=0;
            dt=Limit(dt,.0001,.10);
            size=Math.Max(1,size);
            double k=100/size;
            if(previousSize>0 && previousSize!=size)
            {
                beamX*=previousSize/size;
                beamY*=previousSize/size;
            }
            previousSize=size;
            if(pose.Dragging)
            {
                previousRoll=pose.Roll;
                rolling=false;
                pose.RollX=Ease(pose.RollX,0,24,dt);
                pose.RollY=Ease(pose.RollY,0,24,dt);
                Drag(dt,dx*k,dy*k,pose);
                return;
            }
            pose.Push=Ease(pose.Push,0,22,dt);
            pose.Pull=Ease(pose.Pull,0,22,dt);
            wasDragging=false;
            // If the cat is not stepping, the entire input delta goes into
            // the relative vector. Yaw alone never changes the foot position.
            beamX+=dx*k; beamY+=dy*k;
            Roll(dt,pose);
            jitterX+=dx*k; jitterY+=dy*k;
            quiet+=dt;
            if(Length(jitterX,jitterY)>=3.6)
            {
                quiet=0; jitterX=jitterY=0;
            }
            double mouse=Length(dx,dy)*k/dt;
            pointerSpeed=Ease(pointerSpeed,mouse,mouse>pointerSpeed?26:13,dt);
            double z=beamY/FloorScale, radius=Length(beamX,z);
            double click=Math.Max(pose.LeftPaw,pose.RightPaw);
            double primed=Math.Max(pose.LiftLeft,pose.LiftRight);
            bool striking=primed>.72 || click>.001 || pose.Drag>.06;
            // Aim for a parallel lane from the beginning of an up-screen
            // chase. This keeps the light out from behind the head *during*
            // approach, without sliding the seated body around the target.
            const double clearance=40;
            if(Math.Abs(beamX)>12) lane=Math.Sign(beamX);
            double upward=dy<0 ? -dy/Math.Max(.001,Length(dx,dy)) : 0;
            double lead=beamY< -2 && upward>.65 ? Limit((upward-.65)/.35,0,1) : 0;
            if (mouse>0 || quiet>.065) north=Ease(north,lead,24,dt);
            double sideOffset=lane*clearance;
            double aim=radius>5 ? Math.Atan2(beamX-sideOffset*north,-z) : yaw;
            double error=Arc(aim-yaw);
            // Resolve ambiguous reversals on one side, even with small pointer noise.
            if(Math.Abs(error)>3.01 && Math.Abs(turn)>1 && error*turn<0)
                error-=Math.Sign(error)*Tau;
            double maxTurn=striking?29:18;
            double change=Limit(error*(1-Math.Exp(-(striking?40:24)*dt)),-maxTurn*dt,maxTurn*dt);
            if(Math.Abs(error)<.002) change=error;
            yaw+=change;
            turn=Ease(turn,change/dt,25,dt);
            double unaligned=Math.Abs(Arc(aim-yaw));
            double ready=Limit((.74-unaligned)/.56,0,1);
            ready=ready*ready*(3-2*ready);
            bool pivot=unaligned>.74;

            // Walk the shortest approach to a small patch of floor. Never
            // reposition to the other side of the beam just because it turned.
            if(radius>Stop+4.0) running=true;
            if(radius<=Stop+.35) running=false;

            double ex=0,ey=0;
            if(running)
            {
                double fraction=1-Stop/radius;
                ex=beamX*fraction; ey=beamY*fraction;
            }
            // If the dot has passed between the feet, make a small backstep
            // only after the mouse stops. Don't backpedal through a reversal.
            if(radius<Stop-12 && (quiet>.11 || striking)) adjusting=true;
            if(radius>Stop-1 || (!striking && quiet<.08)) adjusting=false;
            if(adjusting)
            {
                ex=beamX-Stop*Math.Sin(aim);
                ey=beamY+Stop*FloorScale*Math.Cos(aim);
            }
            if(beamY< -2 && Math.Abs(beamX-ex)<clearance &&
                (north>.08 || quiet>.09 || striking || Math.Abs(beamX)>clearance))
            {
                ex=beamX-sideOffset;
                ey=beamY+FloorScale*Math.Sqrt(Stop*Stop-clearance*clearance);
            }
            double gap=Length(ex,ey);
            double travel=0;
            if(gap>.09 && !pivot && pose.Curl<.26)
            {
                // A larger gap and a faster pointer both increase stride speed.
                // Brake on arrival without overshooting a stationary beam.
                double approach=gap*(striking?55:10.5);
                double desired=Math.Min(approach+pointerSpeed*.17,Math.Max(360,Math.Max(gap*8,110+pointerSpeed*1.4)));
                if(striking) desired=gap*55;
                speed=Ease(speed,desired,striking?68:26,dt);
                double fraction=Limit(1-Math.Exp(-(striking?57:16)*dt),0,1);
                travel=ready*Math.Min(gap*fraction,speed*dt);
                // Keep the feet under the crouch. Cover the gap on take-off,
                // not while the cat is winding up or waking.
                if(!striking)
                {
                    travel*=1-.98*pose.Crouch;
                    travel*=1-.96*pose.Startle;
                    // Constant horizontal velocity along the ballistic arc.
                    if(pose.Leap>0)
                        travel=ready*gap*dt/(dt+.244*(1-pose.Flight));
                }
                beamX-=ex*(travel/gap);
                beamY-=ey*(travel/gap);
            }
            else speed=0;
            bool onMove=travel>.015 || (pivot && quiet<.24);
            settle=onMove?0:settle+dt;
            double still=Limit((settle-.07)/.18,0,1);
            sit=Ease(sit,still*still*(3-2*still),still<sit?33:19,dt);
            double rate=travel/dt;
            double pace=rate/(rate+370);
            if(rate>2) pace=.15+.85*pace;
            run=Ease(run,pace,rate>0?28:18,dt);
            double frequency=Math.Min(7.6,rate/(66+88*pace));
            gait=(gait+Tau*dt*frequency)%Tau;
            pose.GroundX=-beamX; pose.GroundY=-beamY;
            pose.Yaw=yaw; pose.Run=run; pose.Gait=gait; pose.Sit=sit;
            if(rolling) pose.Yaw+=Arc(tumble-yaw)*pose.Curl;
        }
    }
}