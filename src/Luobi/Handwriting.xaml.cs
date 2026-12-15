using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Luobi;

internal partial class Handwriting : UserControl
{
    private readonly DispatcherTimer idle = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private string[] languages = Array.Empty<string>();
    private string language = "";
    private bool english;
    private int revision;

    internal event Action<string>? Accepted;

    public Handwriting()
    {
        InitializeComponent();
        Pad.DefaultDrawingAttributes.Width = Pad.DefaultDrawingAttributes.Height = 3;
        Pad.Strokes.StrokesChanged += (_, change) =>
        {
            foreach (var stroke in change.Added) stroke.DrawingAttributes.Color = Pad.DefaultDrawingAttributes.Color;
            UpdateInk();
        };
        idle.Tick += async (_, _) =>
        {
            if (!Pad.IsMouseCaptured && !Pad.IsStylusCaptured) await ReadAsync();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { Reset(); return; }
            if (TryFindResource("Ink") is SolidColorBrush ink) Pad.DefaultDrawingAttributes.Color = ink.Color;
            LoadLanguages(InkReader.Languages());
        };
    }

    internal void LoadLanguages(string[] installed)
    {
        languages = installed;
        bool preferEnglish = TryFindResource("English") is true;
        if (english != preferEnglish || !languages.Contains(language))
        {
            english = preferEnglish;
            string? preferred = english
                ? languages.FirstOrDefault(id => LanguageLabel(id).StartsWith("English", StringComparison.Ordinal))
                : languages.FirstOrDefault(InkReader.Chinese);
            language = preferred ?? languages.FirstOrDefault() ?? "";
        }
        Pad.IsEnabled = LanguageButton.IsEnabled = language.Length > 0;
        LanguageButton.ToolTip = LanguageButton.Content = LanguageLabel(language);
        UpdateInk();
    }

    // Windows returns recognizer identifiers in the OS language. Keep the
    // original value for the recognition API and localize just the visible name.
    internal string LanguageLabel(string name)
    {
        if (name.Length == 0) return this.T("手写语言");
        string label = name
            .Replace("Microsoft ", "").Replace("手写识别器", "").Replace("手寫辨識器", "")
            .Replace(" Handwriting Recognizer", "").Trim();
        if (TryFindResource("English") is not true) return label;
        bool Has(params string[] terms) => terms.Any(term => name.Contains(term, StringComparison.OrdinalIgnoreCase));
        if (Has("简体", "簡體", "Simplified", "zh-Hans", "zh-CN")) return "Chinese (Simplified)";
        if (Has("繁体", "繁體", "Traditional", "zh-Hant", "zh-TW")) return "Chinese (Traditional)";
        if (Has("中文", "汉语", "漢語")) return "Chinese";
        if (Has("英语", "英語", "英文", "English"))
        {
            if (Has("美国", "美國", "United States")) return "English (US)";
            if (Has("英国", "英國", "United Kingdom")) return "English (UK)";
            return "English";
        }
        if (Has("日文", "日语", "日本語")) return "Japanese";
        if (Has("韩文", "韩语", "韓文", "韓語")) return "Korean";
        if (label.Length > 0 && label.All(c => c <= 127)) return label;
        return $"Recognizer {Array.IndexOf(languages, name) + 1}";
    }

    private void PickLanguage(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = LanguageButton, Placement = PlacementMode.Bottom };
        foreach (string name in languages)
        {
            var item = new MenuItem { Header = LanguageLabel(name), IsChecked = name == language };
            item.Click += (_, _) => { language = name; LoadLanguages(languages); };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    internal void Reset()
    {
        if (Pad.Strokes.Count > 0) Pad.Strokes.Clear();
        else UpdateInk();
    }

    private void UpdateInk()
    {
        ++revision;
        idle.Stop();
        Options.Children.Clear();
        Choices.Visibility = Visibility.Collapsed;
        bool any = Pad.Strokes.Count != 0;
        Hint.Visibility = !any && Pad.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        Back.IsEnabled = Clear.IsEnabled = any;
        Retry.IsEnabled = any || !Pad.IsEnabled;
        Message.Text = !Pad.IsEnabled ? this.T("请在 Windows 语言选项中安装「手写」，再点「识别」。") :
            any ? this.T("停笔后自动识别…") : this.T("停笔后点选候选字，插入草稿。");
        if (any && Pad.IsEnabled) idle.Start();
    }

    internal async Task ReadAsync()
    {
        if (!Pad.IsEnabled) LoadLanguages(InkReader.Languages());
        if (!Pad.IsEnabled || Pad.Strokes.Count == 0) return;
        UpdateInk();
        idle.Stop();
        int stamp = revision;
        Retry.IsEnabled = false;
        Message.Text = this.T("正在本机识别…");
        string[] results;
        try { results = await InkReader.RecognizeAsync(Pad.Strokes, language); }
        catch (Exception)
        {
            if (stamp == revision) Message.Text = this.T("识别失败，请检查手写语言或点「识别」重试。");
            return;
        }
        finally { if (stamp == revision) Retry.IsEnabled = true; }
        if (stamp != revision) return;
        if (results.Length == 0) { Message.Text = this.T("没有识别到文字，请重写或切换语言。"); return; }
        Message.Text = "";
        foreach (string result in results)
        {
            var choice = new Button
            {
                Content = result, FontSize = 17, Margin = new Thickness(0, 0, 3, 0),
                Padding = new Thickness(10, 3, 10, 3)
            };
            if (Options.Children.Count == 0)
            {
                choice.SetResourceReference(BackgroundProperty, "Accent");
                choice.SetResourceReference(ForegroundProperty, "OnAccent");
            }
            choice.Click += (_, _) =>
            {
                if (stamp != revision) return;
                Reset();
                Accepted?.Invoke(result);
            };
            Options.Children.Add(choice);
        }
        Choices.Visibility = Visibility.Visible;
        Choices.ScrollToLeftEnd();
    }

    private void BackClick(object sender, RoutedEventArgs e)
    {
        if (Pad.Strokes.Count > 0) Pad.Strokes.RemoveAt(Pad.Strokes.Count - 1);
    }
    private void ClearClick(object sender, RoutedEventArgs e) => Reset();
    private async void RetryClick(object sender, RoutedEventArgs e) => await ReadAsync();
}
