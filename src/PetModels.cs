using System;
using System.Drawing;

namespace KittyCursor
{
    // The feet, target, ground plane and camera all come from the same rig.
    // Only local proportions, markings and the locomotion cycle vary by pet.
    internal sealed partial class SimpleKitten
    {
        const int Shiba=1, Bunny=2, Panda=3;
        static readonly Color[] PetFur={Color.Empty,Hex(0xf6a448),Hex(0xfffaf5),Hex(0xd86132)};
        static readonly Color[] PetMark={Color.Empty,Hex(0xfff4d6),Hex(0xf7a9ac),Hex(0x422833)};
        static readonly Color Cream=Hex(0xfff2d9), Cocoa=Hex(0x36212a), Blush=Hex(0xf79b9c);
        Color Limb { get { return pet==Panda ? mark : fur; } }
        Color Toe { get { return pet==Shiba || pet==Panda || coat==5 ? mark : fur; } }
        Color OutlineColor { get { return coat==0 || coat==3 ? Light : pet==0 ? Ink : Cocoa; } }

        void PetRig()
        {
            double activity=run*(1-contact);
            if(pet==Bunny)
            {
                // Both rear feet leave the ground together. The forequarters
                // rise first and touch down just before the haunches.
                double jump=activity*Math.Max(0,.5+.6*Math.Cos(phase));
                double landing=activity*Math.Sin(phase);
                double rebound=activity*(1-Math.Cos(phase*2));
                hips+=Y*(12*jump-2.3*rebound+landing)+forward*(4+3*sit);
                shoulder+=Y*(9*jump-4.6*rebound-2*landing-3);
                skull+=Y*(9*jump-2.3*rebound-3*landing-5)-forward*2;
            }
            else if(pet==Shiba)
            {
                shoulder+=Y*(1+activity*Math.Cos(phase*2));
                skull+=forward*(3+activity*2)+Y*(activity*2);
            }
            else
            {
                double sway=activity*Math.Sin(phase);
                hips+=right*(sway*2.2)-Y*2;
                shoulder-=right*(sway*2)+Y*3;
                skull-=right*(sway*2.6)+Y*(3+1.8*activity);
            }
        }

        void BunnyStride(bool front,int sign,ref double swing,ref double height)
        {
            // The tiny offset keeps the two paws legible in profile.
            double t=phase+(front?.38:-.38)+sign*.075;
            swing=Math.Sin(t)*(front?.78:-.92);
            height=Math.Max(0,.48+.72*Math.Cos(t))*(front?1:.9);
        }

        void PetChest()
        {
            if(pet==Bunny)
                Oval(hips,18+2*sit,17,18,fur);
            else if(pet==Shiba)
                Oval(shoulder+forward*8-Y*2,13,15,11,mark);
            else
            {
                Oval(hips,18,16,19,fur);
                Bone(hips-Y*5,shoulder-Y*5,14,mark);
                Oval(shoulder+forward*5-Y*1.8,16,15,15,mark);
            }
        }

