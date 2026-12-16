using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Luobi;

internal partial class TipWindow : Window
{
    private readonly bool english;
    private BitmapImage? alipay, wechat;

    internal TipWindow(Desk owner, Appearance appearance)
    {
        InitializeComponent();
        Owner = owner;
        english = appearance.English;
        Palette.Apply(this, appearance);
        Resources[typeof(Button)] = owner.Resources[typeof(Button)];
        var area = ShapeLayout.WorkArea(owner);
        Height = Math.Min(706, area.Height);
        Width = Math.Min(area.Width, Math.Clamp((Height - 154) * .735 + 62, 310, 468));
        Thanks.Text = english ? "Thanks! Have a lovely day!" : "谢啦，祝你天天开心哦！";
        Loaded += (_, _) => Select(Alipay);
        ContentRendered += (_, _) =>
        {
            if (SystemParameters.ClientAreaAnimation) PlayThanks();
        };
    }

    // A single beat on opening. No payment events or timers, and no changes
    // to the bounds of the two tabs or to the scannable region.
    internal void PlayThanks()
    {
        static DoubleAnimation Ease(double from, double to, int ms, int delay = 0) =>
            new(from, to, TimeSpan.FromMilliseconds(ms))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
        var beat = new DoubleAnimationUsingKeyFrames();
        foreach (var (ms, scale) in new[] { (0,.78), (210,1.19), (390,.96), (540,1.07), (780,1.0) })
            beat.KeyFrames.Add(new SplineDoubleKeyFrame(scale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),
                new KeySpline(.3,.04,.25,1)));
        var size = new ScaleTransform();
        var lift = new TranslateTransform();
        Pulse.RenderTransform = new TransformGroup { Children = { size, lift } };
        size.BeginAnimation(ScaleTransform.ScaleXProperty, beat);
        size.BeginAnimation(ScaleTransform.ScaleYProperty, beat);
        lift.BeginAnimation(TranslateTransform.YProperty, Ease(5,0,420));
        var text = new TranslateTransform();
        Thanks.RenderTransform = text;
        text.BeginAnimation(TranslateTransform.YProperty, Ease(7,0,560));
        Thanks.BeginAnimation(OpacityProperty, Ease(.25,1,450));

        var glint = Geometry.Parse("M0 -5Q0 0 5 0Q0 0 0 5Q0 0 -5 0Q0 0 0 -5Z");
        var rose = new SolidColorBrush(Color.FromRgb(255,103,124));
        var gold = new SolidColorBrush(Color.FromRgb(244,169,60));
        foreach (var (dx,dy,delay,radius) in new[] { (-17,-12,135,1d), (13,-17,190,.83), (20,4,255,.72),
            (-19,7,220,.54), (10,17,340,.46) })
        {
            var offset = new TranslateTransform();
            var star = new System.Windows.Shapes.Path
            {
                Data = glint, Fill = dx * dy > 0 ? gold : rose, Opacity = 0,
                RenderTransform = new TransformGroup { Children = { new ScaleTransform(radius,radius), offset } }
            };
            Canvas.SetLeft(star,23);
            Canvas.SetTop(star,21);
            HeartField.Children.Add(star);
            offset.BeginAnimation(TranslateTransform.XProperty, Ease(dx*.52,dx,640,delay));
            offset.BeginAnimation(TranslateTransform.YProperty, Ease(dy*.52,dy,640,delay));
            var shimmer = Ease(0,1,275,delay);
            shimmer.AutoReverse = true;
            shimmer.Completed += (_,_) => HeartField.Children.Remove(star);
            star.BeginAnimation(OpacityProperty,shimmer);
        }
    }

    private void Select(Button button)
    {
        var other = button == Alipay ? WeChat : Alipay;
        other.ClearValue(BackgroundProperty);
        other.ClearValue(FontWeightProperty);
        button.SetResourceReference(BackgroundProperty, "Paper");
        button.FontWeight = FontWeights.SemiBold;
        button.Focus();
        string name = (string)button.Content;
        AutomationProperties.SetName(Code, name + (english ? " QR code" : "收款码"));
        try
        {
            Code.Source = button == Alipay ? alipay ??= Load("Alipay.jpg") : wechat ??= Load("WeChat.png");
            Error.Text = "";
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FormatException)
        {
            Code.Source = null;
            Error.Text = english ? "Could not load the QR code." : "收款码加载失败。";
        }
    }

    private static BitmapImage Load(string file)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri("pack://application:,,,/Tips/" + file);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void Choose(object sender, RoutedEventArgs e) => Select((Button)sender);
    private void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private void HandleKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Left: Select(Alipay); break;
            case Key.Right: Select(WeChat); break;
            default: return;
        }
        e.Handled = true;
    }
}
