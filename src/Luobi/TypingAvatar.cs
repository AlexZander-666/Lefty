using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Luobi;

// Only animation signals enter this element, never text or key codes.
internal sealed partial class TypingAvatar : FrameworkElement
{
    private static readonly Brush Ink = Paint(53,53,53), Skin = Brushes.White;
    private static readonly Brush Keycap = Paint(174,174,174), Light = Brushes.White;
    private static class PortraitArt
    {
        internal static readonly Pen Edge = Stroke(Ink, 2.8), Fine = Stroke(Ink, 2.1);
        internal static readonly Geometry Keyboard = Geometry.Parse(
            "M14,74 Q15,71 20,71 H100 Q105,71 106,74 L114,91 Q116,97 109,97 H11 Q4,97 6,91 Z");
    }
    private static Pen Edge => PortraitArt.Edge;
    private static Pen Fine => PortraitArt.Fine;
    private readonly DispatcherTimer clock = new(DispatcherPriority.Background);
    private long lastFrame;
    private double idle = 2, reach, leftAge = 1, rightAge = 1, petAge = 1;
    private double? nextLeft, nextRight;
    private double blinkIn = NextBlink(), blinkOpen = 1, delight;
    private double left, right, breathPhase, typingBlend;
    internal double BodyBlend => typingBlend;
    internal double LeftPress => left;
    internal double RightPress => right;
    private Vector gaze, target;
    private Brush accent = Brushes.White;
    private ImageBrush? photo;
    internal enum IdleMove { None, Nap, Sip, Peek, Doodle, Read, Spark, Stretch, Snow, Watch, Flip, Headstand, Box, Sneeze, Battery, Hop, Ride, Fly, Skate, Extra }
    private LeftyClip? extra, accessory;
    private double costumeAge;
    internal void Wear(LeftyClip? clip)
    {
        accessory = clip;
        costumeAge = 0;
        InvalidateVisual();
    }
    internal event Action<double>? TravelProgress;
    internal bool TravelEnabled { get; set; } = true;
    internal bool TravelLeft { get; set; } = true;
    private IdleMove nextTrip = IdleMove.Hop;
    private static bool Travels(IdleMove activity) => activity is IdleMove.Hop or IdleMove.Ride or IdleMove.Fly or IdleMove.Skate;
    private IdleMove move;
    private bool idleMovesEnabled = true;
    private IdleMove nextMove = IdleMove.Flip;
    private int untilTrip;
    internal bool ReducedMotion { get; }
    internal bool Running => clock.IsEnabled;
    private double moveAge, returnTime, idleDelay = FirstMoveDelay();
    private const double ReturnDuration = .105;
    internal IdleMove IdleAction => returnTime > 0 ? IdleMove.None : move;
    internal bool CanChat => photo == null && move == IdleMove.None && idle >= 2 && petAge >= 1;
    internal bool IdleMovesEnabled
    {
        get => idleMovesEnabled;
        set
        {
            if (value == idleMovesEnabled) return;
            idleMovesEnabled = value;
            ResetIdle();
            InvalidateVisual();
        }
    }

    public TypingAvatar() : this(!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) { }

    internal TypingAvatar(bool reducedMotion)
    {
        ReducedMotion = reducedMotion;
        RenderOptions.SetEdgeMode(this,EdgeMode.Aliased);
        clock.Tick += (_, _) => Step();
        Loaded += (_, _) => Animate();
        Unloaded += (_, _) => { clock.Stop(); ResetIdle(); };
        IsVisibleChanged += (_, _) => Animate();
    }

    private void Animate()
    {
        ResetIdle();
        if (ReducedMotion || !IsVisible || !IsLoaded) { clock.Stop(); return; }
        lastFrame = Environment.TickCount64;
        left = right = reach = typingBlend = delight = 0;
        leftAge = rightAge = petAge = 1;
        nextLeft = nextRight = null;
        untilTrip = 0;
        idle = 2;
        InvalidateVisual();
        Pace();
        clock.Start();
    }

    private void Step()
    {
        long now = Environment.TickCount64;
        double dt = Math.Clamp((now - lastFrame) * .001, .001, .25);
        lastFrame = now;
        Advance(dt);
    }

    private static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static double NextBlink() => 2.6 + Random.Shared.NextDouble() * 3.4;
    private static double FirstMoveDelay() => 3 + Random.Shared.NextDouble();

    private void ResetIdle()
    {
        bool hopping = Travels(IdleAction);
        move = IdleMove.None;
        returnTime = moveAge = 0;
        idleDelay = FirstMoveDelay();
        if (hopping) TravelProgress?.Invoke(1);
    }

