using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal partial class EnglishPad : UserControl
{
    private bool shifted;
    private (bool English, bool Shifted)? labels;
    internal event Action<string>? Accepted;
    internal event Action? Backspace;

    public EnglishPad()
    {
        InitializeComponent();
        // Half-key columns stagger the rows without fixing the panel width.
        for (int i = 0; i < 20; i++) KeyGrid.ColumnDefinitions.Add(new ColumnDefinition());
        AddRow(0, 0, "1234567890");
        AddRow(1, 0, "qwertyuiop");
        AddRow(2, 1, "asdfghjkl");
        AddKey(3, 0, "Shift", 3);
        AddRow(3, 3, "zxcvbnm");
        AddKey(3, 17, "Backspace", 3);
        AddRow(4, 0, ",.");
        AddKey(4, 4, "Space", 6);
        AddRow(4, 10, "-'/");
        AddKey(4, 16, "Enter", 4);
        Loaded += (_, _) => RefreshKeys();
        Reset();
    }

    private void AddRow(int row, int start, string keys)
    {
        foreach (char key in keys)
        {
            AddKey(row, start, key.ToString(), 2);
            start += 2;
        }
    }

    private void AddKey(int row, int column, string code, int width)
    {
        var button = new Button
        {
            Tag = code, Focusable = false, MinHeight = 0, Padding = new Thickness(0),
            Margin = new Thickness(1.5), FontSize = code is "Enter" or "Space" ? 12 : 14
        };
        Grid.SetRow(button, row);
        Grid.SetColumn(button, column);
        Grid.SetColumnSpan(button, width);
        button.Click += KeyClick;
        KeyGrid.Children.Add(button);
    }

    internal void Begin()
    {
        RefreshKeys();
        Focus();
    }

    internal void Reset()
    {
        shifted = false;
        RefreshKeys();
    }

    private static string Upper(string key)
    {
        int index = "1234567890,.-'/".IndexOf(key[0]);
        return index >= 0 ? "!@#$%^&*()<>_\"?"[index].ToString() : key.ToUpperInvariant();
    }

    private void RefreshKeys()
    {
        bool english = TryFindResource("English") is true;
        // Begin also restores focus after each edit. Keep the existing keycaps
        // unless language or Shift actually changed.
        if (labels == (english, shifted)) return;
        labels = (english, shifted);
        Guide.Text = TryFindResource("Text.EnglishGuide") as string ??
            (english ? "Type in English or use the keyboard below." : "直接键入英文，或点下方键盘。");
        AutomationProperties.SetName(this, english ? "English keyboard" : "英文键盘");
        foreach (Button button in KeyGrid.Children)
        {
            string code = (string)button.Tag;
            bool active = shifted && code == "Shift";
            button.SetResourceReference(BackgroundProperty, active ? "Accent" : "Paper");
            button.SetResourceReference(ForegroundProperty, active ? "OnAccent" : "Ink");
            string label = code switch
            {
                "Backspace" => "⌫", "Shift" => "⇧",
                "Space" => TryFindResource("Text.Space") as string ?? (english ? "Space" : "空格"),
                "Enter" => english ? "Enter" : "换行",
                _ => shifted ? Upper(code) : code
            };
            button.Content = label;
            AutomationProperties.SetName(button, code switch
            {
                "Backspace" => english ? "Backspace" : "退格",
                "Shift" => english ? "Shift" : "切换大小写",
                _ => label
            });
        }
    }

    private void KeyClick(object sender, RoutedEventArgs e)
    {
        string code = (string)((Button)sender).Tag;
        switch (code)
        {
            case "Shift": shifted = !shifted; RefreshKeys(); break;
            case "Backspace": CommandKey(Key.Back, ModifierKeys.None); break;
            case "Space": CommandKey(Key.Space, ModifierKeys.None); break;
            case "Enter": CommandKey(Key.Enter, ModifierKeys.None); break;
            default: TypeText(code, ModifierKeys.None); break;
        }
        Focus();
    }

    // TextInput already reflects the active keyboard layout, Caps Lock and
    // physical Shift. Only the on-screen Shift needs a one-shot conversion.
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        if (TypeText(e.Text, Keyboard.Modifiers)) e.Handled = true;
        else base.OnPreviewTextInput(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (CommandKey(e.Key, Keyboard.Modifiers)) e.Handled = true;
        else base.OnPreviewKeyDown(e);
    }

    internal bool TypeText(string text, ModifierKeys modifiers)
    {
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift) ||
            text.Length == 0 || text.Any(c => c < ' ' || c > '~')) return false;
        if (shifted)
        {
            text = Upper(text[..1]) + text[1..];
            Reset();
        }
        Accepted?.Invoke(text);
        return true;
    }

    internal bool CommandKey(Key key, ModifierKeys modifiers)
    {
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return false;
        switch (key)
        {
            case Key.Back: Backspace?.Invoke(); return true;
            case Key.Space: Accepted?.Invoke(" "); return true;
            case Key.Enter: Accepted?.Invoke(Environment.NewLine); return true;
            default: return false;
        }
    }
}
