using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Luobi;

public partial class Desk
{
    private AppearanceProfile profile = AppearanceProfile.Default;
    private Appearance appearance = Appearance.Default;
    private Studio? studio;
    internal Func<int>? HistoryCount { get; set; }
    private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    private void ClearStatus()
    {
        statusTimer.Stop();
        Status.Text = "";
        Status.Visibility = Visibility.Collapsed;
        FitEditor();
    }

    internal void ApplyAppearance(Appearance value)
    {
        if (appearance.English != value.English)
        {
            previousMode = null;
            ClearStatus();
        }
        var area = ShapeLayout.WorkArea(this);
        ShapeLayout? layout = null;
        try
        {
            value.Validate();
            if (value.Outline.Length != 0) layout = ShapeLayout.Fit(value, area, Drawer.Visibility == Visibility.Visible);
        }
        catch (InvalidDataException ex)
        {
            value = Appearance.Default with { English = value.English };
            Inform(value.English ? Ui.Translate(ex.Message, true) + " Default restored." : ex.Message + " 已恢复默认窗口。", true);
        }
        appearance = value;
        Palette.Apply(this, value);
        System.Windows.Input.InputMethod.SetPreferredImeState(Editor, value.English
            ? System.Windows.Input.InputMethodState.Off : System.Windows.Input.InputMethodState.DoNotCare);
        UpdateLabels();
        if (layout is { } shape)
        {
            SizeToContent = SizeToContent.Manual;
            Width = shape.Width + 28;
            Height = shape.Height + 28;
            Surface.CornerRadius = new CornerRadius(0);
            Surface.BorderThickness = new Thickness(0);
            Shell.Clip = OutlineEdge.Data = Silhouette.GeometryFor(value.Outline, shape.Width, shape.Height);
            var safe = shape.Content;
            Viewport.Margin = new Thickness(safe.Left, safe.Top, shape.Width - safe.Right, shape.Height - safe.Bottom);
            Viewport.MaxHeight = safe.Height;
            Body.Margin = new Thickness(9, 5, 9, 5);
            FitEditor();
            ResultScroll.MaxHeight = Math.Min(155, safe.Height * .6);
        }
        else
        {
            Shell.Clip = OutlineEdge.Data = null;
            Surface.CornerRadius = new CornerRadius(21);
            Surface.BorderThickness = new Thickness(1);
            Viewport.Margin = new Thickness(0);
            Body.Margin = new Thickness(18, 13, 18, 16);
            Width = Math.Min(520, area.Width);
            Height = double.NaN;
            SizeToContent = SizeToContent.Height;
            ConstrainLayout(area.Height);
        }
        Viewport.ScrollToTop();
        Dispatcher.BeginInvoke(new Action(KeepOnScreen), DispatcherPriority.Loaded);
    }

    private void FitEditor()
    {
        if (appearance.Outline.Length == 0) return;
        double room = Viewport.MaxHeight - 116;
        if (Drawer.Visibility == Visibility.Visible) room = Math.Clamp(room - 314, 38, 88);
        if (BindingRow.Visibility == Visibility.Visible || TypingRow.Visibility == Visibility.Visible) room -= 45;
        if (Status.Visibility == Visibility.Visible) room -= 29;
        Editor.MinHeight = Editor.MaxHeight = Math.Max(32, room);
    }

    internal void SaveAppearance(AppearanceProfile selection)
    {
        profile = selection;
        ApplyAppearance(profile.Current);
        ProfileChanged?.Invoke(profile);
    }

    private void CustomizeClick(object sender, RoutedEventArgs e) => OpenStudio();
    internal void OpenStudio()
    {
        if (busy || quitting || studio != null) return;
        CancelTyping();
        StopFollowing();
        EndPick();
        CloseDrawer();
        studio = new Studio(appearance, profile.ProPreview, profile.SavedPro) { Owner = this };
        try
        {
            if (studio.ShowDialog() == true)
            {
                int removed = (HistoryCount?.Invoke() ?? 0) - 5;
                if (!studio.ProPreview && removed > 0 &&
                    !Confirmation.Ask(this, studio.Result, studio.Result.English
                        ? $"Keep the latest 5 notes and permanently discard {removed} older notes?"
                        : $"免费版只保留最近 5 条，将永久清除更早的 {removed} 条记录。继续吗？",
                        studio.Result.English ? "Switch to Free" : "切换至免费版"))
                    return;
                SaveAppearance(new(studio.Result, studio.ProPreview, studio.SavedPro));
            }
        }
        finally
        {
            studio = null;
            Editor.Focus();
        }
    }
}