    internal bool TryIdle(IdleMove activity, bool requested = false, LeftyClip? clip = null)
    {
        if (ReducedMotion || photo != null || activity == IdleMove.None) return false;
        if ((activity == IdleMove.Extra) != (clip != null)) return false;
        if (requested)
        {
            ResetIdle();
            idle = 2;
            petAge = leftAge = rightAge = 1;
            nextLeft = nextRight = null;
            left = right = typingBlend = reach = delight = 0;
            InvalidateVisual();
        }
        else if (!idleMovesEnabled || !CanChat || Travels(activity) && !TravelEnabled) return false;
        extra = clip;
        move = activity;
        moveAge = 0;
        if (Travels(activity))
        {
            nextTrip = activity == IdleMove.Skate ? IdleMove.Hop : activity + 1;
            untilTrip = 1;
            TravelProgress?.Invoke(0);
        }
        else if (activity != IdleMove.Extra)
        {
            untilTrip = Math.Max(0,untilTrip-1);
            nextMove = activity == IdleMove.Battery ? IdleMove.Nap : activity + 1;
        }
        Pace();
        return true;
    }

    internal void InterruptIdle()
    {
        if (move != IdleMove.None && returnTime == 0)
        {
            returnTime = ReturnDuration;
            if (Travels(move)) TravelProgress?.Invoke(1);
        }
        if (idle >= 2) idleDelay = FirstMoveDelay();
    }

    // Only local avatar events advance this sequence. In particular, no
    // system idle query or keyboard hook is needed to decide when to play.
    private void AdvanceIdle(double dt)
    {
        if (move == IdleMove.None)
        {
            if (idleMovesEnabled && CanChat && (idleDelay -= dt) <= 0)
                TryIdle(untilTrip == 0 && TravelEnabled ? nextTrip : nextMove);
            return;
        }
        if (returnTime > 0)
        {
            returnTime = Math.Max(0, returnTime - dt);
            if (returnTime == 0) move = IdleMove.None;
            return;
        }
        moveAge += dt;
        if (moveAge < 4)
        {
            if (Travels(move)) TravelProgress?.Invoke(moveAge/4);
            return;
        }
        bool landed = Travels(move);
        move = IdleMove.None;
        idleDelay = 9 + 9 * Random.Shared.NextDouble();
        if (landed) TravelProgress?.Invoke(1);
    }

    private const double ReleaseStart = .075, ReleaseTime = .057;
    private static double Pressure(ref double age, ref double? next, double dt)
    {
        age += dt;
        if (next is double due)
        {
            if (due > dt) next = due - dt;
            else
            {
                age = dt - due;
                next = null;
            }
        }
        return Ease(age / .035) * (1 - Ease((age - ReleaseStart) / ReleaseTime));
    }

    internal void Advance(double dt)
    {
        if (ReducedMotion || !double.IsFinite(dt) || dt <= 0) return;
        if (accessory != null) costumeAge = (costumeAge + dt) % (accessory.Frames.Length / (double)accessory.Fps);
        // Split a step crossing the idle threshold. Reversing partway home preserves the current pose.
        double active = Math.Clamp(1.12 - idle, 0, dt);
        idle += dt;
        reach = Math.Max(0, Math.Min(1, reach + active / .135) - (dt - active) / .42);
        typingBlend = Ease(reach);
        left = Pressure(ref leftAge, ref nextLeft, dt);
        right = Pressure(ref rightAge, ref nextRight, dt);

        // Phase-based breathing adapted from qianyiai/KuroCat 94a5bf3a, src/plazaSprite2dRenderer.ts.
        breathPhase = (breathPhase + dt * 2.35) % Math.Tau;
        gaze += (target - gaze) * (1 - Math.Exp(-dt * 10));
        petAge += dt;
        delight = Ease(petAge / .12) * (1 - Ease((petAge - .46) / .41));
        blinkIn -= dt;
        if (blinkIn < -.18) blinkIn = NextBlink();
        blinkOpen = 1 - Ease(-blinkIn / .055) + Ease((-blinkIn - .075) / .105);
        AdvanceIdle(dt);
        Pace();
        if (photo != null || CurrentPose() != painted) InvalidateVisual();
    }

    private void Pace()
    {
        bool striking = nextLeft != null || nextRight != null || leftAge < .14 || rightAge < .14 ||
            idle < .15 || idle is >= 1 and < 1.55;
        bool moving = move != IdleMove.None || accessory?.Frames.Length > 1 || blinkIn < .22 || petAge < .88 || (target - gaze).LengthSquared > .01;
        var interval = TimeSpan.FromMilliseconds(striking ? 16 : Travels(move) || move is IdleMove.Flip or IdleMove.Headstand ? 33 : moving ? 70 : 200);
        if (clock.Interval != interval) clock.Interval = interval;
    }

