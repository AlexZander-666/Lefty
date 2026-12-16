using System;
using System.Windows;
using System.Windows.Media;

namespace Luobi;

internal sealed partial class TypingAvatar
{
    private void TravelPose(DrawingContext dc, Blocks stage, Pose pose, DpiScale dpi)
    {
        // Match foot cadence and direction to the actual window movement.
        double time = Math.Clamp(moveAge/4,0,1);
        double t = Math.Clamp((time-.07)/.86,0,1);
        double launch = Ease(Math.Min(time,1-time)/.07);
        int direction = TravelLeft ? -1 : 1;
        double speed = direction*Math.Sin(Math.Tau*t);
        pose = pose with { LookX = (int)Math.Round(28*speed) };
        if (pose.Move == IdleMove.Ride)
        {
            double distance = direction*(.5-.5*Math.Cos(Math.Tau*t));
            Dash(stage,pose,dc,dpi,speed,distance);
        }
        else if (pose.Move == IdleMove.Skate) Skate(stage,pose,dc,dpi,launch,speed,time,direction);
        else Fly(stage,pose,dc,dpi,launch,speed,time,direction);
    }

    // Map one anchor on the original silhouette to a point on the stage.
    private void TravelBody(DrawingContext dc,DpiScale dpi,Pose pose,double zoom,
        int anchorX,int anchorY,int x,int y,bool feet = true)
    {
        var bounds = new Rect(
            SpriteBounds.Left + (x-84-(anchorX-84)*zoom)*SpriteBounds.Width/1080,
            SpriteBounds.Top + (y-150-(anchorY-150)*zoom)*SpriteBounds.Height/900,
            SpriteBounds.Width*zoom,SpriteBounds.Height*zoom);
        var body = new Blocks(dc,bounds,dpi);
        Bolt(body,feet);
        Eyes(body,pose);
        Dress(body);
    }

    private void Dash(Blocks stage,Pose pose,DrawingContext dc,DpiScale dpi,double speed,double distance)
    {
        double effort = Ease(Math.Abs(speed)/.46);
        if (effort < .04)
        {
            TravelBody(dc,dpi,pose,1,557,967,557,967);
            return;
        }
        // Each foot becomes a loose spiral of pixels. The two strokes trail
        // half a stride apart and unwind at the turnaround, with no solid rim.
        int stride = (int)Math.Round(distance*144);
        double scale = 1-.119*effort;
        int bottom = 967-(int)Math.Round(96*effort);
        int center = 557+(int)Math.Round(speed*48);
        int cell = (int)Math.Round(6+4*effort);
        for (int side = -1; side <= 1; side += 2)
        {
            int phase = (stride+(side < 0 ? 0 : 8)) & 15;
            int x = center+side*104;
            int y = bottom-26-(int)(9*Math.Sin(phase*Math.Tau/16));
            stage.Box(x-13,bottom-5,x+13,y+6*cell,Ink);
            stage.Stamp(x-8*cell,y,cell,FootTrails.Frames[phase]);
        }
        if (Math.Abs(speed) > .35)
        {
            int sign = speed > 0 ? -1 : 1;
            int dust = center+sign*(211+pose.Frame%5*26);
            stage.Box(dust,973,dust+33,993,Mid);
            stage.Box(dust+sign*64,939,dust+sign*64+46,952,Shadow);
            stage.Box(dust+sign*121,1001,dust+sign*121+20,1021,Ink);
        }
        TravelBody(dc,dpi,pose,scale,557,967,center,bottom,false);
    }

    private static class FootTrails
    {
        internal static readonly string[][] Frames = Array.ConvertAll(
            new[] {0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15},Frame);

        private static string[] Frame(int phase)
        {
            var rows = new string[17];
            // Stamp the moving tip last; the thinnest part of the fading curl
            // stays open to the desktop instead of becoming a circular disk.
            Span<char> pixels = stackalloc char[17*17];
            pixels.Fill('.');
            for (int i = 0; i <= 54; i++)
            {
                double u = i/54d;
                double angle = phase*Math.Tau/16 + u*8.3;
                int x = 8+(int)Math.Round((1+u*6)*Math.Cos(angle));
                int y = 8+(int)Math.Round((1+u*6)*Math.Sin(angle));
                pixels[y*17+x] = u < .24 ? 'm' : '#';
                pixels[(y+1)*17+x] = '#';
                pixels[y*17+x+1] = u < .58 ? 's' : 'W';
                if (i > 48) pixels[(y+1)*17+x+1] = 'W';
            }
            for (int i = 0; i < rows.Length; i++) rows[i] = new string(pixels.Slice(i*17,17));
            return rows;
        }
    }

