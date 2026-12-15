using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Luobi;

internal sealed class DesktopSession : IDisposable
{
    private const int Entry = 100, Recent = 101;
    private Quick? quick;
    private readonly ShortcutWindow shortcuts;
    private readonly LocalTranslation translator = new();
    private readonly Action<string> copy;
    private readonly Dictionary<int, Feature> keys = new();
    private string? packageNotice;
    private readonly Forms.NotifyIcon tray = new();
    private AppearanceProfile profile;
    private Desk? desk;
    private nint hwnd => shortcuts.Handle;
    private string conflicts = "";
    private bool disposed;
    private bool confirming;
    private ShortcutEditor? editor;
    private VoiceSettings? voiceSettings;
    private UpdateWindow? updates;
    internal Tour? Tutorial { get; private set; }
    internal LaunchSplash? Launch { get; private set; }
    private Action? returnFromTour;
    internal KeyMap Map => profile.Shortcuts ?? KeyMap.Default;
    private string T(string zh, string en) => profile.Current.English ? en : zh;

    internal DesktopSession(AppearanceProfile settings, Desk? workbench = null, Action<string>? clipboard = null)
    {
        profile = settings;
        // Test sessions never access the user's clipboard, including cold-start checks.
        copy = clipboard ?? (Program.Testing ? _ => { } : Clipboard.SetText);
        shortcuts = new ShortcutWindow(this);
        desk = workbench;
        if (workbench != null) Connect(workbench);
        RefreshTranslation();
    }

    // Only entry, history and saving a note need the quick editor and its in-memory notes.
    private Quick QuickEditor => quick ??= CreateQuick();

    private Quick CreateQuick()
    {
        var window = new Quick(copy, profile.Current, Map);
        window.CommandRequested += QuickCommand;
        window.Translation.Attach(window.Entry, translator.TranslateAsync, copy);
        window.Translation.Dismissed += () => { SetTranslation(false); window.Entry.Focus(); };
        window.Translation.Configure(profile.AutoTranslate && Map.Enabled(Feature.Translate), profile.Current.English);
        window.Voice.SettingsRequested += OpenVoiceSettings;
        return window;
    }

    // Local quick-entry shortcuts use the same controllers as the workspace.
    // Never copy text between the two independent editors to run a command.
    private void QuickCommand(Feature feature)
    {
        if (disposed || confirming || editor != null || voiceSettings != null || desk?.IsModal == true ||
            quick?.Entry.IsVisible != true || !Map.Enabled(feature)) return;
        switch (feature)
        {
            case Feature.Translate:
            case Feature.Favorites:
            case Feature.Shortcuts:
            case Feature.ResetAppearance:
                Command(feature);
                break;
            case Feature.VoiceSettings: OpenVoiceSettings(); break;
            case Feature.Tutorial: OpenTutorial(); break;
            case Feature.Updates: OpenUpdates(); break;
            case Feature.ImageTools:
                Workbench.BeginScan(Map.Enabled(Feature.Scan) ? CaptureMode.Region :
                    Map.Enabled(Feature.Scroll) ? CaptureMode.Scroll : CaptureMode.Record, quick);
                break;
            case Feature.More:
            case Feature.Appearance:
            case Feature.Uninstall:
            case Feature.FileSearch:
                ShowDesk();
                Workbench.RunFeature(feature);
                if (feature != Feature.More && !disposed && Workbench.IsVisible) ShowEntry();
                break;
        }
    }

    internal bool HasTray => tray.Visible && tray.Icon != null;
    internal bool HasKey(int id) => keys.ContainsKey(id);
    internal bool QuickKeysRegistered => HasKey(Entry) && HasKey(Recent);

