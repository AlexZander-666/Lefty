using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Luobi;

// The five folds follow assets/Mark.svg. Draw just the mark on a transparent
// surface and move the reflection along the three strokes of the Z.
internal sealed class LaunchLight : FrameworkElement
{
    internal const double Duration = 1.6;
    internal const double Size = 184;

    internal LaunchLight()
    {
        Width = Height = Size;
        Effect = new DropShadowEffect
        {
            Color = Color.FromRgb(22, 29, 43), BlurRadius = 11, ShadowDepth = 3, Direction = 270, Opacity = .36
        };
    }

    private static readonly DependencyProperty SecondsProperty = DependencyProperty.Register(
        nameof(Seconds), typeof(double), typeof(LaunchLight),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender,
            (target, e) => ((LaunchLight)target).Frame?.Invoke((double)e.NewValue)));

    internal double Seconds
    {
        get => (double)GetValue(SecondsProperty);
        set => SetValue(SecondsProperty, value);
    }

    internal event Action<double>? Frame;
    internal void Play(Action finish)
    {
        var run = new DoubleAnimation(0, Duration, TimeSpan.FromSeconds(Duration));
        Timeline.SetDesiredFrameRate(run, 30);
        run.Completed += (_, _) => finish();
        BeginAnimation(SecondsProperty, run);
    }

    internal void Stop() => BeginAnimation(SecondsProperty, null);

    private static readonly Geometry Upper = Geometry.Parse("M72 597 C212 182 550 348 1195 94 C716 516 302 395 72 597 Z");
    private static readonly Geometry Lower = Geometry.Parse("M70 1200 C263 892 442 727 594 728 C837 730 1015 706 1140 618 C732 1100 421 596 70 1200 Z");
    private static readonly Geometry Return = Geometry.Parse("M72 597 Q228 469 485 496 Q610 505 580 537 L1195 94 L390 348 Z");
    private static readonly Geometry Tail = Geometry.Parse("M70 1200 Q320 996 621 829 L385 788 Z");
    private static readonly Geometry Slash = Geometry.Parse("M1195 94 L554 730 Q513 774 290 935 L70 1200 C228 980 311 790 580 533 Q850 280 1195 94 Z");
    private static readonly Brush Wing = Silver(0xabb0bc, 0xffffff, 0xd5dae2);
    private static readonly Brush Face = Silver(0x858d9e, 0xf8f9ff, 0xafb6c5);
    private static readonly Brush Under = Silver(0x636b7c, 0xa9afbb, 0xe1e4eb);
    private static readonly Pen Edge = new(new SolidColorBrush(Color.FromArgb(105, 75, 82, 99)), 5)
        { LineJoin = PenLineJoin.Round };

    private static Brush Silver(int start, int center, int end)
    {
        static Color Rgb(int n) => Color.FromRgb((byte)(n >> 16), (byte)(n >> 8), (byte)n);
        var gradient = new LinearGradientBrush(Rgb(start), Rgb(end), new Point(.1, .1), new Point(.88, .93));
        gradient.GradientStops.Add(new GradientStop(Rgb(center), .49));
        gradient.Freeze();
        return gradient;
    }

    internal static double Ease(double t, double start, double end)
    {
        double u = Math.Clamp((t - start) / (end - start), 0, 1);
        return u * u * (3 - 2 * u);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double t = Seconds;
        if (t <= 0 || t >= Duration) return;
        double size = Math.Min(RenderSize.Width, RenderSize.Height) / 1280;
        double scale = .90 + .10 * Ease(t, 0, .4) - .045 * Ease(t, 1.1, Duration);
        dc.PushTransform(new ScaleTransform(size, size));
        dc.PushTransform(new ScaleTransform(scale, scale, 640, 640));
        dc.PushOpacity(Ease(t, 0, .4) * (1 - Ease(t, 1.1, Duration)));
        dc.DrawGeometry(Under, Edge, Return);
        dc.DrawGeometry(Under, Edge, Tail);
        dc.DrawGeometry(Face, Edge, Slash);
        dc.DrawGeometry(Wing, Edge, Upper);
        dc.DrawGeometry(Wing, Edge, Lower);

        // A single cool silver highlight. The leading edge enters the next
        // fold just before the previous one clears the corner.
        void Glint(Geometry surface, Point from, Point to, double start, double end)
        {
            if (t < start || t >= end) return;
            var direction = to - from;
            var center = from + direction * (1.48 * (t - start) / (end - start) - .24);
            var radius = direction * .23;
            var light = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = center - radius, EndPoint = center + radius
            };
            light.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            light.GradientStops.Add(new GradientStop(Color.FromArgb(210, 103, 126, 163), .31));
            light.GradientStops.Add(new GradientStop(Colors.White, .52));
            light.GradientStops.Add(new GradientStop(Color.FromRgb(218, 235, 255), .64));
            light.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            dc.DrawGeometry(light, null, surface);
        }
        Glint(Upper, new Point(72, 597), new Point(1195, 94), .4, .66);
        Glint(Slash, new Point(1195, 94), new Point(70, 1200), .56, .94);
        Glint(Lower, new Point(70, 1200), new Point(1140, 618), .84, 1.1);
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }
}
