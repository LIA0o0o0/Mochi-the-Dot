using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace KittyCursor
{
    // Articulated cat in a world with Y up and Z towards the viewer.
    // A short orthographic lens keeps the apparent size stable across a turn.
    internal sealed partial class SimpleKitten
    {
        const double Pi=Math.PI;
        static readonly double Elev=Math.Asin(Chase.FloorScale);
        static readonly double S=Math.Sin(Elev), C=Math.Cos(Elev);
        static readonly V X=new V(1,0,0), Y=new V(0,1,0), Z=new V(0,0,1);

        static Color Hex(int v) { return Color.FromArgb(255,Color.FromArgb(v)); }
        static readonly Color Ink=Hex(0x0b0b11), Gold=Hex(0xffda67), Light=Hex(0xfffef9);
        static readonly Color[] Fur={Hex(0x1c1c23),Hex(0xf39c50),Hex(0xfff5e4),Hex(0x8e95a9),Hex(0xfff5e2),Hex(0xecd1aa)};
        static readonly Color[] Mark={Hex(0x18181f),Hex(0xc46932),Hex(0xe1d4cc),Hex(0x55586b),Hex(0x37323b),Hex(0x654d47)};
        [ThreadStatic] static Raster canvas;
        readonly Raster r;
        readonly Pose p;
        readonly int coat, pet;
        readonly Color fur,mark;
        readonly V forward, right;
        readonly double heading, run, sit, nap, phase, contact, lift, curl;
        readonly double rollCos,rollSin, pitchCos,pitchSin, push,pull, effort, high;
        readonly V target;
        V hips, shoulder, skull;

        static double Mix(double a,double b,double f) {return a+(b-a)*f;}
        static V Lerp(V a,V b,double f) { return a+(b-a)*f; }
        static V Unit(V a)
        {
            return a*(1/Math.Sqrt(Math.Max(1e-9,a.X*a.X+a.Y*a.Y+a.Z*a.Z)));
        }
        static V Cross(V a,V b)
        {
            return new V(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
        }
        static V Front(double h) {return new V(Math.Sin(h),0,-Math.Cos(h));}
        static V Side(double h) {return new V(-Math.Cos(h),0,-Math.Sin(h));}
        static double Clamp(double x,double a,double b) { return Math.Max(a,Math.Min(b,x)); }

        SimpleKitten(Options o,Pose pose)
        {
            if (canvas==null) canvas=new Raster();
            r=canvas; p=pose; pet=o.Pet; coat=pet==0 ? o.Coat : -1;
            fur=pet==0?Fur[coat]:PetFur[pet];
            mark=pet==0?Mark[coat]:PetMark[pet];
            curl=p.Curl;
            heading=p.Yaw;
            if(p.GroomWeight>0)
            {
                double sign=p.GroomSide!=0?p.GroomSide:(Math.Sin(heading)<0?-1:1);
                double desired=sign*(p.Groom==4?1.72:p.Groom==3?2.30:2.46);
                heading+=Math.IEEERemainder(desired-heading,2*Pi)*p.GroomWeight;
            }
            forward=Front(heading); right=Side(heading);
            // Spin in world space about the floor axis perpendicular to
            // travel. The camera roll is reserved for a sideways stumble.
            pitchCos=Math.Cos(p.Roll); pitchSin=Math.Sin(p.Roll);
            double roll=1.45*p.Fall+.105*p.Dizzy*Math.Sin(p.Time*13);
            push=p.Push*(1-curl); pull=p.Pull*(1-curl);
            effort=push+pull;
            rollCos=Math.Cos(roll); rollSin=Math.Sin(roll);
            phase=p.Gait;
            contact=Math.Max(p.LeftPaw,p.RightPaw)*(1-curl);
            lift=Math.Max(p.LiftLeft,p.LiftRight)*(1-curl);
            nap=p.Sleep*(1-curl);
            run=p.Run*(1-contact*.88+.57*effort)*(1-nap)*(1-curl)*(1-.65*p.Dizzy);
            sit=p.Sit*(1-contact*.29)*(1-nap);
            // The dot lies on the floor. Place the paw pad one radius above
            // that plane and adjust depth so its projection meets the beam.
            V pad=new V(-p.GroundX,4.5,(-p.GroundY+C*4.5)/S);
            double length=Math.Sqrt(pad.X*pad.X+pad.Z*pad.Z);
            // A distant flick must not stretch a front leg across the desktop.
            target=length<=75?pad:new V(pad.X*75/length,4.5,pad.Z*75/length);
            // At the top border the feet cannot get close enough on the
            // floor. Stand on the hind legs and put the pad higher instead.
            high=p.HighGrip*contact;
            if(high>0)
            {
                double depth=Math.Max(-19,pad.Z);
                target=new V(pad.X,(p.GroundY+S*depth)/C,depth);
            }
            Rig();
        }
        void Rig()
        {
            double bounce=run*(2.3-2.3*Math.Cos(phase*2));
            double breath=Math.Sin(p.Time*2.7);
            double twist=Math.Sin(phase)*1.8*run;
            double weight=(p.LiftRight-p.LiftLeft)*3.5;
            // Wind-up shifts weight to the supporting paw. The shoulder follows
            // through, keeping the elbow bent even on a fully extended swat.
            hips=Y*(26-11*sit+bounce)+forward*(-16+8*sit+5*contact)+right*twist;
            shoulder=Y*(31+5*sit+2*bounce+2.7*lift-9*contact+breath*.55)
                    +forward*(11-5*sit+12*contact-2*lift)+right*(weight-twist);
            skull=shoulder+Y*(20+4*sit-bounce+breath*.7+2*p.Meow+2*lift)
                    +forward*(11-4*sit+run-9*contact)-right*(twist*.25+3*(p.LeftPaw-p.RightPaw));
            if(pet!=0) PetRig();
            if(effort>0)
            {
                // Hips high and chest low to drive forward. Pulling shifts
                // weight back onto bent hind legs, raising the shoulders.
                hips+=Y*(3*push-7*pull)-forward*(5*push+3*pull);
                shoulder+=Y*(-4*push+9*pull)+forward*(6*push-15*pull);
                skull+=Y*(-6*push+12*pull)+forward*(9*push-19*pull);
            }
            if(high>0)
            {
                hips=Lerp(hips,Y*(32+2*run)+right*twist,high);
                shoulder=Lerp(shoulder,Y*61+forward*11,high);
                skull=Lerp(skull,Y*72-forward*6,high)-forward*(11*push*Math.Min(1,high*9)*(1-high));
            }
            if(p.Dizzy>0)
                skull+=(right*5*Math.Sin(10*p.Time)+Y*2*Math.Cos(13*p.Time))*p.Dizzy;
            InstinctRig();
            if(nap>0)
            {
                hips=Lerp(hips,Y*14-forward*8,nap);
                shoulder=Lerp(shoulder,Y*16+forward*7,nap);
                skull=Lerp(skull,Y*(23+.65*breath)+forward*16+right*7,nap);
            }
            if(p.GroomWeight>0) GroomRig();
            if(curl>0)
            {
                hips=Lerp(hips,Y*33-forward*9,curl);
                shoulder=Lerp(shoulder,Y*33+forward*5,curl);
                skull=Lerp(skull,Y*44+forward*17,curl);
            }
        }
        V Axis(V a)
        {
            if(p.Roll!=0)
            {
                if(Math.Abs(p.RollDirection)==2)
                    a=new V(a.X*pitchCos+a.Y*pitchSin,a.Y*pitchCos-a.X*pitchSin,a.Z);
                else
                    a=new V(a.X,a.Y*pitchCos+a.Z*pitchSin,a.Z*pitchCos-a.Y*pitchSin);
            }
            double y=a.Z*S-a.Y*C;
            return new V(a.X*rollCos-y*rollSin,a.X*rollSin+y*rollCos,a.Y*S+a.Z*C);
        }
        V Project(V point)
        {
            double height=33*curl;
            V basis=Axis(point-Y*height);
            return basis+new V(-(48-height*C)*rollSin,
                (48-height*C)*rollCos+10*p.Fall-3*curl*Math.Abs(pitchSin),0);
        }
        void Egg(V pos,V u,V v,V w,Color color,bool flat=false)
        {
            r.Egg(Project(pos),Axis(u),Axis(v),Axis(w),color,flat);
        }
        void Oval(V pos,double width,double height,double length,Color color)
        {
            Egg(pos,right*width,Y*height,forward*length,color);
        }
        void Bone(V first,V end,double radius,Color color,double width=1)
        {
            V line=end-first;
            double len=Math.Sqrt(line.X*line.X+line.Y*line.Y+line.Z*line.Z);
            if (len<.025) { Oval(end,radius,radius,radius,color); return; }
            V w=line*(1/len);
            V u=Unit(Cross(w,Math.Abs(w.Y)<.90?Y:Z));
            V v=Cross(w,u);
            Egg((first+end)*.5,u*radius*width,v*radius,w*(len*.5+radius*.78),color);
        }
        void Tail()
        {
            if(pet!=0) { PetTail(); return; }
            V start=hips-forward*10;
            double wave=Math.Sin(p.Time*3.5+.38*Math.Sin(phase)),rest=Math.Max(p.Sit,nap);
            double side=Math.Sin(heading);
            V a=start-forward*(16+5*run)-Y*(8+7*rest);
            V b=hips-forward*44+right*(11+9*wave)+Y*(28+4*Math.Sin(p.Time*4));
            V d=hips-forward*(38+9*run)+right*(27+10*wave)+Y*(38+5*wave);
            b=Lerp(b,Y*5-forward*30+right*46,rest);
            d=Lerp(d,Y*(5.4+Math.Max(0,wave)*4)+forward*(10+6*wave)+right*(33+4*wave),rest);
            d=d-forward*(26*rest*side*side);
            InstinctTail(ref a,ref b,ref d);
            if(p.GroomWeight>0) GroomTail(ref a,ref b,ref d);
            V last=Lerp(start,Y*45-forward*24-right*7,curl);
            for(int i=1;i<=21;i++)
            {
                double t=i/21.0,k=1-t;
                V next=start*(k*k*k)+a*(3*k*k*t)+b*(3*k*t*t)+d*(t*t*t);
                // Wrap around the haunches and across the tucked feet.
                double arc=-.41+3.15*t;
                V wrap=Y*(33-28*Math.Sin(arc))-forward*(26*Math.Cos(arc))
                       +right*(-7+19*Math.Sin(3.9*t));
                next=Lerp(next,wrap,curl);
                Color hair=coat==5 || coat==4 || ((coat==1||coat==3) && i>16)?mark:fur;
                Bone(last,next,4.3-.85*t+curl,coat==0 && curl>.75?Hex(0x33333d):hair);
                last=next;
            }
        }
        void Hind(int sign)
        {
            double swing=Math.Cos(phase)*sign, raise=Math.Max(0,Math.Sin(phase)*sign);
            if(pet==Bunny && effort<.1) BunnyStride(false,sign,ref swing,ref raise);
            V hip=hips+right*(sign*9);
            V leg=hip-Y*(10-5*sit)+forward*(7-5*swing*run);
            V foot=right*(sign*(11+4*sit))
                +forward*(-16-15*swing*run+17*sit)+Y*(4.6+11*raise*run);
            foot=Lerp(foot,right*(sign*12)+Y*5-forward*3,nap);
            foot+=forward*(10*pull-9*push);
            foot=Lerp(foot,right*(sign*11)+Y*(5+6*raise*run)+forward*(3-9*swing*run),high);
            V heel=Lerp(leg,foot,.57)-forward*(5*(1-sit));
            InstinctHind(sign,ref hip,ref leg,ref heel,ref foot);
            if(p.GroomWeight>0) GroomHind(sign,ref hip,ref leg,ref heel,ref foot);
            hip=Lerp(hip,right*(sign*12)+Y*29-forward*7,curl);
            leg=Lerp(leg,right*(sign*17)+Y*22+forward*2,curl);
            heel=Lerp(heel,right*(sign*12)+Y*20+forward*6,curl);
            foot=Lerp(foot,right*(sign*12)+Y*15+forward*18,curl);
            Bone(hip,leg,(pet==Bunny?10:8)+2*sit,Limb);
            Bone(leg,heel,5.3,Limb);
            Bone(heel,foot,4.7,Limb);
            Oval(foot+forward*(2*(1-curl)),5.5,4.6,pet==Bunny?9.6:7,Toe);
        }
        void Fore(int sign)
        {
            double tap=sign==1?p.LeftPaw:p.RightPaw;
            double raised=sign==1?p.LiftLeft:p.LiftRight;
            double swing=Math.Cos(phase)*sign, step=Math.Max(0,-Math.Sin(phase)*sign);
            if(pet==Bunny && effort<.1) BunnyStride(true,sign,ref swing,ref step);
            V top=shoulder+right*(sign*9.5)-Y*3;
            V paw=right*(sign*(9+2*run))+forward*(16+18*swing*run)+Y*(4.8+12*step*run);
            paw=Lerp(paw,right*(sign*10)+Y*4+forward*18,nap);
            V rest=paw;
            if (raised>0 || tap>0)
            {
                // The testing gesture ends in midair. Only the fast strike
                // straightens the elbow and puts the pad onto the laser spot.
                V lifted=right*(sign*21)+forward*36+Y*34;
                V contactPoint=target;
                if (p.LeftPaw>.9 && p.RightPaw>.9) contactPoint=contactPoint+X*(sign*3.7);
                paw=rest+(lifted-rest)*raised+(contactPoint-rest)*tap;
            }
            if(effort>0 && tap<.95)
            {
                // Brace the other paw beside the working paw.
                V support=target+right*(sign*11)-forward*(push*8+pull*15);
                paw=Lerp(paw,support,effort*(1-tap));
            }
            if(high>0 && tap<.95)
                paw=Lerp(paw,Y*44+forward*20+right*(sign*12),high*(1-tap));
            V elbow=Lerp(top,paw,.49)-forward*(5+6*step*run+11*raised)
                    +right*(sign*(2+4*raised+1.5*tap))-Y*(7*raised+3*tap);
            elbow+=Y*(7*pull-2*push)+forward*(4*push-6*pull);
            InstinctFore(sign,ref top,ref elbow,ref paw);
            if(p.GroomWeight>0) GroomFore(sign,ref top,ref elbow,ref paw);
            top=Lerp(top,right*(sign*13)+Y*33+forward*9,curl);
            elbow=Lerp(elbow,right*(sign*16)+Y*23+forward*17,curl);
            paw=Lerp(paw,right*(sign*8)+Y*23+forward*26,curl);
            Bone(top,elbow,5.9,Limb);
            Bone(elbow,paw,5.4,Limb);
            V toe=paw+forward*(1.7*(1-tap)*(1-curl));
            Oval(toe,6.1,5.2+raised,6.5,Toe);
            if(curl>.68)
            {
                V pad=toe+forward*5.8;
                Egg(pad,right*(2.8*curl),Y*(2.3*curl),forward*1.2,Hex(0xe79898));
            }
            if(raised>.42 && curl<.05)
            {
                V pad=toe+forward*5.9+Y*.5;
                Egg(pad,right*2.65,Y*2.3,forward*1.2,Hex(0xe69294));
            }
        }
        void Body()
        {
            Tail();
            if(curl>0) Egg(Y*33,right*(30*curl),Y*(30*curl),forward*(26*curl),fur);
            Oval(hips,16+sit*2,15+run*2,18,fur);
            Bone(hips,shoulder,15.8+nap,fur);
            Oval(shoulder,15,15,16,fur);
            Bone(shoulder,skull,13,fur);
            if (coat==1 || coat==3)
                for(int i=-1;i<=1;i++)
                    Oval(Lerp(hips,shoulder,.46)+Y*9+forward*i*6,14,6.8,1.6,mark);
            if (coat==4) Oval(hips+right*9+Y*7,8,9,11,Hex(0xe79942));
            if(pet!=0) PetChest();
            Hind(-1); Hind(1); Fore(-1); Fore(1);
        }

        void Head(bool portrait)
        {
            double angle=portrait?Pi:heading;
            if (!portrait)
            {
                double aim=Math.Atan2(-p.GroundX,p.GroundY/S);
                double turn=Math.IEEERemainder(aim-heading,2*Pi);
                angle+=Clamp(turn,-.52,.52)*.76-.16*Math.Sin(2*angle)+.29*Math.Sin(angle);
                angle+=Math.IEEERemainder(heading-angle,2*Pi)*curl;
                if(p.Dizzy>0 && p.Fall<.01)
                    angle+=Math.IEEERemainder(Pi-angle,2*Pi)*p.Dizzy*.78;
            }
            // The gaze drops towards the floor as the cat gets closer.
            double distance=Math.Sqrt(p.GroundX*p.GroundX+p.GroundY*p.GroundY/(S*S));
            double down=Math.Atan2(skull.Y,Math.Max(12,distance-10));
            double tilt=portrait?-.25:Clamp(.09+.35*down-.225*Math.Max(0,-Math.Cos(angle))
                        +.10*contact-.07*lift+.032*run*Math.Sin(phase*2),.03,.61);
            tilt=Mix(tilt+.065*pull-.17*p.Dizzy-.95*high,.42,curl);
            double cant=portrait?0:.045*Math.Sin(phase)*run+.065*sit*Math.Sin(p.Time*1.6)+.18*nap;
            cant+=.14*p.Dizzy*Math.Sin(11*p.Time);
            angle+=.39*p.ShakeHead+.40*p.Stalk*Math.Sin(heading);
            cant+=p.HeadTilt*.35+.18*p.ShakeHead;
            tilt-=.18*p.Stalk+.32*p.Alert+.14*p.Crouch+.18*p.Leap;
            if(p.GroomWeight>0) GroomHead(ref angle,ref tilt,ref cant);
            V side=Side(angle),front=Front(angle);
            V gaze=front*Math.Cos(tilt)-Y*Math.Sin(tilt);
            V vertical=Y*Math.Cos(tilt)+front*Math.Sin(tilt);
            V u=side*Math.Cos(cant)+vertical*Math.Sin(cant);
            V v=vertical*Math.Cos(cant)-side*Math.Sin(cant);
            V w=gaze;
            double scale=1-.26*curl;
            u=u*scale; v=v*scale; w=w*scale;
            V head=portrait?Y*50:skull;
            if(pet!=0) { PetHead(head,u,v,w,portrait); return; }
            Color face=coat==0?Hex(0x202027):fur;
            Egg(head,u*29,v*24.8,w*25,face);
            if (coat==5) Egg(head+w*9-v*2,u*22,v*18,w*17,mark);
            if (coat==4) Egg(head-u*13+v*11+w*3,u*15,v*12,w*16,Hex(0xec964c));
            for(int sign=-1;sign<=1;sign+=2)
            {
                Color ear=coat==5?mark:coat==4?(sign==1?mark:Hex(0xee9944)):face;
                // Tapered, softly rounded ears with depth in profile.
                double twitch=portrait?0:Math.Pow(Math.Max(0,Math.Cos(p.Time*2.1+sign*1.9)),24)*2.6;
                for (int i=0;i<8;i++)
                {
                    double t=i/7.0;
                    V section=head+u*(sign*(16+(7.5+twitch+5*p.Crouch-4*p.Alert+sign*3*p.ShakeHead)*t))+v*(15+t*(21-8*curl+5*p.Alert-4*p.Crouch))-w*(3+t*2);
                    double width=Mix(10.6,1.9,Math.Pow(t,1.28));
                    Egg(section,u*width,v*(width*.70+1),w*(width*.83+.25),ear);
                }
                if (coat!=0 && coat!=5)
                {
                    V tip=head+u*(sign*20)+v*29-w*2;
                    Bone(head+u*(sign*17)+v*19+w*3,tip,2.7,Hex(0xdc8f82));
                }
                // Place eyes against the surface, so occlusion hides the far
                // eye in profile and both eyes on the rear of the head.
                V normal=Unit(w+u*(sign*.36)-v*.02);
                V eyeRight=Unit(Cross(v,normal)),eyeUp=Unit(Cross(normal,eyeRight));
                V eye=head+u*(sign*11.2)-v*.45+w*(coat==5?23.8:23.0);
                double open=portrait?1:1-Math.Max(Math.Max(p.Blink,nap),.91*curl);
                Color iris=coat==5?Hex(0x96dbf6):Gold;
                double radius=portrait?7.8:7.3*scale*(1+.11*p.Alert+.05*p.Stalk);
                if (!portrait && p.Dizzy>.4)
                {
                    for (int direction=-1;direction<=1;direction+=2)
                    {
                        V axis=Unit(eyeRight+eyeUp*direction);
                        Egg(eye+normal*1.3,axis*5.4,Unit(Cross(axis,normal))*1.35,normal*1.4,iris,true);
                    }
                }
                else if (open<.18)
                {
                    Egg(eye+normal*1.3,eyeRight*5.2,eyeUp*1.15,normal*1.45,coat==0?Gold:Ink,true);
                }
                else
                {
                    if (coat!=0 && coat!=5)
                        Egg(eye,eyeRight*(radius+1),eyeUp*((radius+1)*open),normal*2.4,Ink,true);
                    Egg(eye+normal*.6,eyeRight*radius,eyeUp*(radius*open),normal*2.45,iris,true);
                    double lookY=portrait?0:Clamp((-p.GroundY+skull.Y*C-skull.Z*S)/35,-1,1);
                    double lookX=portrait?0:Clamp(-p.GroundX/56,-1,1);
                    V pupil=eye+normal*2.92+eyeRight*(lookX*1.13-sign*.36)-eyeUp*(lookY*open*1.32);
                    double irisScale=1+.24*p.Alert+.20*p.Stalk+.13*p.Crouch;
                    Egg(pupil,eyeRight*(radius*.64*irisScale),eyeUp*(radius*.63*open*irisScale),normal*1.05,Ink,true);
                }
            }
            if(!portrait && p.GroomWeight>0) GroomFace(head,u,v,w);
            if (p.Meow>.03) Egg(head+w*23-v*11,u*3,v*(.6+p.Meow*3.6),w*1.5,Hex(0xff9b95),true);
        }
        void Effects(Graphics g,float x,float y,float size)
        {
            if (nap<.48 && p.Dizzy<.2 && p.Busy<.25) return;
            var state=g.Save();
            V head=Project(skull);
            g.TranslateTransform(x,y);g.ScaleTransform(size*.01f,size*.01f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if (nap>.48)
            {
                for(int i=0;i<2;i++)
                {
                    double t=(p.Time*.53+i*.5)%1;
                    float a=(float)(head.X+24+15*t),b=(float)(head.Y-23-24*t),k=(float)(2.5+2*t);
                    var path=new [] { new PointF(a-k,b-k),new PointF(a+k,b-k),new PointF(a-k,b+k),new PointF(a+k,b+k) };
                    for(int j=0;j<2;j++)
                        using (var pen=new Pen(j==0?Light:Ink,j==0?5.5f:2.6f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
                            g.DrawLines(pen,path);
                }
            }
            else if(p.Dizzy>=.2)
            {
                // Vary size with apparent depth. Light and dark rims keep
                // the orbit legible on both bright and dark desktops.
                using(var rim=new Pen(Ink,2.6f){LineJoin=LineJoin.Round})
                using(var fill=new SolidBrush(Gold))
                using(var ring=new Pen(Color.FromArgb(185,255,202,70),2.1f))
                {
                    float hx=(float)head.X, hy=(float)head.Y-39;
                    g.DrawEllipse(ring,hx-33,hy-7,66,14);
                    var points=new PointF[10];
                    for(int j=0;j<3;j++)
                    {
                        double t=p.Time*6.8+j*Pi*2/3;
                        double a=hx+33*Math.Cos(t),b=hy+7*Math.Sin(t);
                        double radius=(7.9+1.7*Math.Sin(t))*Math.Min(1,p.Dizzy*1.3);
                        for(int i=0;i<10;i++)
                        {
                            double l=(i%2==0?radius:radius*.46), turn=i*Pi/5+t*.68;
                            points[i]=new PointF((float)(a+Math.Sin(turn)*l),(float)(b-Math.Cos(turn)*l));
                        }
                        g.DrawPolygon(rim,points);
                        g.FillPolygon(fill,points);
                    }
                }
            }
            else
            {
                using(var brush=new SolidBrush(Ink))
                    for(int j=0;j<3;j++)
                    {
                        float a=(float)head.X+31,b=(float)(head.Y-8*j+Math.Sin(p.Time*7+j)*2);
                        g.FillEllipse(Brushes.White,a-3.5f,b-3.5f,7,7); g.FillEllipse(brush,a-2.4f,b-2.4f,4.8f,4.8f);
                    }
            }
            g.Restore(state);
        }
        internal static void Draw(Graphics g,float x,float y,float size,Options o,Pose p,bool atPoint)
        {
            var cat=new SimpleKitten(o,p);
            if (atPoint)
            {
                x+=(float)p.GroundX*.01f*size;
                y+=(float)(p.GroundY-48)*.01f*size;
            }
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var b=new SolidBrush(Color.FromArgb(32,24,20,32)))
            {
                float w=size*(.54f+.20f*(float)Math.Abs(cat.forward.X)*((float)p.Run+.3f));
                w*=(float)(1-.24*p.Curl-.22*p.Leap+.16*p.Land);
                g.FillEllipse(b,x-w*.5f,y+size*.435f,w,size*.115f);
            }
            g.Restore(state);
            cat.r.Begin(size);
            cat.Body();
            cat.Head(false);
            cat.r.Finish(g,x,y,o.Outline,cat.OutlineColor);
            cat.Effects(g,x,y,size);
        }
        internal static Bitmap Portrait(int size) { return Portrait(size,0,0); }
        internal static Bitmap Portrait(int size,int pet,int coat)
        {
            Bitmap bm=new Bitmap(size,size,PixelFormat.Format32bppArgb);
            var cat=new SimpleKitten(new Options { Pet=pet, Coat=coat },new Pose { Yaw=Pi });
            using(var g=Graphics.FromImage(bm))
            {
                float scale=pet==Bunny?1.10f:pet==Panda?1.37f:pet==Shiba?1.44f:1.49f;
                cat.r.Begin(size*scale);cat.Head(true);
                cat.r.Finish(g,size*.5f,size*(pet==Bunny?.667f:pet==Panda?.51f:.562f),true,cat.OutlineColor);
            }
            return bm;
        }
    }
}