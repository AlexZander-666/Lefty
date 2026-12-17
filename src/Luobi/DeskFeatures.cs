using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Luobi;

public partial class Desk
{
    private ShapeLayout? activeShape;
    private ClayButton? clayTarget;
    private readonly Dictionary<Feature, Button> pinnedButtons = new();

    private void UpdateTargetButtons()
    {
        bool picking = target == null && Shortcuts.Enabled(Feature.Pick);
        bool bound = target != null && Shortcuts.Enabled(Feature.Deliver);
        Pick.Visibility = picking && clayTarget == null ? Visibility.Visible : Visibility.Collapsed;
        Write.Visibility = bound && clayTarget == null ? Visibility.Visible : Visibility.Collapsed;
        if (clayTarget == null) return;
        Feature command = bound ? Feature.Deliver : Feature.Pick;
        string name = waiting ? this.T("取消选择") : Label(command);
        if (clayTarget.CommandIcon != command || System.Windows.Automation.AutomationProperties.GetName(clayTarget) != name)
            clayTarget.SetCommand(command, Shortcuts, name);
        clayTarget.IsEnabled = picking || (bound && Write.IsEnabled);
        clayTarget.Opacity = clayTarget.IsEnabled ? 1 : .45;
    }

    private void RenderClay(ShapeLayout? shape)
    {
        activeShape = shape;
        ClaySurface.Children.Clear();
        clayTarget = null;
        Mold.Content = Label(Feature.Mold);
        var cells = shape != null && appearance.ClayActive ? ClayLayout.Cells(appearance, Shortcuts, shape.Value) : new List<ClayCell>();
        var placed = cells.Select(cell => cell.Feature).ToHashSet();
        Mold.Visibility = appearance.ClayActive && Shortcuts.Enabled(Feature.Mold) && !placed.Contains(Feature.Mold)
            ? Visibility.Visible : Visibility.Collapsed;
        // Only tools that could not fit the outline need space inside the writing area.
        bool overflow = false;
        foreach (var (f, button) in pinnedButtons)
        {
            if (f == Feature.Pick) continue;
            bool show = !appearance.ClayActive || (!placed.Contains(f) && Features.OnBar(f));
            button.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            overflow |= show;
        }
        bool targetFallback = Shortcuts.Enabled(Feature.Pick) && !placed.Contains(Feature.Pick);
        DefaultBar.Visibility = !appearance.ClayActive || overflow || targetFallback ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < cells.Count; ++i)
        {
            var tile = new ClayButton(cells[i], appearance, Shortcuts, i, false);
            if (tile.Cell.Feature == Feature.Pick) clayTarget = tile;
            tile.Click += (_, _) =>
            {
                if (!tile.IsEnabled || !ClaySurface.Children.Contains(tile)) return;
                var action = tile.CommandIcon;
                if (action == Feature.Deliver)
                {
                    if (tile == clayTarget && target != null && Write.IsEnabled) Deliver();
                }
                else if (action == Feature.Clear) ClearClick(tile, new RoutedEventArgs());
                else RunFeature(action);
            };
            ClaySurface.Children.Add(tile);
        }
        UpdateTargetButtons();
    }

    private void MoldClick(object sender, RoutedEventArgs e)
    {
        if (IsModal || quitting || !Shortcuts.Enabled(Feature.Mold)) return;
        PrepareVoiceSettings();
        busy = true;
        try
        {
            var mold = new ClayStudio(appearance, Shortcuts, ShapeLayout.WorkArea(this)) { Owner = this };
            if (mold.ShowDialog() == true) SaveAppearance(profile with { Current = mold.Result });
        }
        finally { busy = false; RefreshTarget(); Editor.Focus(); }
    }

    private void UseIcon(Button button, Feature feature)
    {
        string name = Label(feature);
        string keys = Shortcuts.Hint(feature);
        string hint = keys.Length == 0 ? name : name + "  " + keys;
        hint += "\n" + Features.Description(feature, appearance.English);
        string? detail = feature switch
        {
            Feature.Search => "Text.SearchHint",
            Feature.StartTyping => "Text.SimulateHint",
            _ => null
        };
        if (detail != null) hint += "\n" + FindResource(detail);
        FeatureIcons.Apply(button, feature, name, hint, feature == Feature.More ? "" : keys);
        if (feature != Feature.More && Features.Available(feature))
        {
            button.ContextMenu = FeatureOptions(feature);
            ContextMenuService.SetShowOnDisabled(button, true);
        }
        System.Windows.Automation.AutomationProperties.SetAcceleratorKey(button, keys);
    }

    private KeyMap? renderedMap;
    private (bool English, bool Dark, bool Ivory) renderedPalette;
    private Dictionary<Feature, Button>? controls;
    private string KeyLabel(Feature f) => Shortcuts.Hint(f);
    private string Label(Feature f) => Shortcuts.Label(f, appearance.English);
    private void SetToggleIcon(Button button, Feature feature, bool active, bool english)
    {
        string title = Shortcuts.Label(feature, english);
        string state = english ? (active ? "On" : "Off") : (active ? "已开启" : "已关闭");
        string keys = System.Windows.Automation.AutomationProperties.GetAcceleratorKey(button);
        button.ToolTip = keys.Length == 0 ? title : title + "  " + keys;
        System.Windows.Automation.AutomationProperties.SetName(button, title + " · " + state);
        if (active) button.SetResourceReference(BackgroundProperty, "Layer");
        else button.ClearValue(BackgroundProperty);
    }

    private void UpdateToggleIcons()
    {
        SetToggleIcon(Pin, Feature.Pin, Topmost, appearance.English);
    }

    private void RefreshFavorites()
    {
        var palette = (appearance.English, appearance.Dark, appearance.Ivory);
        if (ReferenceEquals(Shortcuts, renderedMap) && palette == renderedPalette) return;
        if (palette != renderedPalette) featureMenus.Clear();
        if (renderedMap == null)
        {
            EnableHomeReorder();
            More.PreviewMouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                OpenFeatureOptions(Feature.More);
            };
            TypingRow.IsVisibleChanged += (_, _) => Simulate.IsEnabled = !TypingRow.IsVisible;
        }
        CancelHomeReorder();
        ReturnHomeIcons();
        renderedMap = Shortcuts;
        renderedPalette = palette;
        controls ??= new()
        {
            [Feature.FileSearch] = FindFilesButton, [Feature.Appearance] = Customize, [Feature.Pin] = Pin,
#if !LEFTY_LITE
            [Feature.Translate] = TranslateButton,
#endif
            [Feature.StartTyping] = Simulate,
            [Feature.Voice] = Mic, [Feature.Scan] = Scan,
            [Feature.Pick] = Pick, [Feature.Search] = WebSearch,
            [Feature.Undo] = UndoDraft, [Feature.Clear] = ClearDraft,
            [Feature.Help] = GuideButton
        };
        Header.Children.Clear();
        Favorites.Children.Clear();
        homeIcons.Clear();
        pinnedButtons.Clear();
        DefaultBar.Children.Clear();
        ToolbarControls.Children.Clear();
        if (More.ContextMenu != null) More.ContextMenu.IsOpen = false;
        UseIcon(Mold, Feature.Mold);
        UseIcon(Pick, Feature.Pick);
        UseIcon(Write, Feature.Deliver);
        UseIcon(More, Feature.More);
        FoldButton.ContextMenu = FeatureOptions(Feature.Desk);
        string deskName = Label(Feature.Desk);
        bool named = deskName != Features.DefaultName(Feature.Desk, appearance.English);
        FoldButton.ToolTip = named ? deskName : FindResource("Text.HideHint");
        System.Windows.Automation.AutomationProperties.SetName(FoldButton, named ? deskName : (string)FindResource("Text.Hide"));
        string groupHint = appearance.English
            ? "Hold and sweep over icons, or drag a box from empty space.\nRelease, then drag the group here."
            : "长按图标后滑过其他图标，或从空白处框选。\n松开后可整组拖到这里。";
        More.ToolTip += "\n" + groupHint;
        System.Windows.Automation.AutomationProperties.SetHelpText(More, groupHint +
            (appearance.English ? " Drag tools out of the menu to restore them." : "也可从菜单拖回工作台。"));
        headerHintWidth = null;
        Header.Children.Add(BrandSpace);
        foreach (var f in Shortcuts.Pins.Union(Features.All).Where(Shortcuts.OnHome))
        {
            if (!controls.TryGetValue(f, out var button))
            {
                button = new Button { Content = Label(f), Tag = f };
                button.Click += (_, _) => ActivateFavorite(f);
                controls.Add(f, button);
            }
            button.Content = Label(f);
            UseIcon(button, f);
            button.Visibility = Visibility.Visible;
            homeIcons.Add(f, button);
        }
        PopulateBar(Header, true);
        PopulateBar(Favorites, false);
        if (!CornerButtons.Children.Contains(FoldButton))
        {
            CornerButtons.Children.Insert(0, FoldButton);
            CornerButtons.Children.Insert(1, More);
        }
        Header.Children.Add(cornerSpace);
        Header.Children.Add(Mold);
        DefaultBar.Children.Add(Write);
        DefaultBar.Children.Add(FavoriteScroll);
        FloatHomeIcons();
        clayDirty = true;

        void Show(UIElement item, Feature f) => item.Visibility = Shortcuts.Enabled(f) ? Visibility.Visible : Visibility.Collapsed;
        Show(PinCapture, Feature.PinCapture);
        Show(CopyPicture, Feature.CopyCapture);
        Show(CopyFull, Feature.CopyFull);
        RefreshTarget();
    }

    private void OpenMinerU()
    {
        PrepareVoiceSettings();
        busy = true;
        try
        {
            var dialog = new MinerUWindow(appearance) { Owner = this };
            if (dialog.ShowDialog() == true && dialog.Result is { Length: > 0 } markdown)
                Insert(markdown);
        }
        finally
        {
            busy = false;
            RefreshTarget();
            Editor.Focus();
        }
    }

    private void ActivateFavorite(Feature f)
    {
        if (!Features.Placeable(f) || !Shortcuts.Enabled(f)) return;
        if (f == Feature.StartTyping && TypingRow.Visibility == Visibility.Visible) return;
        if (f == Feature.ClearRecent) CommandRequested?.Invoke(Feature.ClearRecent);
        else RunFeature(f);
    }

    internal void RunFeature(Feature f)
    {
        if (quitting || busy || !Shortcuts.Enabled(f)) return;
        if (Features.IsCapture(f) && (capture == null || !CaptureActions.IsVisible)) return;
        if (waiting && f != Feature.Pick) { EndPick(); return; }
        var click = new RoutedEventArgs(Button.ClickEvent);
        switch (f)
        {
            case Feature.Entry: case Feature.Recent: case Feature.ResetAppearance: case Feature.Save:
            case Feature.LinkDownload:
            case Feature.Favorites: case Feature.Shortcuts: case Feature.Trick: CommandRequested?.Invoke(f); break;
            case Feature.Pick: StartPick(); break;
            case Feature.Voice: ToggleVoice(); break;
            case Feature.Appearance: OpenStudio(); break;
#if !LEFTY_LITE
            case Feature.Translate: ToggleTranslation(); break;
#endif
            case Feature.FileSearch:
                if (fileSearch != null) { fileSearch.BringForward(); return; }
                fileSearch = new FileSearchWindow(profile.Current) { ShowInTaskbar = true };
                fileSearch.Closed += (_, _) => fileSearch = null;
                fileSearch.ShowBeside(this);
                break;
            case Feature.MinerU: OpenMinerU(); break;
            case Feature.Mold: MoldClick(Mold, click); break;
            case Feature.Deliver: if (Editor.IsKeyboardFocused && Write.IsEnabled) Deliver(); break;
            case Feature.Pin: PinClick(Pin, click); break;
            case Feature.Search: SearchClick(WebSearch, click); break;
            case Feature.Undo: UndoClick(UndoDraft, click); break;
            case Feature.Clear: if (Editor.IsKeyboardFocused) ClearClick(ClearDraft, click); break;
            case Feature.StartTyping: SimulateClick(Simulate, click); break;
            case Feature.VoiceSettings: OpenVoiceSettings(); break;
            case Feature.Avatar: AvatarRequested?.Invoke(); break;
            case Feature.ImageTools: ScanClick(More, click); break;
            case Feature.Scan: BeginScan(); break;
            case Feature.Scroll: BeginScan(CaptureMode.Scroll); break;
            case Feature.Record: BeginScan(CaptureMode.Record); break;
            case Feature.More: MoreClick(More, click); break;
            case Feature.Tutorial: TourRequested?.Invoke(); break;
            case Feature.Help: ShowHelp(); break;
            case Feature.Updates: UpdatesRequested?.Invoke(); break;
            case Feature.PinCapture: PinCaptureClick(PinCapture, click); break;
            case Feature.CopyCapture: CopyCaptureClick(CopyPicture, click); break;
            case Feature.CopyFull: CopyFullClick(CopyFull, click); break;
        }
    }

    internal void SaveDraft(Quick quick)
    {
        if (Voice.Active)
        {
            Inform(appearance.English ? "Finish or cancel dictation first." : "请先完成或取消听写。", true);
            return;
        }
        if (string.IsNullOrWhiteSpace(Editor.Text))
        {
            ClearStatus();
            Editor.Focus();
            return;
        }
        if (quick.SaveNote(Editor.Text) is { } error) Inform(error, true);
        else ClearStatus();
    }
}
