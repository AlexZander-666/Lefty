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
        FeatureIcons.Apply(button, feature, name, hint, keys);
        System.Windows.Automation.AutomationProperties.SetAcceleratorKey(button, keys);
    }

    private KeyMap? renderedMap;
    private bool renderedEnglish;
    private Dictionary<Feature, Button>? controls;
    private string KeyLabel(Feature f) => Shortcuts.Hint(f);
    private string Label(Feature f) => Features.Name(f, appearance.English);
    private static void SetToggleIcon(Button button, Feature feature, bool active, bool english)
    {
        string title = Features.Name(feature, english);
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
        if (ReferenceEquals(Shortcuts, renderedMap) && appearance.English == renderedEnglish) return;
        if (renderedMap == null) EnableHomeReorder();
        CancelHomeReorder();
        ReturnHomeIcons();
        renderedMap = Shortcuts;
        renderedEnglish = appearance.English;
        TranslateButton.Content = Label(Feature.Translate);
        controls ??= new()
        {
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
        System.Windows.Automation.AutomationProperties.SetHelpText(More, appearance.English
            ? "Drop an icon here or drag one out of the menu." : "拖到这里收纳，也可从菜单拖回工作台。");
        headerHintWidth = null;
        void Add(Feature feature, FrameworkElement element)
        {
            if (!HomeEnabled(feature) || InMenu(feature)) return;
            if (element is Button button) UseIcon(button, feature);
            element.Visibility = Visibility.Visible;
            homeIcons.Add(feature, element);
        }
        Header.Children.Add(BrandSpace);
        Add(Feature.FileSearch, FindFilesButton);
        Add(Feature.Appearance, Customize);
        Add(Feature.Pin, Pin);
        Add(Feature.Translate, TranslateButton);
        Add(Feature.StartTyping, Simulate);
        foreach (var f in Shortcuts.Pins.Union(Features.All.Where(Shortcuts.Enabled)))
        {
            if (DefaultHeader(f) || !HomeEnabled(f) || (MoreTools.Contains(f) && !TakenOut(f))) continue;
            if (f is Feature.Scroll or Feature.Record)
            {
                if (CaptureIcon == f) Add(f, Scan);
                continue;
            }
            if (!controls.TryGetValue(f, out var button))
            {
                button = new Button { Content = Label(f), Tag = f };
                button.Click += (_, _) => ActivateFavorite(f);
                if (f == Feature.Simulate)
                {
                    button.IsEnabled = !TypingRow.IsVisible;
                    TypingRow.IsVisibleChanged += (_, _) => button.IsEnabled = !TypingRow.IsVisible;
                }
                if (f == Feature.Deliver)
                    button.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding("IsEnabled") { Source = Write });
                controls.Add(f, button);
            }
            button.Content = Label(f);
            Add(f, button);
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
        switch (f)
        {
            case Feature.Simulate:
                // Either placement can request typing, never confirm it. Only the temporary
                // hotkey bound to the active typing session can confirm a target.
                if (!HomeEnabled(f) || TypingRow.Visibility == Visibility.Visible) return;
                RunFeature(Feature.StartTyping);
                break;
            case Feature.ClearRecent: CommandRequested?.Invoke(Feature.ClearRecent); break;
            case Feature.Desk: Fold(); break;
            case Feature.Deliver: if (Write.IsEnabled && target != null) Deliver(); break;
            default: RunFeature(f); break;
        }
    }

    internal void RunFeature(Feature f)
    {
        if (quitting || busy || studio != null || !Shortcuts.Enabled(f)) return;
        if (Features.IsCapture(f) && (capture == null || !CaptureActions.IsVisible)) return;
        if (waiting && f != Feature.Pick) { EndPick(); return; }
        var click = new RoutedEventArgs(Button.ClickEvent);
        switch (f)
        {
            case Feature.Entry: case Feature.Recent: case Feature.ResetAppearance: case Feature.Save:
            case Feature.Favorites: case Feature.Shortcuts: CommandRequested?.Invoke(f); break;
            case Feature.Pick: StartPick(); break;
            case Feature.Voice: ToggleVoice(); break;
            case Feature.Appearance: OpenStudio(); break;
            case Feature.Translate: ToggleTranslation(); break;
            case Feature.FileSearch:
            case Feature.Uninstall:
                PrepareVoiceSettings();
                busy = true;
                try
                {
                    Window dialog = f == Feature.FileSearch ? new FileSearchWindow(appearance) : new UninstallWindow(appearance);
                    dialog.Owner = this;
                    dialog.ShowDialog();
                }
                finally { busy = false; RefreshTarget(); Editor.Focus(); }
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