    internal void Tap(bool left)
    {
        if (ReducedMotion) return;
        InterruptIdle();
        // Don't count the elapsed portion of an idle timer tick as part of the attack.
        if (clock.Interval.TotalMilliseconds > 16) lastFrame = Environment.TickCount64;
        idle = 0;
        // Schedule at most one future stroke per side.
        ref double? next = ref (left ? ref nextLeft : ref nextRight);
        if (next == null)
        {
            double age = left ? leftAge : rightAge;
            double otherStart = left ? nextRight ?? -rightAge : nextLeft ?? -leftAge;
            double wait = photo == null ? Math.Max(0, .115 - reach * .135) : 0;
            next = Math.Max(Math.Max(wait, returnTime), Math.Max(ReleaseStart + ReleaseTime - age, otherStart + .078));
        }
        Pace();
    }

    internal void Pet()
    {
        if (ReducedMotion) return;
        lastFrame = Environment.TickCount64;
        InterruptIdle();
        petAge = 0;
        Pace();
    }

    internal void Look(double x, double y)
    {
        if (ReducedMotion) return;
        target = new Vector(Math.Clamp(x, -1, 1), Math.Clamp(y, -1, 1));
        Pace();
    }

    internal void Customize(Color color, ImageSource? portrait)
    {
        ResetIdle();
        SetPalette(color);
        RenderOptions.SetEdgeMode(this,portrait == null ? EdgeMode.Aliased : EdgeMode.Unspecified);
        photo = portrait == null ? null : new ImageBrush(portrait) { Stretch = Stretch.Uniform };
        InvalidateVisual();
    }

    private static Brush Paint(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Pen Stroke(Brush color, double width)
    {
        var pen = new Pen(color, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double scale = Math.Min(1, Math.Min(availableSize.Width / 96, availableSize.Height / 80));
        return new Size(96 * scale, 80 * scale);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (photo == null) { DrawLefty(dc); return; }
        double scale = Math.Min(ActualWidth / 120, ActualHeight / 100);
        if (scale <= 0) return;
        dc.PushTransform(new TranslateTransform((ActualWidth - 120 * scale) / 2, (ActualHeight - 100 * scale) / 2));
        dc.PushTransform(new ScaleTransform(scale, scale));
        double nod = delight * (1 + Math.Cos((petAge - .15) * 14));
        double bob = .62 * Math.Sin(breathPhase) + .72 * Math.Max(left, right) + nod;
        dc.DrawRoundedRectangle(accent, Edge, new Rect(24, 52 + bob, 72, 33), 18, 18);
        dc.DrawLine(Fine, new Point(54, 61 + bob), new Point(55, 69));
        dc.DrawLine(Fine, new Point(66, 61 + bob), new Point(65, 69));
        dc.PushTransform(new TranslateTransform(gaze.X * 3, bob + gaze.Y * 1.2));
        dc.PushTransform(new RotateTransform((right - left) * 3 + gaze.X * 3, 60, 56));
        dc.DrawRectangle(photo, null, new Rect(28, 3, 64, 64));
        dc.Pop();
        dc.Pop();
        DrawPortraitKeyboard(dc);
        dc.Pop();
        dc.Pop();
    }

    private void DrawPortraitKeyboard(DrawingContext dc)
    {
        dc.DrawGeometry(Keycap, Edge, PortraitArt.Keyboard);
        dc.DrawLine(Fine, new Point(8, 93), new Point(112, 93));
        for (int i = 0; i < 9; ++i)
        {
            double press = i == 1 ? left : i == 7 ? right : 0;
            dc.DrawRoundedRectangle(press > .5 ? accent : Light, Fine, new Rect(16 + i * 10, 75 + 2 * press, 8, 6), 2, 2);
            if (i is < 3 or > 5)
                dc.DrawRoundedRectangle(Light, Fine, new Rect(13 + i * 10.5, 84, 10, 6), 2, 2);
        }
        dc.DrawRoundedRectangle(Light, Fine, new Rect(46, 84, 28, 6), 2, 2);
        Hand(30, left);
        Hand(90, right);

        void Hand(double x, double press)
        {
            double y = 65 + 6 * press;
            dc.DrawEllipse(accent, Edge, new Point(x, y - 4), 12, 9);
            dc.DrawRoundedRectangle(Skin, Edge, new Rect(x - 10, y - 5, 20, 14), 7, 7);
            dc.DrawLine(Fine, new Point(x - 3, y + 6), new Point(x - 3, y + 8));
            dc.DrawLine(Fine, new Point(x + 3, y + 6), new Point(x + 3, y + 8));
        }
    }
}
