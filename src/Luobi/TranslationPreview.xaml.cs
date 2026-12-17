using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Luobi;

internal partial class TranslationPreview : UserControl
{
    private enum Stage { Waiting, Translating, Ready, Failed, Copied, CopyFailed }
    private readonly DispatcherTimer pause = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private TextBox? editor;
    private Func<string, bool, CancellationToken, Task<string>> translate = null!;
    private Action<string> copy = null!;
    private CancellationTokenSource? pending;
    private bool enabled, english, composing, mixed;
    private bool? targetEnglish;
    private Stage stage;

    internal event Action? Dismissed;
    // Includes the debounce interval, before the card is shown.
    internal bool HasSource => targetEnglish != null;
    internal event Action? SourceAvailabilityChanged;

    public TranslationPreview()
    {
        InitializeComponent();
        pause.Tick += (_, _) => StartTranslation();
        Loaded += (_, _) => Schedule();
        Unloaded += (_, _) => Clear();
    }

    internal void Attach(TextBox editor, Func<string, bool, CancellationToken, Task<string>> translate, Action<string> copy)
    {
        if (this.editor != null) throw new InvalidOperationException("A preview can only be attached once.");
        this.editor = editor;
        this.translate = translate;
        this.copy = copy;
        editor.TextChanged += (_, _) => Schedule();
        editor.IsVisibleChanged += (_, _) => Schedule();
        TextCompositionManager.AddPreviewTextInputStartHandler(editor, (_, e) =>
        {
            if (e.TextComposition.AutoComplete == TextCompositionAutoComplete.Off) SetComposing(true);
        });
        TextCompositionManager.AddPreviewTextInputUpdateHandler(editor, (_, e) =>
            SetComposing(e.TextComposition.CompositionText.Length != 0));
        TextCompositionManager.AddPreviewTextInputHandler(editor, (_, _) => SetComposing(false));
        editor.LostKeyboardFocus += (_, _) => SetComposing(false);
        Schedule();
    }

    internal void Configure(bool enabled, bool english)
    {
        bool changed = this.enabled != enabled;
        this.enabled = enabled;
        this.english = english;
        if (changed) Schedule();
        else if (enabled) Refresh();
    }

    private void SetComposing(bool value)
    {
        if (composing == value) return;
        composing = value;
        Targets.IsEnabled = !value;
        if (!enabled) return;
        if (!value) { Schedule(); return; }
        Cancel();
        // Keep the card and the mixed-language choice, but retire stale text
        // and actions as soon as the user starts composing the next phrase.
        Output.Clear();
        stage = Stage.Waiting;
        if (Visibility == Visibility.Visible) Refresh();
    }

    private void Cancel()
    {
        pause.Stop();
        var old = pending;
        pending = null;
        old?.Cancel();
    }

    private void Clear()
    {
        if (targetEnglish == null && Visibility == Visibility.Collapsed) return;
        Cancel();
        mixed = false;
        targetEnglish = null;
        Output.Clear();
        Visibility = Visibility.Collapsed;
        stage = Stage.Waiting;
        SourceAvailabilityChanged?.Invoke();
    }

    private void Schedule()
    {
        if (!enabled || !IsLoaded || editor?.IsVisible != true) { Clear(); return; }
        if (composing) return;
        var (chinese, latin) = TranslationText.Detect(editor.Text);
        if (!chinese && !latin) { Clear(); return; }
        Cancel();
        bool? oldTarget = targetEnglish;
        bool wasMixed = mixed;
        if (Output.Text.Length > 0) Output.Clear();
        // A choice belongs only to the current stretch of mixed-language input.
        if (!chinese || !latin) targetEnglish = chinese;
        else if (!mixed) targetEnglish = true;
        mixed = chinese && latin;
        pause.Start();
        if (oldTarget == null) SourceAvailabilityChanged?.Invoke();
        // Avoid relabelling and re-binding an unchanged card on every keystroke.
        bool refresh = stage != Stage.Waiting || mixed != wasMixed || targetEnglish != oldTarget;
        stage = Stage.Waiting;
        if (refresh && Visibility == Visibility.Visible) Refresh();
    }

