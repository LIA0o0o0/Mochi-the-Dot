using System;

namespace KittyCursor
{
    internal sealed partial class SimpleKitten
    {
        // Offsets are in the cat's frame. Front and rear limbs leave the
        // floor at different times, without lifting the contact shadow.
        void InstinctRig()
        {
            double low=Math.Max(p.Crouch,p.Stalk*.68);
            if(low>0)
            {
                hips=Lerp(hips,Y*19-forward*19,low)+right*(6.4*p.Wiggle);
                shoulder=Lerp(shoulder,Y*17+forward*11,low);
                skull=Lerp(skull,Y*34+forward*24,low)-right*(p.Wiggle*.8);
            }
            if(p.Leap>0)
            {
                hips=Lerp(hips,Y*44-forward*21,p.Leap);
                shoulder=Lerp(shoulder,Y*49+forward*15,p.Leap);
                skull=Lerp(skull,Y*61+forward*31,p.Leap);
            }
            if(p.Land>0)
            {
                hips=Lerp(hips,Y*19-forward*14,p.Land);
                shoulder=Lerp(shoulder,Y*16+forward*17,p.Land);
                skull=Lerp(skull,Y*32+forward*28,p.Land);
            }
            if(p.Alert>0)
            {
                hips=Lerp(hips,Y*16-forward*11,p.Startle);
                shoulder=Lerp(shoulder,Y*39+forward*5,p.Startle);
                skull+=Y*(10*p.Alert)-forward*(6*p.Alert);
            }
            if(p.Recoil>0 || p.ShakeHead!=0)
            {
                V recoil=(X*p.EdgeX+Z*p.EdgeY)*p.Recoil;
                hips+=recoil*3;
                shoulder+=recoil*7-Y*(p.Recoil*3);
                skull+=recoil*12+right*(p.ShakeHead*4)-Y*(p.Recoil*6);
            }
            if(p.Flurry>0)
            {
                skull-=Y*(2*p.Flurry);
                hips-=forward*(3*p.Flurry);
                shoulder+=right*((p.RightPaw-p.LeftPaw)*3*p.Flurry);
            }
        }

        void InstinctTail(ref V a,ref V b,ref V end)
        {
            double low=Math.Max(p.Crouch,p.Stalk*.8);
            double flick=Math.Sin(p.Time*11);
            if(low>0)
            {
                a=Lerp(a,hips-forward*27-Y*6,low);
                b=Lerp(b,hips-forward*48-Y*15+right*12,low);
                end=Lerp(end,hips-forward*58+right*(22+flick*9)+Y*(2+flick*4),low);
                end+=right*(10*p.Wiggle);
            }
            if(p.Leap>0)
            {
                a=Lerp(a,hips-forward*27,p.Leap);
                b=Lerp(b,hips-forward*47-Y*17,p.Leap);
                end=Lerp(end,hips-forward*61-Y*7+right*14,p.Leap);
            }
            if(p.Alert>0)
            {
                b=Lerp(b,hips-forward*45+Y*21,p.Alert);
                end=Lerp(end,hips-forward*30+Y*46+right*17,p.Alert);
            }
        }
        void InstinctHind(int sign,ref V hip,ref V knee,ref V heel,ref V paw)
        {
            double fold=Math.Max(p.Crouch,p.Land);
            if(fold>0)
            {
                paw=Lerp(paw,right*(sign*13)+Y*4.8-forward*14,fold);
                knee=Lerp(knee,hip+forward*13-Y*6,fold);
                heel=Lerp(heel,paw-forward*11+Y*4,fold);
            }
            if(p.Leap>0)
            {
                paw=Lerp(paw,Y*(29+sign*2)-forward*(51+sign*4)+right*(sign*10),p.Leap);
                knee=Lerp(knee,hip-forward*8-Y*7,p.Leap);
                heel=Lerp(heel,Lerp(knee,paw,.63)-Y*2,p.Leap);
            }
        }
        void InstinctFore(int sign,ref V top,ref V elbow,ref V paw)
        {
            if(p.Crouch>0)
            {
                paw=Lerp(paw,right*(sign*10)+forward*24+Y*4.6,p.Crouch);
                elbow=Lerp(elbow,Lerp(top,paw,.52)-forward*7,p.Crouch);
            }
            if(p.Leap>0)
            {
                paw=Lerp(paw,right*(sign*9)+forward*(52-sign*3)+Y*34,p.Leap);
                elbow=Lerp(elbow,Lerp(top,paw,.50)-Y*1.5,p.Leap);
            }
            if(p.Land>0)
            {
                // Spread the toes, then compress through the shoulders.
                V floor=right*(sign*11)+forward*42+Y*4.8;
                if(Math.Abs(p.GroundX)<60 && Math.Abs(p.GroundY)<24)
                    floor=target+right*(sign*6);
                paw=Lerp(paw,floor,p.Land);
                elbow=Lerp(elbow,Lerp(top,paw,.51)-forward*4,p.Land);
            }
        }
    }
}