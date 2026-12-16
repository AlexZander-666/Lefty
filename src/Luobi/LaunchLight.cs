using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Luobi;

// Retain the two pixel poses. Only position and opacity animate.
internal sealed class LaunchLight : FrameworkElement
{
    internal const double Duration = 1.6;
    internal const double Size = 184;

    internal LaunchLight()
    {
        Width = Height = Size;
        RenderOptions.SetEdgeMode(this,EdgeMode.Aliased);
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

    private static readonly DrawingGroup Open = TypingAvatar.Emblem(false);
    private static readonly DrawingGroup Blink = TypingAvatar.Emblem(true);

    internal static double Ease(double t, double start, double end)
    {
        double u = Math.Clamp((t - start) / (end - start), 0, 1);
        return u * u * (3 - 2 * u);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double t = Seconds;
        if (t <= 0 || t >= Duration) return;
        double lift = t < .42 ? 16 * (1-Ease(t,0,.42)) : 0;
        double hop = t is >= .42 and < .95 ? Math.Sin((t-.42)/.53 * Math.PI) * 11 : 0;
        dc.PushTransform(new TranslateTransform(0,Math.Round(lift-hop)));
        dc.PushOpacity(Ease(t,0,.36) * (1-Ease(t,1.1,Duration)));
        dc.DrawDrawing(t is > .91 and < 1.05 ? Blink : Open);
        dc.Pop();
        dc.Pop();
    }
}
