using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Luobi;

internal partial class Studio : Window
{
    internal static readonly Point[] EllipsePoints = Enumerable.Range(0, 96)
        .Select(i => new Point(.5 + .5 * Math.Cos(i * Math.PI / 48), .5 + .5 * Math.Sin(i * Math.PI / 48))).ToArray();
    internal static readonly Point[] BubblePoints = Silhouette.Normalize(
        Geometry.Parse("M32,0 H428 Q460,0 460,32 V172 Q460,204 428,204 H135 L84,242 V204 H32 Q0,204 0,172 V32 Q0,0 32,0 Z")
            .GetFlattenedPathGeometry().Figures[0].Segments.OfType<PolyLineSegment>().SelectMany(s => s.Points)
            .Prepend(new Point(32, 0)));

    internal Appearance Result { get; private set; }
    internal bool ProPreview { get; private set; }
    internal Appearance? SavedPro { get; private set; }
    private readonly List<Appearance> history = new();
    private bool updating, importing, closed;

    internal static bool IsPreset(Point[] points) =>
        points.Length == 0 || points.SequenceEqual(EllipsePoints) || points.SequenceEqual(BubblePoints);

    internal static Appearance ForFree(Appearance value)
    {
        if (!IsPreset(value.Outline)) return value with { Accent = Appearance.Default.Accent, Outline = Array.Empty<Point>(), Aspect = Appearance.Default.Aspect };
        return value with
        {
            Accent = Appearance.Default.Accent,
            Aspect = value.Outline.Length == 0 ? Appearance.Default.Aspect :
                value.Outline.SequenceEqual(EllipsePoints) ? 1.95 : 460d / 242
        };
    }

