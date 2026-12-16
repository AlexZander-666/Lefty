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
        value = value.ReplaceLineEndings("\r\n");
        if (field.Text.Length - field.SelectionLength + value.Length > 32767) return false;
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
    private Microphone? recorder;
    private VoiceOptions? options;
    private DictationAnchor anchor;
    private CancellationTokenSource? processing;
    private bool english, starting;
    internal Func<Appearance>? CurrentAppearance { get; set; }
    internal event Action? SettingsRequested;
    internal bool Active => Visibility == Visibility.Visible;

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
        owner.Deactivated += (_, _) => Cancel();
        field.IsVisibleChanged += (_, _) => { if (!field.IsVisible) Cancel(); };
        field.SelectionChanged += (_, _) => { if (Review.IsVisible) UpdateReviewAction(); };
    }

    private string L(string zh, string en) => english ? en : zh;

    internal void Configure(bool isEnglish, string hint)
    {
        english = isEnglish;
        AutomationProperties.SetAcceleratorKey(mic, hint);
        UpdateHint();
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
        Cancel();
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
        if (recorder != null) { Finish(); return; }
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
            anchor = DictationAnchor.Capture(field);
            options = selected;
            var input = VoiceInputs.Resolve(selected.InputId);
            recorder = Microphone.Start(input);
            InputName.Text = input.Name.Length > 0 ? input.Name : L("系统默认麦克风", "System default microphone");
            InputName.Visibility = Visibility.Visible;
            started = Stopwatch.GetTimestamp();
            clock.Start();
            Tick(null, EventArgs.Empty);
        }
        catch (VoiceInputUnavailableException)
        {
            Cancel();
            error(L("所选麦克风已断开。请在语音设置中重新选择。", "Microphone disconnected. Choose an input in Voice Settings."));
        }
        catch (OperationCanceledException) { Cancel(); }
        catch (Exception) { MicrophoneError(); }
        finally { starting = false; }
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
        if (elapsed.TotalSeconds >= 60) { Finish(); return; }
        ShowLevel(elapsed, recorder.Level);
    }

    internal void ShowLevel(TimeSpan elapsed, double level)
    {
        if (!Active)
        {
            Action.Content = L("转写", "Transcribe");
            Action.Visibility = Wave.Visibility = Visibility = Visibility.Visible;
            UpdateHint();
            for (int i = 0; i < 9; i++)
            {
                var bar = new Border { Width = 3, Height = 3, Margin = new Thickness(1, 0, 1, 0),
                    CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
                bar.SetResourceReference(Border.BackgroundProperty, "Ink");
                Wave.Children.Add(bar);
            }
            BringIntoView();
        }
        State.Text = L("录音中  ", "Recording  ") + elapsed.ToString(@"mm\:ss") + " / 01:00";
        for (int i = 1; i < Wave.Children.Count; i++)
            ((Border)Wave.Children[i - 1]).Height = ((Border)Wave.Children[i]).Height;
        ((Border)Wave.Children[Wave.Children.Count - 1]).Height = 3 + 18 * Math.Sqrt(level);
    }

    private async void Finish()
    {
        if (recorder == null || options == null) return;
        clock.Stop();
        byte[] wav;
        try { wav = recorder.Stop(); }
        catch (Exception) { MicrophoneError(); return; }
        recorder = null;
        if (wav.Length == 0)
        {
            Cancel();
            error(L("录音过短，请重试。", "Recording too short. Try again."));
            return;
        }
        var selected = options;
        await TranscribeAsync(anchor, wav, token => VoiceStore.TranscribeAsync(selected, wav, token));
    }

    internal async Task TranscribeAsync(DictationAnchor start, byte[] wav, Func<CancellationToken, Task<string>> recognize)
    {
        using var request = new CancellationTokenSource();
        processing = request;
        Action.Visibility = Wave.Visibility = InputName.Visibility = Visibility.Collapsed;
        UpdateHint();
        State.Text = L("本机转写中…", "Transcribing on this device…");
        mic.IsEnabled = false;
        field.Focus();
        try
        {
            string result = await recognize(request.Token);
            if (processing != request) return;
            string? message = null;
            if (string.IsNullOrWhiteSpace(result))
            {
                string name = InputName.Text;
                bool inEnglish = english;
                message = await Task.Run(() => VoiceSignal.EmptyMessage(wav, name, inEnglish), request.Token);
                if (processing != request) return;
            }
            processing = null;
            if (!owner.IsActive || !field.IsVisible) { Cancel(); return; }
            if (message != null)
            {
                Cancel();
                error(message);
            }
            else if (start.Matches(field) && field.IsKeyboardFocused && !composing()) Commit(result);
            else Preview(result);
        }
        catch (Exception)
        {
            if (request.IsCancellationRequested) return;
            Cancel();
            error(L("本机转写失败。请在语音设置中检查引擎和模型，重新下载或导入校验失败的文件。",
                "Transcription failed. Open Voice Settings to check the engine and model. Redownload or import any file that failed verification."));
        }
        finally { Array.Clear(wav); }
    }

    internal void Preview(string text)
    {
        anchor = default;
        Transcript.Text = text;
        State.Text = L("位置已变，请核对后插入", "Position changed. Review before inserting.");
        UpdateReviewAction();
        Review.Visibility = Action.Visibility = Visibility = Visibility.Visible;
        Review.ScrollToTop();
        BringIntoView();
    }

    private void UpdateReviewAction() =>
        Action.Content = field.SelectionLength == 0 ? L("插入", "Insert") : L("替换选区", "Replace");

    private void Commit(string text)
    {
        if (!owner.IsActive || !field.IsVisible || composing()) return;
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
        if (recorder != null) Finish();
        else if (Review.IsVisible) Commit(Transcript.Text);
    }

    private void CancelClick(object sender, RoutedEventArgs e) { Cancel(); field.Focus(); }

    internal bool Cancel()
    {
        bool wasActive = Active;
        if (!wasActive && options == null) return false;
        clock.Stop();
        var request = processing;
        processing = null;
        request?.Cancel();
        recorder?.Dispose();
        recorder = null;
        options = null;
        anchor = default;
        State.Text = Transcript.Text = InputName.Text = "";
        Visibility = Review.Visibility = Wave.Visibility = Action.Visibility = InputName.Visibility = Visibility.Collapsed;
        Wave.Children.Clear();
        mic.IsEnabled = true;
        UpdateHint();
        return wasActive;
    }
}
