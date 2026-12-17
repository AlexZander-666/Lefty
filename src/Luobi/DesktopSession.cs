using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Forms = System.Windows.Forms;

namespace Luobi;

internal sealed class DesktopSession : IDisposable
{
    private const int Entry = 100, Recent = 101;
    private Quick? quick;
    private AvatarWindow? avatar;
    private readonly DailyKeyStats keyStats = new(Program.Testing ? null :
        Path.Combine(Path.GetDirectoryName(AppearanceStore.FilePath)!, "daily-keys.json"));
    private readonly ShortcutWindow shortcuts;
#if !LEFTY_LITE
    private readonly LocalTranslation translator = new();
    private System.Windows.Threading.DispatcherTimer? releaseTranslation;
    internal bool HasTranslationModel => translator.HasSession;
#endif
    private readonly Action<string> copy, saveNote;
    private readonly Dictionary<int, (Feature Action, Chord Hotkey)> keys = new();
    private string? packageNotice;
    private readonly TrayIcon tray;
    private AppearanceProfile profile;
    private AppearanceProfile savedProfile;
    private readonly DesktopPresence? presence;
    private System.Windows.Threading.DispatcherTimer? handover;
    private Desk? desk;
    private nint hwnd => shortcuts.Handle;
    private string conflicts = "";
    private bool disposed;
    private bool confirming;
    private ShortcutEditor? editor;
    private VoiceSettings? voiceSettings;
    private UpdateWindow? updates;
    private LinkDownloadWindow? linkDownload;
    internal Tour? Tutorial { get; private set; }
    internal LaunchSplash? Launch { get; private set; }
    private Action? returnFromTour;
    internal KeyMap Map => profile.Shortcuts ?? KeyMap.Default;
    private string T(string zh, string en) => profile.Current.English ? en : zh;

    internal DesktopSession(AppearanceProfile settings, Desk? workbench = null, Action<string>? clipboard = null,
        DesktopPresence? presence = null)
    {
        savedProfile = profile = settings;
        Features.ActiveLabels = Map;
        this.presence = Program.Testing ? presence : new DesktopPresence(@"Local\Luobi.1.Desktop", @"Local\Luobi.2.Primary");
        // Test sessions never access the user's clipboard, including cold-start checks.
        copy = clipboard ?? (Program.Testing ? _ => { } : Clipboard.SetText);
        shortcuts = new ShortcutWindow(this);
        saveNote = clipboard ?? (Program.Testing ? copy : text => NoteClipboard.SetText(hwnd, text));
        tray = new TrayIcon(this);
        desk = workbench;
        if (workbench != null) Connect(workbench);
#if !LEFTY_LITE
        RefreshTranslation();
#endif
    }

    // Only entry, history and saving a note need the quick editor and its in-memory notes.
    private Quick QuickEditor => quick ??= CreateQuick();

    private void EditorKeyDown(object sender, KeyEventArgs e)
    {
        if (disposed || !Map.Enabled(Feature.Avatar)) return;
        keyStats.Record(e.IsRepeat);
        avatar?.Strike();
    }

    private Quick CreateQuick()
    {
        var window = new Quick(copy, profile.Current, Map, saveNote) { Workspace = () => desk };
        window.Entry.PreviewKeyDown += EditorKeyDown;
        window.CommandRequested += QuickCommand;
        window.FeatureEditRequested += (f, command) => EditFeature(window, f, command);
#if !LEFTY_LITE
        window.Translation.Attach(window.Entry, translator.TranslateAsync, copy);
        window.Translation.SourceAvailabilityChanged += TranslationSourceChanged;
        window.Translation.Dismissed += () => { SetTranslation(false); window.Entry.Focus(); };
        window.Translation.Configure(profile.AutoTranslate && Map.Enabled(Feature.Translate), profile.Current.English);
#endif
        window.Voice.SettingsRequested += OpenVoiceSettings;
        window.Voice.CurrentAppearance = () => profile.Current;
        return window;
    }

