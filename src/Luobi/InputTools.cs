using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Luobi;

public partial class Desk
{
    private Button? previousMode;

    private void InputClick(object sender, RoutedEventArgs e)
    {
        if (sender == InputMenu && Modes.IsVisible) { CloseDrawer(); Editor.Focus(); return; }
        ShowInput(sender == InputMenu ? previousMode ?? (appearance.English ? EnglishMode : TypeMode) : (Button)sender);
    }

    private void ShowInput(Button mode)
    {
        if (waiting) EndPick();
        ShowDrawer("");
        previousMode = mode;
        DrawerTitle.Visibility = ResultScroll.Visibility = Visibility.Collapsed;
        Modes.Visibility = Visibility.Visible;
        foreach (Button tab in Modes.Children)
        {
            if (tab == mode) tab.SetResourceReference(BackgroundProperty, "Paper");
            else tab.Background = Brushes.Transparent;
        }
        if (mode == TypeMode)
        {
            PinyinPad.Visibility = Visibility.Visible;
            PinyinPad.Begin();
        }
        else if (mode == EnglishMode)
        {
            LatinPad.Visibility = Visibility.Visible;
            LatinPad.Begin();
        }
        else if (mode == InkMode)
        {
            InkPad.Visibility = Visibility.Visible;
            mode.Focus();
        }
        else
        {
            Symbols.Visibility = Visibility.Visible;
            Populate("Punctuation");
            mode.Focus();
        }
    }

    private void CommitCandidate(string text)
    {
        if (!Modes.IsVisible || string.IsNullOrEmpty(text)) return;
        Replace(Editor.SelectionStart, Editor.SelectionLength, text, false);
        if (PinyinPad.IsVisible) PinyinPad.Begin();
        if (LatinPad.IsVisible) LatinPad.Begin();
        if (appearance.Outline.Length != 0) Drawer.BringIntoView();
    }

    private void EraseEnglish()
    {
        if (!LatinPad.IsVisible) return;
        int end = Editor.SelectionStart;
        if (Editor.SelectionLength > 0) Replace(end, Editor.SelectionLength, "", false);
        else if (end > 0)
        {
            int start = StringInfo.ParseCombiningCharacters(Editor.Text[..end])[^1];
            Replace(start, end - start, "", false);
        }
        LatinPad.Begin();
    }

    private void CategoryClick(object sender, RoutedEventArgs e) => Populate((string)((Button)sender).Tag);

    private void Populate(string category)
    {
        string row = category switch
        {
            "Math" => "+ − × ÷ ± ≈ ≠ ≤ ≥ ∞ √ ∑ ∏ ∫ π ∂ Δ α β γ θ λ μ σ Ω ∈ ∩ ∪ ² ³ ℃ ‰",
            "Arrows" => "← ↑ → ↓ ↔ ↕ ↖ ↗ ↘ ↙ ⇒ ⇔ ➜ ↵ ✓ ✕ ★ ☆ ◆ ◇ ● ○ ■ □ ▲ △ ▼ ▽ ※ ◎",
            "Emoji" => "😀 😊 😂 😄 😅 🥰 😍 🤔 🫡 🥳 😎 😢 😭 🙃 🙏 👍 👏 🤝 💪 🎉 🌹 ❤️ ✨ 🔥 💡 ☕ 🌙 🍀",
            _ when appearance.English => ", . ? ! : ; ' \" ( ) [ ] { } < > … — – - ~ $ % @ # / & * + =",
            _ => "， 。 、 ？ ！ ： ； “ ” ‘ ’ （ ） 《 》 「 」 【 】 … —— · ～ ￥ ％ ＠ ＃ — ／ ＆"
        };
        Characters.Children.Clear();
        foreach (var symbol in row.Split(' '))
        {
            var item = new Button
            {
                Content = symbol, Width = 39, Height = 35, FontSize = 17, Padding = new Thickness(0)
            };
            if (category == "Emoji") item.FontFamily = new FontFamily("Segoe UI Emoji");
            item.Click += (_, _) => CommitCandidate(symbol);
            Characters.Children.Add(item);
        }
    }
}
