using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal partial class ShortcutEditor : Window
{
    private readonly Func<KeyMap, string?> apply;
    private readonly bool english;
    private readonly string[] actions;
    private readonly TextBlock[] labels = new TextBlock[8];
    private readonly Chord[] bindings = new Chord[8];
    private int recording = -1;
    internal KeyMap Value => new(bindings[0], bindings[1], bindings[2], bindings[3], bindings[4], bindings[5], bindings[6])
        { VoiceOverride = bindings[7] == KeyMap.DefaultVoice ? null : bindings[7] };

    internal ShortcutEditor(Appearance style, KeyMap initial, Func<KeyMap, string?> apply)
    {
        this.apply = apply;
        english = style.English;
        InitializeComponent();
        Palette.Apply(this, style);
        Heading.Text = Title = L("快捷键", "Keyboard shortcuts");
        Guide.Text = L("选中一行，按 Ctrl 或 Alt 加字母或数字。也可以加上 Shift。",
            "Select an action, then press Ctrl or Alt with a letter or number. You can add Shift.");
        Reset.Content = L("恢复默认", "Reset to defaults");
        actions = new[] { L("快写", "Quick note"), L("最近记录", "Recent notes"), L("工作台", "Workspace"),
            L("屏幕取词", "Capture text"), L("选定落点", "Select destination"),
            L("确认模拟输入", "Confirm typing"), L("保存到历史", "Save note"), L("开始或结束听写", "Start or stop dictation") };
        for (int i = 0; i < actions.Length; i++) AddAction(i);
        SetBindings(initial);
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxHeight = area.Height;
            MaxWidth = area.Width;
        };
        Deactivated += (_, _) => StopRecording();
    }

    private string L(string zh, string en) => english ? en : zh;

    private void AddAction(int index)
    {
        var label = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontWeight = FontWeights.Medium };
        labels[index] = label;
        var key = new Border
        {
            Child = label, CornerRadius = new CornerRadius(7), Padding = new Thickness(11, 4, 11, 4),
            MinWidth = 94, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center
        };
        var row = new DockPanel();
        DockPanel.SetDock(key, Dock.Right);
        row.Children.Add(key);
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        name.Children.Add(new TextBlock { Text = actions[index], TextWrapping = TextWrapping.Wrap, FontSize = 14 });
        if (index >= 5)
        {
            var hint = new TextBlock
            {
                Text = index switch
                {
                    5 => L("仅在等待确认时", "Only while awaiting confirmation"),
                    6 => L("仅在快写中", "Only in Quick note"),
                    _ => L("仅在快写或工作台中", "Quick Note and workspace only")
                },
                FontSize = 12, TextWrapping = TextWrapping.Wrap
            };
            hint.SetResourceReference(ForegroundProperty, "Secondary");
            name.Children.Add(hint);
        }
        row.Children.Add(name);
        var button = new Button
        {
            Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(7, 6, 7, 6), Margin = new Thickness(0, index == 5 ? 10 : 0, 0, 0)
        };
        button.Click += (_, _) =>
        {
            recording = recording == index ? -1 : index;
            Refresh();
            if (recording >= 0)
            {
                button.UpdateLayout();
                button.BringIntoView();
            }
        };
        button.LostKeyboardFocus += (_, _) => { if (recording == index) StopRecording(); };
        Rows.Children.Add(button);
    }

    private void SetBindings(KeyMap value)
    {
        (bindings[0], bindings[1], bindings[2], bindings[3], bindings[4], bindings[5], bindings[6]) = value;
        bindings[7] = value.Voice ?? KeyMap.DefaultVoice;
        recording = -1;
        Refresh();
    }

    private void Refresh()
    {
        string? conflict = null;
        for (int i = 0; i < bindings.Length; i++)
        {
            var chord = bindings[i];
            bool duplicate = bindings.Count(other => other == chord) > 1;
            if (duplicate) conflict ??= chord.ToString();
            bool active = recording == i;
            var label = labels[i];
            label.Text = active ? L("按下组合键…", "Press keys…") : chord.ToString();
            label.SetResourceReference(ForegroundProperty, active ? "OnAccent" : "Ink");
            var key = (Border)label.Parent;
            key.SetResourceReference(BackgroundProperty, active ? "Accent" : "Layer");
            if (duplicate && !active) key.SetResourceReference(BorderBrushProperty, "Secondary");
            else key.ClearValue(BorderBrushProperty);
            AutomationProperties.SetName(Rows.Children[i], actions[i] + "  " + label.Text);
        }
        Apply.IsEnabled = recording < 0 && conflict == null && Value.Valid;
        Message.Text = recording >= 0 ? L("按 Esc 取消本次录入。", "Press Esc to cancel recording.") :
            conflict != null ? L($"{conflict} 已重复，请修改其中一项。", $"{conflict} is already in use. Change one shortcut.") : "";
    }

    private void StopRecording()
    {
        if (recording < 0) return;
        recording = -1;
        Refresh();
    }

    internal bool Record(Key key, ModifierKeys modifiers)
    {
        if (recording < 0) return false;
        if (key == Key.Escape) { StopRecording(); return true; }
        if (key == Key.Tab || (key == Key.F4 && modifiers == ModifierKeys.Alt))
        {
            StopRecording();
            return false;
        }
        if (key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift)
            return true;
        var chord = new Chord(key, modifiers);
        if (KeyMap.Reserved(chord, recording))
        {
            Message.Text = L($"{chord} 已用于工作台，请换一个组合键。",
                $"{chord} is used in the workspace. Choose another shortcut.");
            return true;
        }
        if (!chord.Valid)
        {
            Message.Text = L("请使用 Ctrl 或 Alt 加字母或数字。", "Use Ctrl or Alt with a letter or number.");
            return true;
        }
        bindings[recording] = chord;
        StopRecording();
        return true;
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Record(key, Keyboard.Modifiers)) e.Handled = true;
        else if (key == Key.Escape) { e.Handled = true; Close(); }
    }

    internal bool TryApply()
    {
        if (!Apply.IsEnabled) return false;
        string? failure = apply(Value);
        Message.Text = failure ?? "";
        return failure == null;
    }

    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        if (TryApply()) DialogResult = true;
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void ResetClick(object sender, RoutedEventArgs e) => SetBindings(KeyMap.Default);
    private void CancelClick(object sender, RoutedEventArgs e) => Close();
}