    private void Skate(Blocks stage,Pose pose,DrawingContext dc,DpiScale dpi,double launch,double speed,
        double time,int direction)
    {
        double tilt = Ease((time-.37)/.13)*(1-Ease((time-.50)/.13));
        int sole = 1022-(int)Math.Round(116*launch+40*tilt);
        int center = 557+(int)Math.Round(60*speed);
        var pivot = new Point(SpriteBounds.Left+(center-84)*SpriteBounds.Width/1080,
            SpriteBounds.Top+(sole-150)*SpriteBounds.Height/900);
        dc.PushTransform(new RotateTransform(-direction*tilt*11,pivot.X,pivot.Y));
        if (launch > .08)
        {
            int half = (int)Math.Round(260*launch);
            stage.Box(center-half,sole,center+half,sole+39,Ink);
            stage.Box(center-half,sole+9,center+half,sole+23,Light);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int truck = center+sign*(int)(167*launch), tip = center+sign*half;
                stage.Box(tip-23,sole-22,tip+23,sole+18,Ink);
                stage.Box(truck-23,sole+34,truck+23,sole+101,Ink);
                stage.Box(truck-35,sole+48,truck+35,sole+87,Ink);
                int pin = (pose.Frame%3-1)*7;
                stage.Box(truck-12+pin,sole+55,truck+12+pin,sole+79,Light);
            }
        }
        TravelBody(dc,dpi,pose,1-.17*launch,557,1022,center,sole);
        dc.Pop();
    }

    private void Fly(Blocks d,Pose pose,DrawingContext dc,DpiScale dpi,double launch,double speed,
        double time,int direction)
    {
        double turn = Ease((time-.35)/.30);
        double tuck = Ease((time-.30)/.12)*(1-Ease((time-.58)/.12));
        double beat = Math.Sin(pose.Frame*Math.Tau/8);
        double glide = Ease((time-.19)/.07)*(1-Ease((time-.29)/.05)) +
            Ease((time-.70)/.05)*(1-Ease((time-.80)/.07));
        double zoom = 1-launch*(.31+(accessory == null ? .05 : .09)*tuck);
        int y = 600+(int)Math.Round(launch*beat*18*(1-glide));
        int size = (int)Math.Round(launch*(20-9*tuck));
        double angle = direction*360*turn + speed*6;
        if (tuck > .4)
        {
            d.Stamp(148,307+pose.Frame%3*33,16,Flake);
            d.Stamp(1002,782-pose.Frame%3*33,16,Flake);
        }
        var pivot = new Point(SpriteBounds.Left+SpriteBounds.Width/2,
            SpriteBounds.Top+(y-150)*SpriteBounds.Height/900);
        dc.PushTransform(new RotateTransform(angle,pivot.X,pivot.Y));
        if (size > 6)
        {
            double pitch = ((.22+.65*beat)*(1-glide)+.27*glide)*(1-tuck);
            Feather(d,-1,y+57,size,pitch);
            Feather(d,1,y+57,size,pitch);
        }
        pose = pose with { LookY = (int)Math.Round(-18*beat), Heart = turn is > .4 and < .6 ? 1 : 0 };
        TravelBody(dc,dpi,pose,zoom,624,600,624,y);
        dc.Pop();
    }

    // Each column bends around the shoulder. The roots stay behind the
    // body while the three stepped feather tips sweep a much larger arc.
    private static readonly string[] Plume =
    [
        "..........######",
        ".......###WWWWW#",
        ".....##WWWWWWW#.",
        "....#WWWWWW###..",
        "...#WWWWss#WWW#.",
        "..#WWWWsWWWWW#..",
        ".#WWWWWWWW###...",
        "#WWWWss###WW#...",
        "#WWWsWWWWWW#....",
        "#WsWWWWWW##.....",
        ".#ssWWW##.......",
        "..#####........."
    ];

    private static void Feather(Blocks d,int side,int y,int size,double pitch)
    {
        for (int layer = 0; layer < 2; layer++)
        for (int i = 0; i < Plume[0].Length; i++)
        {
            int x = 624 + side*(156+i*size);
            int a = Math.Min(x,x+side*size);
            int top = y+((int)Math.Round(i*pitch)-8)*size;
            if (layer == 0)
            {
                int first = 0, last = Plume.Length;
                while (Plume[first][i] == '.') first++;
                while (Plume[last-1][i] == '.') last--;
                d.Box(a-size/3,top+first*size-size/3,a+size+size/3,top+last*size+size/3,Ink);
                continue;
            }
            for (int j = 0; j < Plume.Length;)
            {
                int start = j;
                char pixel = Plume[j++][i];
                while (j < Plume.Length && Plume[j][i] == pixel) j++;
                if (pixel != '.') d.Box(a,top+start*size,a+size,top+j*size,
                    pixel == '#' ? Ink : pixel == 'W' ? Light : Shadow);
            }
        }
    }
}
