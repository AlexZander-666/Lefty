using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Luobi.Delivery;
using Forms = System.Windows.Forms;

namespace Luobi;

public partial class Desk : Window
{
    private readonly Draft draft = new();
    private readonly DispatcherTimer pick = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private WriteTarget? current;
    private WriteTarget? target
    {
        get => current;
        set
        {
            if (ReferenceEquals(current, value)) return;
            current?.Dispose();
            current = value;
        }
    }
    private nint hwnd;
    private bool quitting, busy, waiting, clicked, composing;
    private long deadline;
    private System.Drawing.Point clickOrigin;
    private int pickVersion;
    private int revision;
    internal string Conflicts { get; set; } = "";
    private KeyMap shortcuts = KeyMap.Default;
    private Dictionary<Chord, Feature> localKeys = KeyMap.Default.Local(KeyScope.Workspace);
    internal KeyMap Shortcuts
    {
        get => shortcuts;
        set
        {
            if (ReferenceEquals(shortcuts, value)) return;
            bool recoveringImage = capture != null && !CanUseCaptureImage &&
                (value.Enabled(Feature.CopyCapture) || value.Enabled(Feature.PinCapture));
            shortcuts = value;
            localKeys = value.Local(KeyScope.Workspace);
            if (!value.Enabled(Feature.Pick)) { target = null; if (waiting) EndPick(); }
            if (!value.Enabled(Feature.Voice)) Voice.Cancel();
            if (!value.Enabled(Feature.Simulate)) CancelTyping();
            if (value.Removed && Drawer.IsVisible && !recoveringImage) CloseDrawer();
        }
    }
    internal event Action<Feature>? CommandRequested;
    internal event Action<AppearanceProfile>? ProfileChanged;
    internal event Action? TourRequested;
    internal event Action? UpdatesRequested;
    private TipWindow? tips;
    private FileSearchWindow? fileSearch;
    internal bool IsModal => busy;

    public Desk() : this(AppearanceProfile.Default) { }

    partial void AddTranslation();

