using System;

namespace KittyCursor
{
    internal sealed partial class SimpleKitten
    {
        int groomSide;
        double groomAngle, groomTilt, groomCant;
        double lick, wipe, outside, scratch, kick, bow;
        V groomU, groomV, groomW;

        static double GroomEase(double t)
        {
            t=Clamp(t,0,1);
            return t*t*(3-2*t);
        }

        static double GroomWindow(double t,double start,double high,double low,double end)
        {
            return GroomEase((t-start)/(high-start))*GroomEase((end-t)/(end-low));
        }

        void GroomRig()
        {
            double t=p.GroomT, weight=p.GroomWeight;
            groomSide=Math.Sin(heading)>0?-1:1;
            V near=right*groomSide;
            V pelvis=hips, chest=shoulder, head=skull;
            if(p.Groom==1)
            {
                // Bend into the near shoulder. The tongue follows the chin
                // down and pulls back through the fur on each upward stroke.
                double beat=(t-.115)/.22;
                double cycle=beat-Math.Floor(beat);
                double active=GroomWindow(t,.10,.15,.72,.78);
                double nod=active*GroomWindow(cycle,0,.43,.52,1);
                lick=active*GroomWindow(cycle,.24,.48,.60,.87);
                chest=Y*(34-2*nod)+forward*6+near*1.5;
                head=Y*(59-7.5*nod)+forward*(16-5*nod)+near*(4+3*nod);
                groomAngle=heading-groomSide*(.48+.32*nod+.09*Math.Sin(t*8));
                groomTilt=.245+.405*nod;
                groomCant=-groomSide*(.09+.14*nod);
            }
            else if(p.Groom==2)
            {
                // Lick twice, loop the paw around the outside of the eye,
                // then draw it down the cheek. The return path stays wider.
                lick=GroomWindow(t,.125,.183,.201,.247)+GroomWindow(t,.256,.31,.33,.38);
                wipe=GroomWindow(t,.37,.474,.487,.62)+GroomWindow(t,.62,.728,.742,.878);
                outside=GroomWindow(t,.36,.418,.439,.51)+GroomWindow(t,.61,.671,.692,.76);
                chest=Y*35+forward*6-near*3;
                head=Y*(59-3.4*lick-3*wipe)+forward*12+near*(1+3*wipe);
                groomAngle=heading-groomSide*(.46-.15*wipe);
                groomTilt=.26+.145*lick-.14*wipe;
                groomCant=-groomSide*(.08+.19*wipe);
            }
            else if(p.Groom==3)
            {
                // Sit back over the planted haunch. The near ear tips down
                // to meet the foot rather than stretching the leg overhead.
                scratch=GroomWindow(t,.07,.19,.785,.91);
                kick=(.5+.5*Math.Sin(2*Pi*(t-.19)*11.5))*scratch;
                pelvis=Y*(15+kick)+forward*(-9)-near*2;
                chest=Y*(33-4*scratch)+forward*5-near*3;
                head=Y*(55-7*scratch-2.5*kick)+forward*(10-6*scratch)+near*3;
                groomAngle=heading-groomSide*(.49+.065*kick);
                groomTilt=.075+.07*kick;
                groomCant=-groomSide*(.17+.32*scratch+.13*kick);
            }
            else if(p.Groom==4)
            {
                // Hips rise first, front legs reach out, then the cat rocks
                // back against the planted toes before lifting its chest.
                bow=GroomWindow(t,.105,.365,.66,.90);
                double rock=GroomWindow(t,.34,.58,.645,.81);
                pelvis=Y*(29+11*bow)+forward*(-15-5*rock);
                chest=Y*(30-14*bow)+forward*(13+6*bow-3*rock);
                head=Y*(50-22*bow)+forward*(24+9*bow-3*rock);
                groomAngle=heading-groomSide*(.26-.12*bow);
                groomTilt=.21-.12*bow;
                groomCant=-groomSide*.05*Math.Sin(2*Pi*t);
            }
            hips=Lerp(hips,pelvis,weight);
            shoulder=Lerp(shoulder,chest,weight);
            skull=Lerp(skull,head,weight);

            // Use the head's local axes for wash and scratch targets. The
            // paw follows the moving cheek or ear through the whole stroke.
            if(p.Groom==2 || p.Groom==3)
            {
                V side=Side(groomAngle), front=Front(groomAngle);
                V vertical=Y*Math.Cos(groomTilt)+front*Math.Sin(groomTilt);
                groomU=side*Math.Cos(groomCant)+vertical*Math.Sin(groomCant);
                groomV=vertical*Math.Cos(groomCant)-side*Math.Sin(groomCant);
                groomW=front*Math.Cos(groomTilt)-Y*Math.Sin(groomTilt);
            }
        }

