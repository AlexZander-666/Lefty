using System;
using System.Windows.Controls;
using Forms = System.Windows.Forms;
using D = System.Drawing;

namespace Luobi;

internal sealed partial class AvatarWindow
{
    private D.Rectangle? hopHome;
    private D.Rectangle hopWork;
    private D.Point lastPosition;

    // Physical coordinates keep the launch and landing points identical at
    // fractional scale. Three separate arcs include short planted intervals.
    internal static D.Point HopPosition(D.Rectangle home, D.Rectangle work, double time)
    {
        if (time <= .1 || time >= .94) return home.Location;
        int left = Math.Max(0, home.Left - work.Left), right = Math.Max(0, work.Right - home.Right);
        double distance = Math.Min(home.Width * 1.55, Math.Max(left, right)) * (right > left ? 1 : -1);
        int above = Math.Max(0,home.Top - work.Top), below = Math.Max(0,work.Bottom - home.Bottom);
        double height = above > home.Height * .4
            ? -Math.Min(above,home.Height * 1.16) : Math.Min(below,home.Height * .88);
        var (start,end,from,to,stretch) = time switch
        {
            < .46 => (.10,.40,0d,1d,1d),
            < .74 => (.46,.68,1d,.55,.65),
            _ => (.74,.94,.55,0d,.46)
        };
        double phase = Math.Clamp((time - start) / (end - start), 0, 1);
        int dx = (int)Math.Round(distance * (from + phase * (to - from)));
        int dy = (int)Math.Round(height * stretch * 4 * phase * (1-phase));
        return new D.Point(home.Left + dx,home.Top + dy);
    }

    internal static D.Point TripPosition(D.Rectangle home, D.Rectangle work, double time, TypingAvatar.IdleMove move)
    {
        if (move == TypingAvatar.IdleMove.Hop) return HopPosition(home,work,time);
        if (time is <= .07 or >= .93) return home.Location;
        double t = (time-.07)/.86;
        double left = home.Left-work.Left, right = work.Right-home.Right;
        double reach = Math.Min(Math.Max(left,right)*.92,work.Width*.64) * (right > left ? 1 : -1);
        double progress = .5 - .5*Math.Cos(Math.Tau*t);
        double x = home.Left + reach*progress;
        double y = home.Top;
        if (move == TypingAvatar.IdleMove.Fly)
        {
            // A broad loop, returning on a different arc after the somersault.
            double up = home.Top-work.Top, down = work.Bottom-home.Bottom;
            double altitude = Math.Min(Math.Max(up,down)*.9,work.Height*.52) * (up > down ? -1 : 1);
            y += altitude * Math.Sin(Math.PI*t) * (.68 + .32*Math.Sin(Math.Tau*t));
        }
        else
        {
            double bounce = Math.Min(home.Height*.12,Math.Max(0,home.Top-work.Top));
            y -= move == TypingAvatar.IdleMove.Skate
                ? bounce * Math.Max(0, 1-Math.Pow((t-.5)/.16,2))
                : bounce * Math.Abs(Math.Sin(8*Math.PI*t));
        }
        return new D.Point((int)Math.Round(x),(int)Math.Round(y));
    }

    private void Travel(double progress)
    {
        if (press != null) return;
        if (progress >= 1) { Land(); return; }
        if (!IsVisible || menuOpen || zoomQueued || saveZoom.IsEnabled ||
            figure.ReducedMotion || Speech?.IsOpen == true) return;
        if (hopHome == null)
        {
            if (progress > .1 || !Native.GetWindowRect(this.Handle(),out var r)) return;
            var home = D.Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
            hopWork = Forms.Screen.FromRectangle(home).WorkingArea;
            if (!hopWork.Contains(home)) return;
            figure.TravelLeft = home.Left-hopWork.Left >= hopWork.Right-home.Right;
            hopHome = home;
            lastPosition = home.Location;
        }
        MoveWithoutFocus(TripPosition(hopHome.Value,hopWork,progress,figure.IdleAction));
    }

