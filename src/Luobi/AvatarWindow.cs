using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal sealed record AvatarOptions(bool Visible = true, int Tint = 0, int Size = 156,
    bool Portrait = false, double? X = null, double? Y = null)
{
    public bool Quiet { get; init; }
    public bool Still { get; init; }
    public string? ExtraOutfit { get; init; }
    public bool StayPut { get; init; }
    public TypingAvatar.Outfit Costume { get; init; }
    internal AvatarOptions Normalized() => this with
    {
        // Older builds saved Visible=false even before first use. A shown
        // character always persisted both coordinates before it could be hidden.
        Visible = Visible || (X == null && Y == null && !Portrait),
        Tint = Math.Clamp(Tint, 0, 4), Size = Math.Clamp(Size, 84, 336),
        ExtraOutfit = ExtraOutfit is { Length: > 0 and <= 64 } ? ExtraOutfit : null,
        Costume = Enum.IsDefined(Costume) ? Costume : TypingAvatar.Outfit.None,
        X = X is >= -100000 and <= 100000 ? X : null, Y = Y is >= -100000 and <= 100000 ? Y : null
    };
}

internal sealed partial class AvatarWindow : Window
{
    private static readonly Color[] Colors =
    [
        Color.FromRgb(255,255,255), Color.FromRgb(226,226,226), Color.FromRgb(201,201,201),
        Color.FromRgb(178,178,178), Color.FromRgb(148,148,148)
    ];
    private readonly DispatcherTimer gaze = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly DispatcherTimer saveZoom = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private readonly Action<AvatarOptions> save;
    private readonly string portraitFile;
    private readonly TypingAvatar figure = new();
    internal TypingAvatar Figure => figure;
    internal DailyKeyStats? Stats { get; init; }
    internal Popup? Speech { get; private set; }
    private long chatAfter, chatEnd;
    private int line;
    private bool menuOpen, reporting;
    private const int HoldMs = 350;
    private Point? press, zoomBase;
    private long pressedAt, hoverDue;
    private bool dragging, moveQueued, zoomQueued, placementQueued;
    private double requestedSize;
    private AvatarOptions options;
    private AvatarOptions? saved;
    private BitmapSource? portrait;
    private bool portraitLoaded, packLoaded;
    private bool english, left;
    private string L(string zh, string en) => english ? en : zh;

