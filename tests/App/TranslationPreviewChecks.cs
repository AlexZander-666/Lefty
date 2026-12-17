using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task TranslationPreviewChecks()
    {
        var editor = new TextBox();
        var preview = new TranslationPreview();
        var body = new StackPanel { Width = 270, Children = { editor, preview } };
        var host = new Window
        {
            Content = body, ShowActivated = false, Opacity = 0, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, SizeToContent = SizeToContent.WidthAndHeight
        };
        var requests = new List<(string Text, bool English, CancellationToken Token)>();
        var late = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        string copied = "";
        bool dismissed = false, failCopy = false, failTranslation = false;
        Task<string> Translate(string text, bool english, CancellationToken token)
        {
            requests.Add((text, english, token));
            if (text == "stale") return late.Task;
            if (failTranslation) throw new InvalidOperationException("Sensitive engine details");
            return Task.FromResult(english ? "See you tomorrow." : string.Join("\r\n", Enumerable.Repeat("明天见。", 8)));
        }
        void Copy(string text)
        {
            if (failCopy) throw new InvalidOperationException();
            copied = text;
        }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task WaitFor(Func<bool> completed, string message)
        {
            for (int i = 0; i < 150 && !completed(); ++i) await Task.Delay(20);
            Expect(completed(), message);
        }
        void Snapshot(string name)
        {
            host.UpdateLayout();
            Expect(preview.IsVisible && preview.ActualHeight is >= 80 and <= 88 &&
                preview.Dismiss.ActualWidth >= 24 && preview.Copy.ActualWidth > 30, "preview sizing " + name);
            if (preview.Targets.IsVisible)
                Expect(preview.ToEnglish.TranslatePoint(new Point(preview.ToEnglish.ActualWidth, 0), preview).X <=
                    preview.Copy.TranslatePoint(new Point(), preview).X + 1, "mixed-language actions fit " + name);
            if (snapshots == null) return;
            var image = new RenderTargetBitmap((int)preview.ActualWidth, (int)preview.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(preview.Card);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var output = File.Create(Path.Combine(snapshots, "translation-" + name + ".png"));
            encoder.Save(output);
        }
        try
        {
            Palette.Apply(host, Appearance.Default);
            preview.Attach(editor, Translate, Copy);
            preview.Dismissed += () => dismissed = true;
            host.Show();
            await host.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            editor.Text = "disabled";
            Expect(!preview.IsVisible, "translation starts disabled");
            editor.Clear();
            preview.Configure(true, false);
            editor.Text = "123!?";
            Expect(!preview.IsVisible, "no language to translate");
            editor.Text = "draft";
            await Task.Delay(120);
            editor.Text = "stale";
            await Task.Delay(150);
            Expect(requests.Count == 0, "translation waits for a pause in typing");
            await WaitFor(() => requests.Count > 0, "pending translation starts");
            Expect(requests.Count == 1 && requests[0].Text == "stale" && !requests[0].English &&
                preview.IsVisible && !preview.Copy.IsEnabled, "English requests Chinese and coalesces edits");
            editor.Text = "明天见";
            editor.Select(0, 2);
            Expect(requests[0].Token.IsCancellationRequested && preview.IsVisible && !preview.Status.IsVisible,
                "editing cancels in place without a pause instruction");
            await WaitFor(() => preview.Output.Text.Length > 0, "new translation wins");
            late.SetResult("too late");
            await host.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            Expect(requests[^1].English && preview.Output.Text == "See you tomorrow." && preview.Output.IsReadOnly &&
                editor.Text == "明天见" && editor.SelectedText == "明天" && !preview.IsKeyboardFocusWithin,
                "late translation cannot overwrite output, focus, selection or draft");
            Snapshot("light");
            Expect(preview.ToChinese.Content is "中" && preview.ToEnglish.Content is "EN" &&
                preview.ToChinese.ToolTip is "译为中文" && preview.ToEnglish.ToolTip is "译为英文" &&
                AutomationProperties.GetName(preview.ToChinese) == "译为中文" &&
                AutomationProperties.GetName(preview.ToEnglish) == "译为英文",
                "compact language controls retain their Chinese descriptions");
            Expect(HasActionIcon(preview.Copy, "⧉"), "the translation copy icon is named");
            failCopy = true;
            Click(preview.Copy);
            Expect(copied == "" && preview.Copy.Content is "重试复制" && HasActionIcon(preview.Copy, "↻"),
                "copy failure preserves translation and presents a retry icon");
            failCopy = false;
            Click(preview.Copy);
            Expect(copied == preview.Output.Text && preview.Copy.Content is "已复制" && HasActionIcon(preview.Copy, "✓"),
                "only copy the translation and confirm with a check mark");

            Palette.Apply(host, Appearance.Default with { English = true, Dark = true });
            preview.Configure(true, true);
            editor.Text = "Meet 明天";
            int before = requests.Count;
            await WaitFor(() => requests.Count > before && preview.Copy.IsEnabled, "translate mixed text without a click");
            Expect(requests.Count == before + 1 && requests[^1].English && preview.Targets.IsVisible && !preview.Status.IsVisible &&
                preview.ToChinese.Content is "中" && preview.ToEnglish.Content is "EN" &&
                preview.ToChinese.ToolTip is "To Chinese" && preview.ToEnglish.ToolTip is "To English" &&
                AutomationProperties.GetName(preview.ToChinese) == "To Chinese" &&
                AutomationProperties.GetName(preview.ToEnglish) == "To English",
                "mixed text defaults to English");
            Snapshot("mixed-dark");
            Click(preview.ToChinese);
            host.UpdateLayout();
            Expect(!requests[^1].English && preview.Output.Text.StartsWith("明天见") &&
                preview.Output.ExtentHeight > preview.Output.ViewportHeight, "scroll a long Chinese result");
            preview.Output.Select(0, 2);
            Expect(preview.Output.SelectedText == "明天", "translation is selectable");
            editor.Text += "呀";
            await WaitFor(() => preview.Copy.IsEnabled, "apply a manual Chinese target to the next edit");
            Expect(!requests[^1].English && requests[^1].Text == editor.Text, "manual Chinese target survives mixed edits");
            Click(preview.ToEnglish);
            Expect(requests[^1].English && preview.Output.Text == "See you tomorrow.", "switch the mixed target");
            editor.Text += "!";
            await WaitFor(() => preview.Copy.IsEnabled, "continue mixed translation");
            Expect(requests[^1].Text == editor.Text && requests[^1].English, "keep the user's mixed target while editing");
            editor.Text = "English";
            editor.Text = "English 中文";
            Expect(preview.Targets.IsVisible && !preview.Copy.IsEnabled, "pure input resets mixed target");
            failTranslation = true;
            Click(preview.ToChinese);
            Expect(preview.Copy.Content is "Retry" && !preview.Status.Text.Contains("Sensitive") &&
                preview.Output.Text == "", "engine errors are private and recoverable");
            Snapshot("error-dark");
            failTranslation = false;
            Click(preview.Copy);
            Expect(preview.Output.Text.StartsWith("明天见"), "retry same translation");
            Palette.Apply(host, Appearance.Default with { Ivory = true });
            preview.Configure(true, false);
            body.Width = 550;
            await host.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            Snapshot("ivory");
            Expect(ReferenceEquals(preview.Card.Background, host.Resources["Layer"]) &&
                ReferenceEquals(preview.Output.Foreground, host.Resources["Ink"]), "preview follows theme changes");
            void Compose(RoutedEvent phase, TextCompositionAutoComplete mode = TextCompositionAutoComplete.Off) =>
                editor.RaiseEvent(new TextCompositionEventArgs(
                InputManager.Current.PrimaryKeyboardDevice, new TextComposition(InputManager.Current, editor, "", mode))
                { RoutedEvent = phase });
            Compose(TextCompositionManager.PreviewTextInputStartEvent, TextCompositionAutoComplete.On);
            Expect(preview.Copy.IsEnabled, "ordinary keys leave the preview alone until the draft changes");
            Compose(TextCompositionManager.PreviewTextInputStartEvent);
            Expect(preview.IsVisible && !preview.Copy.IsEnabled && !preview.Targets.IsEnabled &&
                preview.Output.Text.Length == 0, "IME preedit retires the previous translation without a layout jump");
            Compose(TextCompositionManager.PreviewTextInputEvent);
            await WaitFor(() => preview.Copy.IsEnabled && preview.Targets.IsEnabled, "resume mixed translation after IME");
            Expect(!requests[^1].English, "preedit preserves the chosen mixed language target");
            editor.Clear();
            Expect(!preview.IsVisible && preview.Output.Text == "", "empty draft clears translation");
            before = requests.Count;
            Compose(TextCompositionManager.PreviewTextInputStartEvent);
            editor.Text = "ni";
            await Task.Delay(520);
            Expect(requests.Count == before && !preview.IsVisible, "skip active IME preedit");
            Compose(TextCompositionManager.PreviewTextInputEvent);
            editor.Text = "你好";
            await WaitFor(() => preview.Output.Text.Length > 0, "translation resumes after IME commit");
            editor.Visibility = Visibility.Collapsed;
            Expect(!preview.IsVisible && preview.Output.Text.Length == 0, "hidden editor clears the result");
            editor.Visibility = Visibility.Visible;
            editor.Text = "One 二";
            Click(preview.Dismiss);
            Expect(dismissed && !preview.IsVisible && preview.Output.Text.Length == 0 && editor.Text == "One 二",
                "dismiss requests shutdown without changing the draft");
        }
        finally
        {
            late.TrySetCanceled();
            preview.Configure(false, false);
            host.Close();
        }
    }
}