        void PetTail()
        {
            double awake=(1-nap)*(1-curl);
            if(pet==Bunny)
            {
                V puff=hips-forward*17+Y*(4+awake*Math.Sin(phase)*2*run);
                Oval(Lerp(puff,Y*35-forward*24,curl),9,9.5,9,Light);
                return;
            }
            if(pet==Shiba)
            {
                // A crescent sweeping back over the rump with a cream tip.
                double wag=Math.Sin(9*p.Time+.55*Math.Sin(phase))*(.23+.35*run+.18*contact)*awake;
                V back=forward*(-Math.Cos(wag))+right*Math.Sin(wag);
                V root=hips+back*10;
                V last=root;
                for(int i=1;i<=15;i++)
                {
                    double t=i/15.0, a=t*4.85;
                    V end=root+back*(Math.Sin(a)*13+4*t)+Y*(14-14*Math.Cos(a))+right*(10*t);
                    end=Lerp(end,root+back*(14*Math.Sin(3*t))+right*(24*t)-Y*(8*t),nap);
                    end=Lerp(end,Y*(33+16*Math.Sin(a))-forward*22+right*(13*Math.Cos(a)),curl);
                    Bone(last,end,7.6-2.4*t*t,i>=11?mark:fur);
                    last=end;
                }
                return;
            }
            // A red panda balances with its ringed tail. At rest the tip
            // follows a broad curve along the ground outside the hind paws.
            double wave=awake*Math.Sin(3.8*p.Time+.34*Math.Sin(phase));
            double rest=Math.Max(sit,nap);
            V baseTail=hips-forward*12;
            V a1=hips-forward*31+Y*2;
            V a2=hips-forward*47+right*(12+10*wave)+Y*(6+8*wave);
            V tip=hips-forward*60+right*(22+14*wave)+Y*(18+7*wave);
            a1=Lerp(a1,Y*10-forward*30,rest);
            a2=Lerp(a2,Y*9-forward*38+right*45,rest);
            tip=Lerp(tip,Y*(9.6+wave*1.2)-forward*(12*Math.Sin(heading)*Math.Sin(heading)-7)+right*(34+wave*3),rest);
            if(p.GroomWeight>0) GroomTail(ref a1,ref a2,ref tip);
            V prev=Lerp(baseTail,Y*39-forward*22,curl);
            for(int i=1;i<=18;i++)
            {
                double t=i/18.0, k=1-t;
                V end=baseTail*(k*k*k)+a1*(3*t*k*k)+a2*(3*t*t*k)+tip*(t*t*t);
                double angle=-.28+2.93*t;
                V tucked=Y*(33-24*Math.Sin(angle))-forward*(22*Math.Cos(angle))+right*(11*Math.Sin(angle));
                end=Lerp(end,tucked,curl);
                double radius=Mix(8.1+2.1*Math.Sin(t*Pi)-2*t*t,6.3,curl);
                Bone(prev,end,radius,((i-1)/3)%2==0 ? Hex(0xb84527) : Hex(0xffaf62));
                prev=end;
            }
        }

        void PetEar(V head,V u,V v,V w,int sign,bool portrait)
        {
            double twitch=portrait?0:Math.Pow(Math.Max(0,Math.Cos(p.Time*1.9+sign*1.8)),20);
            if(pet==Bunny)
            {
                double bend=portrait?0:Clamp(.12+run*(.42+.32*Math.Cos(phase-.68))
                         +.63*p.Leap+.55*p.Crouch+.24*scratch+1.36*nap+1.47*curl-.2*p.Alert,0,1.55);
                double spread=.17+sign*.075+.16*twitch+.08*p.ShakeHead+.16*nap;
                V across=u*Math.Cos(spread)-v*(sign*Math.Sin(spread));
                V up=v*Math.Cos(spread)+u*(sign*Math.Sin(spread));
                V axis=up*Math.Cos(bend)-w*Math.Sin(bend);
                V normal=w*Math.Cos(bend)+up*Math.Sin(bend);
                double length=Mix(20.5,13,curl);
                V center=head+u*(sign*10.5)+v*15-w*4+axis*(length-1);
                Egg(center,across*8.7,axis*(length+3),normal*6.5,fur);
                Egg(center+normal*4.2,across*5,axis*(length-1.8),normal*3.6,mark);
            }
            else if(pet==Shiba)
            {
                for(int i=0;i<6;i++)
                {
                    double t=i*.2, width=11-8.3*Math.Pow(t,1.32);
                    V center=head+u*(sign*(17+(3+3*twitch)*t))+v*(13+t*(19-11*curl+3*p.Alert))-w*(2+4*t);
                    Egg(center,u*width,v*(width*.8+1.4),w*(width*.72+1),fur);
                }
                V inner=head+u*(sign*19)+v*(23-7*curl)+w*1.3;
                Egg(inner,u*4.6,v*(7-3*curl),w*3.1,Hex(0xa7543c));
            }
            else
            {
                V center=head+u*(sign*(22+1.4*twitch))+v*(19-7*curl+2*p.Alert)-w*4;
                Egg(center,u*11.8,v*12.7,w*8.5,Cream);
                Egg(center+w*4.5,u*8.1,v*9.1,w*5.8,mark);
            }
        }

