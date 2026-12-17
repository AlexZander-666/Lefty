using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Luobi;

internal partial class Quick : Window
{
    private const int PageSize = 5;
    internal const int HistoryLimit = 50;
    private readonly List<string> notes = new();
    private readonly Action<string> copy, saveNote;
    private bool english, dark, closing, composing, confirming;
    private string saveShortcutLabel = KeyMap.Default.Hint(Feature.Save);
    private int index, first, wheelRemainder;
    private KeyMap map = KeyMap.Default;
    internal Func<Desk?>? Workspace { get; init; }
    internal event Action<Feature, FeatureEdit>? FeatureEditRequested;
    internal void SyncNames(KeyMap latest)
    {
        map = latest;
        UpdateTitle();
        UpdateHelp();
    }
    private Dictionary<Chord, Feature> commands = KeyMap.Default.Local(KeyScope.Quick);
    private Dictionary<Chord, Feature> historyKeys = KeyMap.Default.Local(KeyScope.History);
    internal void ConfigureKeys(KeyMap value)
    {
        CancelTyping();
        map = value;
        commands = map.Local(KeyScope.Quick);
        historyKeys = map.Local(KeyScope.History);
        IsSaveShortcut = (key, mods) => commands.TryGetValue(new(key, mods), out var f) && f == Feature.Save;
        SaveShortcutLabel = map.Hint(Feature.Save);
        if (!map.Enabled(Feature.Voice)) Voice.Cancel();
    }
    internal Func<Key, ModifierKeys, bool> IsSaveShortcut { get; set; } =
        (key, modifiers) => key == Key.S && modifiers == ModifierKeys.Control;
    internal string SaveShortcutLabel
    {
        get => saveShortcutLabel;
        set
        {
            saveShortcutLabel = value;
            UpdateHelp();
        }
    }
    internal bool HasDraft => Entry.Text.Length > 0 || notes.Count > 0;
    internal int Count => notes.Count;

    partial void AddTranslation();

    internal Quick(Action<string> copy, Appearance? initial = null, KeyMap? shortcuts = null,
        Action<string>? saveNote = null)
    {
        this.copy = copy;
        this.saveNote = saveNote ?? copy;
        InitializeComponent();
        AddTranslation();
        Voice.Attach(this, Entry, Mic, () => composing, Error);
        Voice.CopyText = copy;
        Voice.IsVisibleChanged += (_, _) => { if (!Voice.Active) Failure.Visibility = Visibility.Collapsed; };
        Deactivated += (_, _) => { if (confirming) ResetFeedback(); };
        AllowsTransparency = !SystemAcrylicAvailable();
        SourceInitialized += (_, _) => ApplyGlass();
        DpiChanged += (_, e) => { if (!AllowsTransparency) SetCorners(e.NewDpi); };
        Closing += (_, e) =>
        {
            if (closing) return;
            e.Cancel = true;
            Hide();
        };
        TextCompositionManager.AddPreviewTextInputStartHandler(Entry, (_, _) => composing = true);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(Entry, (_, e) =>
            composing = e.TextComposition.CompositionText.Length != 0);
        TextCompositionManager.AddPreviewTextInputHandler(Entry, (_, _) => composing = false);
        Entry.LostKeyboardFocus += (_, _) => composing = false;
        if (shortcuts != null && !ReferenceEquals(shortcuts, map)) ConfigureKeys(shortcuts);
        Configure(initial ?? Appearance.Default);
    }

    private string L(string zh, string en) => english ? en : zh;

    internal void Configure(Appearance style)
    {
        english = style.English;
        dark = style.Dark;
        Palette.Apply(this, style);
        void Edit(Feature feature, FeatureEdit command) => FeatureEditRequested?.Invoke(feature, command);
        Mic.ContextMenu = FeatureMenu.Create(style, Feature.Voice, Edit);
        SaveButton.ContextMenu = FeatureMenu.Create(style, Feature.Save, Edit);
        Heading.ContextMenu = FeatureMenu.Create(style, Feature.Recent, Edit);
        ClearRecent.ContextMenu = FeatureMenu.Create(style, Feature.ClearRecent, Edit);
        Rows.ContextMenu = FeatureMenu.Create(style, Feature.CopyNote, Edit);
        InputMethod.SetPreferredImeState(Entry, english ? InputMethodState.Off : InputMethodState.DoNotCare);
        UpdateTitle();
        Prompt.Text = L("此刻想记下什么？", "What’s on your mind?");
        Sheen.Visibility = dark ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(Entry, L("快写", "Quick note"));
        UpdateHelp();
        ResetFeedback();
        if (!Recent.IsVisible) Rows.Children.Clear();
        if (this.Handle() != 0) ApplyGlass();
    }

