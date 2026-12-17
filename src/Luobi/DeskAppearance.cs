using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;

namespace Luobi;

public partial class Desk
{
    private AppearanceProfile profile = AppearanceProfile.Default;
    private Appearance appearance = Appearance.Default;
    private Studio? studio;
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
        if (appearance.English != value.English) ClearStatus();
        var area = ShapeLayout.WorkArea(this);
        // Preserve the original profile on disk. Only the palette is active:
        // drawers and DPI changes must also see the rectangular workspace.
        value = MergePalette(Appearance.Default, value);
        try
        {
            value.Validate();
        }
        catch (InvalidDataException ex)
        {
            value = Appearance.Default with { English = value.English };
            Inform(value.English ? Ui.Translate(ex.Message, true) + " Default restored." : ex.Message + " 已恢复默认窗口。", true);
        }
        appearance = value;
        baseShape = null;
        clayDirty = true;
        foreach (var pin in pins) pin.Configure(value);
        Palette.Apply(this, value);
        System.Windows.Input.InputMethod.SetPreferredImeState(Editor, value.English
            ? System.Windows.Input.InputMethodState.Off : System.Windows.Input.InputMethodState.DoNotCare);
        AutomationProperties.SetName(Grip, appearance.English ? "Resize" : "调整大小");
        AutomationProperties.SetHelpText(Grip, appearance.English ? "Drag to resize · Double-click for auto fit" : "拖动调整大小 · 双击恢复自动");
        UpdateLabels();
        SizeWorkspace(area);
        Viewport.ScrollToTop();
        Dispatcher.BeginInvoke(new Action(KeepOnScreen), DispatcherPriority.Loaded);
    }

    internal static Appearance MergePalette(Appearance original, Appearance selection) => original with
    {
        Dark = selection.Dark, Ivory = selection.Ivory, English = selection.English, Accent = selection.Accent
    };

    internal void SaveAppearance(AppearanceProfile selection)
    {
        profile = profile with { Current = MergePalette(profile.Current, selection.Current) };
        ApplyAppearance(profile.Current);
        ProfileChanged?.Invoke(profile);
    }

    private void CustomizeClick(object sender, RoutedEventArgs e) => OpenStudio();
    internal void OpenStudio()
    {
        if (busy || quitting) return;
        if (studio != null) { studio.BringForward(); return; }
        EndPick();
        var window = studio = new Studio(profile.Current) { ShowInTaskbar = true, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        window.Closed += (_, _) =>
        {
            studio = null;
            if (!quitting && window.Accepted) SaveAppearance(profile with { Current = window.Result });
        };
        window.ShowBeside(this);
    }
}