    internal AvatarWindow(AvatarOptions initial, bool en, Action<AvatarOptions> persist, string? file = null)
    {
        portraitFile = file ?? Path.Combine(Path.GetDirectoryName(AppearanceStore.FilePath)!, "avatar.png");
        packFile = Path.Combine(Path.GetDirectoryName(portraitFile)!, LeftyPack.AssetName);
        portraitLoaded = packLoaded = Program.Testing && file == null;
        options = initial.Normalized();
        figure.IdleMovesEnabled = !options.Still;
        figure.TravelEnabled = !options.StayPut;
        figure.TravelProgress += Travel;
        requestedSize = options.Size;
        save = persist;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Cursor = Cursors.Hand;
        Content = figure;
        petTimer.Tick += (_, _) => StepPet();
        SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(this.Handle())!.AddHook(MouseActivate);
            OnToolStartup();
        };
        Configure(en);
        UpdateFigure();
        var area = SystemParameters.WorkArea;
        Width = options.Size;
        Height = Width / 1.2;
        Left = options.X ?? area.Right - Width - 32;
        Top = options.Y ?? area.Bottom - Height - 24;
        if (!new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight).Contains(new Rect(Left, Top, Width, Height)))
        {
            Left = area.Right - Width - 32;
            Top = area.Bottom - Height - 24;
        }
        gaze.Tick += (_, _) =>
        {
            if (!IsVisible || overTools || !Native.GetCursorPos(out var cursor)) return;
            var p = PointFromScreen(new Point(cursor.X, cursor.Y));
            if (pet == null && !dragging) figure.Look((p.X - Width / 2) / 300, (p.Y - Height * .4) / 260);
            // An inactive HWND can miss button-up if the pointer leaves it during a drag.
            if (press != null && Mouse.LeftButton == MouseButtonState.Released && (dragging || !IsMouseOver))
                EndPress();
            else if (press is { } origin && dragging && !moveQueued)
                MoveToPointer(origin, new Point(cursor.X, cursor.Y));
            UpdateHover(p);
            ChatTick(Environment.TickCount64);
        };
        saveZoom.Tick += (_, _) => Remember();
        Loaded += (_, _) =>
        {
            if (hideForCapture) { Hide(); return; }
            if (IsVisible) { KeepVisible(); Remember(); gaze.Start(); }
        };
        Closing += (_, _) => { EndPress(); Land(); FinishZoom(); };
        Closed += (_, _) =>
        {
            WatchTool(null);
            overTools = false;
            updating?.Cancel();
            gaze.Stop();
            saveZoom.Stop();
            PauseChat();
            UseClassic(closing: true);
        };
        IsVisibleChanged += (_, _) =>
        {
            PauseChat();
            if (IsVisible)
            {
                gaze.Start();
                ResumePet();
                return;
            }
            gaze.Stop();
            EndPress();
            Land();
            FinishZoom();
            PausePet();
            hoverDue = 0;
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || !CaptureMouse()) return;
            PauseChat();
            press = e.GetPosition(this);
            InterruptAvatar();
            FinishZoom();
            pressedAt = Environment.TickCount64;
            hoverDue = long.MaxValue;
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (press is not { } origin) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndPress(); return; }
            if (!dragging)
            {
                if (!ShouldDrag(e.GetPosition(this) - origin)) return;
                dragging = true;
                Cursor = Cursors.SizeAll;
            }
            if (!moveQueued)
            {
                moveQueued = true;
                CompositionTarget.Rendering += MoveFrame;
            }
            e.Handled = true;
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (press is not { } origin) return;
            var point = e.GetPosition(this);
            bool tap = !dragging && !ShouldDrag(point - origin);
            if (!tap) dragging = true;
            EndPress(PointToScreen(point));
            if (tap) PetHead();
            e.Handled = true;
        };
        LostMouseCapture += (_, _) => EndPress();
        MouseLeave += (_, _) => hoverDue = 0;
        MouseRightButtonUp += (_, e) => { e.Handled = true; ShowOptions(); };
        MouseWheel += (_, e) =>
        {
            hoverDue = long.MaxValue;
            ScrollAvatar(e.Delta);
            e.Handled = true;
        };
        AllowDrop = true;
        Drop += (_, e) =>
        {
            hoverDue = long.MaxValue;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths) Import(paths[0]);
            e.Handled = true;
        };
    }

    // Keep left-button interactions out of the editor's focus chain. Right-click
    // and owned dialogs retain the normal Windows activation behavior.
    private static nint MouseActivate(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int wmMouseActivate = 0x0021, wmLeftDown = 0x0201, wmLeftDoubleClick = 0x0203;
        if (message != wmMouseActivate || ((int)lParam >> 16) is not (wmLeftDown or wmLeftDoubleClick)) return 0;
        handled = true;
        return 3; // MA_NOACTIVATE
    }

    private bool ShouldDrag(Vector delta) => Environment.TickCount64 - pressedAt >= HoldMs ||
        Math.Abs(delta.X) >= SystemParameters.MinimumHorizontalDragDistance ||
        Math.Abs(delta.Y) >= SystemParameters.MinimumVerticalDragDistance;

    private void MoveFrame(object? sender, EventArgs args)
    {
        CompositionTarget.Rendering -= MoveFrame;
        moveQueued = false;
        if (Mouse.LeftButton != MouseButtonState.Pressed) { EndPress(); return; }
        if (press is { } origin) MoveToPointer(origin);
    }

    private void MoveToPointer(Point origin, Point? release = null)
    {
        if (!IsVisible || !Native.GetWindowRect(this.Handle(), out var bounds)) return;
        if (release == null && Native.GetCursorPos(out var cursor)) release = new Point(cursor.X, cursor.Y);
        if (release is not { } screen) return;
        // Use the original grip, including after the HWND crosses a DPI boundary.
        var dpi = VisualTreeHelper.GetDpi(this);
        int x = (int)Math.Round(screen.X - origin.X * dpi.DpiScaleX);
        int y = (int)Math.Round(screen.Y - origin.Y * dpi.DpiScaleY);
        if (x != bounds.Left || y != bounds.Top)
            Native.SetWindowPos(this.Handle(), 0, x, y, 0, 0, 0x15);
    }

    private void EndPress(Point? release = null)
    {
        if (press is not { } origin) return;
        press = null;
        if (moveQueued)
        {
            CompositionTarget.Rendering -= MoveFrame;
            moveQueued = false;
        }
        if (dragging) MoveToPointer(origin, release);
        Cursor = Cursors.Hand;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (dragging && IsVisible)
        {
            // A deliberate drag establishes a new home, even if caught in flight.
            hopHome = null;
            KeepVisible();
            Remember();
        }
        else Land();
        dragging = false;
        hoverDue = long.MaxValue;
        ResumePet();
    }

    private void UpdateHover(Point point)
    {
        var sprite = figure.SpriteBounds;
        bool head = pet != null || options.Portrait && portrait != null
            ? new Rect(Width * .23, Height * .03, Width * .54, Height * .64).Contains(point)
            : new Rect(sprite.X + sprite.Width * .19, sprite.Y + sprite.Height * .25,
                sprite.Width * .6, sprite.Height * .58).Contains(point);
        if (!IsMouseOver || !head) { hoverDue = 0; return; }
        if (press != null || Mouse.Captured != null || Mouse.LeftButton == MouseButtonState.Pressed ||
            Mouse.RightButton == MouseButtonState.Pressed)
        {
            hoverDue = long.MaxValue;
            return;
        }
        long now = Environment.TickCount64;
        if (hoverDue == 0) hoverDue = now + 600;
        if (now < hoverDue) return;
        hoverDue = long.MaxValue;
        PetHead();
    }

    internal void Configure(bool en)
    {
        PauseChat();
        english = en;
        Title = Features.Name(Feature.Avatar, english);
        AutomationProperties.SetHelpText(this, L("单击或悬停摸头 · 拖动移动 · 滚轮缩放 · 右键设置 · 拖入头像",
            "Click or hover over the head to pet · Drag to move · Scroll to resize · Right-click for options · Drop a portrait"));
    }

    internal void Strike()
    {
        PauseChat();
        if (pet == null) figure.Tap(left = !left);
        else if (petAction == 0 && !figure.ReducedMotion) StartPetAction(6);
    }

    private void PauseChat()
    {
        if (Speech != null) Speech.IsOpen = false;
        Speech = null;
        chatAfter = Environment.TickCount64 + 45_000;
    }

    internal void SetChat(bool enabled)
    {
        options = options with { Quiet = !enabled };
        PauseChat();
        Remember();
    }

    internal void SetMoves(bool enabled)
    {
        options = options with { Still = !enabled };
        figure.IdleMovesEnabled = enabled;
        if (pet != null) StartPetAction(0);
        Remember();
    }

    // Reuse the existing gaze tick. Only the idle deadline and the current
    // pose matter. Neither the draft nor the active application is inspected.
    internal void ChatTick(long now)
    {
        bool canChat = pet == null ? figure.CanChat : petAction == 0;
        if (Speech != null)
        {
            if (now >= chatEnd || !reporting && !canChat)
            {
                Speech.IsOpen = false;
                Speech = null;
            }
            return;
        }
        if (now < chatAfter || !IsVisible || options.Quiet || press != null || menuOpen ||
            zoomQueued || !canChat || Mouse.Captured != null) return;
        string words = line switch
        {
            0 => L("我就闪一下。", "Back in a flash."),
            1 => L("偷喝一口，嘘。", "Just a little sip…"),
            2 => L("要不要一起伸个懒腰？", "Stretch break together?"),
            3 => L("我刚才数了三朵云。", "I just counted three clouds."),
            _ => L("我帮你看着键盘。", "I'll watch the keyboard.")
        };
        line = (line + Random.Shared.Next(1, 5)) % 5;
        Say(words,now);
    }

    private void Say(string words, long now, bool updateStatus = false)
    {
        if (overTools) return; // Popup has a separate HWND without capture exclusion.
        reporting = updateStatus;
        chatEnd = now + 4200;
        chatAfter = now + Random.Shared.Next(120_000, 240_001);
        var ink = Brushes.Black;
        var paper = Brushes.White;
        var card = new StackPanel { Margin = new Thickness(2) };
        card.Children.Add(new Border
        {
            Background = paper, BorderBrush = ink,
            BorderThickness = new Thickness(1.5), Padding = new Thickness(14, 7, 14, 7),
            Child = new TextBlock { Text = words, FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                Foreground = ink, FontSize = 14, FontWeight = FontWeights.Medium }
        });
        foreach (int size in new[] { 7, 4 })
            card.Children.Add(new System.Windows.Shapes.Rectangle
            {
                Width = size, Height = size, Fill = paper, Stroke = ink, StrokeThickness = 1,
                Margin = new Thickness(size == 7 ? 18 : 6, 2, 0, 0)
            });
        Speech = new Popup
        {
            PlacementTarget = (UIElement)Content, Placement = PlacementMode.Top, AllowsTransparency = true,
            StaysOpen = true, IsHitTestVisible = false, Focusable = false, Child = card,
            PopupAnimation = SystemParameters.ClientAreaAnimation && !Program.Testing ? PopupAnimation.Fade : PopupAnimation.None
        };
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Speech.HorizontalOffset = (ActualWidth - card.DesiredSize.Width) * .5;
        Speech.Opened += (_, _) =>
        {
            if (PresentationSource.FromVisual(card) is HwndSource source)
                LaunchSplash.MakePassive(source.Handle);
        };
        Speech.IsOpen = true;
    }

    internal void ScrollAvatar(int delta)
    {
        if (!IsVisible || press != null || delta == 0) return;
        double next = Math.Clamp(requestedSize + delta / 10d, 84, 336);
        if (next == requestedSize) return;
        requestedSize = next;
        if (zoomQueued) return;
        zoomQueued = true;
        CompositionTarget.Rendering += RenderZoom;
    }

    private void RenderZoom(object? sender, EventArgs e)
    {
        if (!zoomQueued) return;
        CompositionTarget.Rendering -= RenderZoom;
        zoomQueued = false;
        int size = (int)Math.Round(requestedSize);
        if (options.Size == size) return;
        saveZoom.Stop();
        saveZoom.Start();
        ApplySize(size);
    }

    private void FinishZoom()
    {
        RenderZoom(null, EventArgs.Empty);
        if (!saveZoom.IsEnabled) return;
        if (IsVisible) KeepVisible();
        Remember();
    }

    internal void ResizeAvatar(int size)
    {
        requestedSize = Math.Clamp(size, 84, 336);
        if (requestedSize == options.Size) return;
        saveZoom.Stop();
        ApplySize((int)requestedSize);
    }

    private void ApplySize(int size)
    {
        PauseChat();
        InterruptAvatar();
        options = options with { Size = size };
        // Preserve the same base for the entire gesture. Rounding a series of
        // tiny deltas independently would slowly pull the character sideways.
        var anchor = zoomBase ??= new Point(Left + Width / 2, Top + Height);
        Left = anchor.X - options.Size / 2d;
        Top = anchor.Y - options.Size / 1.2;
        Width = options.Size;
        Height = Width / 1.2;
        if (placementQueued) return;
        placementQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            placementQueued = false;
            if (!IsVisible) return;
            KeepVisible();
            if (!saveZoom.IsEnabled) Remember();
        }));
    }

    private void KeepVisible()
    {
        if (!Native.GetWindowRect(this.Handle(), out var r)) return;
        var work = System.Windows.Forms.Screen.FromHandle(this.Handle()).WorkingArea;
        int x = Math.Clamp(r.Left, work.Left, Math.Max(work.Left, work.Right - (r.Right - r.Left)));
        int y = Math.Clamp(r.Top, work.Top, Math.Max(work.Top, work.Bottom - (r.Bottom - r.Top)));
        if (x != r.Left || y != r.Top) Native.SetWindowPos(this.Handle(), 0, x, y, 0, 0, 0x15);
    }

    private void Remember()
    {
        saveZoom.Stop();
        zoomBase = null;
        if (hopHome != null || temporary) return;
        options = options with { Visible = true, X = Left, Y = Top };
        if (options == saved) return;
        saved = options;
        save(options);
    }

    // Keep optional image decoding and pack parsing off the default startup
    // path. A selected look still appears on the very first frame.
    private void LoadLooks(bool menu)
    {
        if (!portraitLoaded && (menu || options.Portrait))
        {
            portraitLoaded = true;
            if (portrait == null && File.Exists(portraitFile)) portrait = AvatarPortrait.Load(portraitFile);
        }
        if (!packLoaded && (menu || options.ExtraOutfit != null))
        {
            packLoaded = true;
            if (pack == null && File.Exists(packFile)) pack = LeftyPack.Load(packFile);
        }
    }

    private void UpdateFigure()
    {
        LoadLooks(menu:false);
        figure.Costume = options.Costume;
        figure.Wear(SelectedAccessory);
        figure.Customize(Colors[options.Tint], options.Portrait ? portrait : null);
    }

    internal void Import(string path)
    {
        try
        {
            var image = AvatarPortrait.Decode(path);
            AvatarPortrait.Save(image, portraitFile);
            portrait = image;
            Change(options with { Portrait = true });
        }
        catch (Exception)
        {
            MessageBox.Show(this, L("请使用本地 PNG 或 JPG 头像（最大 16 MB），并检查存储权限。",
                "Use a local PNG or JPG portrait up to 16 MB and check storage permissions."), Title);
        }
    }

    private void Change(AvatarOptions next)
    {
        UseClassic();
        options = next;
        UpdateFigure();
        Strike();
        Remember();
    }

    internal void ShowOptions()
    {
        PauseChat();
        InterruptAvatar();
        EndPress();
        FinishZoom();
        hoverDue = long.MaxValue;
        BuildOptions().IsOpen = true;
    }

    internal ContextMenu BuildOptions()
    {
        LoadLooks(menu:true);
        var menu = new ContextMenu { PlacementTarget = (UIElement)Content };
        CaptureEditor.StyleMenu(menu, Appearance.Default);
        menu.Opened += (_, _) => menuOpen = true;
        menu.Closed += (_, _) => menuOpen = false;
        MenuItem Item(string title, Action action, bool selected = false)
        {
            var item = new MenuItem { Header = title, IsChecked = selected };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }
        if (Stats is { } stats)
        {
            string total = stats.Today.ToString("N0");
            string title = L($"左助今日按键  ·  {total}", $"Lefty keys today  ·  {total}");
            if (!stats.Enabled) title += L("（已暂停）", " (paused)");
            Item(title, () =>
            {
                if (!stats.SetEnabled(!stats.Enabled))
                    MessageBox.Show(this, L("无法保存统计设置，当前已暂停。请检查写入权限，重启后核对开关。",
                        "Could not save this setting. Counting is paused. Check write access and verify the switch after restarting."), Title);
            }, stats.Enabled).ToolTip =
                stats.Enabled ? L("暂停统计", "Pause counting") : L("继续统计", "Resume counting");
            menu.Items.Add(new Separator());
        }
        if (pet != null || !options.Portrait || portrait == null)
        {
            AddActions(menu);
            Item(L("闲时小动作", "Idle gestures"), () => SetMoves(options.Still), !options.Still);
            Item(L("桌面跑跳和飞行", "Roam the desktop"), () =>
            {
                options = options with { StayPut = !options.StayPut };
                figure.TravelEnabled = !options.StayPut;
                InterruptAvatar();
                Remember();
            }, !options.StayPut);
            Item(L("偶尔冒泡", "Occasional chat"), () => SetChat(options.Quiet), !options.Quiet);
            menu.Items.Add(new Separator());
        }
        Item(L("导入人物头像…", "Import portrait…"), () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = L("选择头像，图片会居中裁成正方形", "Choose a portrait · center square crop"),
                AddToRecent = false, Filter = "PNG / JPEG|*.png;*.jpg;*.jpeg"
            };
            if (dialog.ShowDialog(this) == true) Import(dialog.FileName);
        });
        if (portrait != null)
        {
            Item(L("我的人物", "My character"), () => Change(options with { Portrait = true }), pet == null && options.Portrait);
            Item(L("移除本地头像", "Remove saved portrait"), () =>
            {
                try { File.Delete(portraitFile); }
                catch (Exception) { MessageBox.Show(this, L("无法移除头像。", "Could not remove the portrait."), Title); return; }
                portrait = null;
                Change(options with { Portrait = false });
            });
        }
        menu.Items.Add(new Separator());
        Item("Lefty", () => Change(options with { Portrait = false }),
            pet == null && (!options.Portrait || portrait == null));
        AddWardrobe(menu);
        AddPetCatalog(menu);
        var update = Item(updating != null ? L("正在找新花样…","Checking for new looks…") :
            L("有新花样吗", "Get new looks"), () => _ = RefreshPack(LeftyPack.UpdateAsync));
        update.IsEnabled = updating == null;
        var tint = new MenuItem { Header = L("配色", "Color") };
        menu.Items.Add(tint);
        string[] names = [L("初雪", "Snow"), L("月白", "Moonlight"), L("雾银", "Silver"), L("铅灰", "Pencil"), L("雨云", "Raincloud")];
        for (int i = 0; i < Colors.Length; ++i)
        {
            int index = i;
            var color = new MenuItem { Header = names[i], IsChecked = options.Tint == index,
                Icon = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7),
                    BorderBrush = Brushes.DimGray, BorderThickness = new Thickness(1), Background = new SolidColorBrush(Colors[i]) } };
            color.Click += (_, _) => Change(options with { Tint = index });
            tint.Items.Add(color);
        }
        menu.Items.Add(new Separator());
        Item(L("隐藏人物", "Hide character"), Close);
        return menu;
    }
}
