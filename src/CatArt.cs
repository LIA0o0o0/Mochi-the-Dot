using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace KittyCursor
{
    // Original vector character. All coordinates are in a 100-unit tall local rig.
    internal sealed class CatArt
    {
        const double Pi = Math.PI;
        static Color C(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }
        static readonly Color Ink = C(0x242131), Snow = C(0xfffcf5), Pink = C(0xf69a9e);
        static readonly Color[] Fur = { C(0x393747), C(0xffaf53), C(0xfffdf5), C(0xaab0c6), C(0xfff8e8), C(0xf8dfbd) };
        static readonly Color[] Shade = { C(0x252637), C(0xe87936), C(0xe5d7cf), C(0x757f9b), C(0xe5c5a3), C(0xc18a65) };
        static readonly Color[] Mark = { C(0x57556b), C(0xc65e31), C(0xeadcd0), C(0x55546a), C(0xe89249), C(0x695053) };
        static readonly Color[] Iris = { C(0xffcb59), C(0x78c9ac), C(0x78c0ee), C(0xffce63), C(0xaddb86), C(0x89dcf7) };

        Graphics g;
        Options o;
        Pose p;
        Color fur, shade, mark;
        int coat;
        float sleep, step, walk, facing, drag, meow, dizzy, liftL, liftR, bob, breathe, fall, wave;
        bool edge;
        float lick, wash, swipe, kick, stretch, groom;
        static float S(double x) { return (float)Math.Sin(x); }
        static float Mix(float a, float b, float x) { return a + (b-a)*x; }
        static Color Blend(Color a, Color b, float x)
        {
            return Color.FromArgb((int)Mix(a.R,b.R,x),(int)Mix(a.G,b.G,x),(int)Mix(a.B,b.B,x));
        }
        static Pen Stroke(Color c, float w)
        {
            return new Pen(c,w) { LineJoin=LineJoin.Round, StartCap=LineCap.Round, EndCap=LineCap.Round };
        }
        void Dot(Color c, float cx, float cy, float rx, float ry)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b,cx-rx,cy-ry,2*rx,2*ry);
        }
        void Ring(Color c, float w, float x, float y, float r)
        {
            using (var b=Stroke(c,w)) g.DrawEllipse(b,x-r,y-r,2*r,2*r);
        }
        void Line(Color c, float w, float x1, float y1, float x2, float y2)
        {
            using (var b=Stroke(c,w)) g.DrawLine(b,x1,y1,x2,y2);
        }
        void Curve(Color c, float w, float x, float y, float a, float b, float u, float v, float x2, float y2)
        {
            using (var pen=Stroke(c,w)) g.DrawBezier(pen,x,y,a,b,u,v,x2,y2);
        }
        void Shape(GraphicsPath path, Color baseColor, Color shadow, float width)
        {
            if (!edge)
            {
                RectangleF r=path.GetBounds();
                using (var brush=new LinearGradientBrush(new RectangleF(r.X-1,r.Y-2,r.Width+2,r.Height+4),
                        baseColor, shadow, LinearGradientMode.Vertical)) g.FillPath(brush,path);
            }
            using (var b=Stroke(edge ? Snow : Ink,edge ? width+6 : width)) g.DrawPath(b,path);
        }
        void Oval(float x, float y, float rx, float ry, Color c, Color bottom, float w)
        {
            using (var path=new GraphicsPath())
            {
                path.AddEllipse(x-rx,y-ry,rx*2,ry*2);
                Shape(path,c,bottom,w);
            }
        }
        public static void Preview(Graphics g, Rectangle bounds, Options options, double t, Pose idle=null)
        {
            double phase=t%7;
            double heading=2.12+.10*S(t*.9);
            var pose=new Pose { Time=t, Face=.5*S(t*1.6), Blink=Math.Max(0,1-Math.Abs(t%3.9-3.2)*9),
                LiftRight=.64*Math.Max(0,Math.Min(1,1.35-Math.Abs(phase-2.1)*2.7)),
                LiftLeft=Math.Max(0,1-Math.Abs(phase-4.98)*10),
                LeftPaw=Math.Max(0,Math.Min(1,Math.Min((phase-5.02)*17,(5.31-phase)*7))),
                Sit=1, Yaw=heading, Heading=heading, GroundX=-53*Math.Sin(heading), GroundY=53*Chase.FloorScale*Math.Cos(heading) };
            if (!options.Swat) pose.LeftPaw=pose.LiftLeft=0;
            if (!options.Feint) pose.LiftRight=0;
            if (idle!=null)
            {
                pose=idle;
                pose.Yaw=pose.Heading=heading;
                pose.Sit=1;
                pose.GroundX=-53*Math.Sin(heading);
                pose.GroundY=53*Chase.FloorScale*Math.Cos(heading);
            }
            float size=Math.Min(bounds.Width,bounds.Height)*.82f;
            float cx=bounds.Left+bounds.Width*.5f,cy=bounds.Top+bounds.Height*.5f;
            if (options.Pointer==0 || !options.Simple) Draw(g,cx,cy,size,options,pose);
            else
            {
                float x=cx-(float)pose.GroundX*.0084f*size;
                float y=cy-(float)(pose.GroundY-48)*.0096f*size;
                AtPoint(g,x,y,size,options,pose);
                float dot=Math.Max(4.1f,size*.045f);
                var state=g.Save();
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.White,x-dot,y-dot,dot*2,dot*2);
                dot*=.77f;
                g.FillEllipse(Brushes.Red,x-dot,y-dot,dot*2,dot*2);
                g.Restore(state);
            }
        }
        public static void AtPoint(Graphics g,float x,float y,float size,Options o,Pose p)
        {
            if (o.Simple) SimpleKitten.Draw(g,x,y,size,o,p,true);
            else
            {
                var state=g.Save();
                g.TranslateTransform(x,y);
                // A pull keeps the same side of the object on a reversal.
                double heading=p.Heading+Math.IEEERemainder(p.Yaw-p.Heading,2*Pi)*p.Drag;
                g.TranslateTransform((float)(-Math.Sin(heading)*size*.69),(float)(Math.Cos(heading)*size*.69));
                if(p.Curl<.65) g.RotateTransform((float)(heading*180/Pi));
                Draw(g,0,0,size,o,p);
                g.Restore(state);
            }
        }
        public static void Draw(Graphics g, float x, float y, float size, Options options, Pose pose)
        {
            // Reuse the folded, depth-tested model during a somersault.
            if (options.Simple || pose.Curl>=.65) { SimpleKitten.Draw(g,x,y,size,options,pose,false); return; }
            GraphicsState state=g.Save();
            try
            {
                var cat=new CatArt();
                cat.Prepare(g,options,pose);
                g.TranslateTransform(x,y);
                g.ScaleTransform(size/100f,size/100f);
                cat.Render();
            }
            finally { g.Restore(state); }
        }
        void Prepare(Graphics graphics, Options options, Pose pose)
        {
            g=graphics; o=options; p=pose;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            coat=o.Coat; fur=Fur[coat]; shade=Shade[coat]; mark=Mark[coat];
            sleep=(float)p.Sleep; step=S(p.Stride); walk=(float)p.Walk;
            facing=(float)p.Face; drag=(float)p.Drag; meow=(float)p.Meow; dizzy=(float)p.Dizzy;
            liftL=(float)Math.Max(p.LeftPaw,p.LiftLeft); liftR=(float)Math.Max(p.RightPaw,p.LiftRight); fall=(float)p.Fall;
            bob=-5*Math.Abs(step)*walk;
            breathe=S(p.Time*2.5)*1.2f;
            wave=S(p.Time*3.2+p.Stride*.32);
            groom=(float)p.GroomWeight;
            if(p.Groom==1) lick=groom*(.5f+.5f*S(p.GroomT*Pi*6-2));
            if(p.Groom==2)
            {
                wash=groom;
                if(p.GroomT<.36) lick=groom*(.5f+.5f*S(p.GroomT*Pi*12));
                else swipe=groom*(.5f-.5f*S((p.GroomT-.36)*Pi*7.5+Pi*.5));
                liftL=Math.Max(liftL,groom);
            }
            if(p.Groom==3) kick=groom*(.70f+.22f*S(p.GroomT*Pi*23));
            if(p.Groom==4) stretch=groom*S(p.GroomT*Pi);
        }
        void Render()
        {
            float curl=(float)p.Curl;
            Dot(Color.FromArgb(37,37,22,46),0,47,35+sleep*6,5);
            GraphicsState original=g.Save();
            g.TranslateTransform((float)(p.EdgeX*p.Recoil*9+p.Wiggle*3),
                    fall*8+bob*.5f+(float)(p.EdgeY*p.Recoil*9-p.Leap*19-p.Alert*5));
            g.RotateTransform(fall*84+S(p.Time*19)*dizzy*6+walk*facing*7);
            float low=(float)(p.Crouch+.6*p.Stalk+p.Land);
            g.TranslateTransform(0,low*9);
            g.ScaleTransform(1-.16f*curl+.05f*low,1-.23f*curl-.18f*low);
            if (o.Outline) { edge=true; Rig(); }
            edge=false; Rig();
            g.Restore(original);
            Effects();
        }
        void Rig()
        {
            Tail(false);
            float drop=13*sleep+5*drag+(float)(p.Pull*6-p.Push*5);
            Oval(0,23+drop*.6f,24+sleep*7,23-drop*.4f,fur,shade,3);
            if (!edge)
            {
                Dot(Blend(fur,Snow,.60f),0,29,13,13);
                Curve(Ink,10,-18,13,-10,21,10,21,18,13);
                Curve(C(0x4ac6ae),5.8f,-18,13,-10,21,10,21,18,13);
                Dot(Ink,0,23,6.4f,6.4f); Dot(C(0xffc543),0,23,4.9f,4.9f);
                Dot(Ink,0,24,1.6f,1.5f); Dot(Snow,-1.6f,20.8f,1.2f,1);
            }
            if (liftL<.16f && drag<.08f) Paw(-1,liftL);
            if (liftR<.16f && drag<.08f) Paw(1,liftR);
            var state=g.Save();
            g.TranslateTransform(facing*3+sleep*3, -14+drop*1.87f+bob*.5f+breathe+meow*-3+(float)p.LookY*2);
            g.TranslateTransform(-kick*7,lick*10+stretch*16+kick*5);
            g.RotateTransform((float)(p.HeadTilt*19+p.ShakeHead*22)-lick*11-kick*23);
            g.RotateTransform(4*facing+6*sleep+2.6f*step*walk+4*(liftL-liftR)+wave*.95f);
            g.ScaleTransform(1+sleep*.04f,1-.14f*sleep-.04f*drag);
            Head();
            g.Restore(state);
            if (liftL>=.16f || drag>=.08f) Paw(-1,liftL);
            if (liftR>=.16f || drag>=.08f) Paw(1,liftR);
            if(kick>.03f)
            {
                float x=Mix(-22,-37,groom),y=Mix(34,-12,groom)-kick*21;
                Line(edge?Snow:Ink,edge?22:17,-21,26,x,y);
                if(!edge) Line(fur,11,-21,26,x,y);
                Oval(x,y,9,8,fur,shade,2.5f);
                if(!edge) Dot(Pink,x,y,4,3);
            }
            if (sleep>.2f) Tail(true);
        }
        void Tail(bool front)
        {
            var state=g.Save();
            if (sleep<.9f) g.RotateTransform(-5*facing*walk*(1-sleep));
            float x=47+wave*7, y=-5+S(p.Time*2.25)*7+bob;
            float endX=Mix(x,5,sleep), endY=Mix(y,40,sleep);
            using (var path=new GraphicsPath())
            {
                if (front)
                {
                    path.AddBezier(34,34,36,43,22,45,9,41);
                }
                else
                {
                    path.AddBezier(15,35,40,49,56,23,51,7+sleep*12);
                    path.AddBezier(51,7+sleep*12,49,2+sleep*22,47+wave*3,-2+sleep*45,endX,endY);
                }
                float width=front? 12*sleep : 12;
                using (var b=Stroke(edge ? Snow : Ink,width+(edge?11:5))) g.DrawPath(b,path);
                if (!edge)
                {
                    using (var b=Stroke(coat==5?mark:fur,width)) g.DrawPath(b,path);
                    if (!front && sleep<.5f)
                    {
                        Dot(coat==4?Ink:mark,endX,endY,5.8f,5.8f);
                        if (coat==1 || coat==3) Line(mark,4,46.7f,9,55,8);
                    }
                }
            }
            g.Restore(state);
        }
        void Paw(int side, float raised)
        {
            float active=Math.Max(raised,drag);
            float reach=side*step*walk;
            float x=side*(14+raised*18*(1-drag)+drag*5+sleep*4)+facing*walk*4;
            float y=39-Math.Max(0,reach)*11+Math.Min(0,reach)*-2-active*36+drag*14+bob*.3f;
            x+=side*(float)(5*p.Push-4*p.Pull);
            y+=(float)(14*p.Pull-19*p.Push);
            if(side<0 && wash>0)
            {
                x=Mix(x,-9-18*swipe,wash);
                y=Mix(y,8-36*swipe,wash);
            }
            x+=side*6*stretch; y+=10*stretch-(float)p.Leap*12;
            if (active>.04f)
            {
                Line(edge?Snow:Ink,edge?24:18,side*15,25,x,y);
                if (!edge) Line(fur,13,side*15,25,x,y);
            }
            float r=9+active*2;
            Color foot=coat==5 ? mark : (coat==4 && side==1 ? Mark[4] : fur);
            Oval(x,y,r,r*.93f,foot,Blend(foot,Ink,.16f),2.7f);
            if (edge) return;
            if (active>.34f)
            {
                Dot(Pink,x,y+2.8f,4.3f,3.4f);
                for (int i=-1;i<=1;i++) Dot(Pink,x+i*5,y-4+Math.Abs(i)*1.5f,1.8f,2.2f);
            }
            else
            {
                Color stitch=Blend(foot,Ink,.55f);
                Line(stitch,1.5f,x-2,y+4,x-2,y+7);
                Line(stitch,1.5f,x+2,y+4,x+2,y+7);
            }
        }
        void Head()
        {
            using (var a=new GraphicsPath())
            {
                a.AddBezier(-37,-5,-37,-15,-37,-39,-31,-38);
                a.AddBezier(-31,-38,-27,-38,-17,-30,-12,-24);
                a.AddBezier(-12,-24,-4,-26,4,-26,12,-24);
                a.AddBezier(12,-24,17,-30,27,-38,31,-38);
                a.AddBezier(31,-38,37,-39,37,-15,37,-5);
                a.AddBezier(37,-5,48,23,23,30,0,30);
                a.AddBezier(0,30,-23,30,-48,23,-37,-5);
                a.CloseFigure();
                Shape(a,fur,Blend(fur,shade,.68f),3.3f);
                if (edge) return;
                var clip=g.Save();
                g.SetClip(a,CombineMode.Intersect);
                if (coat==4)
                {
                    Dot(mark,-25,-18,24,25);
                    Dot(C(0x444054),26,-17,21,20);
                    Dot(mark,35,22,10,9);
                }
                if (coat==5)
                {
                    Dot(mark,-32,-30,19,17); Dot(mark,32,-30,19,17);
                    Dot(mark,0,7,27,19);
                }
                if (coat==1 || coat==3 || coat==0)
                {
                    for (int i=-1;i<=1;i++) Curve(mark,i==0?5:4,i*12,-25,i*12,-21,i*10,-17,i*9,-14-Math.Abs(i)*3);
                }
                g.Restore(clip);
                using (var pen=Stroke(Ink,3.3f)) g.DrawPath(pen,a);
            }
            for (int side=-1;side<=1;side+=2)
            {
                var ear=g.Save();
                g.ScaleTransform(side,1);
                using (var inside=new GraphicsPath())
                {
                    inside.AddBezier(20,-21,23,-24,29,-32,30,-29);
                    inside.AddBezier(30,-29,31,-28,32,-18,31,-13);
                    inside.AddBezier(31,-13,27,-18,24,-19,20,-21);
                    using (var b=new SolidBrush(Pink)) g.FillPath(b,inside);
                }
                Line(Ink,2,34,9,43,7); Line(Ink,1.9f,34,14,42,16);
                g.Restore(ear);
            }
            var face=g.Save();
            g.TranslateTransform(facing*5,(float)p.LookY*3);
            Eye(-1); Eye(1);
            Color muzzle=coat==0 || coat==5 ? Snow : Ink;
            Dot(Color.FromArgb(165,Pink),-25,13,5.2f,2.5f);
            Dot(Color.FromArgb(165,Pink),25,13,5.2f,2.5f);
            if (meow>.06f)
            {
                Dot(Ink,0,13+meow*3,3+meow*3,2+meow*6);
                Dot(Pink,0,14+meow*6,2+meow*2,1+meow*2);
            }
            else
            {
                Curve(muzzle,2,-6,13,-6,16,-2,17,0,13);
                Curve(muzzle,2,0,13,2,17,6,16,6,13);
            }
            if(lick>.10f) Dot(Pink,0,16+lick*2,4*lick,5*lick);
            Dot(coat==0||coat==5 ? Pink : Ink,0,10.8f,2.7f,1.9f);
            g.Restore(face);
        }
        void Eye(int side)
        {
            float x=side*15.3f;
            Color lid=coat==0||coat==5?Snow:Ink;
            if (dizzy>.38f)
            {
                Line(lid,3.2f,x-4,-1,x+4,7); Line(lid,3.2f,x+4,-1,x-4,7); return;
            }
            float open=1-Math.Max(sleep,(float)p.Blink);
            if (open<.23f)
            {
                Curve(lid,2.7f,x-6,3,x-5,8,x+4,8,x+6,3); return;
            }
            var state=g.Save();
            g.TranslateTransform(x,3);
            g.ScaleTransform(1,open);
            Dot(Ink,0,0,9.5f,10.5f);
            Dot(Iris[coat],0,.5f,8,8.6f);
            Dot(Ink,facing*2,(float)p.LookY*1.1f-.7f,5.2f,7.2f);
            Dot(Color.White,facing*1.6f-2.7f,-4,2.35f,2.35f);
            Dot(Snow,3,2.8f,1,1);
            g.Restore(state);
        }
        void Effects()
        {
            if (sleep>.6f)
            {
                for (int i=0;i<2;i++)
                {
                    float s=(float)((p.Time*.5+i*.5)%1);
                    float x=20+s*14, y=-23-s*25, r=3+3*s;
                    for (int k=0;k<2;k++)
                    {
                        Color c=k==0?Snow:C(0x676296);
                        float w=k==0?6:3;
                        Line(c,w,x-r,y-r,x+r,y-r); Line(c,w,x+r,y-r,x-r,y+r); Line(c,w,x-r,y+r,x+r,y+r);
                    }
                }
            }
            if (dizzy>.18f)
            {
                for (int i=0;i<3;i++)
                {
                    double a=p.Time*5+i*2*Pi/3;
                    float x=33*S(a), y=-45+9*S(a+1.57);
                    Star(x,y,6);
                }
            }
            if (meow>.1f)
            {
                float y=-36-12*meow;
                Curve(Ink,10,43,y,40,y-10,33,y-6,43,y+2); Curve(Ink,10,43,y,47,y-10,53,y-6,43,y+2);
                Curve(Pink,6,43,y,40,y-10,33,y-6,43,y+2); Curve(Pink,6,43,y,47,y-10,53,y-6,43,y+2);
            }
            if (p.Busy>.18)
            {
                for (int i=0;i<3;i++)
                {
                    float x=(i-1)*12,y=-53-5*S(p.Time*6+i);
                    Dot(Ink,x,y,5,5); Dot(C(0x74e4c0),x,y,3,3);
                }
            }
        }
        void Star(float x,float y,float size)
        {
            var points=new PointF[8];
            for (int i=0;i<8;i++)
            {
                float k=i%2==0?size:size*.43f;
                points[i]=new PointF(x+k*S(i*Pi/4),y+k*S(i*Pi/4+Pi/2));
            }
            using (var b=Stroke(Ink,3)) g.DrawPolygon(b,points);
            using (var b=new SolidBrush(C(0xffd254))) g.FillPolygon(b,points);
        }
        public static Bitmap Portrait(int size) { return SimpleKitten.Portrait(size); }
    }
}