    private static string WithHint(string label, string keys) => keys.Length == 0 ? label : $"{label}  {keys}";

    private void UpdateTitle() => Title = L("左助 · ", "Lefty · ") +
        map.Label(Recent.Visibility == Visibility.Visible ? Feature.Recent : Feature.Entry, english);

    private void UpdateHelp()
    {
        Voice.Configure(english, map.Hint(Feature.Voice));
        Mic.Visibility = map.Enabled(Feature.Voice) ? Visibility.Visible : Visibility.Collapsed;
        Writing.ColumnDefinitions[1].Width = new GridLength(map.Enabled(Feature.Voice) ? 37 : 0);
        SaveButton.Content = map.Label(Feature.Save, english);
        SymbolButtons.Show(SaveButton, "⛁", Features.Description(Feature.Save, english));
        if (TypingRow.Children[0] is Button stop)
            SymbolButtons.Show(stop, "■", L("停止模拟输入", "Stop typing"));
        SaveButton.Visibility = map.Enabled(Feature.Save) && SaveShortcutLabel.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        string save = map.Enabled(Feature.Save) ? WithHint(map.Label(Feature.Save, english), SaveShortcutLabel) : "";
        Entry.ToolTip = save.Length > 0 ? save : null;
        AutomationProperties.SetHelpText(Entry, save);
        AutomationProperties.SetAcceleratorKey(Entry, SaveShortcutLabel);
        UpdateClearHint();
        if (Recent.IsVisible) RefreshRows();
    }

    internal void ShowEntry() => Present(false);
    internal void ShowRecent(bool confirmClear = false)
    {
        Present(true);
        if (confirmClear && !closing && notes.Count > 0 && map.Enabled(Feature.ClearRecent)) PromptClear();
    }

