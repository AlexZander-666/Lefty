using System;
using System.Collections.Generic;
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
    private readonly List<int> keys = new();
    private readonly DispatcherTimer pick = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private Forms.NotifyIcon? tray;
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
    private bool quitting, busy, waiting, clicked;
    private long deadline;
    private System.Drawing.Point clickOrigin;
    private int pickVersion;
    private int revision;
    private string conflicts = "";

    public Desk()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            hwnd = this.Handle();
            HwndSource.FromHwnd(hwnd)!.AddHook(Hotkey);
            if (!Program.Testing)
            {
                RegisterKeys();
                MakeTray();
            }
        };
        if (!Program.Testing)
        {
            pick.Tick += WatchPick;
            followTimer.Tick += OnFollowTick;
        }
        Loaded += (_, _) => Editor.Focus();
        RefreshTarget();
        SizeChanged += (_, _) => KeepOnScreen();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(KeepOnScreen));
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
        Viewport.MaxHeight = Math.Max(140, available - 28);
        double reserve = Drawer.IsVisible ? (Tools.IsVisible ? 404 : Query.IsVisible ? 350 : 305) : 245;
        Editor.MinHeight = available < 570 && Drawer.IsVisible ? 55 : 100;
        Editor.MaxHeight = Math.Clamp(available - reserve - 100, Editor.MinHeight, 190);
        ResultScroll.MaxHeight = Math.Clamp(available - reserve - Editor.MaxHeight, 58, 176);
    }

    internal void RegisterKeys()
    {
        foreach (int key in new[] { (int)'L', (int)'O', (int)'V' })
        {
            if (Native.RegisterHotKey(hwnd, key, 0x4003, (uint)key)) keys.Add(key);
            else conflicts += (char)key + " ";
        }
        if (conflicts.Length > 0) Inform("热键冲突：" + conflicts + "，请用托盘或窗口按钮。", true);
    }

    private nint Hotkey(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg != 0x0312 || !keys.Contains((int)w) || Program.Testing) return 0;
        handled = true;
        DispatchShortcut((int)w);
        return 0;
    }

    internal void DispatchShortcut(int shortcut)
    {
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

    internal bool HasTray => tray?.Visible == true && tray.Icon != null;
    internal bool HasKey(int key) => keys.Contains(key);
    internal void MakeTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开落笔    Ctrl+Alt+L", null, (_, _) => Reveal());
        menu.Items.Add("屏幕取词    Ctrl+Alt+O", null, (_, _) => BeginScan());
        menu.Items.Add("使用指南", null, (_, _) => { Reveal(); ShowHelp(); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出并清除草稿", null, (_, _) => Quit());
        tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "落笔 · Ctrl+Alt+L 续写", ContextMenuStrip = menu, Visible = true
        };
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Reveal(); };
    }

    internal void Reveal()
    {
        if (busy) return;
        if (waiting) EndPick();
        Show();
        Activate();
        KeepOnScreen();
        Editor.Focus();
    }

    internal void Fold()
    {
        StopFollowing();
        if (waiting) EndPick();
        CloseDrawer();
        Hide();
    }

    private void Quit()
    {
        if (Editor.Text.Length != 0 && MessageBox.Show(this, "退出将清除内存中的草稿，确定退出吗？",
            "落笔", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        CleanUp();
        Application.Current.Shutdown();
    }

    internal void CleanUp()
    {
        if (quitting) return;
        quitting = true;
        StopFollowing();
        target = null;
        EndPick();
        foreach (int key in keys) Native.UnregisterHotKey(hwnd, key);
        keys.Clear();
        if (tray != null)
        {
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Icon?.Dispose();
            tray.Dispose();
        }
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (waiting) { EndPick(); Inform("已取消选择。"); }
            else if (Drawer.IsVisible) { CloseDrawer(); Editor.Focus(); }
            else Fold();
            e.Handled = true;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.E) { ShowTools(); e.Handled = true; }
            if (e.Key == Key.Enter && Editor.IsKeyboardFocused) { Deliver(); e.Handled = true; }
        }
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None &&
            (Query.IsKeyboardFocused || New.IsKeyboardFocused || Old.IsKeyboardFocused) &&
            Results.Children.Count > 0 && Results.Children[0] is Button first &&
            (Query.IsKeyboardFocused || Results.Children.Count == 1))
        {
            first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            e.Handled = true;
        }
    }

    private void HeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && !e.Handled) DragMove();
    }
    private void PinClick(object sender, RoutedEventArgs e)
    {
        StopFollowing();
        Topmost = !Topmost;
        PinTitle.Text = Topmost ? "已置顶" : "置顶";
        Pin.Background = Topmost ? new SolidColorBrush(Color.FromRgb(232,243,235)) : Brushes.Transparent;
        Editor.Focus();
    }
    private void FoldClick(object sender, RoutedEventArgs e) => Fold();
    private void HelpClick(object sender, RoutedEventArgs e) => ShowHelp();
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
        revision++;
        string value = Editor.Text;
        draft.Set(value, Editor.CaretIndex, Environment.TickCount64);
        Hint.Visibility = value.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Amount.Text = new StringInfo(value).LengthInTextElements + " 字";
        if (Tools.IsVisible || Query.IsVisible) CloseDrawer();
        RefreshTarget();
    }
    private void SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && Editor.IsKeyboardFocused && Query.IsVisible) CloseDrawer();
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
    private void Inform(string message, bool error = false)
    {
        Status.Text = message;
        Status.Foreground = new SolidColorBrush(error ? Color.FromRgb(155,61,31) : Color.FromRgb(65,104,86));
    }

    private void RefreshTarget()
    {
        Destination.Text = target == null ? "尚未选择输入框" : "写到  ·  " + target.Label;
        Destination.ToolTip = Destination.Text;
        Detach.Visibility = target == null ? Visibility.Collapsed : Visibility.Visible;
        Write.IsEnabled = target != null && Editor.Text.Length > 0 && !waiting && !busy;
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
        StopFollowing();
        if (waiting) { EndPick(); Inform("已取消选择。"); return; }
        CloseDrawer();
        target = null;
        waiting = true;
        clicked = false;
        deadline = Environment.TickCount64 + 15000;
        RefreshTarget();
        Destination.Text = "请单击要写入的文本框…";
        Inform("15 秒内选择，Ctrl+Alt+L 取消。");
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
                Inform("请点击文本框内部，或在框内按 Ctrl+Alt+V。", true);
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
        if (notify) Inform(target == null ? reason + " 可手动复制。" : "请确认落点。写入不会代按回车。", target == null);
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