    internal void Start(bool showConflictDialog = true)
    {
        // HWND_MESSAGE keeps global hotkeys separate from typing confirmation on
        // the originating editor's HWND, without another hidden WPF visual tree.
        shortcuts.CreateHandle(new Forms.CreateParams { Parent = (nint)(-3) });
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray.MouseClick += (_, e) => TrayClick(e.Button);
        tray.MouseDown += (_, e) => { if (e.Button == Forms.MouseButtons.Right) PrepareTrayMenu(); };
        // Some shell context requests deliver only the release notification.
        tray.MouseUp += (_, e) =>
        {
            if (disposed || e.Button != Forms.MouseButtons.Right || TrayMenuLoaded) return;
            PrepareTrayMenu();
            tray.ContextMenuStrip?.Show(Forms.Cursor.Position);
        };
        conflicts = Register(Map);
        RefreshMenu();
        tray.Visible = true;
        var window = Workbench;
        Application.Current.MainWindow = window;
        bool warn = showConflictDialog && conflicts.Length != 0;
        if (!warn && LaunchSplash.Enabled && !window.IsVisible)
        {
            Launch = new LaunchSplash(window);
            Launch.Closed += (_, _) => Launch = null;
            Launch.Present();
        }
        else window.Reveal();
        if (conflicts.Length == 0) return;
        string Warning() => T($"快捷键冲突，{conflicts} 已被占用。可从托盘打开功能或更换快捷键。",
            $"Shortcut conflict ({conflicts}). Use the tray menu or change your shortcuts.");
        string warning = Warning();
        window.Inform(warning, true);
        if (!warn) return;
        confirming = true;
        try
        {
            if (!Confirmation.Ask(window, profile.Current, warning, T("修改快捷键", "Edit shortcuts"))) return;
        }
        finally { confirming = false; }
        EditKeys();
        if (window.Status.Text == warning)
        {
            if (conflicts.Length == 0) window.Inform(T("快捷键已可用。", "Shortcuts are available."));
            else window.Inform(Warning(), true);
        }
    }

    internal void TrayClick(Forms.MouseButtons button)
    {
        if (button == Forms.MouseButtons.Left) ShowDesk();
    }

    private string Register(KeyMap map, KeyMap? tolerateExisting = null)
    {
        var failed = new List<string>();
        foreach (var (id, chord, action) in map.Registrations())
        {
            if (chord.Register(hwnd, id)) keys.Add(id, action);
            else if (tolerateExisting == null || !tolerateExisting.KeysFor(action).Contains(chord))
                failed.Add(chord.ToString());
        }
        return string.Join(", ", failed);
    }

    private void ReleaseKeys()
    {
        foreach (int id in keys.Keys) Native.UnregisterHotKey(hwnd, id);
        keys.Clear();
    }

    internal string? TryKeys(KeyMap proposed)
    {
        if (!proposed.Valid) return T("组合键无效或重复。", "Invalid or duplicate shortcut.");
        var before = Map;
        ReleaseKeys();
        string? Rollback(string error)
        {
            ReleaseKeys();
            if (editor == null) conflicts = Register(before);
            return error;
        }
        // A previously occupied key should not prevent changing the toolbar or
        // restoring a feature. A newly assigned unavailable key still rejects the edit.
        string failed = Register(proposed, editor == null ? null : before);
        if (failed == "" && proposed.Enabled(Feature.Simulate))
        {
            foreach (var key in proposed.KeysFor(Feature.Simulate))
            {
                if (editor != null && before.KeysFor(Feature.Simulate).Contains(key)) continue;
                if (!key.Register(hwnd, 102)) { failed = key.ToString(); break; }
                Native.UnregisterHotKey(hwnd, 102);
            }
        }
        if (failed != "") return Rollback(T("快捷键已被占用，请更换 ", "Shortcut unavailable. Change ") + failed);
        var updated = profile with { Shortcuts = proposed };
        if (!Program.Testing && !AppearanceStore.Save(AppearanceStore.FilePath, updated))
            return Rollback(T("无法保存设置。", "Could not save settings."));
        conflicts = string.Join(", ", proposed.Global().Where(k => !HasKey(k.Id)).Select(k => k.Hotkey));
        profile = updated;
        quick?.ConfigureKeys(Map);
        quick?.Configure(profile.Current);
        if (desk != null) { desk.Shortcuts = Map; desk.Conflicts = conflicts; desk.UpdateShortcutHints(); }
        RefreshTranslation();
        if (!Map.Enabled(Feature.Updates)) updates?.Close();
        if (!Program.Testing)
        {
            foreach (var f in Features.All.Where(FeaturePackages.Supported))
            {
                if (before.Enabled(f) && !Map.Enabled(f) && !FeaturePackages.Remove(f))
                    packageNotice = T("功能已停用。部分组件仍在使用或目录不可写，请重启后在「功能下载」中重试卸载。",
                        "Disabled. Some components are busy or read-only. Retry removal in Downloads after restart.");
                if (!before.Enabled(f) && Map.Enabled(f) && !FeaturePackages.Installed(f))
                    packageNotice = T("部分组件需重新安装，请打开「常用功能 → 功能下载」。",
                        "Reinstall missing components in Favorites → Downloads.");
            }
        }
        RefreshMenu();
        return null;
    }

