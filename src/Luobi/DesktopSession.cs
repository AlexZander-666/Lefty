using System;
using System.Collections.Generic;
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
    private KeyMap automatic = KeyMap.Default;
    internal KeyMap Map => profile.Shortcuts ?? automatic;
    private string T(string zh, string en) => profile.Current.English ? en : zh;

    internal DesktopSession(AppearanceProfile settings, Desk? workbench = null)
    {
        profile = settings;
        desk = workbench;
        quick.IsSaveShortcut = (key, mods) => new Chord(key, mods) == Map.Save;
        quick.SaveShortcutLabel = Map.Save.ToString();
        quick.Configure(profile.Current, profile.ProPreview);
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
        if (!Program.Testing) ShowEntry();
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
        quick.Configure(profile.Current, profile.ProPreview);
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
                desk.HistoryCount = () => quick.Count;
                desk.ProfileChanged += value => Configure(value with { Shortcuts = profile.Shortcuts });
            }
            desk.Conflicts = conflicts;
            desk.Shortcuts = Map;
            desk.UpdateShortcutHints();
            return desk;
        }
    }

    private bool Ready()
    {
        if (disposed || confirming || editor != null || desk?.IsModal == true) return false;
        desk?.Fold();
        return true;
    }

    internal void ShowEntry() { if (Ready()) quick.ShowEntry(); }
    internal void ShowRecent() { if (Ready()) quick.ShowRecent(); }
    internal void ShowDesk()
    {
        if (editor != null) { editor.Activate(); return; }
        quick.Hide();
        Workbench.Reveal();
    }

    private void Configure(AppearanceProfile value)
    {
        profile = value;
        quick.Configure(profile.Current, profile.ProPreview);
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
        Add(T("屏幕取词", "Capture text") + "    " + Map.Scan, () => { quick.Hide(); Workbench.DispatchShortcut('O'); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add(T("外观与语言", "Appearance and language"), () => { ShowDesk(); Workbench.OpenStudio(); });
        Add(T("恢复默认外观", "Restore default appearance"), () =>
        {
            if (desk?.IsModal == true) return;
            ShowDesk();
            Workbench.SaveAppearance(profile with { Current = Appearance.Default with { English = profile.Current.English }, SavedPro = null });
        });
        Add(T("快捷键…", "Shortcuts…"), EditKeys);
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
                if (!Confirmation.Ask(quick.IsVisible ? quick : desk?.IsVisible == true ? desk : null,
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
        ReleaseKeys();
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose();
        desk?.CleanUp();
        quick.Shutdown();
    }
}