    internal Desk(AppearanceProfile initial)
    {
        profile = initial;
        InitializeComponent();
        AddTranslation();
        WheelScroll.Attach(ResultScroll);
        WheelScroll.Attach(FavoriteScroll);
        Shortcuts = initial.Shortcuts ?? KeyMap.Default;
        Voice.Attach(this, Editor, Mic, () => composing, message => Inform(message, true));
        Voice.IsVisibleChanged += (_, _) => RefreshTarget();
        IsVisibleChanged += (_, _) => { if (!IsVisible && capture != null && !selectingScreen) CloseDrawer(); };
        Palette.Apply(this, profile.Current);
        TextCompositionManager.AddPreviewTextInputStartHandler(this, (_, _) => composing = true);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(this, (_, e) =>
            composing = e.TextComposition.CompositionText.Length != 0);
        TextCompositionManager.AddPreviewTextInputHandler(this, (_, _) => composing = false);
        LostKeyboardFocus += (_, _) => composing = false;
        statusTimer.Tick += (_, _) => ClearStatus();
        SourceInitialized += (_, _) =>
        {
            hwnd = this.Handle();
            ApplyAppearance(profile.Current);
        };
        if (!Program.Testing) pick.Tick += WatchPick;
        // Loaded can run inside SourceInitialized while SizeWorkspace adjusts
        // the HWND. Do not attach the input method from that nested layout.
        Loaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (IsVisible && IsActive && !IsKeyboardFocusWithin && !Drawer.IsVisible && !IsModal) Editor.Focus();
        }));
        foreach (FrameworkElement part in new FrameworkElement[] { Header, CornerButtons, Drawer, Voice, Feedback, BindingRow, TypingRow, DefaultBar })
            part.SizeChanged += (_, _) => FitEditor();
        RefreshTarget();
        SizeChanged += (_, _) => KeepOnScreen();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(RefitToMonitor));
        Closing += (_, e) => { if (!quitting) { e.Cancel = true; Fold(); } };
    }

    private void RefitToMonitor()
    {
        // Moving a window changes the available bounds, not the theme, IME or scroll position.
        SizeWorkspace(ShapeLayout.WorkArea(this));
        KeepOnScreen();
    }

    private void KeepOnScreen()
    {
        if (hwnd == 0 || !IsVisible || !Native.GetWindowRect(hwnd, out var r)) return;
        var area = Forms.Screen.FromHandle(hwnd).WorkingArea;
        if (resizeDrag != null) return;
        int x = Math.Clamp(r.Left, area.Left, Math.Max(area.Left, area.Right - (r.Right - r.Left)));
        int y = Math.Clamp(r.Top, area.Top, Math.Max(area.Top, area.Bottom - (r.Bottom - r.Top)));
        if (x != r.Left || y != r.Top) Native.SetWindowPos(hwnd, 0, x, y, 0, 0, 0x15);
    }

    internal void DispatchShortcut(int shortcut)
    {
        if (shortcut == 'L' && CancelTyping()) return;
        if (busy) return;
        if (waiting) { EndPick(); Reveal(); Inform("已取消选择。"); return; }
        switch (shortcut)
        {
            case 'L':
                if (IsActive && IsVisible) Fold();
                else
                {
                    Reveal();
                }
                break;
            case 'O': BeginScan(); break;
        }
    }

    internal void Reveal()
    {
        if (busy && !selectingScreen) return;
        if (waiting) EndPick();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        FitEditor();
        KeepOnScreen();
        Editor.Focus();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (IsVisible && IsActive && !IsKeyboardFocusWithin && !Drawer.IsVisible && !IsModal) Editor.Focus();
        }));
    }

    internal void Fold()
    {
        if (More.ContextMenu != null) More.ContextMenu.IsOpen = false;
        CancelTyping();
        if (waiting) EndPick();
        if (Drawer.Visibility != Visibility.Collapsed || capture != null || captureOcr != null || recognitionJob != null)
            CloseDrawer();
        Hide();
    }

    internal void CleanUp()
    {
        if (quitting) return;
        quitting = true;
        studio?.Close();
        fileSearch?.Close();
        tips?.Close();
        independentOcr?.Cancel();
        ScrollCapture.StopAll();
        RegionRecorder.StopAll();
        Voice.Cancel();
        CloseDrawer();
        foreach (var pin in pins.ToArray()) pin.Close();
        CancelTyping();
        statusTimer.Stop();
        target = null;
        EndPick();
    }

    private void WindowKey(object sender, KeyEventArgs e) =>
        e.Handled = HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, composing, e.IsRepeat);

    private void MicClick(object sender, RoutedEventArgs e) => ToggleVoice();

    private void ToggleVoice()
    {
        if (busy || quitting || composing) return;
        if (!Voice.Active) PrepareVoiceSettings();
        Voice.Toggle();
    }

    internal void PrepareVoiceSettings()
    {
        Voice.FinishRecording();
        CancelTyping();
        if (waiting) EndPick();
        CloseDrawer();
        ClearStatus();
    }

    private void OpenVoiceSettings()
    {
        Voice.OpenSettings();
    }

    internal bool HandleKey(Key key, ModifierKeys modifiers, bool imeActive = false, bool repeat = false)
    {
        if (key == Key.Escape && CancelHomeReorder()) return true;
        if (key == Key.Escape && More.ContextMenu is { IsOpen: true } menu)
        {
            menu.IsOpen = false;
            Editor.Focus();
            return true;
        }
        if (key == Key.Escape && resizeDrag != null)
        {
            if (Mouse.Captured is System.Windows.Controls.Primitives.Thumb thumb) thumb.CancelDrag();
            return true;
        }
        if (key == Key.Escape && modifiers == ModifierKeys.None && Voice.Cancel())
        {
            Editor.Focus();
            return true;
        }
        if (imeActive || key is Key.ImeProcessed or Key.DeadCharProcessed) return false;
        if (key == Key.Escape && modifiers == ModifierKeys.None)
        {
            if (repeat) return true;
            if (CancelTyping()) return true;
            if (waiting) { EndPick(); Inform("已取消选择。"); }
            else if (Drawer.IsVisible) { CloseDrawer(); Editor.Focus(); }
            else Fold();
            return true;
        }
        if (localKeys.TryGetValue(new Chord(key, modifiers), out var feature))
        {
            if (Features.IsCapture(feature) && (capture == null || !CaptureActions.IsVisible)) return false;
            if (feature == Feature.Deliver && (!Editor.IsKeyboardFocused || target == null || !Write.IsEnabled))
                return false;
            if (!repeat) RunFeature(feature);
            return true;
        }
        if (key == Key.Enter && modifiers == ModifierKeys.None &&
            (Query.IsKeyboardFocused || New.IsKeyboardFocused || Old.IsKeyboardFocused) &&
            Results.Children.Count > 0 && Results.Children[0] is Button first &&
            (Query.IsKeyboardFocused || Results.Children.Count == 1))
        {
            first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return true;
        }
        return false;
    }

    private void HeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && !e.Handled &&
            (e.OriginalSource == Surface || e.OriginalSource == Shell || Header.IsMouseOver))
        {
            DragMove();
            RefitToMonitor();
        }
    }
    private void PinClick(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        UpdateToggleIcons();
        Editor.Focus();
    }
    private void FindFilesClick(object sender, RoutedEventArgs e) => RunFeature(Feature.FileSearch);
    private void FoldClick(object sender, RoutedEventArgs e) => Fold();
    private void DismissStatus(object sender, RoutedEventArgs e) { ClearStatus(); Editor.Focus(); }

    private void TipClick(object sender, RoutedEventArgs e)
    {
        if (IsModal || quitting) return;
        if (waiting) EndPick();
        if (tips != null) { tips.BringForward(); return; }
        tips = new TipWindow(this, appearance);
        tips.Closed += (_, _) => tips = null;
        tips.ShowBeside(this);
    }
    private void HelpClick(object sender, RoutedEventArgs e) => ShowHelp();
    private void DismissClick(object sender, RoutedEventArgs e) { CloseDrawer(); Editor.Focus(); }
    private void UndoClick(object sender, RoutedEventArgs e) { Editor.Focus(); if (Editor.CanUndo) Editor.Undo(); }
    private void ClearClick(object sender, RoutedEventArgs e)
    {
        Editor.SelectAll();
        Insert("");
        ClearStatus();
    }
    private void DraftChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized) return;
        CancelTyping();
        revision++;
        string value = Editor.Text;
        // The paused editing tools are the only consumers of the pause history.
        if (Features.Available(Feature.Edit)) draft.Set(value, Editor.CaretIndex, Environment.TickCount64);
        Hint.Visibility = value.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Tools.IsVisible || ocrTiles != null || CaptureActions.IsVisible) CloseDrawer();
        // Editing changes the layout and action availability, not the target
        // label, accessible name or shortcut hint.
        RefreshDraftActions(textChanged: true);
    }
    private void SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && Editor.IsKeyboardFocused && (ocrTiles != null || CaptureActions.IsVisible)) CloseDrawer();
    }

    private void SearchClick(object sender, RoutedEventArgs e) =>
        SearchDraft(url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }));

    internal void SearchDraft(Action<string> search)
    {
        if (SearchDraft(Editor, search) is { } error) Inform(error, true);
        else ClearStatus();
    }

    internal static string? SearchDraft(TextBox editor, Action<string> search)
    {
        string query = (editor.SelectionLength > 0 ? editor.SelectedText : editor.Text).Trim();
        if (query.Length == 0) { editor.Focus(); return null; }
        if (query.Length > 1500) return "请选取 1 至 1,500 个字符进行搜索。";
        try
        {
            search(Draft.SearchUrl(query));
            return null;
        }
        catch (Exception) { return "无法打开默认浏览器。"; }
    }
    private void UpdateLabels()
    {
        RefreshTarget();
        UpdateShortcutHints();
    }

    private string HintKeys(string text) => text
        .Replace("{desk}", Shortcuts.Enabled(Feature.Desk) && Shortcuts.Desk.Valid ? Shortcuts.Desk.ToString() :
            (appearance.English ? "the tray icon" : "托盘图标"))
        .Replace("{appearance}", KeyLabel(Feature.Appearance))
        .Replace("{scan}", Shortcuts.Scan.ToString())
        .Replace("{simulate}", Shortcuts.Simulate.ToString());

    internal void UpdateShortcutHints()
    {
        RefreshFavorites();
        UpdateToggleIcons();
        Voice.Configure(appearance.English, Shortcuts.Hint(Feature.Voice));
        SymbolButtons.Show(StopTyping, "■", (string)FindResource("Text.Stop"));
        System.Windows.Automation.AutomationProperties.SetAcceleratorKey(FoldButton, Shortcuts.Hint(Feature.Desk));
        CaptureHint(PinCapture, Feature.PinCapture, "Text.PinCapture");
        CaptureHint(CopyPicture, Feature.CopyCapture, "Text.CopyCapture");
        CaptureHint(CopyFull, Feature.CopyFull, "Text.CopyFull");
        Write.ToolTip = FindResource("Text.WriteHint");

        void CaptureHint(Button button, Feature feature, string resource)
        {
            string name = Label(feature);
            string keys = Shortcuts.Hint(feature);
            string hint = (name == Features.DefaultName(feature, appearance.English) ? (string)FindResource(resource) : name)
                + (keys.Length == 0 ? "" : "  " + keys);
            button.Content = name;
            button.ContextMenu = FeatureOptions(feature);
            FeatureIcons.Apply(button,feature,name,hint,"");
            button.ToolTip = hint;
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            System.Windows.Automation.AutomationProperties.SetAcceleratorKey(button, keys);
        }
    }

    internal void Inform(string message, bool error = false)
    {
        statusTimer.Stop();
        Status.Text = this.T(message);
        Status.Visibility = Visibility.Visible;
        FitEditor();
        Status.SetResourceReference(ForegroundProperty, error ? "Ink" : "Secondary");
        Status.FontWeight = error ? FontWeights.SemiBold : FontWeights.Normal;
        if (!waiting && !error) statusTimer.Start();
        if (appearance.Outline.Length > 0 && !Drawer.IsVisible) Status.BringIntoView();
    }

    private void RefreshTarget()
    {
        BindingRow.Visibility = target != null || waiting ? Visibility.Visible : Visibility.Collapsed;
        Destination.Text = waiting ? this.T("请单击要写入的文本框…") : target == null ? "" :
            appearance.English ? "To  ·  " + target.EnglishLabel :
            "写到  ·  " + target.Label;
        Destination.ToolTip = Destination.Text;
        Pick.Content = this.T(waiting ? "取消选择" : "选择落点");
        System.Windows.Automation.AutomationProperties.SetName(Pick, (string)Pick.Content);
        Pick.ToolTip = waiting ? this.T("取消选择") : FindResource("Text.TargetHint");
        Detach.Visibility = Visibility.Collapsed;
        RefreshDraftActions();
    }

    private void RefreshDraftActions(bool textChanged = false)
    {
        // With a manual size, only the expandable OCR drawer depends on draft height.
        if (!textChanged || manualSize == null || SelectionActions.IsVisible) FitEditor();
        Write.IsEnabled = Shortcuts.Enabled(Feature.Deliver) && target != null && Editor.Text.Length > 0 && !waiting && !busy && !Voice.Active;
        UpdateTargetButtons();
    }
    private void DetachClick(object sender, RoutedEventArgs e)
    {
        target = null;
        RefreshTarget();
        ClearStatus();
        Editor.Focus();
    }
    private void PickClick(object sender, RoutedEventArgs e) => StartPick();
    internal void StartPick()
    {
        Voice.FinishRecording();
        CancelTyping();
        if (waiting) { EndPick(); Inform("已取消选择。"); return; }
        CloseDrawer();
        target = null;
        waiting = true;
        clicked = false;
        deadline = Environment.TickCount64 + 15000;
        RefreshTarget();
        ClearStatus();
        pick.Start();
    }
    private void EndPick()
    {
        ++pickVersion;
        pick.Stop();
        waiting = false;
        RefreshTarget();
    }
    private async void WatchPick(object? sender, EventArgs e)
    {
        if (Environment.TickCount64 > deadline)
        {
            EndPick();
            Inform("选择超时。");
            return;
        }
        if (Native.LeftDown)
        {
            if (!clicked) clicked = Native.GetCursorPos(out clickOrigin);
            return;
        }
        if (!clicked) return;
        clicked = false;
        var handle = Native.GetForegroundWindow();
        if (Native.IsOurWindow(handle)) return;
        if (!Native.GetCursorPos(out var released)) return;
        int version = pickVersion;
        pick.Stop();
        await System.Threading.Tasks.Task.Delay(100);
        if (!waiting || quitting || version != pickVersion) return;
        EndPick();
        if (handle == Native.GetForegroundWindow())
        {
            if (Bind(true, handle) && (!target!.Contains(clickOrigin.X, clickOrigin.Y) ||
                !target.Contains(released.X, released.Y)))
            {
                target = null;
                RefreshTarget();
                Inform("请点击文本框内部。", true);
            }
        }
        else Inform("目标窗口已切换，请重新选择。", true);
        Reveal();
    }

    internal bool Bind(bool notify, nint expected = 0)
    {
        target = null;
        string reason = "请先在其他窗口选中输入框。";
        try
        {
            if (expected == 0) expected = Native.GetForegroundWindow();
            if (expected != 0 && !Native.IsOurWindow(expected))
                target = WriteTarget.Capture(out reason, expected);
        }
        catch (Exception) { reason = "无法核验此输入框。"; }
        RefreshTarget();
        if (notify && target == null) Inform(reason, true);
        else if (target != null) ClearStatus();
        return target != null;
    }

    private void WriteClick(object sender, RoutedEventArgs e) => Deliver();
    internal bool Deliver()
    {
        if (!Shortcuts.Enabled(Feature.Deliver) || !Write.IsEnabled || target == null)
        {
            Inform("请先写下内容并选择落点。");
            return false;
        }
        bool ok = false;
        string reason;
        try
        {
            if (target.RequiresForeground && !Native.SetForegroundWindow(target.WindowHandle))
                reason = "无法激活目标窗口，请重新选择。";
            else ok = target.TryWrite(Editor.Text, out reason);
        }
        catch (Exception) { reason = "无法确认写入结果，请检查目标。"; }
        target = null;
        RefreshTarget();
        if (ok) ClearStatus();
        else Inform(reason, true);
        if (IsActive) Editor.Focus();
        return ok;
    }
}
