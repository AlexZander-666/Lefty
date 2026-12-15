using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Luobi;

// The small entry window owns the session. The workbench, ink controls and
// dictionary do not have to be constructed just to capture a quick thought.
internal sealed class DesktopSession : IDisposable
{
    private const int Entry = 100, Recent = 101;
    private readonly Quick quick = new();
    private readonly HashSet<int> keys = new();
    private readonly Forms.NotifyIcon tray = new();
    private AppearanceProfile profile;
    private Desk? desk;
    private nint hwnd;
    private string conflicts = "";
    private bool disposed;
    private bool confirming;
    private ShortcutEditor? editor;
    internal Tour? Tutorial { get; private set; }
    private Action? returnFromTour;
    private KeyMap automatic = KeyMap.Default;
    internal KeyMap Map => profile.Shortcuts ?? automatic;
    private string T(string zh, string en) => profile.Current.English ? en : zh;

    internal DesktopSession(AppearanceProfile settings, Desk? workbench = null)
    {
        profile = settings;
        desk = workbench;
        quick.IsSaveShortcut = (key, mods) => new Chord(key, mods) == Map.Save;
        quick.SaveShortcutLabel = Map.Save.ToString();
        quick.Configure(profile.Current);
        quick.OpenDesk += ShowDesk;
    }

    internal bool HasTray => tray.Visible && tray.Icon != null;
    internal bool HasKey(int id) => keys.Contains(id);
    internal bool WorkbenchLoaded => desk != null;
    internal bool QuickKeysRegistered => HasKey(Entry) && HasKey(Recent);

