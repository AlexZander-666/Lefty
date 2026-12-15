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
    private readonly Action<string> copy;
    private bool english, dark, closing, composing, confirming;
    private string saveShortcutLabel = "Ctrl+S";
    private int index, first, wheelRemainder;
    internal event Action? OpenDesk;
    internal Chord? VoiceShortcut { get; set; } = KeyMap.DefaultVoice;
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

    internal Quick(Action<string> copy, Appearance? initial = null)
    {
        this.copy = copy;
        InitializeComponent();
        Voice.Attach(this, Entry, Mic, () => composing, Error);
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
        Configure(initial ?? Appearance.Default);
    }

    private string L(string zh, string en) => english ? en : zh;

    internal void Configure(Appearance style)
    {
        english = style.English;
        dark = style.Dark;
        Palette.Apply(this, style);
        Voice.Configure(english, VoiceShortcut);
        InputMethod.SetPreferredImeState(Entry, english ? InputMethodState.Off : InputMethodState.DoNotCare);
        Title = L("纸波纹 · 快写", "Zephyr · Quick Note");
        Prompt.Text = L("此刻想记下什么？", "What’s on your mind?");
        Sheen.Visibility = dark ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(Entry, L("快写", "Quick note"));
        UpdateHelp();
        ResetFeedback();
        if (!Recent.IsVisible) Rows.Children.Clear();
        if (this.Handle() != 0) ApplyGlass();
    }

    private void UpdateHelp()
    {
        AutomationProperties.SetHelpText(Entry, L($"{SaveShortcutLabel} 保存，Ctrl+E 打开工作台",
            $"{SaveShortcutLabel} to save, Ctrl+E for the workspace"));
        if (Recent.IsVisible) RefreshRows();
    }

    internal void ShowEntry() => Present(false);
    internal void ShowRecent() => Present(true);

    private void Present(bool history)
    {
        if (closing) return;
        wheelRemainder = 0;
        ResetFeedback();
        Writing.Visibility = history ? Visibility.Collapsed : Visibility.Visible;
        Recent.Visibility = history ? Visibility.Visible : Visibility.Collapsed;
        UpdateGlassOpacity();
        if (history)
        {
            index = first = 0;
            RefreshRows();
        }
        else Rows.Children.Clear();
        Show();
        if (!ShowActivated) return;
        Activate();
        FocusContent();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!IsVisible || !IsActive || closing) return;
            FocusContent();
            // Use physical monitor bounds even on mixed-DPI desktops.
            var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
            if (!Native.GetWindowRect(this.Handle(), out var frame)) return;
            int x = area.Left + Math.Max(0, area.Width - (frame.Right - frame.Left)) / 2;
            int y = area.Top + Math.Max(0, area.Height - (frame.Bottom - frame.Top)) / 3;
            Native.SetWindowPos(this.Handle(), 0, x, y, 0, 0, 0x15);
        }));
    }

    private void FocusContent()
    {
        if (Recent.IsVisible) Recent.Focus();
        else Entry.Focus();
    }

    private void KeyPressed(object sender, KeyEventArgs e) =>
        e.Handled = HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, composing, e.IsRepeat);

    private void MicClick(object sender, RoutedEventArgs e)
    {
        ResetFeedback();
        Voice.Toggle();
    }

    internal bool HandleKey(Key key, ModifierKeys modifiers, bool imeActive = false, bool repeat = false)
    {
        if (key == Key.Escape && modifiers == ModifierKeys.None && Voice.Cancel())
        {
            Entry.Focus();
            return true;
        }
        if (imeActive || key is Key.ImeProcessed or Key.DeadCharProcessed) return false;
        if (modifiers == ModifierKeys.None && key == Key.Escape)
        {
            if (!repeat) Hide();
            return true;
        }
        if (Writing.IsVisible)
        {
            if (VoiceShortcut == new Chord(key, modifiers))
            {
                if (!repeat) { ResetFeedback(); Voice.Toggle(); }
                return true;
            }
            if (modifiers == ModifierKeys.Control && key == Key.E) { Workspace(); return true; }
            if (IsSaveShortcut(key, modifiers))
            {
                SaveEntry();
                return true;
            }
        }
        else if (Recent.IsVisible && modifiers == ModifierKeys.None)
        {
            if (key is Key.Down or Key.Up) { MoveSelection(key == Key.Down ? 1 : -1); return true; }
            if (key == Key.Enter && (!Recent.IsKeyboardFocusWithin || Keyboard.FocusedElement is not Button))
            {
                CopyNote(index);
                return true;
            }
        }
        return false;
    }

    private void RightClick(object sender, MouseButtonEventArgs e)
    {
        if (!Writing.IsVisible) return;
        e.Handled = true;
        Workspace();
    }

    private void Workspace()
    {
        Hide();
        OpenDesk?.Invoke();
    }

    private void Changed(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized) return;
        Prompt.Visibility = Entry.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Failure.Visibility = Visibility.Collapsed;
    }

    internal void SaveEntry()
    {
        var value = Entry.Text;
        if (string.IsNullOrWhiteSpace(value))
        {
            Error(L("先写点内容。", "Write a note before saving."));
            return;
        }
        if (value.Length > 32767)
        {
            Error(L("内容过长，请分成几条保存。", "This note is too long. Split it into shorter notes."));
            return;
        }
        notes.Insert(0, value);
        Rows.Children.Clear();
        if (notes.Count > HistoryLimit) notes.RemoveAt(HistoryLimit);
        ClearField();
        Hide();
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
        int next = Math.Clamp(index + direction, 0, notes.Count - 1);
        ResetFeedback();
        if (next != index)
        {
            index = next;
            RefreshRows();
        }
        if (IsActive) Recent.Focus();
    }

    private void RefreshRows()
    {
        Heading.Text = L("最近快写", "Recent notes");
        ClearRecent.Visibility = notes.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Position.Text = notes.Count == 0 ? "" : $"{index + 1} / {notes.Count}";
        Guide.Text = notes.Count == 0
            ? L($"还没有快写。在快写框按 {SaveShortcutLabel} 保存。", $"No notes yet. Press {SaveShortcutLabel} in Quick Note to save one.")
            : L("滚轮或 ↑ ↓ 选择，回车复制", "Scroll or use ↑ ↓ to select. Enter copies.");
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
                Rows.Children.Add(button);
            }
            var row = (Button)Rows.Children[i - first];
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
        if (position < 0 || position >= notes.Count) return;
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
        confirming = false;
        ClearRecent.Content = L("清空", "Clear");
        Failure.Visibility = Visibility.Collapsed;
    }

    private void ClearClick(object sender, RoutedEventArgs e)
    {
        if (!confirming)
        {
            confirming = true;
            ClearRecent.Content = L("确认清空", "Clear all notes?");
            return;
        }
        notes.Clear();
        index = first = wheelRemainder = 0;
        ResetFeedback();
        RefreshRows();
    }

    internal void Shutdown()
    {
        if (closing) return;
        closing = true;
        Voice.Cancel();
        notes.Clear();
        Rows.Children.Clear();
        ClearField();
        Close();
    }
}
