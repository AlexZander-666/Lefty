using System;
using System.Windows;
using System.Windows.Media;

namespace Luobi;

internal sealed partial class TypingAvatar
{
    private void PlayTrick(DrawingContext dc, Blocks stage, Pose pose, DpiScale dpi)
    {
        double t = Math.Min(1,moveAge/4);
        double Ramp(double start,double end) => Ease((t-start)/(end-start));
        double Hold(double a,double b,double c,double d) => Ramp(a,b)-Ramp(c,d);
        int X(double x) => (int)Math.Round(x);
        Point Map(double x,double y) => new(SpriteBounds.Left+(x-84)*SpriteBounds.Width/1080,
            SpriteBounds.Top+(y-150)*SpriteBounds.Height/900);

        // Keep the soles planted during anticipation and recovery. The head
        // and hat share the same transform so accessories follow the tumble.
        void Body(double scaleX,double scaleY,double floor,double angle=0,double sway=0,bool kick=false)
        {
            Point pivot = Map(624+sway,floor-422*scaleY);
            var bounds = new Rect(pivot.X-SpriteBounds.Width*scaleX/2,pivot.Y-SpriteBounds.Height*scaleY/2,
                SpriteBounds.Width*scaleX,SpriteBounds.Height*scaleY);
            if (angle != 0) dc.PushTransform(new RotateTransform(angle,pivot.X,pivot.Y));
            var sprite = new Blocks(dc,bounds,dpi);
            Bolt(sprite,!kick);
            Eyes(sprite,pose);
            Dress(sprite);
            if (kick)
            {
                int wiggle = X(63*Math.Sin(t*65));
                sprite.Box(441,952,475,1024+wiggle,Ink);
                sprite.Box(637,952,671,1024-wiggle,Ink);
                Hand(sprite,458+wiggle/3,1024+wiggle);
                Hand(sprite,654-wiggle/3,1024-wiggle);
            }
            if (angle != 0) dc.Pop();
        }
        void Pop(int x,int y,int size)
        {
            if (size > 1) stage.Stamp(x,y,size,Flake);
        }

        switch (pose.Move)
        {
            case IdleMove.Flip:
            {
                double tuck = Hold(.13,.29,.55,.70);
                double squash = Hold(.02,.12,.14,.22)+Hold(.62,.70,.71,.81);
                double air = Math.Clamp((t-.15)/.54,0,1);
                double altitude = 4*air*(1-air);
                double turn = Ramp(.20,.64);
                double scale = 1-.36*tuck;
                pose = pose with { Heart = t is > .72 and < .91 ? 1 : 0 };
                Body(scale+.14*squash,scale-.26*squash,1022-215*altitude,360*turn);
                int width = X(146-74*altitude);
                stage.Box(590-width,1025,590+width,1040,Mid);
                Pop(201,533,X(tuck*19));
                Pop(986,366,X(tuck*17));
                break;
            }
            case IdleMove.Headstand:
            {
                double stuck = Hold(.09,.34,.72,.93);
                double air = Hold(.05,.23,.24,.34)+Hold(.72,.81,.82,.96);
                double spin = Ramp(.11,.31)+Ramp(.76,.93);
                double shake = Hold(.34,.4,.68,.74);
                bool kicking = t is > .33 and < .74;
                double scale = 1-.24*stuck-.23*air;
                pose = pose with { Blink = t is > .29 and < .41 or > .85 and < .92 };
                double sink = Costume == Outfit.None && accessory == null ? 75 : -13;
                Body(scale,scale,1022+sink*stuck-air*200,spin*180+shake*Math.Sin(t*43)*5,0,kicking);
                if (kicking)
                {
                    int grass = X(12+10*Math.Sin(t*55));
                    stage.Box(427,1010,781,1035,Ink);
                    stage.Box(383,990-grass,430,1010,Mid);
                    stage.Box(779,990+grass,823,1020+grass,Mid);
                    Pop(321,408,12+pose.Frame%4);
                    Pop(852,338,10+pose.Frame%5);
                }
                break;
            }
            case IdleMove.Box:
            {
                double box = Hold(0,.17,.82,1);
                double hide = Hold(.12,.29,.65,.82);
                double peek = Hold(.34,.42,.53,.60);
                int top = X(1020-310*box);
                int dx = X(18*Math.Sin(t*59)*(hide-peek));
                pose = pose with { LookX = t < .48 ? -34 : 34 };
                Body(1-.53*hide,1-.55*hide,1022+155*hide-165*peek,0,dx);
                if (box < .03) break;
                stage.Box(271+dx,top,939+dx,1030,Ink);
                stage.Box(301+dx,top+27,909+dx,1005,Shadow);
                stage.Box(553+dx,top+15,648+dx,1005,Light);
                stage.Box(254+dx,top,954+dx,top+46,Ink);
                stage.Box(181+dx,top-46,307+dx,top+5,Ink);
                stage.Box(903+dx,top-46,1029+dx,top+5,Ink);
                if (box == 1)
                {
                    stage.Stamp(745+dx,802,14,Flash);
                    stage.Box(333+dx,947,473+dx,970,Mid);
                }
                break;
            }
            case IdleMove.Sneeze:
            {
                double inhale = Hold(.02,.29,.31,.37)+.62*Hold(.53,.66,.68,.74);
                double recoil = Hold(.29,.37,.4,.51)+Hold(.66,.74,.78,.92);
                pose = pose with { Blink = inhale > .8 || recoil > .2 };
                Body(1-.18*inhale-.05*recoil,1-.08*inhale-.36*recoil,1022,0,
                    -55*inhale+99*recoil+inhale*12*Math.Sin(t*110));
                if (recoil > .1)
                {
                    Pop(314-X(179*recoil),722,X(20*recoil));
                    Pop(324-X(102*recoil),576,X(14*recoil));
                    Pop(408-X(181*recoil),896,X(11*recoil));
                }
                break;
            }
            case IdleMove.Battery:
            {
                double flat = Hold(.06,.28,.74,.87);
                double spring = Hold(.77,.87,.88,.98);
                pose = pose with { Blink = flat > .65, Heart = spring > .6 ? 1 : 0 };
                Body(1+.13*flat-.1*spring,1-.73*flat-.09*spring,1022-56*spring);
                if (flat < .3) break;
                stage.Box(387,351,822,561,Ink);
                stage.Box(820,407,862,504,Ink);
                stage.Box(416,382,793,532,Light);
                int level = X(4*Ramp(.3,.74));
                for (int i=0;i<level;i++) stage.Box(439+i*89,408,506+i*89,509,Ink);
                if (level == 0 && pose.Frame%6 < 3) stage.Box(439,408,506,509,Mid);
                if (level == 4) Pop(894,302,20);
                break;
            }
        }
    }
}