    // Local quick-entry shortcuts use the same controllers as the workspace.
    // Never copy text between the two independent editors to run a command.
    private void QuickCommand(Feature feature)
    {
        if (disposed || confirming || desk?.IsModal == true ||
            quick?.Entry.IsVisible != true || !Map.Enabled(feature)) return;
        switch (feature)
        {
#if !LEFTY_LITE
            case Feature.Translate:
#endif
            case Feature.Favorites:
            case Feature.Shortcuts:
            case Feature.ResetAppearance:
                Command(feature);
                break;
            case Feature.VoiceSettings: OpenVoiceSettings(); break;
            case Feature.Tutorial: OpenTutorial(); break;
            case Feature.Updates: OpenUpdates(); break;
            case Feature.More:
                ShowDesk();
                Workbench.RunFeature(feature);
                break;
            case Feature.Appearance:
            case Feature.FileSearch:
                Workbench.RunFeature(feature);
                break;
        }
    }

    internal bool HasTray => tray.Registered;
    internal void InformTray(string message) => desk?.Inform(message, true);

    internal void Reopen()
    {
        if (disposed) return;
        RetryShortcuts();
        tray.Refresh();
        ShowDesk();
    }

    private void RestoreTray()
    {
        if (disposed) return;
        RetryShortcuts();
        tray.Refresh();
        desk?.Inform(HasTray
            ? T("已向 Windows 注册图标。若未显示，请展开时钟旁的 ∧，将左助拖到任务栏。",
                "Icon registered. If hidden, open ∧ by the clock and drag Lefty to the taskbar.")
            : T("托盘尚未就绪，正在自动重试。重新运行左助可打开工作台。",
                "Retrying the tray icon. Run Lefty again to reopen the workspace."), !HasTray);
    }
    internal bool HasKey(int id) => keys.ContainsKey(id);
    internal bool MatchesShortcut(int id, nint message) =>
        keys.TryGetValue(id, out var binding) && binding.Hotkey.MatchesHotkey(message);
    internal bool QuickKeysRegistered => HasKey(Entry) && HasKey(Recent);

    internal void Start(bool showConflictDialog = true)
    {
        // HWND_MESSAGE keeps global hotkeys separate from typing confirmation on
        // the originating editor's HWND, without another hidden WPF visual tree.
        shortcuts.CreateHandle(new Forms.CreateParams { Parent = (nint)(-3) });
        bool companion = presence != null && !presence.TryLead();
        conflicts = Register(Map);
        RefreshMenu();
        using (var icon = Application.GetResourceStream(new Uri("pack://application:,,,/Luobi.ico")).Stream)
            tray.Start(new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize));
        var window = Workbench;
        Application.Current.MainWindow = window;
        bool warn = !companion && showConflictDialog && conflicts.Length != 0;
        if (!warn && LaunchSplash.Enabled && !window.IsVisible)
        {
            Launch = new LaunchSplash(window);
            Launch.Closed += (_, _) => Launch = null;
            Launch.Present();
        }
        else window.Reveal();
        if (!HasTray && conflicts.Length == 0) RestoreTray();
        if (companion)
        {
            // Keep both drafts alive. Don't interrupt startup with a modal
            // conflict dialog or show two pets on top of one another.
            handover = new() { Interval = TimeSpan.FromSeconds(3) };
            handover.Tick += (_, _) => RetryShortcuts();
            handover.Start();
            window.Inform(conflicts.Length == 0
                ? T("另一份左助正在运行。", "Another copy of Lefty is running.")
                : T("另一份左助正在运行。占用的快捷键会在它退出后重试。",
                    "Another copy is running. Lefty will retry busy shortcuts when it exits."), conflicts.Length != 0);
            return;
        }
        if (!Program.Testing) RestoreAvatar();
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

    private void RetryShortcuts()
    {
        if (disposed || hwnd == 0 || confirming) return;
        bool becomingPrimary = handover != null;
        if (becomingPrimary)
        {
            if (presence?.TryLead() != true) return;
            handover!.Stop();
            handover = null;
            if (!Program.Testing) RestoreAvatar();
        }
        if (conflicts.Length == 0) return;
        conflicts = Register(Map);
        if (desk != null) desk.Conflicts = conflicts;
        Tutorial?.ConfigureKeys(Map);
        if (becomingPrimary && desk?.IsVisible == true)
            desk.Inform(conflicts.Length == 0
                ? T("快捷键已恢复。", "Shortcuts restored.")
                : T($"快捷键仍被占用：{conflicts}", $"Shortcuts still in use: {conflicts}"), conflicts.Length != 0);
    }