    private void Present(bool history)
    {
        if (closing) return;
        wheelRemainder = 0;
        ResetFeedback();
        Writing.Visibility = history ? Visibility.Collapsed : Visibility.Visible;
        Recent.Visibility = history ? Visibility.Visible : Visibility.Collapsed;
        UpdateTitle();
        UpdateGlassOpacity();
        if (history)
        {
            index = first = 0;
            RefreshRows();
        }
        else Rows.Children.Clear();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        if (!ShowActivated) return;
        Activate();
        FocusContent();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!IsVisible || !IsActive || closing) return;
            if (!IsKeyboardFocusWithin) FocusContent();
            PositionAtPointer(this);
        }));
    }

    internal static void PositionAtPointer(Window window)
    {
        // Use physical monitor bounds even on mixed-DPI desktops.
        var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        if (!Native.GetWindowRect(window.Handle(), out var frame)) return;
        int width = frame.Right - frame.Left, height = frame.Bottom - frame.Top;
        int x = area.Left + Math.Max(0, area.Width - width) / 2;
        int y = area.Top + Math.Max(0, area.Height - height) / 3;
        if (window is Quick quick && quick.Workspace?.Invoke() is { IsVisible: true } desk &&
            Native.GetWindowRect(desk.Handle(), out var home) &&
            x < home.Right && x + width > home.Left && y < home.Bottom && y + height > home.Top)
        {
            if (home.Top - area.Top >= height) y = home.Top - height;
            else if (area.Bottom - home.Bottom >= height) y = home.Bottom;
            else if (area.Right - home.Right >= width) x = home.Right;
            else if (home.Left - area.Left >= width) x = home.Left - width;
        }
        Native.SetWindowPos(window.Handle(), 0, x, y, 0, 0, 0x15);
    }

    private void FocusContent()
    {
        if (Recent.IsVisible) Recent.Focus();
        else Entry.Focus();
    }

    private void KeyPressed(object sender, KeyEventArgs e) =>
        e.Handled = HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, composing, e.IsRepeat);

    private void MicClick(object sender, RoutedEventArgs e) => ToggleVoice();

    private void ToggleVoice()
    {
        CancelTyping();
        ResetFeedback();
        Voice.Toggle();
    }

    internal bool HandleKey(Key key, ModifierKeys modifiers, bool imeActive = false, bool repeat = false)
    {
        if (imeActive || key is Key.ImeProcessed or Key.DeadCharProcessed) return false;
        if (modifiers == ModifierKeys.None && key == Key.Escape)
        {
            if (repeat) return true;
            if (Writing.IsVisible && Voice.Cancel()) Entry.Focus();
            else if (confirming) { ResetFeedback(); Recent.Focus(); }
            else if (!CancelTyping()) Hide();
            return true;
        }
        if (Writing.IsVisible)
        {
            bool bound = commands.TryGetValue(new(key, modifiers), out var command);
            if (bound && command == Feature.Voice)
            {
                if (!repeat) ToggleVoice();
                return true;
            }
            if (IsSaveShortcut(key, modifiers))
            {
                if (!repeat) SaveEntry();
                return true;
            }
            if (bound && command != Feature.Save)
            {
                if (!repeat) RunCommand(command);
                return true;
            }
        }
        else if (Recent.IsVisible && historyKeys.TryGetValue(new(key, modifiers), out var history))
        {
            if (!repeat && notes.Count != 0)
            {
                if (history == Feature.CopyNote) CopyNote(index);
                if (history == Feature.ClearRecent) ClearClick(ClearRecent, new RoutedEventArgs());
            }
            return true;
        }
        else if (Recent.IsVisible && modifiers == ModifierKeys.None)
        {
            switch (key)
            {
                case Key.Down: MoveSelection(1); return true;
                case Key.Up: MoveSelection(-1); return true;
                case Key.PageDown: MoveSelection(PageSize); return true;
                case Key.PageUp: MoveSelection(-PageSize); return true;
                case Key.Home: MoveSelection(-index); return true;
                case Key.End: MoveSelection(notes.Count - 1 - index); return true;
                case Key.Enter when repeat: return true;
            }
            if (map.Enabled(Feature.CopyNote) && key == Key.Enter && (!Recent.IsKeyboardFocusWithin || Keyboard.FocusedElement is not Button))
            {
                CopyNote(index);
                return true;
            }
        }
        return false;
    }

    private void Changed(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized) return;
        Prompt.Visibility = Entry.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Failure.Visibility = Visibility.Collapsed;
    }

    private void SaveClick(object sender, RoutedEventArgs e) => SaveEntry();

    internal void SaveEntry()
    {
        if (Voice.Active) { Error(L("请先完成或取消听写。", "Finish or cancel dictation first.")); return; }
        if (string.IsNullOrWhiteSpace(Entry.Text))
        {
            ResetFeedback();
            if (IsActive) Entry.Focus();
            return;
        }
        if (SaveNote(Entry.Text) is { } error) { Error(error); return; }
        ClearField();
        Hide();
    }

    internal string? SaveNote(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value.Length > 32767)
            return L("内容过长，请分条保存。", "Split this note before saving.");
        if (value.Contains('\0')) return L("不支持空字符。", "Null characters are unsupported.");
        // Publish first so a busy clipboard leaves both the draft and history
        // intact. Retrying then makes exactly one history entry.
        try { saveNote(value); }
        catch (Exception) { return L("暂时无法写入剪贴板。\n草稿已保留，请重试。", "Clipboard unavailable.\nDraft kept. Try again."); }
        notes.Insert(0, value);
        Rows.Children.Clear();
        if (notes.Count > HistoryLimit) notes.RemoveAt(HistoryLimit);
        return null;
    }

    private void ClearField()
    {
        Entry.Clear();
        Entry.IsUndoEnabled = false;
        Entry.IsUndoEnabled = true;
    }

    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        if (!Recent.IsVisible) return;
        e.Handled = true;
        Scroll(e.Delta);
    }

    internal void Scroll(int delta)
    {
        // Wheel events may represent a fraction of one detent or several at once.
        const int wheelDelta = 120;
        long total = (long)wheelRemainder + delta;
        int steps = (int)(total / wheelDelta);
        wheelRemainder = (int)(total % wheelDelta);
        if (steps != 0) MoveSelection(-steps);
    }

    private void MoveSelection(int direction)
    {
        if (notes.Count == 0) return;
        SelectNote(Math.Clamp(index + direction, 0, notes.Count - 1));
        if (IsActive) Recent.Focus();
    }

    private void SelectNote(int next)
    {
        ResetFeedback();
        if (next != index)
        {
            index = next;
            RefreshRows();
        }
    }

    private void RefreshRows()
    {
        FeatureIcons.SetHeading(Heading, Feature.Recent, map.Label(Feature.Recent, english));
        string copyKey = map.Hint(Feature.CopyNote);
        AutomationProperties.SetAcceleratorKey(Recent, copyKey);
        ClearRecent.Visibility = notes.Count == 0 || !map.Enabled(Feature.ClearRecent) ? Visibility.Collapsed : Visibility.Visible;
        Position.Text = notes.Count == 0 ? "" : $"{index + 1} / {notes.Count}";
        Guide.Visibility = notes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Guide.Text = L("暂无记录", "No notes yet");
        first = Math.Clamp(first, Math.Max(0, index - PageSize + 1), Math.Min(index, Math.Max(0, notes.Count - PageSize)));
        if (notes.Count == 0) Rows.Children.Clear();
        for (int i = first; i < Math.Min(first + PageSize, notes.Count); ++i)
        {
            if (Rows.Children.Count == i - first)
            {
                var button = new Button
                {
                    Content = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis },
                    Height = 40, Margin = new Thickness(0, 1, 0, 1), FontSize = 15
                };
                button.Click += RowClick;
                button.GotKeyboardFocus += (_, _) => SelectNote((int)button.Tag);
                Rows.Children.Add(button);
            }
            var row = (Button)Rows.Children[i - first];
            row.IsEnabled = map.Enabled(Feature.CopyNote);
            if (row.Tag is not int number || number != i)
            {
                row.Tag = i;
                var note = notes[i].AsSpan().Trim();
                int length = Math.Min(160, note.Length);
                if (length < note.Length && char.IsHighSurrogate(note[length - 1])) --length;
                ((TextBlock)row.Content).Text = note[..length].ToString()
                    .Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
            }
            bool highlighted = row.ReadLocalValue(BackgroundProperty) != DependencyProperty.UnsetValue;
            if (i == index && !highlighted)
            {
                row.SetResourceReference(BackgroundProperty, "Accent");
                row.SetResourceReference(ForegroundProperty, "OnAccent");
            }
            else if (i != index && highlighted)
            {
                row.ClearValue(BackgroundProperty);
                row.ClearValue(ForegroundProperty);
            }
        }
    }

    private void RowClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        if (Rows.Children.Contains(button)) CopyNote((int)button.Tag);
    }

    private void CopyNote(int position)
    {
        if (!map.Enabled(Feature.CopyNote) || position < 0 || position >= notes.Count) return;
        SelectNote(position);
        try { copy(notes[position]); }
        catch (Exception)
        {
            Error(L("剪贴板正忙，请重试。", "Clipboard unavailable. Try again."));
            return;
        }
        Hide();
    }

    private void Error(string message)
    {
        Failure.Text = message;
        Failure.Visibility = Visibility.Visible;
    }

    private void ResetFeedback()
    {
        if (confirming)
        {
            confirming = false;
            UpdateClearHint();
        }
        Failure.Visibility = Visibility.Collapsed;
    }

    private void PromptClear()
    {
        confirming = true;
        Error(L("确认清空最近记录？点 ✓ 确认，按 Esc 取消。", "Clear all recent notes? Select ✓ to confirm or press Esc to cancel."));
        UpdateClearHint();
    }

    private void UpdateClearHint()
    {
        string key = map.Hint(Feature.ClearRecent);
        string label = confirming ? L("确认清空", "Clear all notes?") : map.Label(Feature.ClearRecent, english);
        ClearRecent.Content = WithHint(label, key);
        SymbolButtons.Show(ClearRecent, confirming ? "✓" : "🗑");
        AutomationProperties.SetHelpText(ClearRecent, Features.Description(Feature.ClearRecent, english));
        AutomationProperties.SetAcceleratorKey(ClearRecent, key);
    }

    private void ClearClick(object sender, RoutedEventArgs e)
    {
        if (!confirming) { PromptClear(); return; }
        notes.Clear();
        index = first = wheelRemainder = 0;
        ResetFeedback();
        RefreshRows();
        if (IsActive) Recent.Focus();
    }

    internal void PrepareForTool()
    {
        CancelTyping();
        Voice.FinishRecording();
    }

    internal void Shutdown()
    {
        if (closing) return;
        closing = true;
        CancelTyping();
        Voice.Cancel();
        notes.Clear();
        Rows.Children.Clear();
        ClearField();
        Close();
    }
}