    internal Studio(Appearance initial, bool proPreview = true, Appearance? savedPro = null)
    {
        ProPreview = proPreview;
        SavedPro = proPreview ? null : savedPro;
        Result = proPreview ? initial : ForFree(initial);
        InitializeComponent();
        Closed += (_, _) => closed = true;
        foreach (var (name, value) in new[] { ("自动黑白", "#202020"), ("雾蓝", "#526A89"),
            ("松绿", "#3C766A"), ("丁香", "#846A97"), ("陶红", "#AE5F53") })
        {
            var swatch = new Button
            {
                Tag = value, DataContext = name, Width = 34, Height = 34, Padding = new Thickness(0),
                ToolTip = name, Content = new Border { Width = 23, Height = 23, CornerRadius = new CornerRadius(12) }
            };
            AutomationProperties.SetName(swatch, name);
            swatch.Click += (_, _) => Change(Result with { Accent = value });
            ColorsRow.Children.Add(swatch);
        }
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxHeight = area.Height;
            MaxWidth = area.Width;
        };
        Refresh();
    }

    private void Change(Appearance value)
    {
        if (!ProPreview) value = ForFree(value);
        if (value != Result)
        {
            if (history.Count == 32) history.RemoveAt(0);
            history.Add(Result);
            Result = value;
        }
        Refresh();
    }

    private void Refresh()
    {
        updating = true;
        if (!string.Equals(Hex.Text, Result.Accent, StringComparison.OrdinalIgnoreCase)) Hex.Text = Result.Accent;
        updating = false;
        Apply.IsEnabled = true;
        Undo.IsEnabled = history.Count > 0;
        Message.Text = "";
        RefreshTheme();
        DrawModel();
    }

    private void RefreshTheme()
    {
        Palette.Apply(this, Result);
        Resources["Subtle"] = Resources["Secondary"];
        Resources["Wash"] = Resources["Layer"];
        Chinese.Background = Result.English ? Brushes.Transparent : (Brush)Resources["Paper"];
        English.Background = Result.English ? (Brush)Resources["Paper"] : Brushes.Transparent;
        IvoryMode.Background = Result.Ivory ? (Brush)Resources["Paper"] : Brushes.Transparent;
        Free.Background = ProPreview ? Brushes.Transparent : (Brush)Resources["Paper"];
        Pro.Background = ProPreview ? (Brush)Resources["Paper"] : Brushes.Transparent;
        AllowDrop = Board.IsHitTestVisible = Accents.IsEnabled = Import.IsEnabled = ProPreview;
        Accents.Visibility = ProPreview ? Visibility.Visible : Visibility.Collapsed;
        Guide.Text = this.T(ProPreview
            ? "在上方一笔画出外形，松开时自动闭合。也可以拖入素描图片。"
            : "免费版可选三种外形和深浅色。切换到 Pro 预览可手绘、导入素描和自定义颜色。");
        LightMode.Background = Result.Dark || Result.Ivory ? Brushes.Transparent : (Brush)Resources["Paper"];
        DarkMode.Background = Result.Dark ? (Brush)Resources["Paper"] : Brushes.Transparent;
        Round.Background = Result.Outline.Length == 0 ? (Brush)Resources["Wash"] : Brushes.Transparent;
        Oval.Background = Result.Outline.SequenceEqual(EllipsePoints) ? (Brush)Resources["Wash"] : Brushes.Transparent;
        Bubble.Background = Result.Outline.SequenceEqual(BubblePoints) ? (Brush)Resources["Wash"] : Brushes.Transparent;
        foreach (Button button in ColorsRow.Children)
        {
            var color = Palette.Accent(Result with { Accent = (string)button.Tag });
            button.ToolTip = this.T((string)button.DataContext);
            AutomationProperties.SetName(button, (string)button.ToolTip);
            var chip = (Border)button.Content;
            chip.Background = new SolidColorBrush(color);
            chip.Child = Result.Accent == (string)button.Tag ? new TextBlock
            {
                FontFamily = new FontFamily("Segoe MDL2 Assets"), Text = "\uE73E", FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Palette.OnAccent(color))
            } : null;
        }
        var accent = Palette.Accent(Result);
        AccentSample.Background = new SolidColorBrush(accent);
        AccentLabel.Foreground = new SolidColorBrush(Palette.OnAccent(accent));
    }

    private void BoardResized(object sender, SizeChangedEventArgs e) => DrawModel();
    private void DrawModel()
    {
        if (Board.ActualWidth <= 32 || Board.ActualHeight <= 32) return;
        double w = Model.Width = Math.Min(Board.ActualWidth - 32, (Board.ActualHeight - 32) * Result.Aspect);
        double h = Model.Height = w / Result.Aspect;
        bool standard = Result.Outline.Length == 0;
        Preview.Data = standard ? new RectangleGeometry(new Rect(0, 0, w, h), h * .09, h * .09)
            : Silhouette.GeometryFor(Result.Outline, w, h);
        try
        {
            var safe = standard ? new Rect(0, 0, 1, 1) : Silhouette.Interior(Result.Outline, 2.15 / Result.Aspect);
            Mock.Width = w * safe.Width;
            Mock.Height = h * safe.Height;
            Canvas.SetLeft(Mock, w * safe.X);
            Canvas.SetTop(Mock, h * safe.Y);
            Mock.Visibility = Visibility.Visible;
        }
        catch (InvalidDataException ex)
        {
            Mock.Visibility = Visibility.Hidden;
            Apply.IsEnabled = false;
            Message.Text = this.T(ex.Message);
        }
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void StudioKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Board.IsMouseCaptured)
        {
            Board.ReleaseMouseCapture();
            e.Handled = true;
        }
        if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && !Hex.IsKeyboardFocused && !importing)
        {
            UndoClick(sender, e);
            e.Handled = true;
        }
    }

    private void PlanClick(object sender, RoutedEventArgs e)
    {
        if (ProPreview == (sender == Pro)) return;
        ProPreview = sender == Pro;
        if (ProPreview)
        {
            if (SavedPro is { } saved) Result = saved with { English = Result.English };
            SavedPro = null;
        }
        else
        {
            SavedPro = Result;
            Result = ForFree(Result);
        }
        history.Clear();
        Refresh();
    }

    private void ModeClick(object sender, RoutedEventArgs e) => Change(Result with { Dark = sender == DarkMode, Ivory = sender == IvoryMode });
    private void LanguageClick(object sender, RoutedEventArgs e) => Change(Result with { English = sender == English });
    private void ResetClick(object sender, RoutedEventArgs e) => Change(Appearance.Default with { English = Result.English });
    private void UndoClick(object sender, RoutedEventArgs e)
    {
        if (history.Count == 0) return;
        Result = history[^1];
        history.RemoveAt(history.Count - 1);
        Refresh();
    }

    private void HexChanged(object sender, TextChangedEventArgs e)
    {
        if (updating || !ProPreview) return;
        var code = Hex.Text.Trim();
        if (code.StartsWith('#')) code = code[1..];
        if (code.Length != 6 || !int.TryParse(code, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _))
        {
            Message.Text = this.T("请输入六位颜色值，例如 #45807A。");
            Apply.IsEnabled = false;
            return;
        }
        Change(Result with { Accent = "#" + code.ToUpperInvariant() });
    }

    private void ShapeClick(object sender, RoutedEventArgs e)
    {
        var outline = sender == Oval ? EllipsePoints : sender == Bubble ? BubblePoints : Appearance.Default.Outline;
        var shape = ForFree(Result with { Outline = outline });
        Change(shape with { Accent = Result.Accent });
    }

    private void StartStroke(object sender, MouseButtonEventArgs e)
    {
        if (!ProPreview || !Board.CaptureMouse()) return;
        Focus();
        Model.Visibility = Visibility.Hidden;
        Line.Points = new PointCollection { e.GetPosition(Board) };
        e.Handled = true;
    }

    private void ExtendStroke(object sender, MouseEventArgs e)
    {
        if (!Board.IsMouseCaptured) return;
        var p = e.GetPosition(Board);
        p.X = Math.Clamp(p.X, 0, Board.ActualWidth);
        p.Y = Math.Clamp(p.Y, 0, Board.ActualHeight);
        if (Line.Points.Count < 8192 && (p - Line.Points[^1]).LengthSquared >= 2) Line.Points.Add(p);
    }

    private void EndStroke(object sender, MouseButtonEventArgs e)
    {
        if (!Board.IsMouseCaptured) return;
        ExtendStroke(sender, e);
        var points = Line.Points.ToArray();
        Board.ReleaseMouseCapture();
        FinishStroke(points);
    }

    private void AbortStroke(object sender, MouseEventArgs e)
    {
        Model.Visibility = Visibility.Visible;
        Line.Points.Clear();
    }

    internal void FinishStroke(Point[] points)
    {
        if (!ProPreview) return;
        var bounds = Rect.Empty;
        foreach (var p in points) bounds.Union(p);
        if (bounds.Width < 12 || bounds.Height < 12)
        {
            Message.Text = this.T("请按住鼠标左键，画出更大的轮廓。");
            return;
        }
        try { SetShape(Silhouette.Normalize(points), bounds.Width / bounds.Height); }
        catch (InvalidDataException ex) { Message.Text = this.T(ex.Message); }
    }

    private void SetShape(Point[] outline, double aspect)
    {
        var candidate = Result with { Outline = outline, Aspect = aspect };
        candidate.Validate();
        _ = Silhouette.Interior(outline, 2.15 / aspect);
        Change(candidate);
    }

    private async void ImportClick(object sender, RoutedEventArgs e)
    {
        if (!ProPreview) return;
        var dialog = new OpenFileDialog
        {
            Title = this.T("选择一张素描"), Filter = this.T("素描图片") + "|*.png;*.jpg;*.jpeg;*.bmp",
            AddToRecent = false
        };
        if (dialog.ShowDialog(this) == true) await ImportAsync(dialog.FileName);
    }

    private void CheckDrop(object sender, DragEventArgs e)
    {
        e.Effects = ProPreview && !importing && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void ImportDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!ProPreview || importing) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files) await ImportAsync(files[0]);
        else Message.Text = this.T("请一次拖入一张 PNG、JPG 或 BMP 图片。");
    }

    internal async Task ImportAsync(string path)
    {
        if (!ProPreview || importing) return;
        importing = true;
        bool canApply = Apply.IsEnabled;
        Controls.IsEnabled = Free.IsEnabled = Pro.IsEnabled = Apply.IsEnabled = Reset.IsEnabled = false;
        Message.Text = this.T("正在本机提取外形…");
        try
        {
            var shape = await Task.Run(() =>
            {
                var points = SketchTrace.Load(path, out double aspect);
                return (points, aspect);
            });
            if (!closed) SetShape(shape.points, shape.aspect);
        }
        catch (InvalidDataException ex)
        {
            Message.Text = this.T(ex.Message);
            Apply.IsEnabled = canApply;
        }
        finally
        {
            importing = false;
            Controls.IsEnabled = Free.IsEnabled = Pro.IsEnabled = Reset.IsEnabled = true;
        }
    }

    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Result.Outline.Length > 0) _ = ShapeLayout.Fit(Result, ShapeLayout.WorkArea(Owner ?? this));
            DialogResult = true;
        }
        catch (InvalidDataException ex) { Message.Text = this.T(ex.Message); }
    }
}
