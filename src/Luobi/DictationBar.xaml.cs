using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Luobi;

internal readonly record struct DictationAnchor(string Text, int Start, int Length)
{
    internal static DictationAnchor Capture(TextBox field) => new(field.Text, field.SelectionStart, field.SelectionLength);
    internal bool Matches(TextBox field) => this == Capture(field);

    internal static bool Insert(TextBox field, string value)
    {
        if (!field.IsEnabled || field.IsReadOnly || string.IsNullOrWhiteSpace(value) || value.Contains('\0')) return false;
        value = value.ReplaceLineEndings("\r\n");
        int limit = field.MaxLength > 0 ? Math.Min(field.MaxLength, 32767) : 32767;
        if (value.Length > limit - (field.Text.Length - field.SelectionLength)) return false;
        int start = field.SelectionStart;
        field.BeginChange();
        try
        {
            field.SelectedText = value;
            field.CaretIndex = start + value.Length;
        }
        finally { field.EndChange(); }
        return true;
    }
}

internal partial class DictationBar : UserControl
{
    private Window owner = null!;
    private TextBox field = null!;
    private Button mic = null!;
    private Func<bool> composing = null!;
    private Action<string> error = null!;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(90) };
    private long started;
    private IVoiceRecording? recorder;
    private VoiceOptions? options;
    private DictationAnchor anchor;
    private CancellationTokenSource? opening, processing;
    private bool english, starting;
    internal Func<Appearance>? CurrentAppearance { get; set; }
    internal event Action? SettingsRequested;
    internal bool Active { get; private set; }
    internal Action<string> CopyText { get; set; } = Program.Testing ? _ => { } : Clipboard.SetText;
    internal Func<VoiceOptions, byte[], CancellationToken, Task<string>> Recognize { get; set; } = VoiceStore.TranscribeAsync;

    public DictationBar()
    {
        InitializeComponent();
        clock.Tick += Tick;
    }

    internal void Attach(Window window, TextBox draft, Button button, Func<bool> imeActive, Action<string> fail)
    {
        owner = window;
        field = draft;
        mic = button;
        composing = imeActive;
        error = fail;
        owner.Deactivated += (_, _) => FinishRecording();
        owner.StateChanged += (_, _) => { if (owner.WindowState == WindowState.Minimized) FinishRecording(); };
        field.IsVisibleChanged += (_, _) =>
        {
            if (!field.IsVisible) FinishRecording();
            // Quick shares its window with the history page. Only the editor
            // that owns this transcript should display it.
            ShowBar(Active);
        };
        field.SelectionChanged += (_, _) => { if (Review.Visibility == Visibility.Visible) UpdateReviewAction(); };
    }

    private void ShowBar(bool active)
    {
        Active = active;
        Visibility = active && field.IsVisible ? Visibility.Visible : Visibility.Collapsed;
    }

    private string L(string zh, string en) => english ? en : zh;

    internal void Configure(bool isEnglish, string hint)
    {
        english = isEnglish;
        SymbolButtons.Show(CancelButton, "×", L("取消听写", "Cancel dictation"));
        AutomationProperties.SetAcceleratorKey(mic, hint);
        UpdateHint();
        if (Review.Visibility == Visibility.Visible) UpdateReviewAction();
    }

    private void UpdateHint()
    {
        bool recording = Wave.Visibility == Visibility.Visible;
        string label = recording ? L("结束并转写", "Stop and transcribe") : Features.Name(Feature.Voice, english);
        string hint = AutomationProperties.GetAcceleratorKey(mic);
        mic.ToolTip = hint.Length == 0 ? label : $"{label}  {hint}";
        AutomationProperties.SetHelpText(mic, recording ? label : label + "\n" + L("点击开始听写", "Click to dictate"));
        AutomationProperties.SetName(mic, label);
        if (recording) mic.SetResourceReference(BackgroundProperty, "Accent");
        else mic.ClearValue(BackgroundProperty);
        mic.SetResourceReference(ForegroundProperty, recording ? "OnAccent" : "Ink");
    }

    internal void OpenSettings()
    {
        FinishRecording();
        SettingsRequested?.Invoke();
        if (owner.IsActive) field.Focus();
    }

    internal bool EnsureReady(VoiceOptions selected)
    {
        if (VoiceStore.Ready(selected)) return true;
        OpenSettings();
        // Even if setup succeeded, only another deliberate click may start recording.
        return false;
    }

    internal async void Toggle()
    {
        if (opening != null) { Cancel(); return; }
        if (recorder != null) { FinishRecording(); return; }
        if (starting || Active || !owner.IsActive || !field.IsVisible || Program.Testing || composing()) return;
        starting = true;
        try
        {
            if (!FeaturePackages.Installed(Feature.Voice))
            {
                var style = CurrentAppearance?.Invoke() ?? Appearance.Default with { English = english };
                await FeaturePackages.EnsureAsync(owner, style, Feature.Voice, CancellationToken.None);
                return;
            }
            var selected = VoiceStore.Load();
            if (!EnsureReady(selected)) return;
            field.Focus();
            await OpenMicrophone(selected);
        }
        catch (VoiceInputUnavailableException)
        {
            Cancel();
            error(L("所选麦克风已断开。\n请在语音设置中重新选择。", "Microphone disconnected.\nChoose an input in Voice Settings."));
        }
        catch (OperationCanceledException) { Cancel(); }
        catch (Exception) { MicrophoneError(); }
        finally { starting = false; }
    }

    private async Task OpenMicrophone(VoiceOptions selected)
    {
        using var request = new CancellationTokenSource();
        opening = request;
        var start = DictationAnchor.Capture(field);
        State.Text = L("正在准备麦克风…", "Preparing microphone…");
        Action.Visibility = Visibility.Collapsed;
        ShowBar(true);
        Microphone? prepared = null;
        try
        {
            var (input, device) = await Task.Run(() =>
            {
                var source = VoiceInputs.Resolve(selected.InputId);
                return (source, Microphone.Prepare(source, selected.Seconds, request.Token));
            }, request.Token);
            prepared = device;
            if (request.IsCancellationRequested || !owner.IsActive || !field.IsVisible || !field.IsKeyboardFocused ||
                field.IsReadOnly || !field.IsEnabled || composing() || !start.Matches(field))
            {
                Cancel();
                return;
            }
            opening = null;
            prepared.Start();
            BeginRecording(selected, input.Name, prepared);
            prepared = null;
        }
        catch (Exception) when (request.IsCancellationRequested) { }
        finally
        {
            opening = null;
            prepared?.Dispose();
        }
    }

    internal void BeginRecording(VoiceOptions selected, string deviceName, IVoiceRecording recording)
    {
        anchor = DictationAnchor.Capture(field);
        options = selected;
        recorder = recording;
        Wave.ToolTip = deviceName.Length > 0 ? deviceName : L("系统默认麦克风", "System default microphone");
        AutomationProperties.SetName(Wave, (string)Wave.ToolTip);
        started = Stopwatch.GetTimestamp();
        clock.Start();
        Tick(null, EventArgs.Empty);
    }

    private void MicrophoneError()
    {
        Cancel();
        error(L("无法录音，请检查麦克风和 Windows 隐私权限。", "Recording failed. Check your microphone and Windows privacy settings."));
    }

    private void Tick(object? sender, EventArgs args)
    {
        if (recorder == null) return;
        var elapsed = Stopwatch.GetElapsedTime(started);
        if (elapsed.TotalSeconds >= options!.Seconds) { FinishRecording(); return; }
        ShowLevel(elapsed, recorder.Level);
    }

    internal void ShowLevel(TimeSpan elapsed, double level)
    {
        if (Wave.Visibility != Visibility.Visible)
        {
            Action.Content = L("转写", "Transcribe");
            SymbolButtons.Show(Action,"■",L("结束并转写", "Stop and transcribe"));
            Action.Visibility = Wave.Visibility = Visibility.Visible;
            ShowBar(true);
            UpdateHint();
            for (int i = 0; i < 32; i++)
            {
                var bar = new Border { MaxWidth = 6, Height = 5, Margin = new Thickness(1, 0, 1, 0),
                    CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
                bar.SetResourceReference(Border.BackgroundProperty, "Ink");
                Wave.Children.Add(bar);
            }
            BringIntoView();
        }
        State.Text = elapsed.ToString(@"mm\:ss") +
            " / " + TimeSpan.FromSeconds(options?.Seconds ?? 60).ToString(@"mm\:ss");
        for (int i = 1; i < Wave.Children.Count; i++)
            ((Border)Wave.Children[i - 1]).Height = ((Border)Wave.Children[i]).Height;
        ((Border)Wave.Children[Wave.Children.Count - 1]).Height = 5 + 32 * Math.Sqrt(Math.Clamp(level, 0, 1));
    }

    internal async void FinishRecording()
    {
        if (opening != null) { Cancel(); return; }
        if (recorder == null || options == null) return;
        clock.Stop();
        var recording = recorder;
        recorder = null;
        byte[] wav;
        try { wav = recording.Stop(); }
        catch (Exception) { MicrophoneError(); return; }
        finally { recording.Dispose(); }
        if (wav.Length == 0)
        {
            Cancel();
            error(L("录音过短，请重试。", "Recording too short. Try again."));
            return;
        }
        var selected = options;
        await TranscribeAsync(anchor, wav, token => Recognize(selected, wav, token));
    }

    internal async Task TranscribeAsync(DictationAnchor start, byte[] wav, Func<CancellationToken, Task<string>> recognize)
    {
        using var request = new CancellationTokenSource();
        processing = request;
        Action.Visibility = Wave.Visibility = Visibility.Collapsed;
        UpdateHint();
        State.Text = L("本机转写中…", "Transcribing on this device…");
        mic.IsEnabled = false;
        if (owner.IsActive && field.IsVisible && !composing()) field.Focus();
        try
        {
            string result = await recognize(request.Token);
            if (processing != request) return;
            string? message = null;
            if (string.IsNullOrWhiteSpace(result))
            {
                bool inEnglish = english;
                message = await Task.Run(() => VoiceSignal.EmptyMessage(wav, inEnglish), request.Token);
                if (processing != request) return;
            }
            processing = null;
            if (message != null)
            {
                Cancel();
                error(message);
            }
            else
            {
                // The field belongs to the original editor for its whole lifetime.
                // A hidden editor can accept an unchanged draft without stealing focus.
                bool hidden = !field.IsVisible || owner.WindowState == WindowState.Minimized;
                if ((hidden || owner.IsActive && field.IsKeyboardFocused) && !composing() &&
                    start.Matches(field) && DictationAnchor.Insert(field, result)) Cancel();
                else Preview(result);
            }
        }
        catch (Exception)
        {
            if (request.IsCancellationRequested) return;
            Cancel();
            error(L("本机转写失败。\n请在语音设置中检查引擎和模型。",
                "Transcription failed.\nCheck the engine and model in Voice Settings."));
        }
        finally { Array.Clear(wav); }
    }

    internal void Preview(string text)
    {
        anchor = default;
        Transcript.Text = text;
        UpdateReviewAction();
        Review.Visibility = Action.Visibility = CopyTranscript.Visibility = Visibility.Visible;
        ShowBar(true);
        Review.ScrollToTop();
        if (IsVisible && owner.IsActive) BringIntoView();
    }

    private void UpdateReviewAction()
    {
        State.Text = L("请核对听写结果", "Review transcript");
        CopyTranscript.Content = L("复制", "Copy");
        SymbolButtons.Show(CopyTranscript,"⧉");
        Action.Content = field.SelectionLength == 0 ? L("插入", "Insert") : L("替换选区", "Replace");
        SymbolButtons.Show(Action,"↩");
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        if (!Review.IsVisible) return;
        try
        {
            CopyText(Transcript.Text);
            CopyTranscript.Content = L("已复制", "Copied");
            SymbolButtons.Show(CopyTranscript,"✓");
        }
        catch (Exception) { error(L("剪贴板正忙，请重试。", "Clipboard busy. Try again.")); }
    }

    private void Commit(string text)
    {
        if (!owner.IsActive || !field.IsVisible || composing() || field.IsReadOnly || !field.IsEnabled) return;
        field.Focus();
        if (DictationAnchor.Insert(field, text)) Cancel();
        else
        {
            Preview(text);
            error(L("插入后会超过 32,767 字符，请先缩短草稿。", "Shorten the draft first. The limit is 32,767 characters."));
        }
    }

    private void ActionClick(object sender, RoutedEventArgs e)
    {
        if (recorder != null) FinishRecording();
        else if (Review.IsVisible) Commit(Transcript.Text);
    }

    private void CancelClick(object sender, RoutedEventArgs e) { Cancel(); field.Focus(); }

    internal bool Cancel()
    {
        bool wasActive = Active;
        if (!wasActive && options == null) return false;
        clock.Stop();
        opening?.Cancel();
        opening = null;
        var request = processing;
        processing = null;
        request?.Cancel();
        recorder?.Dispose();
        recorder = null;
        options = null;
        anchor = default;
        State.Text = Transcript.Text = "";
        Wave.ToolTip = null;
        AutomationProperties.SetName(Wave, "");
        Review.Visibility = Wave.Visibility = Action.Visibility = CopyTranscript.Visibility = Visibility.Collapsed;
        ShowBar(false);
        Wave.Children.Clear();
        mic.IsEnabled = true;
        UpdateHint();
        return wasActive;
    }
}