        void PetEye(V head,V u,V v,V w,int sign,bool portrait)
        {
            double scale=1-.26*curl;
            double x=pet==Bunny?11.2:12, z=pet==Panda?22:21.9;
            V normal=Unit(w+u*(sign*.39)),horizontal=Unit(Cross(v,normal));
            V vertical=Unit(Cross(normal,horizontal));
            V eye=head+u*(sign*x)+w*z+v*(pet==Shiba?1.8:0);
            double open=portrait?1:1-Math.Max(Math.Max(p.Blink,nap),.91*curl);
            if(!portrait && p.Dizzy>.4)
            {
                for(int d=-1;d<=1;d+=2)
                {
                    V diag=Unit(horizontal+vertical*d);
                    Egg(eye+normal*2,diag*5.6,Unit(Cross(diag,normal))*1.45,normal*2,Ink,true);
                }
                return;
            }
            if(open<.18)
            {
                Egg(eye+normal*1.75,horizontal*(4.8*scale),vertical*1.3,normal*2,Cocoa,true);
                return;
            }
            double r=(pet==Bunny?4.85:4.6)*scale*(1+.14*p.Alert+.14*p.Stalk);
            double lookX=portrait?0:Clamp(-p.GroundX/62,-1,1);
            double lookY=portrait?0:Clamp((-p.GroundY+skull.Y*C-skull.Z*S)/41,-1,1);
            eye+=horizontal*(lookX*.88)-vertical*(lookY*open);
            Egg(eye+normal*1.25,horizontal*r,vertical*(r*open*1.09),normal*(2.65*scale),Ink,true);
            Egg(eye+normal*(1.2+2.48*scale)-horizontal*(r*.26)+vertical*(r*open*.31),
                    horizontal*(r*.31),vertical*(r*.31*open),normal*.8,Light,true);
        }

        void PetHead(V head,V u,V v,V w,bool portrait)
        {
            double width=pet==Panda?30:pet==Bunny?27.8:28;
            Egg(head,u*width,v*(pet==Bunny?24.8:24),w*24,fur);
            for(int side=-1;side<=1;side+=2)
            {
                V lateral=u*side;
                PetEar(head,u,v,w,side,portrait);
                if(pet==Shiba)
                {
                    Egg(head+lateral*13.5-v*9+w*10,u*14,v*10,w*11.3,mark);
                    Egg(head+lateral*11.4+v*10.3+w*19.3,u*4.6,v*2.95,w*2.7,mark);
                }
                else if(pet==Panda)
                {
                    // Ivory brows, cheek ruffs and chestnut tear stripes.
                    V stripe=v*.85-lateral*.52;
                    V across=lateral*.85+v*.52;
                    Egg(head+lateral*19-v*6+w*7,across*15,stripe*11,w*11,Cream);
                    Egg(head+lateral*12.5+v*10+w*18.6,across*5.3,stripe*7.4,w*4,Cream);
                    Egg(head+lateral*14.7-v*4+w*17.2,across*6.9,stripe*10.7,w*5.9,Hex(0x8e3428));
                }
                else
                {
                    Egg(head+lateral*16.4-v*7+w*18.7,u*4.8,v*2.9,w*2.45,Blush);
                }
                PetEye(head,u,v,w,side,portrait);
            }

            double joy=portrait?0:Math.Max(p.Meow,pet==Shiba?run*(1-contact)*.88:0);
            double lickOut=Math.Max(lick*p.GroomWeight,joy);
            double noseZ=pet==Shiba?31:pet==Panda?28:24.7;
            double bounce=pet==Bunny && !portrait ? (.45+.85*p.Meow)*Math.Sin(19*p.Time)*(1-nap) : 0;
            if(pet!=Bunny)
            {
                double length=pet==Shiba?11.4:8.9;
                Egg(head+w*18-v*7.8,u*(pet==Shiba?15:11.6),v*(pet==Shiba?10.7:8.6),w*length,Cream);
            }
            V nose=head+w*(noseZ-.6)-v*(4.55-bounce);
            double noseWidth=pet==Shiba?4.7:pet==Panda?3.95:2.95;
            Egg(nose,u*noseWidth,v*(noseWidth*.73),w*2.1,pet==Bunny?Hex(0xdb7875):Cocoa,true);
            V mouth=head+w*(noseZ-1.2)-v*9.15;
            if(lickOut>.06)
            {
                Egg(mouth,u*4.7,v*(1.6+2.3*lickOut),w*1.5,Cocoa,true);
                Egg(mouth+w*1.3-v*(4*lickOut),u*(3.5*lickOut),v*(5.9*lickOut),w*1.8,Hex(0xff8791),true);
            }
            else
            {
                for(int i=-1;i<=1;i+=2)
                    Egg(mouth+u*(i*1.8)+v*.35,(u+v*(i*.32))*2.45,v*.88,w*1.6,Cocoa,true);
            }
        }
    }
}