    private string Register(KeyMap map, KeyMap? tolerateExisting = null)
    {
        var failed = new List<string>();
        foreach (var (id, chord, action) in map.Registrations())
        {
            if (keys.ContainsKey(id)) continue;
            if (chord.Register(hwnd, id)) keys.Add(id, (action, chord));
            else if (tolerateExisting == null || !tolerateExisting.KeysFor(action).Contains(chord))
                failed.Add(chord.ToString());
        }
        return string.Join(", ", failed);
    }

    private void ReleaseKeys()
    {
        foreach (var id in keys.Keys) Native.UnregisterHotKey(hwnd, id);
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
            conflicts = Register(before);
            return error;
        }
        // A previously occupied key should not prevent changing the toolbar or
        // restoring a feature. A newly assigned unavailable key still rejects the edit.
        string failed = Register(proposed, editor == null ? null : before);
        if (failed == "" && proposed.Enabled(Feature.Simulate) && proposed.Simulate.Valid &&
            (editor == null || before.Simulate != proposed.Simulate))
        {
            if (!proposed.Simulate.Register(hwnd, 102)) failed = proposed.Simulate.ToString();
            else Native.UnregisterHotKey(hwnd, 102);
        }
        if (failed != "") return Rollback(T("快捷键已被占用，请更换 ", "Shortcut unavailable. Change ") + failed);
        var updated = profile with { Shortcuts = proposed };
        if (!SaveProfile(updated))
            return Rollback(T("无法保存设置。", "Could not save settings."));
        conflicts = string.Join(", ", proposed.Global().Where(k => !HasKey(k.Id)).Select(k => k.Hotkey));
        profile = updated;
        Features.ActiveLabels = Map;
        Tutorial?.ConfigureKeys(Map);
        if (!Map.Enabled(Feature.Avatar)) avatar?.Close();
        else if (!before.Enabled(Feature.Avatar) && !Program.Testing) RestoreAvatar();
        if (avatar != null) avatar.TrickHint = Map.Hint(Feature.Trick);
        quick?.ConfigureKeys(Map);
        quick?.Configure(profile.Current);
        if (desk != null) { desk.Shortcuts = Map; desk.Conflicts = conflicts; desk.UpdateShortcutHints(); }
#if !LEFTY_LITE
        RefreshTranslation();
#endif
        if (!Map.Enabled(Feature.Updates)) updates?.Close();
        if (!Map.Enabled(Feature.LinkDownload)) linkDownload?.Close();
        if (!Program.Testing)
        {
            foreach (var f in Features.All.Where(FeaturePackages.Supported))
            {
                if (before.Enabled(f) && !Map.Enabled(f) && !FeaturePackages.Remove(f))
                    packageNotice = T("功能已停用。部分组件正在使用或目录不可写，文件已保留。",
                        "The feature is disabled. Files in use or in a read-only folder were kept.");
            }
        }
        RefreshMenu();
        return null;
    }

    private void EditKeys(bool favorites = false)
    {
        if (!Ready()) return;
        if (editor != null)
        {
            editor.RevealPage(favorites);
            return;
        }
        // Leave the workspace, its capture and the active registrations intact until Apply.
        var window = editor = new ShortcutEditor(profile.Current, Map, TryKeys, favorites)
        {
            Topmost = desk?.Topmost == true || quick?.IsVisible == true,
            ShowInTaskbar = true
        };
        window.RenameRequested += f => EditFeature(window, f, FeatureEdit.Rename);
        window.Closed += (_, _) =>
        {
            editor = null;
            if (disposed || packageNotice == null) return;
            ShowDesk();
            desk?.Inform(packageNotice, true);
            packageNotice = null;
        };
        window.ShowBeside(ToolAnchor, compact: true);
    }

    private void EditFeature(Window owner, Feature feature, FeatureEdit command)
    {
        if (disposed || confirming || desk?.IsModal == true || !Features.Available(feature)) return;
        if (command == FeatureEdit.Shortcut)
        {
            EditKeys();
            editor?.RecordShortcut(feature);
            return;
        }
        var style = owner is ShortcutEditor settings ? settings.CurrentStyle : profile.Current;
        FeatureRename.Open(owner, style, feature, Map, value =>
        {
            if (disposed) return;
            var next = Map.WithLabel(feature, style.English, value);
            if (ReferenceEquals(next, Map)) return;
            var updated = profile with { Shortcuts = next };
            if (!SaveProfile(updated))
            {
                tray.Warn(T("无法保存名称，请检查设置目录。", "Could not save the name. Check your settings folder."));
                return;
            }
            // Labels never change registration or the user's pending shortcut edits.
            profile = updated;
            Features.ActiveLabels = Map;
            editor?.SyncNames(next);
            desk?.SyncNames(next);
            quick?.SyncNames(next);
#if !LEFTY_LITE
            desk?.ConfigureTranslation(profile.AutoTranslate && next.Enabled(Feature.Translate), profile.Current.English);
#endif
            Tutorial?.ConfigureKeys(next);
            RefreshMenu();
        });
    }

    private Window? ToolAnchor => quick?.IsActive == true ? quick : desk;

    private void OpenUpdates()
    {
        if (disposed || confirming || desk?.IsModal == true || Program.Testing) return;
        if (updates != null) { updates.Activate(); return; }
        LeaveTour();
        updates = new UpdateWindow(profile.Current) { Topmost = desk?.Topmost == true };
        updates.Closed += (_, _) => updates = null;
        updates.ShowBeside(ToolAnchor);
    }

    private void OpenVoiceSettings()
    {
        if (voiceSettings != null) { voiceSettings.BringForward(); return; }
        if (disposed || confirming || desk?.IsModal == true || Program.Testing) return;
        LeaveTour();
        quick?.Voice.FinishRecording();
        desk?.Voice.FinishRecording();
        voiceSettings = new VoiceSettings(profile.Current) { ShowInTaskbar = true };
        voiceSettings.Closed += (_, _) => voiceSettings = null;
        voiceSettings.ShowBeside(ToolAnchor);
    }

    private sealed class ShortcutWindow(DesktopSession session) : Forms.NativeWindow
    {
        protected override void WndProc(ref Forms.Message message)
        {
            if (message.Msg == 0x0312 && !Program.Testing && !session.disposed &&
                session.MatchesShortcut((int)message.WParam, message.LParam) &&
                (session.keys[(int)message.WParam].Action is Feature.Scan or Feature.Trick ||
                    !session.confirming))
                session.DispatchShortcut((int)message.WParam);
            else base.WndProc(ref message);
        }
    }

    internal void DispatchShortcut(int id)
    {
        // Tests can explicitly dispatch the primary ids even while another
        // running instance owns the OS registration.
        Feature feature;
        if (keys.TryGetValue(id, out var binding)) feature = binding.Action;
        else
        {
            var entry = Map.Registrations().FirstOrDefault(k => k.Id == id);
            if (entry.Id == 0) return;
            feature = entry.Action;
        }
        if (disposed) return;
        // Registered chords reach WM_HOTKEY instead of the editor's PreviewKeyDown.
        // Only an explicit recording takes precedence over launching a tool.
        if (editor != null && Map.KeysFor(feature) is [var key] && editor.Record(key.Key, key.Modifiers)) return;
        if (feature == Feature.LinkDownload)
        {
            OpenLinkDownload(quickMode: true);
            return;
        }
        if (feature == Feature.Trick)
        {
            Command(feature);
            return;
        }
        if (feature == Feature.Scan && (editor != null || voiceSettings != null || updates != null || confirming || Tutorial != null ||
            desk?.TypingActive == true || quick?.TypingActive == true ||
            quick?.Voice.Active == true || desk?.Voice.Active == true || desk?.IsModal == true ||
            desk?.IndependentScanActive == true))
        {
            _ = Workbench.BeginIndependentScan(quick);
            return;
        }
        if (feature == Feature.Desk && (quick?.CancelTyping() == true || desk?.CancelTyping() == true)) return;
        if (feature == Feature.Desk && desk?.SelectingScreen == true)
        {
            if (desk.IsVisible && desk.IsActive) desk.Hide();
            else desk.Reveal();
            return;
        }
        if (feature is Feature.Entry or Feature.Recent) Command(feature);
        else
        {
            if (feature is not (Feature.Scan or Feature.Scroll or Feature.Record)) LeaveTour();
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

    private void OpenLinkDownload(bool quickMode)
    {
        if (disposed || confirming || desk?.IsModal == true ||
            !Map.Enabled(Feature.LinkDownload)) return;
        if (linkDownload == null)
        {
            linkDownload = new LinkDownloadWindow(profile.Current, quickMode) { Topmost = quickMode || desk?.Topmost == true };
            linkDownload.BackgroundFinished += tray.DownloadResult;
            linkDownload.Closed += (_, _) => linkDownload = null;
        }
        bool position = !quickMode && !linkDownload.IsVisible;
        linkDownload.Reveal(quickMode);
        if (position && linkDownload is { IsVisible: true }) linkDownload.ShowBeside(ToolAnchor);
    }

    private void Command(Feature f)
    {
        if (disposed) return;
        if (f == Feature.Trick)
        {
            if (!Map.Enabled(f) || !Map.Enabled(Feature.Avatar)) return;
            if (avatar == null) ShowAvatar();
            avatar?.ShuffleOverTools();
            return;
        }
        if (confirming) return;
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
            case Feature.LinkDownload: OpenLinkDownload(quickMode: false); break;
#if !LEFTY_LITE
            case Feature.Translate:
                if (Map.Enabled(f)) SetTranslation(!profile.AutoTranslate);
                break;
#endif
            case Feature.ResetAppearance:
                if (!Map.Enabled(f)) return;
                ShowDesk();
                Workbench.RestoreHomeDefaults();
                editor?.RestoreHomeDefaults(Map);
                Workbench.SaveAppearance(profile with { Current = Appearance.Default with { English = profile.Current.English } });
                break;
        }
    }

    internal void RestoreAvatar(string? testPortrait = null)
    {
        if (profile.Avatar.Visible && avatar == null && !disposed) ShowAvatar(testPortrait);
    }

    private void ShowAvatar() => ShowAvatar(null);

    private void ShowAvatar(string? testPortrait)
    {
        if (disposed || !Map.Enabled(Feature.Avatar)) return;
        if (avatar != null) { avatar.ShowOptions(); return; }
        avatar = new AvatarWindow(profile.Avatar, profile.Current.English, options =>
        {
            profile = profile with { Avatar = options };
            Persist();
        }, testPortrait) { Stats = keyStats, TrickHint = Map.Hint(Feature.Trick) };
        avatar.Closed += (_, _) =>
        {
            avatar = null;
            if (disposed || !Map.Enabled(Feature.Avatar)) return;
            profile = profile with { Avatar = profile.Avatar with { Visible = false } };
            Persist();
        };
        avatar.Show();
    }

    private void Connect(Desk window)
    {
        window.Voice.CopyText = copy;
        window.AvatarRequested += ShowAvatar;
        window.OpenTrayRequested += () => window.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!disposed && !confirming && !window.IsModal) tray.ShowMenu();
        }), System.Windows.Threading.DispatcherPriority.Background);
        window.RestoreTrayRequested += RestoreTray;
        window.QuitRequested += Quit;
        window.Editor.PreviewKeyDown += EditorKeyDown;