    internal void Start()
    {
        hwnd = new WindowInteropHelper(quick).EnsureHandle();
        HwndSource.FromHwnd(hwnd)!.AddHook(Shortcut);
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowEntry(); };
        conflicts = Register(Map);
        if (profile.Shortcuts == null && (!QuickKeysRegistered || !HasKey('L') || !HasKey('O')))
        {
            int registered = keys.Count;
            ReleaseKeys();
            var other = Register(KeyMap.Alternate);
            if (keys.Count > registered && QuickKeysRegistered)
            {
                automatic = KeyMap.Alternate;
                conflicts = other;
            }
            else
            {
                ReleaseKeys();
                conflicts = Register(Map);
            }
        }
        RefreshMenu();
        tray.Visible = true;
        if (!Program.Testing) StartWelcome(Path.Combine(Path.GetDirectoryName(AppearanceStore.FilePath)!, "tour-seen"));
        if (automatic == KeyMap.Alternate && !Program.Testing)
            tray.ShowBalloonTip(4500, tray.Text, T("默认快捷键被占用。Ctrl+4 快写，Ctrl+5 最近记录。",
                "Default keys in use. Ctrl+4 opens Quick Note, Ctrl+5 opens Recent."), Forms.ToolTipIcon.Info);
        if (conflicts.Length == 0) return;
        string warning = T("快捷键冲突，请使用托盘。", "Shortcut unavailable. Use the tray.") + " " + conflicts;
        if (desk != null) desk.Inform(warning, true);
        if (!Program.Testing) tray.ShowBalloonTip(4000, tray.Text, warning, Forms.ToolTipIcon.Warning);
    }

    private string Register(KeyMap map)
    {
        var failed = new List<string>();
        foreach (var (id, chord) in map.Global())
        {
            if (chord.Register(hwnd, id)) keys.Add(id);
            else failed.Add(chord.ToString());
        }
        return string.Join(", ", failed);
    }

    private void ReleaseKeys()
    {
        foreach (int id in keys) Native.UnregisterHotKey(hwnd, id);
        keys.Clear();
    }

    internal string? TryKeys(KeyMap proposed)
    {
        if (!proposed.Valid) return T("组合键无效或重复。", "Invalid or duplicate shortcut.");
        ReleaseKeys();
        string failed = Register(proposed);
        if (failed == "" && proposed.Simulate.Register(hwnd, 102))
            Native.UnregisterHotKey(hwnd, 102);
        else
        {
            ReleaseKeys();
            return T("快捷键已被占用，请更换 ", "Shortcut unavailable. Change ") +
                   (failed == "" ? proposed.Simulate.ToString() : failed);
        }
        var updated = profile with { Shortcuts = proposed };
        if (!Program.Testing && !AppearanceStore.Save(AppearanceStore.FilePath, updated))
        {
            ReleaseKeys();
            return T("无法保存快捷键。", "Could not save shortcuts.");
        }
        conflicts = "";
        profile = updated;
        quick.SaveShortcutLabel = Map.Save.ToString();
        quick.Configure(profile.Current);
        if (desk != null) { desk.Shortcuts = Map; desk.Conflicts = ""; desk.UpdateShortcutHints(); }
        RefreshMenu();
        return null;
    }

    private void EditKeys()
    {
        if (editor != null || !Ready()) return;
        quick.Hide();
        ReleaseKeys();
        try
        {
            editor = new ShortcutEditor(profile.Current, Map, TryKeys);
            editor.ShowDialog();
        }
        finally
        {
            editor = null;
            if (keys.Count == 0 && !disposed) conflicts = Register(Map);
        }
    }

    private nint Shortcut(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (Program.Testing || confirming || msg != 0x0312 || !keys.Contains((int)w)) return 0;
        handled = true;
        if (w == Entry) ShowEntry();
        else if (w == Recent) ShowRecent();
        else
        {
            LeaveTour();
            quick.Hide();
            Workbench.DispatchShortcut((int)w);
        }
        return 0;
    }

    private Desk Workbench
    {
        get
        {
            if (desk == null)
            {
                desk = new Desk(profile);
                desk.TourRequested += OpenTutorial;
                desk.ProfileChanged += value => Configure(value with { Shortcuts = profile.Shortcuts });
            }
            desk.Conflicts = conflicts;
            desk.Shortcuts = Map;
            desk.UpdateShortcutHints();
            return desk;
        }
    }

    internal void StartWelcome(string marker)
    {
        if (File.Exists(marker)) ShowEntry();
        else ShowTour(marker);
    }

    internal void OpenTutorial() => ShowTour(null);

    private void ShowTour(string? marker)
    {
        if (Tutorial != null) { Tutorial.Activate(); return; }
        bool fromDesk = desk?.IsVisible == true;
        if (!Ready()) return;
        returnFromTour = fromDesk ? ShowDesk : quick.Recent.IsVisible ? ShowRecent : ShowEntry;
        quick.Hide();
        Tutorial = new Tour(profile.Current, Map, HasKey);
        Tutorial.Closed += (_, _) =>
        {
            Tutorial = null;
            if (marker != null && !Tour.MarkSeen(marker) && !disposed && !Program.Testing)
                tray.ShowBalloonTip(4000, tray.Text, T("无法保存教程设置，下次启动时将再次显示。",
                    "Could not save your preference. The tour will open again at startup."), Forms.ToolTipIcon.Warning);
            var resume = returnFromTour;
            returnFromTour = null;
            if (!disposed) resume?.Invoke();
        };
        Tutorial.Show();
    }

    // A requested hotkey or tray action takes precedence over restoring the previous view.
    private void LeaveTour()
    {
        returnFromTour = null;
        Tutorial?.Close();
    }

    private bool Ready()
    {
        if (disposed || confirming || editor != null || desk?.IsModal == true) return false;
        LeaveTour();
        desk?.Fold();
        return true;
    }

    internal void ShowEntry() { if (Ready()) quick.ShowEntry(); }
    internal void ShowRecent() { if (Ready()) quick.ShowRecent(); }
    internal void ShowDesk()
    {
        if (editor != null) { editor.Activate(); return; }
        LeaveTour();
        quick.Hide();
        Workbench.Reveal();
    }

    private void Configure(AppearanceProfile value)
    {
        profile = value;
        quick.Configure(profile.Current);
        RefreshMenu();
        Persist();
    }

    private void Persist()
    {
        if (!Program.Testing && !AppearanceStore.Save(AppearanceStore.FilePath, profile))
            tray.ShowBalloonTip(4000, tray.Text, Ui.Translate("外观已应用，但无法保存。请检查本地应用数据目录。",
                profile.Current.English), Forms.ToolTipIcon.Warning);
    }

    private void RefreshMenu()
    {
        var old = tray.ContextMenuStrip;
        var menu = new Forms.ContextMenuStrip();
        string keysHint = Map.Entry + " / " + Map.Recent;
        void Add(string label, Action action) => menu.Items.Add(label, null, (_, _) =>
        {
            if (confirming || disposed) return;
            if (editor != null) { editor.Activate(); return; }
            if (desk?.IsModal == true) { desk.Reveal(); return; }
            action();
        });
        Add(T("快写", "Quick entry") + "    " + Map.Entry, ShowEntry);
        Add(T("最近记录", "Recent") + "    " + Map.Recent, ShowRecent);
        Add(T("工作台", "Workbench") + "    " + Map.Desk, ShowDesk);
        Add(T("屏幕取词", "Capture text") + "    " + Map.Scan, () => { LeaveTour(); quick.Hide(); Workbench.DispatchShortcut('O'); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add(T("外观与语言", "Appearance and language"), () => { ShowDesk(); Workbench.OpenStudio(); });
        Add(T("恢复默认外观", "Restore default appearance"), () =>
        {
            if (desk?.IsModal == true) return;
            ShowDesk();
            Workbench.SaveAppearance(profile with { Current = Appearance.Default with { English = profile.Current.English } });
        });
        Add(T("快捷键…", "Shortcuts…"), EditKeys);
        Add(T("新手教程", "Getting Started"), OpenTutorial);
        Add(T("使用指南", "Help"), () => { if (desk?.IsModal != true) { ShowDesk(); Workbench.ShowHelp(); } });
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add(T("退出并清除记录", "Quit and clear drafts"), Quit);
        tray.Text = T("纸波纹", "Zephyr") + " · " + keysHint;
        tray.ContextMenuStrip = menu;
        if (old != null) quick.Dispatcher.BeginInvoke(new Action(old.Dispose));
    }

    private void Quit()
    {
        if (desk?.IsModal == true || confirming) return;
        if (quick.HasDraft || desk?.Editor.Text.Length > 0)
        {
            confirming = true;
            try
            {
                if (!Confirmation.Ask(Tutorial != null ? Tutorial : quick.IsVisible ? quick : desk?.IsVisible == true ? desk : null,
                    profile.Current, T("退出将清除草稿和全部快写记录，确定退出吗？", "Quit and clear all drafts and recent entries?"),
                    T("退出并清除", "Quit and clear"))) return;
            }
            finally { confirming = false; }
        }
        Dispose();
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        LeaveTour();
        ReleaseKeys();
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose();
        desk?.CleanUp();
        quick.Shutdown();
    }
}