    private void MoveWithoutFocus(D.Point point)
    {
        if (point == lastPosition || this.Handle() == 0) return;
        if (Native.SetWindowPos(this.Handle(),0,point.X,point.Y,0,0,0x15)) lastPosition = point;
    }

    private void Land()
    {
        if (hopHome is not { } home) return;
        MoveWithoutFocus(home.Location);
        hopHome = null;
    }

    private void AddWardrobe(ContextMenu menu)
    {
        var wardrobe = new MenuItem { Header = L("换装", "Wardrobe") };
        foreach (var (costume,zh,en) in new[]
        {
            (TypingAvatar.Outfit.None,"原样","Original"),
            (TypingAvatar.Outfit.Santa,"圣诞帽","Santa hat"),
            (TypingAvatar.Outfit.Spring,"新春帽","Spring Festival hat"),
            (TypingAvatar.Outfit.Scarf,"围巾","Scarf"),
            (TypingAvatar.Outfit.Detective,"侦探帽","Detective cap"),
            (TypingAvatar.Outfit.Scholar,"学士帽","Graduation cap"),
            (TypingAvatar.Outfit.Night,"睡帽","Nightcap"),
            (TypingAvatar.Outfit.Crown,"皇冠","Crown"),
            (TypingAvatar.Outfit.Headphones,"耳机","Headphones")
        })
        {
            var item = new MenuItem
            {
                Header = L(zh,en), Tag = costume,
                IsChecked = (!options.Portrait || portrait == null) && SelectedAccessory == null && options.Costume == costume
            };
            item.Click += (_,_) => Change(options with { Costume = costume, Portrait = false, ExtraOutfit = null });
            wardrobe.Items.Add(item);
        }
        AddDownloaded(menu, wardrobe, true);
        menu.Items.Add(wardrobe);
    }

    private void AddActions(ContextMenu menu)
    {
        var play = new MenuItem { Header = L("来个活儿", "Do a trick"), IsEnabled = !figure.ReducedMotion };
        foreach (var (move,zh,en) in new[]
        {
            (TypingAvatar.IdleMove.Ride,"小短腿开转","Whirlwind dash"),
            (TypingAvatar.IdleMove.Skate,"滑一圈","Skate break"),
            (TypingAvatar.IdleMove.Fly,"空中翻个跟头","Loop the loop"),
            (TypingAvatar.IdleMove.Flip,"原地翻跟头","Flip in place"),
            (TypingAvatar.IdleMove.Headstand,"倒栽葱","Head over heels"),
            (TypingAvatar.IdleMove.Box,"躲进纸箱","Box hideout"),
            (TypingAvatar.IdleMove.Sneeze,"打个喷嚏","Achoo"),
            (TypingAvatar.IdleMove.Battery,"没电了","Low battery"),
            (TypingAvatar.IdleMove.Hop,"弹弹弹","Triple bounce"),
            (TypingAvatar.IdleMove.Spark,"突然来电","Power surge"),
            (TypingAvatar.IdleMove.Peek,"偷偷瞄一眼","Peekaboo"),
            (TypingAvatar.IdleMove.Nap,"眯五分钟","Power nap"),
            (TypingAvatar.IdleMove.Sip,"嘬一口","Take a sip"),
            (TypingAvatar.IdleMove.Read,"假装很忙","Look busy"),
            (TypingAvatar.IdleMove.Doodle,"随手画两笔","Doodle"),
            (TypingAvatar.IdleMove.Stretch,"伸个大懒腰","Big stretch"),
            (TypingAvatar.IdleMove.Snow,"下雪啦","Snow day"),
            (TypingAvatar.IdleMove.Watch,"几点下班","Clock watch")
        })
        {
            var item = new MenuItem { Header = L(zh,en), Tag = move };
            item.Click += (_,_) =>
            {
                menu.IsOpen = false;
                PauseChat();
                figure.TryIdle(move,requested:true);
            };
            play.Items.Add(item);
        }
        AddDownloaded(menu, play, false);
        menu.Items.Add(play);
    }
}
