using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
namespace KittyCursor
{
    internal static class ArtCheck
    {
        static void IconFile()
        {
            int[] sizes={16,24,32,48,64,128,256};
            using (var ico = new BinaryWriter(File.Create(@"build\Mochi.ico")))
            {
                ico.Write((short)0); ico.Write((short)1); ico.Write((short)sizes.Length);
                int offset=6+16*sizes.Length;
                var images = new List<byte[]>();
                foreach (int s in sizes)
                {
                    using (var bmp=CatArt.Portrait(s))
                    using (var ms=new MemoryStream())
                    {
                        bmp.Save(ms,ImageFormat.Png);
                        images.Add(ms.ToArray());
                        ico.Write((byte)s); ico.Write((byte)s); ico.Write((short)0);
                        ico.Write((short)1); ico.Write((short)32);
                        ico.Write((int)ms.Length); ico.Write(offset);
                        offset+=(int)ms.Length;
                    }
                }
                foreach (var data in images) ico.Write(data);
            }
        }
        static void Main()
        {
            IconFile();
            using (var panel=new Bitmap(1280,690))
            using (var g=Graphics.FromImage(panel))
            {
                g.Clear(Color.FromArgb(255,242,225));
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                for (int i=0;i<24;i++)
                {
                    int k=i%8, row=i/8;
                    double h=k*Math.PI/4;
                    var p=new Pose { GroundX=-53*Math.Sin(h), GroundY=53*Chase.FloorScale*Math.Cos(h), Yaw=h, Heading=h, Run=row==0?1:0,Sit=row>0?1:0,Gait=.9+i*1.2,Time=1.6,LeftPaw=row==2?1:0 };
                    float x=80+k*160-(float)p.GroundX*.78f,y=113+row*230-(float)(p.GroundY-48);
                    CatArt.AtPoint(g,x,y,101,new Options(),p);
                    g.FillEllipse(Brushes.White,x-5,y-5,10,10);
                    g.FillEllipse(Brushes.Red,x-3.5f,y-3.5f,7,7);
                }
                panel.Save(@"build\turns.png", ImageFormat.Png);
            }
            using(var b=new Bitmap(1140,750))
            using(var g=Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(254,243,224));
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                for(int row=0;row<5;row++) for(int i=0;i<6;i++)
                {
                    int k=i+row*6;
                    double h=row==1?4.0:row==2?Math.PI:row==3?1.24:2.1;
                    var p=new Pose { Sit=1, Yaw=h, GroundX=-53*Math.Sin(h),GroundY=53*Chase.FloorScale*Math.Cos(h) };
                    if(row==4)
                    {
                        p.Curl=i==0?0:i==1?.55:1;
                        p.Roll=i<3?0:(i-2)*Math.PI*.5;
                    }
                    else
                    {
                        double l=new double[]{0,.55,1,.5,0,0}[i];
                        double t=new double[]{0,0,0,.5,1,.5}[i];
                        if(row==1||row==3) { p.LiftLeft=l;p.LeftPaw=t; }
                        else { p.LiftRight=l;p.RightPaw=t; }
                    }
                    float x=92+i*190-(float)p.GroundX*.80f;
                    float y=68+row*150-(float)(p.GroundY-48)*1.09f;
                    CatArt.AtPoint(g,x,y,110,new Options(),p);
                    g.FillEllipse(Brushes.White,x-5,y-5,10,10);
                    g.FillEllipse(Brushes.Red,x-3.5f,y-3.5f,7,7);
                }
                b.Save(@"build\action.png",ImageFormat.Png);
            }
            using(var b=new Bitmap(1120,1020))
            using(var g=Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(254,243,224));
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                for(int row=0;row<6;row++) for(int i=0;i<7;i++)
                {
                    double h=row==0?0:row==1?Math.PI:row==2?Math.PI/2:row==3?-Math.PI/2:row==4?1.56:2.6;
                    var p=new Pose { Time=1+i*.11, Yaw=h, GroundX=-53*Math.Sin(h),GroundY=53*Chase.FloorScale*Math.Cos(h) };
                    if(row<4)
                    {
                        p.Curl=1;
                        p.RollDirection=new int[]{1,-1,2,-2}[row];
                        p.Roll=i*Math.PI/3*Math.Sign(p.RollDirection);
                    }
                    else if(i==6) { p.Dizzy=1; p.Sit=1; }
                    else
                    {
                        p.Sit=i==0?1:0;
                        p.RightPaw=1;
                        p.Push=i==1||i==2?1:0; p.Pull=i==4||i==5?1:0;
                        p.Gait=i*1.6; p.Run=.62*(p.Push+p.Pull);
                        double reach=53+p.Push*3-6*p.Pull;
                        p.GroundX=-reach*Math.Sin(h);p.GroundY=reach*Chase.FloorScale*Math.Cos(h);
                    }
                    float x=80+i*160+(float)(row>=4?24:0);
                    float y=110+row*170+(row>=4?23:0);
                    if(row<4) SimpleKitten.Draw(g,x,y-33,124,new Options(),p,false);
                    else
                    {
                        CatArt.AtPoint(g,x,y,102,new Options(),p);
                        g.FillEllipse(Brushes.White,x-5,y-5,10,10);
                        g.FillEllipse(Brushes.Red,x-3.5f,y-3.5f,7,7);
                    }
                }
                b.Save(@"build\gestures.png",ImageFormat.Png);
            }
            using(var b=new Bitmap(1200,1092))
            using(var g=Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(220,241,237));
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                for(int j=0;j<6;j++) for(int i=0;i<6;i++)
                {
                    var p=new Pose { Yaw=2.1, GroundX=-46, GroundY=-10, Time=3+i*.145, Sit=1 };
                    if(j<4)
                    {
                        p.Groom=j+1;
                        p.GroomWeight=1;
                        p.GroomT=new double[]{.155,.225,.31,.476,.56,.73}[i];
                        p.Blink=p.Groom==2 && i<3?.25:1;
                    }
                    else if(j==4)
                    {
                        p.Sit=0;p.Yaw=1.72;
                        if(i==0) {p.Stalk=1; p.HeadTilt=1;}
                        if(i==1||i==2) {p.Crouch=1; p.Wiggle=i==1?-1:1;}
                        if(i==3||i==4) p.Leap=i==3?.45:1;
                        if(i==5) p.Land=1;
                    }
                    else
                    {
                        if(i==0) p.Sleep=1;
                        if(i==1) p.Alert=p.Startle=1;
                        if(i==2||i==3) {p.Recoil=1;p.ShakeHead=i==2?-1:1;p.EdgeX=-1;}
                        if(i==4) {p.Flurry=p.LeftPaw=p.LiftRight=1;}
                        if(i==5) {p.Flurry=p.RightPaw=p.LiftLeft=1;}
                    }
                    float x=i*200+156,y=j*182+146;
                    CatArt.AtPoint(g,x,y,127,new Options { Coat=5, Outline=false },p);
                    g.FillEllipse(Brushes.White,x-5,y-5,10,10);
                    g.FillEllipse(Brushes.Red,x-3.5f,y-3.5f,7,7);
                }
                b.Save(@"build\habits.png",ImageFormat.Png);
            }
            Console.WriteLine("Generated motion boards and Windows icon.");
        }
    }
}