    private async void StartTranslation()
    {
        Cancel();
        if (!enabled || !IsLoaded || editor?.IsVisible != true || composing || targetEnglish is not bool target) return;
        string text = editor.Text;
        using var request = new CancellationTokenSource();
        pending = request;
        stage = Stage.Translating;
        Visibility = Visibility.Visible;
        Refresh();
        try
        {
            string result = await translate(text, target, request.Token);
            // Cancellation is advisory. Even a late, non-cooperative engine must
            // never replace a newer result or re-open a dismissed preview.
            if (pending != request) return;
            if (string.IsNullOrWhiteSpace(result)) stage = Stage.Failed;
            else
            {
                Output.Text = result;
                Output.ScrollToHome();
                stage = Stage.Ready;
            }
        }
        catch (Exception)
        {
            if (pending != request) return;
            stage = Stage.Failed;
        }
        finally
        {
            if (pending == request) { pending = null; Refresh(); }
        }
    }

    private void TargetClick(object sender, RoutedEventArgs e)
    {
        if (!mixed || composing) return;
        bool target = sender == ToEnglish;
        if (targetEnglish == target) return;
        targetEnglish = target;
        Output.Clear();
        StartTranslation();
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        if (stage == Stage.Failed) { StartTranslation(); return; }
        if (!Copy.IsEnabled || Output.Text.Length == 0 || composing) return;
        try { copy(Output.Text); stage = Stage.Copied; }
        catch (Exception) { stage = Stage.CopyFailed; }
        Refresh();
    }

    private void DismissClick(object sender, RoutedEventArgs e)
    {
        Configure(false, english);
        Dismissed?.Invoke();
    }

    private void Refresh()
    {
        string L(string zh, string en) => english ? en : zh;
        bool ready = stage is Stage.Ready or Stage.Copied or Stage.CopyFailed;
        Targets.Visibility = mixed ? Visibility.Visible : Visibility.Collapsed;
        Direction.Visibility = mixed ? Visibility.Collapsed : Visibility.Visible;
        Direction.Text = targetEnglish == true ? L("中文 → 英文", "Chinese → English") : L("英文 → 中文", "English → Chinese");
        ToChinese.Content = "中";
        ToEnglish.Content = "EN";
        ToChinese.ToolTip = L("译为中文", "To Chinese");
        ToEnglish.ToolTip = L("译为英文", "To English");
        AutomationProperties.SetName(ToChinese, (string)ToChinese.ToolTip);
        AutomationProperties.SetName(ToEnglish, (string)ToEnglish.ToolTip);
        ToChinese.SetResourceReference(BackgroundProperty, targetEnglish == false ? "Paper" : "Layer");
        ToEnglish.SetResourceReference(BackgroundProperty, targetEnglish == true ? "Paper" : "Layer");
        Dismiss.ToolTip = L("关闭翻译", "Turn off translation");
        AutomationProperties.SetName(Dismiss, (string)Dismiss.ToolTip);
        AutomationProperties.SetName(Output, L("译文", "Translation"));
        Copy.Content = stage switch
        {
            Stage.Failed => L("重试", "Retry"),
            Stage.Copied => L("已复制", "Copied"),
            Stage.CopyFailed => L("重试复制", "Retry copy"),
            _ => L("复制译文", "Copy")
        };
        var help = stage switch
        {
            Stage.Failed => L("重新翻译", "Retry translation"),
            Stage.CopyFailed => L("复制失败，请重试。", "Could not copy. Try again."),
            Stage.Copied => L("已复制译文", "Translation copied"),
            _ => L("复制译文", "Copy translation")
        };
        SymbolButtons.Show(Copy, stage switch
        {
            Stage.Failed or Stage.CopyFailed => "↻",
            Stage.Copied => "✓",
            _ => "⧉"
        }, help);
        Copy.IsEnabled = ready || stage == Stage.Failed;
        Output.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        Status.Visibility = stage is Stage.Translating or Stage.Failed ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = stage switch
        {
            Stage.Translating => L("正在翻译…", "Translating…"),
            Stage.Failed => L("翻译失败，请重试。", "Translation failed. Try again."),
            _ => ""
        };
    }
}