    private void EditKeys(bool favorites = false)
    {
        bool returnToDesk = desk?.IsVisible == true;
        bool returnToQuick = quick?.Entry.IsVisible == true;
        if (editor != null || !Ready()) return;
        quick?.Hide();
        ReleaseKeys();
        try
        {
            editor = new ShortcutEditor(profile.Current, Map, TryKeys, favorites,
                owner => new FeatureDownloads((ShortcutEditor)owner, profile.Current).ShowDialog());
            editor.ShowDialog();
        }
        finally
        {
            editor = null;
            if (keys.Count == 0 && !disposed)
            {
                conflicts = Register(Map);
                RefreshMenu();
            }
            if (returnToDesk || packageNotice != null)
            {
                ShowDesk();
                if (packageNotice != null) desk?.Inform(packageNotice, true);
                packageNotice = null;
            }
            else if (returnToQuick && !disposed) ShowEntry();
        }
    }

    private void OpenUpdates()
    {
        if (disposed || confirming || editor != null || voiceSettings != null || desk?.IsModal == true || Program.Testing) return;
        if (updates != null) { updates.Activate(); return; }
        LeaveTour();
        quick?.Hide();
        desk?.PrepareVoiceSettings();
        updates = new UpdateWindow(profile.Current) { Topmost = desk?.Topmost == true };
        updates.Closed += (_, _) => updates = null;
        updates.Show();
    }

    private void OpenVoiceSettings()
    {
        if (voiceSettings != null) { voiceSettings.Activate(); return; }
        if (disposed || confirming || editor != null || desk?.IsModal == true || Program.Testing) return;
        LeaveTour();
        quick?.PrepareForTool();
        desk?.PrepareVoiceSettings();
        try
        {
            voiceSettings = new VoiceSettings(profile.Current) { Topmost = true };
            if (quick?.IsVisible == true) voiceSettings.Owner = quick;
            else if (desk?.IsVisible == true) voiceSettings.Owner = desk;
            voiceSettings.ShowDialog();
        }
        finally { voiceSettings = null; }
    }

    private sealed class ShortcutWindow(DesktopSession session) : Forms.NativeWindow
    {
        protected override void WndProc(ref Forms.Message message)
        {
            if (message.Msg == 0x0312 && !Program.Testing && !session.disposed && !session.confirming &&
                session.voiceSettings == null && session.editor == null && session.keys.ContainsKey((int)message.WParam))
                session.DispatchShortcut((int)message.WParam);
            else base.WndProc(ref message);
        }
    }

    internal void DispatchShortcut(int id)
    {
        // Tests can explicitly dispatch the primary ids even while another
        // running instance owns the OS registration.
        if (!keys.TryGetValue(id, out var feature))
        {
            var entry = Map.Registrations().FirstOrDefault(k => k.Id == id);
            if (entry.Id == 0) return;
            feature = entry.Action;
        }
        if (quick?.CancelTyping() == true && feature == Feature.Desk) return;
        if (feature is Feature.Entry or Feature.Recent) Command(feature);
        else
        {
            LeaveTour();
            var window = Workbench;
            if (feature is Feature.Scan or Feature.Scroll or Feature.Record && quick?.IsVisible == true)
            {
                window.BeginScan(feature switch
                {
                    Feature.Scroll => CaptureMode.Scroll,
                    Feature.Record => CaptureMode.Record, _ => CaptureMode.Region
                }, quick);
                return;
            }
            if (feature == Feature.Desk && quick?.IsVisible == true)
            {
                ShowDesk();
                return;
            }
            quick?.Hide();
            if (feature is Feature.Desk or Feature.Scan)
                window.DispatchShortcut(feature == Feature.Desk ? 'L' : 'O');
            else
            {
                if (feature is Feature.Board or Feature.PinImage or Feature.PinText) window.Reveal();
                window.RunFeature(feature);
            }
        }
    }

    private void Command(Feature f)
    {
        if (disposed || confirming || editor != null) return;
        switch (f)
        {
            case Feature.Entry: ShowEntry(); break;
            case Feature.Save:
                if (desk == null || !Map.Enabled(f)) return;
                desk.SaveDraft(QuickEditor);
                break;
            case Feature.Recent: ShowRecent(); break;
            case Feature.ClearRecent:
                if (Map.Enabled(f) && Map.Enabled(Feature.Recent) && Ready()) QuickEditor.ShowRecent(confirmClear: true);
                break;
            case Feature.Shortcuts: EditKeys(); break;
            case Feature.Favorites: EditKeys(true); break;
            case Feature.Translate:
                if (Map.Enabled(f)) SetTranslation(!profile.AutoTranslate);
                break;
            case Feature.ResetAppearance:
                if (!Map.Enabled(f)) return;
                ShowDesk();
                Workbench.SaveAppearance(profile with { Current = Appearance.Default with { English = profile.Current.English } });
                break;
        }
    }