        void GroomHead(ref double angle,ref double tilt,ref double cant)
        {
            angle+=Math.IEEERemainder(groomAngle-angle,2*Pi)*p.GroomWeight;
            tilt=Mix(tilt,groomTilt,p.GroomWeight);
            cant=Mix(cant,groomCant,p.GroomWeight);
        }

        void GroomFore(int sign,ref V top,ref V elbow,ref V paw)
        {
            double weight=p.GroomWeight;
            V side=right*sign;
            if(p.Groom==2 && sign==groomSide)
            {
                // Sweep over a curved surface without passing through the head.
                double lateral=7+12*wipe+7*outside;
                double height=-20+33*wipe;
                double depth=Math.Sqrt(Math.Max(100,31*31-lateral*lateral-height*height));
                V hand=skull+groomU*(sign*lateral)+groomV*height+groomW*depth;
                V joint=Lerp(top,hand,.47)+side*7-forward*3-Y*7;
                elbow=Lerp(elbow,joint,weight);
                paw=Lerp(paw,hand,weight);
                double pad=weight*GroomEase(wipe*3);
                if(pad>.04)
                    Egg(paw+forward*1.7+Z*5.85,X*(3.2*pad),Y*(2.6*pad),Z*1.1,Hex(0xef9b9f),true);
            }
            else
            {
                double reach=p.Groom==4?GroomWindow(p.GroomT,.10,.31,.715,.915):0;
                V toe=forward*(17+44*reach)+side*(11+2*reach)+Y*4.8;
                V joint=Lerp(top,toe,.48)-forward*(5-4*reach)-Y*(2+reach);
                paw=Lerp(paw,toe,weight);
                elbow=Lerp(elbow,joint,weight);
            }
        }

        void GroomHind(int sign,ref V hip,ref V leg,ref V heel,ref V foot)
        {
            V side=right*sign;
            if(p.Groom==3 && sign==groomSide)
            {
                double amount=p.GroomWeight*scratch;
                V toe=skull+groomU*(sign*(26-2*kick))+groomV*(5+13*kick)+groomW*(10-3*kick);
                V knee=hip+side*13+Y*(11+3*kick)+forward*10;
                V hock=Lerp(knee,toe,.54)-forward*10+side*3-Y*3;
                leg=Lerp(leg,knee,amount);
                heel=Lerp(heel,hock,amount);
                foot=Lerp(foot,toe,amount);
                if(amount>.04)
                    Egg(foot+forward*2+Z*5.65,X*(2.95*amount),Y*(2.4*amount),Z*1.1,Hex(0xee969e),true);
            }
            else if(p.Groom==4)
            {
                V toe=side*12-forward*24+Y*4.6;
                V knee=hip+forward*(10-4*bow)-Y*12;
                V hock=Lerp(knee,toe,.58)-forward*(7-3*bow);
                leg=Lerp(leg,knee,p.GroomWeight);
                heel=Lerp(heel,hock,p.GroomWeight);
                foot=Lerp(foot,toe,p.GroomWeight);
            }
        }

        void GroomTail(ref V a,ref V b,ref V d)
        {
            double f=p.GroomWeight, wave=Math.Sin(3*Pi*p.GroomT);
            V near=right*groomSide;
            if(p.Groom==4)
            {
                a=Lerp(a,hips-forward*31+Y*15,f);
                b=Lerp(b,hips-forward*23+Y*(53+3*wave),f);
                d=Lerp(d,hips-forward*(6+4*wave)+Y*(42+3*wave)+near*6,f);
            }
            else
            {
                a=Lerp(a,Y*5-forward*40,f);
                b=Lerp(b,Y*5-forward*44+near*17,f);
                d=Lerp(d,Y*(6+2*wave)-forward*(14+4*wave)+near*35,f);
            }
        }

        void GroomFace(V head,V u,V v,V w)
        {
            double tongue=p.GroomWeight*lick;
            if(tongue<.025) return;
            V mouth=head+w*24-v*8.5+u*(groomSide*1.4);
            Egg(mouth,u*(4.6*tongue),v*(2.75*tongue),w*1.3,Ink,true);
            Egg(mouth-v*(4.1*tongue)+w*1.4,u*(3.85*tongue),v*(5.7*tongue),
                w*1.55,Hex(0xff96a3),true);
        }
    }
}
