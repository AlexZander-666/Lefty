using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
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
    internal KeyMap Shortcuts { get; set; } = KeyMap.Default;
    internal event Action<AppearanceProfile>? ProfileChanged;
    internal event Action? TourRequested;
    internal event Action? UpdatesRequested;
    internal bool IsModal => studio != null || busy;

    public Desk() : this(AppearanceProfile.Default) { }

    internal Desk(AppearanceProfile initial)
    {
        profile = initial;
        InitializeComponent();
        Voice.Attach(this, Editor, Mic, () => composing, message => Inform(message, true));
        Voice.IsVisibleChanged += (_, _) => RefreshTarget();
        IsVisibleChanged += (_, _) => { if (!IsVisible && capture != null) CloseDrawer(); };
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
            HwndSource.FromHwnd(hwnd)!.AddHook(Hotkey);
            ApplyAppearance(profile.Current);
        };
        if (!Program.Testing)
        {
            pick.Tick += WatchPick;
            followTimer.Tick += OnFollowTick;
        }
        Loaded += (_, _) => Editor.Focus();
        RefreshTarget();
        SizeChanged += (_, _) => KeepOnScreen();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (appearance.Outline.Length > 0) ApplyAppearance(appearance);
            KeepOnScreen();
        }));
        Closing += (_, e) => { if (!quitting) { e.Cancel = true; Fold(); } };
    }

    private void KeepOnScreen()
    {
        if (hwnd == 0 || !IsVisible || !Native.GetWindowRect(hwnd, out var r)) return;
        var area = Forms.Screen.FromHandle(hwnd).WorkingArea;
        ConstrainLayout(Math.Min(MaxHeight, area.Height / VisualTreeHelper.GetDpi(this).DpiScaleY));
        int x = Math.Clamp(r.Left, area.Left, Math.Max(area.Left, area.Right - (r.Right - r.Left)));
        int y = Math.Clamp(r.Top, area.Top, Math.Max(area.Top, area.Bottom - (r.Bottom - r.Top)));
        if (x != r.Left || y != r.Top) Native.SetWindowPos(hwnd, 0, x, y, 0, 0, 0x15);
    }

    internal void ConstrainLayout(double available)
    {
        if (appearance.Outline.Length > 0) return;
        Viewport.MaxHeight = Math.Max(140, available - 28);
        double reserve = Drawer.IsVisible ? (Tools.IsVisible ? 404 : CaptureActions.IsVisible ? 390 : Query.IsVisible ? 350 : 305) : 245;
        Editor.MinHeight = available < 570 && Drawer.IsVisible ? 55 : 100;
        Editor.MaxHeight = Math.Clamp(available - reserve - 100, Editor.MinHeight, 190);
        ResultScroll.MaxHeight = Math.Clamp(available - reserve - Editor.MaxHeight, 58, 176);
    }

    private nint Hotkey(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg != 0x0312 || Program.Testing) return 0;
        if (w == 'K' && armed)
        {
            handled = true;
            ConfirmTyping();
            return 0;
        }
        return 0;
    }

    internal void DispatchShortcut(int shortcut)
    {
        if (CancelTyping()) return;
        if (studio != null) { if (studio.IsVisible) studio.Activate(); return; }
        if (busy) return;
        if (waiting) { EndPick(); Reveal(); Inform("已取消选择。"); return; }
        switch (shortcut)
        {
            case 'L':
                if (IsActive && IsVisible) Fold();
                else
                {
                    if (!Program.Testing && target == null) Bind(false);
                    Reveal();
                }
                break;
            case 'V':
                Bind(true);
                Reveal();
                break;
            case 'O': BeginScan(); break;
        }
    }

    internal void Reveal()
    {
        CancelTyping();
        if (studio != null) { if (studio.IsVisible) studio.Activate(); return; }
        if (busy) return;
        if (waiting) EndPick();
        Show();
        Activate();
        KeepOnScreen();
        Editor.Focus();
    }

    internal void Fold()
    {
        CancelTyping();
        StopFollowing();
        if (waiting) EndPick();
        CloseDrawer();
        Hide();
    }

    internal void CleanUp()
    {
        if (quitting) return;
        quitting = true;
        ScrollCapture.StopAll();
        RegionRecorder.StopAll();
        Voice.Cancel();
        CloseDrawer();
        foreach (var pin in pins.ToArray()) pin.Close();
        CancelTyping();
        statusTimer.Stop();
        StopFollowing();
        target = null;
        EndPick();
    }

    private void WindowKey(object sender, KeyEventArgs e) =>
        e.Handled = HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, composing, e.IsRepeat);

    private void MicClick(object sender, RoutedEventArgs e) => ToggleVoice();

    private void ToggleVoice()
    {
        if (busy || quitting || studio != null || composing) return;
        if (!Voice.Active) PrepareVoiceSettings();
        Voice.Toggle();
    }

    internal void PrepareVoiceSettings()
    {
        Voice.Cancel();
        CancelTyping();
        StopFollowing();
        if (waiting) EndPick();
        CloseDrawer();
        ClearStatus();
    }

    private void VoicePreferencesClick(object sender, RoutedEventArgs e)
    {
        CloseDrawer();
        Voice.OpenSettings();
    }

    internal bool HandleKey(Key key, ModifierKeys modifiers, bool imeActive = false, bool repeat = false)
    {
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
        if (Voice.Shortcut == new Chord(key, modifiers))
        {
            if (!repeat) ToggleVoice();
            return true;
        }
        if (modifiers == ModifierKeys.Control)
        {
            switch (key)
            {
                case Key.E: ShowTools(); break;
                case Key.B: if (!repeat) OpenStudio(); break;
                case Key.D when Editor.IsKeyboardFocused && target != null && Write.IsEnabled:
                    if (!repeat) Deliver();
                    break;
                default: return false;
            }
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
            (e.OriginalSource == Surface || e.OriginalSource == Shell || Header.IsMouseOver)) DragMove();
    }
    private void PinClick(object sender, RoutedEventArgs e)
    {
        StopFollowing();
        Topmost = !Topmost;
        PinTitle.Text = this.T(Topmost ? "已置顶" : "置顶");
        Pin.FontWeight = Topmost ? FontWeights.SemiBold : FontWeights.Normal;
        Editor.Focus();
    }
    private void FoldClick(object sender, RoutedEventArgs e) => Fold();
    private void HelpClick(object sender, RoutedEventArgs e) => ShowHelp();
    private void TourClick(object sender, RoutedEventArgs e) => TourRequested?.Invoke();
    private void UpdatesClick(object sender, RoutedEventArgs e) => UpdatesRequested?.Invoke();
    private void DismissClick(object sender, RoutedEventArgs e) { CloseDrawer(); Editor.Focus(); }
    private void UndoClick(object sender, RoutedEventArgs e) { Editor.Focus(); if (Editor.CanUndo) Editor.Undo(); }
    private void ClearClick(object sender, RoutedEventArgs e)
    {
        Editor.SelectAll();
        Insert("");
        Inform("草稿已清空，可按 Ctrl+Z 撤销。");
    }
    private void DraftChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized) return;
        CancelTyping();
        revision++;
        string value = Editor.Text;
        draft.Set(value, Editor.CaretIndex, Environment.TickCount64);
        Hint.Visibility = value.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText();
        if (Tools.IsVisible || Query.IsVisible || CaptureActions.IsVisible) CloseDrawer();
        RefreshTarget();
    }
    private void SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && Editor.IsKeyboardFocused && (Query.IsVisible || CaptureActions.IsVisible)) CloseDrawer();
    }

    private void CopyClick(object sender, RoutedEventArgs e) => CopyDraft(Clipboard.SetText);
    internal void CopyDraft(Action<string> setText)
    {
        if (Editor.Text.Length == 0) { Inform("先写下要复制的内容。"); return; }
        try
        {
            setText(Editor.Text);
            Inform("已复制草稿。请在目标处粘贴。");
        }
        catch (Exception) { Inform("剪贴板正忙，请稍后重试。", true); }
        Editor.Focus();
    }
    private void SearchClick(object sender, RoutedEventArgs e) =>
        SearchDraft(url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }));

    internal void SearchDraft(Action<string> search)
    {
        string query = (Editor.SelectionLength > 0 ? Editor.SelectedText : Editor.Text).Trim();
        if (query.Length is 0 or > 1500) { Inform("请选取 1 至 1,500 个字符进行搜索。", true); return; }
        StopFollowing();
        try
        {
            search(Draft.SearchUrl(query));
            Inform("已在默认浏览器请求搜索，草稿保留。");
        }
        catch (Exception) { Inform("无法打开默认浏览器，草稿保留。", true); }
    }
    private void CountText()
    {
        Amount.Text = Editor.Text.Length == 0 ? "" : new StringInfo(Editor.Text).LengthInTextElements +
            (appearance.English ? " chars" : " 字");
    }

    private void UpdateLabels()
    {
        PinTitle.Text = this.T(Topmost ? "已置顶" : "置顶");
        FollowTitle.Text = this.T(followTimer.IsEnabled ? "双光标 · 开" : "双光标");
        CountText();
        RefreshTarget();
        UpdateShortcutHints();
    }

    private string HintKeys(string text) => text
        .Replace("{desk}", Shortcuts.Desk.ToString())
        .Replace("{scan}", Shortcuts.Scan.ToString())
        .Replace("{simulate}", Shortcuts.Simulate.ToString())
        .Replace("{pick}", Shortcuts.Pick.ToString());

    internal void UpdateShortcutHints()
    {
        Voice.Configure(appearance.English, Shortcuts.Voice);
        VoicePreferences.Content = appearance.English ? "Voice input" : "语音输入";
        Pick.ToolTip = HintKeys(this.T("选择输入框  {pick}"));
        Scan.ToolTip = HintKeys(this.T("屏幕取词  {scan}"));
    }

    internal void Inform(string message, bool error = false)
    {
        statusTimer.Stop();
        Status.Text = HintKeys(this.T(message));
        Status.Visibility = Visibility.Visible;
        FitEditor();
        Status.SetResourceReference(ForegroundProperty, error ? "Ink" : "Secondary");
        Status.FontWeight = error ? FontWeights.SemiBold : FontWeights.Normal;
        if (!waiting && !error && !followTimer.IsEnabled) statusTimer.Start();
        if (appearance.Outline.Length > 0 && !Drawer.IsVisible) Status.BringIntoView();
    }

    private void RefreshTarget()
    {
        BindingRow.Visibility = target != null || waiting ? Visibility.Visible : Visibility.Collapsed;
        FitEditor();
        Destination.Text = waiting ? this.T("请单击要写入的文本框…") : target == null ? "" :
            appearance.English ? "To  ·  " + target.EnglishLabel :
            "写到  ·  " + target.Label;
        Destination.ToolTip = Destination.Text;
        Pick.Content = this.T(waiting ? "取消选择" : "选择落点");
        Pick.Visibility = target == null ? Visibility.Visible : Visibility.Collapsed;
        Write.Visibility = target != null ? Visibility.Visible : Visibility.Collapsed;
        Detach.Visibility = target == null ? Visibility.Collapsed : Visibility.Visible;
        Write.IsEnabled = target != null && Editor.Text.Length > 0 && !waiting && !busy && !Voice.Active;
        DragText.IsEnabled = Editor.Text.Length > 0 && !waiting && !busy;
    }
    private void DetachClick(object sender, RoutedEventArgs e)
    {
        target = null;
        RefreshTarget();
        Inform("已解除落点。");
        Editor.Focus();
    }
    private void PickClick(object sender, RoutedEventArgs e) => StartPick();
    internal void StartPick()
    {
        Voice.Cancel();
        CancelTyping();
        StopFollowing();
        if (waiting) { EndPick(); Inform("已取消选择。"); return; }
        CloseDrawer();
        target = null;
        waiting = true;
        clicked = false;
        deadline = Environment.TickCount64 + 15000;
        RefreshTarget();
        Inform("15 秒内选择，{desk} 取消。");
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
            Inform("选择已超时，草稿保留。");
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
                Inform("请点击文本框内部，或在框内按 {pick}。", true);
            }
        }
        else Inform("目标窗口已切换，请重新选择。", true);
        Reveal();
    }

    internal bool Bind(bool notify, nint expected = 0)
    {
        StopFollowing();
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
        if (notify) Inform(target == null ? this.T(reason) + (appearance.English ? " Try copying." : " 可手动复制。") : "请确认落点。写入不会代按回车。", target == null);
        return target != null;
    }

    private void WriteClick(object sender, RoutedEventArgs e) => Deliver();
    internal bool Deliver()
    {
        StopFollowing();
        if (!Write.IsEnabled || target == null)
        {
            Inform("请先写下内容并选择落点。");
            return false;
        }
        bool ok = false;
        string reason;
        try
        {
            if (target.RequiresForeground && (!Native.SetForegroundWindow(target.WindowHandle) ||
                Native.GetForegroundWindow() != target.WindowHandle))
                reason = "无法激活目标窗口，请重选或拖出文字。";
            else ok = target.TryWrite(Editor.Text, out reason);
        }
        catch (Exception) { reason = "无法确认写入结果，请检查目标。"; }
        target = null;
        RefreshTarget();
        Inform(ok ? "已写入，草稿保留。再次写入需重选。" : reason, !ok);
        if (IsActive) Editor.Focus();
        return ok;
    }
}
