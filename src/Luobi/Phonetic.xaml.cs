using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal partial class Phonetic : UserControl
{
    private const int PageSize = 6;
    private List<PinyinLexicon.Candidate> choices = new();
    private int offset;
    internal event Action<string>? Accepted;

    public Phonetic()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => { if (IsVisible) Display(); };
        Display();
    }

    internal void Begin()
    {
        if (Composition.Text.Length == 0) Display();
        Composition.Focus();
    }
    internal void Reset()
    {
        if (Composition.Text.Length == 0) Display();
        else Composition.Clear();
    }
    internal bool ClearComposition()
    {
        if (Composition.Text.Length == 0) return false;
        Reset();
        Begin();
        return true;
    }

    private void Changed(object sender, TextChangedEventArgs e)
    {
        offset = 0;
        try { choices = PinyinLexicon.Find(Composition.Text); }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            choices.Clear();
            Display();
            Guide.Text = this.T("词库不可用，请使用系统输入法。");
            return;
        }
        Display();
    }

    private void Display()
    {
        bool empty = Composition.Text.Length == 0;
        Example.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        bool english = TryFindResource("English") is true;
        Example.Text = english ? "Pinyin or initials" : "nihao  或  nh";
        if (empty) Guide.Text = english ? "Try nihao or nh. Use v for ü." : "输入全拼或首字母，ü 用 v 代替。";
        else if (choices.Count == 0) Guide.Text = this.T("没有候选词，按回车输入原文。");
        else if (choices[offset].Text.Length >= 6)
            Guide.Text = english ? $"Space inserts “{choices[offset].Text}”" : $"空格输入「{choices[offset].Text}」";
        else Guide.Text = this.T("空格首选　1–6 选词　− / = 翻页");
        Previous.IsEnabled = offset > 0;
        Forward.IsEnabled = offset + PageSize < choices.Count;
        Page.Text = choices.Count == 0 ? "" : $"{1 + offset / PageSize}/{(choices.Count + PageSize - 1) / PageSize}";
        ChoiceGrid.Children.Clear();
        for (int i = 0; i < PageSize && offset + i < choices.Count; i++)
        {
            string text = choices[offset + i].Text;
            var item = new Button
            {
                Content = new TextBlock { Text = $"{i + 1}   {text}", TextTrimming = TextTrimming.CharacterEllipsis },
                ToolTip = text, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            item.SetResourceReference(BackgroundProperty, i == 0 ? "Accent" : "Paper");
            item.SetResourceReference(ForegroundProperty, i == 0 ? "OnAccent" : "Ink");
            int slot = i;
            item.Click += (_, _) => Accept(slot);
            ChoiceGrid.Children.Add(item);
        }
    }

    private void Move(int delta)
    {
        int start = offset + delta * PageSize;
        if (start >= 0 && start < choices.Count) { offset = start; Display(); }
        Begin();
    }

    private void NextClick(object sender, RoutedEventArgs e) => Move(1);
    private void PreviousClick(object sender, RoutedEventArgs e) => Move(-1);
    private void Accept(int slot, string suffix = "")
    {
        if (offset + slot >= choices.Count) return;
        var choice = choices[offset + slot];
        Commit(choice.Text + suffix, choice.Used);
    }

    private void Commit(string text, int used)
    {
        Composition.Text = Composition.Text[used..];
        Composition.CaretIndex = Composition.Text.Length;
        Accepted?.Invoke(text);
        Begin();
    }

    private void KeyPressed(object sender, KeyEventArgs e) => e.Handled = Handle(e.Key, Keyboard.Modifiers);
    internal bool Handle(Key key, ModifierKeys modifiers)
    {
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return false;
        string input = Composition.Text;
        if (modifiers == ModifierKeys.None)
        {
            if (key is Key.PageUp or Key.OemMinus) { Move(-1); return true; }
            if (key is Key.PageDown or Key.OemPlus) { Move(1); return true; }
            if (key == Key.Space)
            {
                if (input.Length == 0) Commit(" ", 0);
                else Accept(0);
                return true;
            }
            if (key == Key.Enter)
            {
                if (input.Length > 0) Commit(input, input.Length);
                return true;
            }
            int digit = key is >= Key.D0 and <= Key.D9 ? key - Key.D0 :
                key is >= Key.NumPad0 and <= Key.NumPad9 ? key - Key.NumPad0 : -1;
            if (digit >= 0)
            {
                if (input.Length == 0) Commit(digit.ToString(), 0);
                else if (digit is >= 1 and <= PageSize) Accept(digit - 1);
                return true;
            }
        }
        string punctuation = (key, modifiers == ModifierKeys.Shift) switch
        {
            (Key.OemComma, false) => "，", (Key.OemPeriod, false) => "。",
            (Key.OemSemicolon, false) => "；", (Key.OemSemicolon, true) => "：",
            (Key.OemQuestion, true) => "？", (Key.D1, true) => "！", _ => ""
        };
        if (punctuation.Length == 0) return false;
        if (input.Length == 0) Commit(punctuation, 0);
        else Accept(0, punctuation);
        return true;
    }
}