#if !LEFTY_LITE
        window.Translation.Attach(window.Editor, translator.TranslateAsync, copy);
        window.Translation.SourceAvailabilityChanged += TranslationSourceChanged;
        window.Translation.Dismissed += () => { SetTranslation(false); window.Editor.Focus(); };
#endif
        window.CommandRequested += Command;
        window.FeatureEditRequested += (f, command) => EditFeature(window, f, command);
        window.Voice.SettingsRequested += OpenVoiceSettings;
        window.Voice.CurrentAppearance = () => profile.Current;
        window.TourRequested += OpenTutorial;
        window.UpdatesRequested += OpenUpdates;
        window.ProfileChanged += value => Configure(profile with { Current = value.Current });
        window.HomeOrderChanged += value =>
        {
            profile = profile with { Shortcuts = value };
            Features.ActiveLabels = Map;
            editor?.SyncLayout(value);
            Tutorial?.ConfigureKeys(value);
            Persist();
        };
#if !LEFTY_LITE
        window.Loaded += (_, _) => RefreshTranslation();
#endif
    }

#if !LEFTY_LITE
    private bool NeedsTranslation => desk?.Translation.HasSource == true || quick?.Translation.HasSource == true;

    // A quick switch between editors should not pay for another cold model load.
    // Keep the 30-second idle timeout while either editor has translatable input.
    private void TranslationSourceChanged()
    {
        releaseTranslation?.Stop();
        if (disposed || NeedsTranslation || !HasTranslationModel) return;
        if (releaseTranslation == null)
        {
            releaseTranslation = new() { Interval = TimeSpan.FromSeconds(3) };
            releaseTranslation.Tick += (_, _) =>
            {
                releaseTranslation.Stop();
                if (!disposed && !NeedsTranslation) translator.Release();
            };
        }
        releaseTranslation.Start();
    }

    private void RefreshTranslation()
    {
        bool enabled = profile.AutoTranslate && Map.Enabled(Feature.Translate);
        quick?.Translation.Configure(enabled, profile.Current.English);
        desk?.ConfigureTranslation(enabled, profile.Current.English);
        if (!enabled)
        {
            releaseTranslation?.Stop();
            translator.Release();
        }
    }

    private void SetTranslation(bool enabled)
    {
        profile = profile with { AutoTranslate = enabled };
        RefreshTranslation();
        Persist();
    }