    private void Connect(Desk window)
    {
        window.Translation.Attach(window.Editor, translator.TranslateAsync, copy);
        window.Translation.Dismissed += () => { SetTranslation(false); window.Editor.Focus(); };
        window.CommandRequested += Command;
        window.Voice.SettingsRequested += OpenVoiceSettings;
        window.TourRequested += OpenTutorial;
        window.UpdatesRequested += OpenUpdates;
        window.ProfileChanged += value => Configure(profile with { Current = value.Current });
        window.HomeOrderChanged += value =>
        {
            profile = profile with { Shortcuts = value };
            Persist();
        };
        window.Loaded += (_, _) => RefreshTranslation();
    }

    private void RefreshTranslation()
    {
        bool enabled = profile.AutoTranslate && Map.Enabled(Feature.Translate);
        quick?.Translation.Configure(enabled, profile.Current.English);
        desk?.ConfigureTranslation(enabled, profile.Current.English);
        if (!enabled) translator.Release();
    }

    private void SetTranslation(bool enabled)
    {
        profile = profile with { AutoTranslate = enabled };
        RefreshTranslation();
        Persist();
    }

    private Desk Workbench
    {
        get
        {
            if (desk == null)
            {
                desk = new Desk(profile);
                Connect(desk);
            }
            desk.Conflicts = conflicts;
            // SourceInitialized applies the initial profile. Reopening the same
            // window must not rebuild tooltips or reconfigure dictation.
            if (!ReferenceEquals(desk.Shortcuts, Map))
            {
                desk.Shortcuts = Map;
                desk.UpdateShortcutHints();
            }
            return desk;
        }
    }

    internal void OpenTutorial()
    {
        Launch?.Close();
        if (Tutorial != null) { Tutorial.Activate(); return; }
        if (!Ready()) return;
        returnFromTour = quick?.IsVisible != true ? ShowDesk : quick.Recent.IsVisible ? ShowRecent : ShowEntry;
        quick?.Hide();
        Tutorial = new Tour(profile.Current, Map, HasKey);
        Tutorial.Closed += (_, _) =>
        {
            Tutorial = null;
            var resume = returnFromTour;
            returnFromTour = null;
            if (!disposed) resume?.Invoke();
        };
        Tutorial.Show();
    }

    // A requested hotkey or tray action takes precedence over restoring the previous view.
    private void LeaveTour()
    {
        Launch?.Close();
        returnFromTour = null;
        Tutorial?.Close();
    }

    private bool Ready(bool fold = true)
    {
        if (disposed || confirming || editor != null || voiceSettings != null || desk?.IsModal == true) return false;
        LeaveTour();
        if (fold) desk?.Fold();
        return true;
    }

    // Activate the destination before hiding the current editor. Hiding the
    // foreground window first can hand keyboard focus to another application.
    internal void ShowEntry() => ShowQuick(false);
    internal void ShowRecent() => ShowQuick(true);
    private void ShowQuick(bool recent)
    {
        if (!Map.Enabled(recent ? Feature.Recent : Feature.Entry) || !Ready(fold: false)) return;
        if (recent) QuickEditor.ShowRecent();
        else QuickEditor.ShowEntry();
        desk?.Fold();
    }
    internal void ShowDesk()
    {
        if (disposed || confirming) return;
        if (voiceSettings != null) { voiceSettings.Activate(); return; }
        if (editor != null) { editor.Activate(); return; }
        LeaveTour();
        Workbench.Reveal();
        quick?.Hide();
    }

    private void Configure(AppearanceProfile value)
    {
        profile = value;
        quick?.Configure(profile.Current);
        RefreshTranslation();
        RefreshMenu();
        Persist();
    }

    private void Persist()
    {
        if (!Program.Testing && !AppearanceStore.Save(AppearanceStore.FilePath, profile))
            tray.ShowBalloonTip(4000, tray.Text, T("设置已应用，但无法保存。请检查本地应用数据目录。",
                "Settings applied but could not be saved. Check your local app data folder."), Forms.ToolTipIcon.Warning);
    }

    internal bool TrayMenuLoaded => tray.ContextMenuStrip != null;