#endif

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
        returnFromTour = quick?.IsVisible != true ? null : quick.Recent.IsVisible ? ShowRecent : ShowEntry;
        quick?.Hide();
        Tutorial = new Tour(profile.Current, Map, HasKey);
        Tutorial.Closed += (_, _) =>
        {
            Tutorial = null;
            var resume = returnFromTour;
            returnFromTour = null;
            if (!disposed) resume?.Invoke();
        };
        Tutorial.ShowBeside(desk);
    }

    // A requested hotkey or tray action takes precedence over restoring the previous view.
    private void LeaveTour()
    {
        Launch?.Close();
        returnFromTour = null;
        Tutorial?.Close();
    }

    private bool Ready()
    {
        if (disposed || confirming || desk?.IsModal == true) return false;
        LeaveTour();
        return true;
    }

    // Quick entry never changes the workspace's visibility or draft.
    internal void ShowEntry() => ShowQuick(false);
    internal void ShowRecent() => ShowQuick(true);
    private void ShowQuick(bool recent)
    {
        if (!Map.Enabled(recent ? Feature.Recent : Feature.Entry) || disposed || confirming ||
            (desk?.IsModal == true && !desk.SelectingScreen)) return;
        if (recent && quick?.TypingActive == true) return;
        bool preserveDesk = desk?.SelectingScreen == true || desk?.TypingActive == true ||
            desk?.IndependentScanActive == true || desk?.Voice.Active == true;
        if (!preserveDesk) LeaveTour();
        if (recent) QuickEditor.ShowRecent();
        else QuickEditor.ShowEntry();
    }
    internal void ShowDesk()
    {
        if (disposed || confirming) return;
        LeaveTour();
        Workbench.Reveal();
        if (quick?.TypingActive != true && quick?.Voice.Active != true) quick?.Hide();
    }

    private void Configure(AppearanceProfile value)
    {
        profile = value;
        Features.ActiveLabels = Map;
        avatar?.Configure(profile.Current.English);
        quick?.Configure(profile.Current);
#if !LEFTY_LITE
        RefreshTranslation();
#endif
        RefreshMenu();
        Persist();
    }

    private bool SaveProfile(AppearanceProfile next)
    {
        if (!Program.Testing && !AppearanceStore.SaveChanges(AppearanceStore.FilePath, savedProfile, next)) return false;
        savedProfile = next;
        return true;
    }

    private void Persist()
    {
        if (!SaveProfile(profile))
            tray.Warn(T("设置已应用，但无法保存。请检查本地应用数据目录。",
                "Settings applied but could not be saved. Check your local app data folder."));
    }

    internal bool TrayMenuLoaded => tray.Menu != null;

    private sealed class TrayColors(bool dark, bool ivory) : Forms.ProfessionalColorTable
    {
        private static System.Drawing.Color Tone(int v) => System.Drawing.Color.FromArgb(v, v, v);
        public override System.Drawing.Color ToolStripDropDownBackground => ivory
            ? System.Drawing.Color.FromArgb(247,243,232) : Tone(dark ? 35 : 255);
        public override System.Drawing.Color ImageMarginGradientBegin => ToolStripDropDownBackground;
        public override System.Drawing.Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
        public override System.Drawing.Color ImageMarginGradientEnd => ToolStripDropDownBackground;
        public override System.Drawing.Color MenuBorder => ivory ? System.Drawing.Color.FromArgb(213,205,187) : Tone(dark ? 70 : 194);
        public override System.Drawing.Color MenuItemSelected => ivory ? System.Drawing.Color.FromArgb(236,230,215) : Tone(dark ? 66 : 226);
        public override System.Drawing.Color MenuItemBorder => MenuItemSelected;
        public override System.Drawing.Color SeparatorDark => MenuBorder;
        public override System.Drawing.Color SeparatorLight => ToolStripDropDownBackground;
    }

    internal Forms.ContextMenuStrip? PrepareTrayMenu()
    {
        if (!disposed && (!TrayMenuLoaded || tray.Menu!.Items.ContainsKey("RestorePins") !=
            (desk?.HasPassThroughPins == true))) RefreshMenu(create: true);
        return tray.Menu;
    }

    private void RefreshMenu(bool create = false)
    {
        var old = tray.Menu;
        tray.SetText(T("左助", "Lefty") + " " + ReleaseClient.CurrentVersion + " · " +
            (Features.TranslationAvailable ? T("完整版", "Full") : T("精简版", "Lite")));
        if (!create && old == null) return;
        var menu = new Forms.ContextMenuStrip();
        if (!SystemParameters.HighContrast)
        {
            var colors = new TrayColors(profile.Current.Dark, profile.Current.Ivory);
            menu.Renderer = new Forms.ToolStripProfessionalRenderer(colors) { RoundedEdges = false };
            menu.BackColor = colors.ToolStripDropDownBackground;
            menu.ForeColor = profile.Current.Dark ? System.Drawing.Color.WhiteSmoke :
                profile.Current.Ivory ? System.Drawing.Color.FromArgb(48,45,38) : System.Drawing.Color.FromArgb(32,32,32);
        }
        menu.Items.Add(new Forms.ToolStripLabel(tray.Text) { Name = "InstalledEdition" });
        menu.Items.Add(new Forms.ToolStripSeparator());
        void Add(Feature? feature, string label, Action action)
        {
            // Display only. Global registration and editor bindings own dispatch.
            bool editing = false;
            var item = new Forms.ToolStripMenuItem(label, null, (_, _) =>
            {
                if (editing || confirming || disposed) return;
                if (desk?.IsModal == true) { desk.Reveal(); return; }
                action();
            })
            {
                Tag = feature,
                AccessibleDescription = feature is { } tool ? Features.Description(tool, profile.Current.English) : label,
                ShortcutKeyDisplayString = feature is { } f ? Map.Hint(f) : ""
            };
            if (feature is Feature command)
                item.MouseDown += (_, e) =>
                {
                    if (e.Button != Forms.MouseButtons.Right || confirming || disposed) return;
                    editing = true;
                    menu.Close();
                    Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        editing = false;
                        if (disposed || confirming) return;
                        var options = FeatureMenu.Create(profile.Current, command,
                            (f, edit) => EditFeature(Workbench, f, edit));
                        options.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                        options.IsOpen = true;
                    }));
                };
            menu.Items.Add(item);
        }
        void Tool(Feature f, Action action) => Add(f, Map.Label(f, profile.Current.English), action);
        if (Map.Enabled(Feature.Entry)) Tool(Feature.Entry, ShowEntry);
        if (Map.Enabled(Feature.Recent)) Tool(Feature.Recent, ShowRecent);
        Tool(Feature.Desk, ShowDesk);
        if (desk?.HasPassThroughPins == true)
            menu.Items.Add(new Forms.ToolStripMenuItem(T("恢复贴图点击", "Restore pin interaction"), null,
                (_, _) => desk?.RestorePinInteraction()) { Name = "RestorePins" });
        if (Map.Enabled(Feature.Avatar)) Tool(Feature.Avatar, ShowAvatar);
        if (Map.Enabled(Feature.Scan)) Tool(Feature.Scan,
            () => { LeaveTour(); Workbench.BeginScan(CaptureMode.Region, quick?.IsVisible == true ? quick : null); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        Tool(Feature.Favorites, () => EditKeys(true));
        Tool(Feature.Shortcuts, () => EditKeys());
        if (Map.Enabled(Feature.Appearance)) Tool(Feature.Appearance, () => Workbench.OpenStudio());
        if (Map.Enabled(Feature.VoiceSettings)) Tool(Feature.VoiceSettings, OpenVoiceSettings);
        if (Map.Enabled(Feature.ResetAppearance)) Tool(Feature.ResetAppearance, () => Command(Feature.ResetAppearance));
        if (Map.Enabled(Feature.Tutorial)) Tool(Feature.Tutorial, OpenTutorial);
        if (Map.Enabled(Feature.Updates)) Tool(Feature.Updates, OpenUpdates);
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add(null, T("退出并清除记录", "Quit and clear drafts"), Quit);
        tray.Menu = menu;
        if (old != null) Application.Current.Dispatcher.BeginInvoke(new Action(old.Dispose));
    }

    private void Quit()
    {
        if (disposed || desk?.IsModal == true || confirming) return;
        bool dictating = quick?.Voice.Active == true || desk?.Voice.Active == true;
        if (quick?.HasDraft == true || desk?.Editor.Text.Length > 0 || dictating)
        {
            confirming = true;
            try
            {
                if (!Confirmation.Ask(Tutorial != null ? Tutorial : quick?.IsVisible == true ? quick : desk?.IsVisible == true ? desk : null,
                    profile.Current, dictating
                        ? T("退出将取消听写并清除草稿和全部快写记录，确定退出吗？", "Quit, cancel dictation and clear all drafts and recent entries?")
                        : T("退出将清除草稿和全部快写记录，确定退出吗？", "Quit and clear all drafts and recent entries?"),
                    T("退出并清除", "Quit and clear"))) return;
            }
            finally { confirming = false; }
        }
        CloseTransfers();
    }

    private void CloseTransfers()
    {
        if (((Window?)linkDownload ?? (Window?)updates ?? voiceSettings) is Window transfer)
        {
            // Let the transfer finish removing its temporary file before shutting down WPF.
            confirming = true;
            transfer.Closed += (_, _) => Application.Current.Dispatcher.BeginInvoke(new Action(CloseTransfers));
            transfer.Close();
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
        if (ReferenceEquals(Features.ActiveLabels, Map)) Features.ActiveLabels = null;
        if (desk != null) desk.Editor.PreviewKeyDown -= EditorKeyDown;
        if (quick != null) quick.Entry.PreviewKeyDown -= EditorKeyDown;
        keyStats.Dispose();
        avatar?.Close();
        // Cancel before releasing the native sessions. Otherwise closing the
        // app could wait for every remaining paragraph in a long draft.
#if !LEFTY_LITE
        releaseTranslation?.Stop();
        desk?.Translation.Configure(false, profile.Current.English);
        quick?.Translation.Configure(false, profile.Current.English);
        translator.Dispose();
#endif
        updates?.Close();
        editor?.Close();
        voiceSettings?.Close();
        linkDownload?.Close();
        LeaveTour();
        ReleaseKeys();
        handover?.Stop();
        presence?.Dispose();
        if (hwnd != 0) shortcuts.DestroyHandle();
        tray.Dispose();
        desk?.CleanUp();
        quick?.Shutdown();
    }
}