    internal Forms.ContextMenuStrip? PrepareTrayMenu()
    {
        if (!disposed && !TrayMenuLoaded) RefreshMenu(create: true);
        return tray.ContextMenuStrip;
    }

    private void RefreshMenu(bool create = false)
    {
        var old = tray.ContextMenuStrip;
        tray.Text = T("左助", "Lefty");
        if (!create && old == null) return;
        var menu = new Forms.ContextMenuStrip();
        void Add(Feature? feature, string label, Action action)
        {
            // Display only. Global registration and editor bindings own dispatch.
            menu.Items.Add(new Forms.ToolStripMenuItem(label, null, (_, _) =>
            {
                if (confirming || disposed) return;
                if (voiceSettings != null) { voiceSettings.Activate(); return; }
                if (editor != null) { editor.Activate(); return; }
                if (desk?.IsModal == true) { desk.Reveal(); return; }
                action();
            })
            {
                Tag = feature,
                ShortcutKeyDisplayString = feature is { } f ? Map.Hint(f) : ""
            });
        }
        if (Map.Enabled(Feature.Entry)) Add(Feature.Entry, T("快写", "Quick entry"), ShowEntry);
        if (Map.Enabled(Feature.Recent)) Add(Feature.Recent, T("最近记录", "Recent"), ShowRecent);
        Add(Feature.Desk, T("工作台", "Workbench"), ShowDesk);
        if (Map.Enabled(Feature.Scan)) Add(Feature.Scan, Features.Name(Feature.Scan, profile.Current.English),
            () => { LeaveTour(); Workbench.BeginScan(CaptureMode.Region, quick?.IsVisible == true ? quick : null); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add(Feature.Favorites, T("常用功能…", "Favorites…"), () => EditKeys(true));
        Add(Feature.Shortcuts, T("快捷键…", "Shortcuts…"), () => EditKeys());
        if (Map.Enabled(Feature.Appearance)) Add(Feature.Appearance, Features.Name(Feature.Appearance, profile.Current.English), () => { ShowDesk(); Workbench.OpenStudio(); });
        if (Map.Enabled(Feature.VoiceSettings)) Add(Feature.VoiceSettings, T("语音输入…", "Voice input…"), OpenVoiceSettings);
        if (Map.Enabled(Feature.ResetAppearance)) Add(Feature.ResetAppearance, T("恢复默认外观", "Restore default appearance"), () => Command(Feature.ResetAppearance));
        if (Map.Enabled(Feature.Tutorial)) Add(Feature.Tutorial, T("新手教程", "Getting Started"), OpenTutorial);
        if (Map.Enabled(Feature.Updates)) Add(Feature.Updates, T("检查更新…", "Check for updates…"), OpenUpdates);
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add(null, T("退出并清除记录", "Quit and clear drafts"), Quit);
        tray.ContextMenuStrip = menu;
        if (old != null) Application.Current.Dispatcher.BeginInvoke(new Action(old.Dispose));
    }

    private void Quit()
    {
        if (disposed || desk?.IsModal == true || confirming) return;
        quick?.PrepareForTool();
        if (quick?.HasDraft == true || desk?.Editor.Text.Length > 0)
        {
            confirming = true;
            try
            {
                if (!Confirmation.Ask(Tutorial != null ? Tutorial : quick?.IsVisible == true ? quick : desk?.IsVisible == true ? desk : null,
                    profile.Current, T("退出将清除草稿和全部快写记录，确定退出吗？", "Quit and clear all drafts and recent entries?"),
                    T("退出并清除", "Quit and clear"))) return;
            }
            finally { confirming = false; }
        }
        if (updates != null)
        {
            // Let the transfer finish removing its temporary file before shutting down WPF.
            confirming = true;
            updates.Closed += (_, _) => Application.Current.Dispatcher.BeginInvoke(new Action(FinishQuit));
            updates.Close();
            return;
        }
        FinishQuit();
    }

    private void FinishQuit()
    {
        Dispose();
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        // Cancel before releasing the native sessions. Otherwise closing the
        // app could wait for every remaining paragraph in a long draft.
        desk?.Translation.Configure(false, profile.Current.English);
        quick?.Translation.Configure(false, profile.Current.English);
        updates?.Close();
        LeaveTour();
        ReleaseKeys();
        if (hwnd != 0) shortcuts.DestroyHandle();
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose();
        desk?.CleanUp();
        quick?.Shutdown();
        translator.Dispose();
    }
}
