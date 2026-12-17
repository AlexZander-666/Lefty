using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void CheckVoiceSettings()
    {
        // Exercise the exact audio envelope sent to the recognizer without
        // opening a microphone or persisting the synthetic sound.
        var pcm = new short[1600];
        Expect(Microphone.Peak(pcm) == 0 && Microphone.Wave(pcm.AsSpan(0, 1599)).Length == 0,
            "idle meter and rejection of sub-100 ms clips");
        pcm[0] = short.MinValue;
        pcm[^1] = 16384;
        var wave = Microphone.Wave(pcm);
        Expect(Microphone.Peak(pcm) == 1 && Microphone.Peak(pcm.AsSpan(1)) == 0.5 &&
            wave.Length == 3244 && wave.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
            BitConverter.ToInt32(wave, 4) == wave.Length - 8 && wave.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8) &&
            BitConverter.ToInt16(wave, 20) == 1 && BitConverter.ToInt16(wave, 22) == 1 &&
            BitConverter.ToInt32(wave, 24) == 16000 && BitConverter.ToInt16(wave, 34) == 16 &&
            wave.AsSpan(36, 4).SequenceEqual("data"u8) && BitConverter.ToInt32(wave, 40) == 3200 &&
            BitConverter.ToInt16(wave, 44) == short.MinValue && BitConverter.ToInt16(wave, wave.Length - 2) == 16384,
            "16 kHz mono WAV envelope and signed meter extrema");

        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "Lefty Voice");
        var initial = VoiceStore.Defaults(folder);
        Expect(initial.Seconds == 60 && VoiceStore.Migrate(initial with { Seconds = 301 }) == initial &&
            VoiceStore.Migrate(initial with { Seconds = 120 }).Seconds == 120,
            "the recording limit defaults to a minute and invalid settings retain the selected model");
        Expect(VoiceSignal.Prepare(new byte[300 * 16000 * 2 + 44]).Length == 0,
            "a five-minute silent recording is accepted and skipped");
        bool rejected = false;
        try { VoiceSignal.Prepare(new byte[300 * 16000 * 2 + 46]); }
        catch (InvalidDataException) { rejected = true; }
        Expect(rejected, "audio beyond the five-minute limit is rejected");
        VoiceInput[] inputs = [new("fixture-array", "Microphone Array", 1), new("fixture-usb", "USB Mic", 3)];
        var repair = Directory.CreateTempSubdirectory("Lefty-voice-repair-");
        try
        {
            var engine = VoiceStore.Engine;
            using (var bad = File.Create(Path.Combine(repair.FullName, engine.Name)))
            {
                bad.SetLength(engine.Size);
                try { VoiceStore.VerifyInstalledAsync(bad, engine, default).GetAwaiter().GetResult(); }
                catch (InvalidDataException) { }
            }
            foreach (bool en in new[] { false, true })
            {
                var setup = new VoiceSettings(Appearance.Default with { English = en },
                    initial with { Directory = repair.FullName }, inputs);
                try
                {
                    var row = (DockPanel)setup.Rows.Children[0];
                    var info = row.Children.OfType<WrapPanel>().Single();
                    var status = (TextBlock)((Viewbox)info.Children[1]).Child;
                    Expect(setup.Missing().Contains(engine) &&
                        status.Text.Contains(en ? "Verification failed" : "校验失败") &&
                        row.Children.OfType<Button>().Any(b => b.IsEnabled && (string)b.Content == (en ? "Redownload" : "重新下载")),
                        "damaged engine can be redownloaded or reimported without deleting it first");
                }
                finally { setup.Close(); }
            }
        }
        finally
        {
            VoiceStore.Delete(repair.FullName, VoiceStore.Engine);
            repair.Delete();
        }
        foreach (bool english in new[] { false, true })
        foreach (var theme in new[] { "light", "ivory", "dark" })
        {
            var style = Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" };
            string name = $"voice-{(english ? "en" : "zh")}-{theme}";
            var window = new VoiceSettings(style, initial, inputs, inputs[0].Name);
            try
            {
                bool compact = theme == "dark";
                var view = (FrameworkElement)window.Content;
                double width = compact ? 390 : window.Width;
                view.Measure(new Size(width, double.PositiveInfinity));
                var size = new Size(width, Math.Min(compact ? 420 : window.Height, Math.Ceiling(view.DesiredSize.Height)));
                view.Measure(size);
                view.Arrange(new Rect(size));
                view.UpdateLayout();
                Expect(window.Title == (english ? "Voice Settings · Offline dictation" : "语音设置 · 离线语音输入") &&
                    HasHeadingIcon(window.Heading, Feature.VoiceSettings, window.Title) &&
                    window.Message.Visibility == Visibility.Collapsed && window.SizeToContent == SizeToContent.Height &&
                    window.FindName("Download") == null && window.FindName("DownloadPlan") == null &&
                    window.FindName("LanguageLabel") == null && window.FindName("Chinese") == null &&
                    window.Value.Language == "auto" && window.Message.Text.Length == 0 &&
                    window.Rows.Children.Count == 3 && window.Rows.ActualWidth > 240 &&
                    window.DualLabel.Text == (english ? "Dual models" : "双模型") &&
                    window.Apply.ActualWidth > 50 && window.Apply.TranslatePoint(new Point(), view).Y < size.Height - 30 &&
                    window.Value == initial && window.Apply.IsEnabled &&
                    window.Meter.Visibility == Visibility.Collapsed &&
                    window.Missing().Select(f => f.Id).SequenceEqual(new[] { VoiceStore.Engine.Id, "qwen" }),
                    "voice setup uses automatic language with no footer download or plan " + name);
                var engineAction = ((DockPanel)window.Rows.Children[0]).Children.OfType<Button>()
                    .Single(b => Equals(b.Content,english ? "Download" : "下载"));
                var limits = window.Limits.Children.OfType<RadioButton>();
                var modelChoices = window.Rows.Children.OfType<DockPanel>().SelectMany(row => row.Children.OfType<RadioButton>());
                Expect(SystemParameters.HighContrast || limits.Concat(modelChoices).Append(window.Dual)
                    .All(choice => choice.Foreground == (Brush)window.Resources["Ink"]) &&
                    limits.All(choice => choice.Margin.Right > 0),
                    "voice option labels keep theme contrast and time choices stay separated " + name);
                Expect(HasActionIcon(window.Cancel, "×") && HasActionIcon(window.Apply, "✓") &&
                    HasActionIcon(window.Pause, "Ⅱ") && HasActionIcon(window.Discard, "🗑") &&
                    HasActionIcon(engineAction, "↓") && window.Rows.Children.OfType<DockPanel>().All(row =>
                        HasActionIcon(row.Children.OfType<Button>().First(), "🗑")),
                    "voice actions use accessible icons in each theme " + name);
                Expect(engineAction.IsEnabled && window.DownloadFiles(VoiceStore.Engine).SequenceEqual(new[] { VoiceStore.Engine }) &&
                    window.DownloadFiles(VoiceStore.Models[1]).SequenceEqual(new[] { VoiceStore.Engine,VoiceStore.Models[1] }),
                    "download targets only the requested row and its missing engine");
                var popup = window.SourceDialog(VoiceStore.Models[1]);
                try
                {
                    var content = (FrameworkElement)popup.Content;
                    content.Measure(new Size(popup.Width,double.PositiveInfinity));
                    var dimensions = new Size(popup.Width,Math.Ceiling(content.DesiredSize.Height));
                    content.Arrange(new Rect(dimensions));
                    content.UpdateLayout();
                    var choices = ((StackPanel)((Border)content).Child).Children.OfType<Button>().ToArray();
                    var heading = ((StackPanel)((Border)content).Child).Children.OfType<DockPanel>().Single()
                        .Children.OfType<TextBlock>().Single();
                    Expect(HasHeadingIcon(heading, Feature.SaveImage, popup.Title),
                        "source selection keeps its accessible download heading " + name);
                    Expect(choices.Length == 3 && Equals(choices[0].Content,english ? "China mirror" : "国内链接") &&
                        Equals(choices[1].Content,english ? "Original source" : "国外链接") &&
                        Equals(choices[2].Content,english ? "Import local file…" : "导入本地文件…") &&
                        choices[0].ContentTemplate == null && choices[1].ContentTemplate == null &&
                        HasActionIcon(choices[2], "▱") &&
                        !Directory.Exists(folder), "a source choice is required before any download");
                    if (snapshots != null)
                    {
                        var image = new RenderTargetBitmap((int)dimensions.Width,(int)dimensions.Height,96,96,PixelFormats.Pbgra32);
                        image.Render(content);
                        CaptureFiles.SaveTo(Path.Combine(snapshots,name+"-sources.png"),image);
                    }
                    choices[english ? 1 : 0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Expect(Equals(popup.Tag,english ? VoiceDownloadRoute.International : VoiceDownloadRoute.Domestic),
                        "the selected download button identifies the correct route");
                }
                finally { if (popup.IsVisible || popup.Tag == null) popup.Close(); }
                Expect(window.InputDevice.SelectedIndex == 0 && window.InputDevice.Items.Count == 3 &&
                    window.InputDevice.SelectedItem?.ToString() == (english ? "Follow system default · Microphone Array" :
                        "跟随系统默认 · Microphone Array") &&
                    System.Windows.Automation.AutomationProperties.GetName(window.InputDevice) ==
                        (english ? "Microphone" : "麦克风") &&
                    window.InputDevice.ActualWidth > 180 &&
                    window.InputDevice.TranslatePoint(new Point(window.InputDevice.ActualWidth, 0), view).X <= size.Width,
                    "localized microphone selection follows the system without storing its current device " + name);
                Expect(window.DurationLabel.Text == (english ? "Time limit" : "最长录音") &&
                    window.Limits.Children.OfType<RadioButton>().Count() == 4 && window.Value.Seconds == 60,
                    "localized dictation limit defaults to one minute " + name);
                foreach (var option in window.Limits.Children.OfType<RadioButton>())
                {
                    option.IsChecked = true;
                    Expect(window.Value.Seconds == (int)option.Tag && window.Value.Language == initial.Language,
                        "changing the time limit leaves language and model choices intact " + name);
                }
                window.Limits.Children.OfType<RadioButton>().Single(b => (int)b.Tag == initial.Seconds).IsChecked = true;
                foreach (var model in VoiceStore.Models)
                {
                    var rowPanel = (DockPanel)window.Rows.Children[1 + Array.IndexOf(VoiceStore.Models, model)];
                    var radio = rowPanel.Children.OfType<RadioButton>().Single();
                    var info = (WrapPanel)radio.Content;
                    var label = (TextBlock)info.Children[0];
                    var status = (TextBlock)((Viewbox)info.Children[1]).Child;
                    Expect(label.Text == (model.Id == "qwen" ? "Qwen3-ASR 0.6B Q4" : "Transcribe 2 Nano Q8") && info.Children.Count == 2 &&
                        !info.Children.OfType<TextBlock>().SelectMany(t => t.Inlines).OfType<System.Windows.Documents.Hyperlink>().Any() &&
                        rowPanel.Children.OfType<Button>().Any(b => b.IsEnabled && (string)b.Content == (english ? "Download" : "下载")),
                        "each model has its own download action and no browser link " + name);
                    double labelY = label.TranslatePoint(new Point(0, label.ActualHeight / 2), info).Y;
                    double statusY = status.TranslatePoint(new Point(0, status.ActualHeight / 2), info).Y;
                    Expect(!status.Text.Contains("MB") && status.Text.Contains(english ? "Not installed" : "未安装") &&
                        status.FontSize < label.FontSize && status.Foreground == (Brush)window.Resources["Secondary"] &&
                        status.TextWrapping == TextWrapping.NoWrap && status.ActualHeight > 0 &&
                        (compact || Math.Abs(statusY - labelY) < 2),
                        $"pack status stays together after the model name {name} ({labelY}, {statusY})");
                }
                if (snapshots != null)
                {
                    var image = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
                    image.Render(view);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using var file = File.Create(Path.Combine(snapshots, name + ".png"));
                    encoder.Save(file);
                }
                if (compact)
                {
                    // Simulate only the post-verification file state. The transport and
                    // digest checks use small known payloads in VoiceStoreChecks.
                    var installation = Directory.CreateTempSubdirectory("Lefty-voice-rows-");
                    var staged = new VoiceSettings(style, initial with { Directory = installation.FullName }, inputs);
                    try
                    {
                        var engine = VoiceStore.Engine;
                        var model = VoiceStore.Models[0];
                        var first = (DockPanel)staged.Rows.Children[0];
                        var status = (TextBlock)first.Children.OfType<WrapPanel>().Single().Children.OfType<Viewbox>().Single().Child;
                        var download = first.Children.OfType<Button>().Single(b => Equals(b.Content, english ? "Download" : "下载"));
                        bool refreshed = false;
                        var partial = staged.Install(staged.DownloadFiles(model), null, (file, _, _) =>
                        {
                            if (file == engine)
                            {
                                using var installed = File.Create(Path.Combine(installation.FullName, engine.Name));
                                installed.SetLength(engine.Size);
                                return Task.CompletedTask;
                            }
                            refreshed = file == model && download.Visibility == Visibility.Collapsed &&
                                status.Text.Contains(english ? "Installed" : "已安装") && !staged.Apply.IsEnabled &&
                                staged.Meter.Visibility == Visibility.Visible;
                            return Task.FromException(new InvalidDataException());
                        });
                        Expect(partial.IsCompletedSuccessfully && refreshed && staged.Apply.IsEnabled &&
                            staged.Message.Text.Contains("SHA-256") && staged.DownloadFiles(model).SequenceEqual([model]),
                            "verified engine row updates before model transfer and survives a failed model download " + name);
                    }
                    finally
                    {
                        staged.Close();
                        VoiceStore.Delete(installation.FullName, VoiceStore.Engine);
                        installation.Delete();
                    }
                    bool pausedOnce = false;
                    var pending = window.Install(window.Missing(), null, (_, _, token) =>
                    {
                        window.Pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        window.Discard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        pausedOnce = token.IsCancellationRequested && !window.Pause.IsEnabled && !window.Discard.IsEnabled &&
                            !window.Apply.IsEnabled && window.Message.Text == (english ? "Pausing…" : "正在暂停…");
                        return Task.FromCanceled(token);
                    });
                    Expect(pausedOnce, "a second action cannot turn a pending pause into a discard " + name);
                    Expect(pending.IsCompletedSuccessfully && window.Apply.IsEnabled && window.Meter.Visibility == Visibility.Collapsed &&
                        engineAction.Visibility == Visibility.Visible && !Directory.Exists(folder) &&
                        window.Message.Text.Contains(english ? "Paused" : "已暂停"),
                        "voice settings return to an editable state after cancellation " + name);
                    var failed = window.Install(window.Missing(), null, (_, _, _) => Task.FromException(new InvalidDataException()));
                    Expect(failed.IsCompletedSuccessfully && window.Message.Text.Contains("CrispASR") &&
                        window.Message.Text.Contains("SHA-256") && engineAction.IsEnabled && !Directory.Exists(folder),
                        "verification failure identifies the component and allows retry " + name);
                }
                window.InputDevice.SelectedIndex = 2;
                Expect(window.Value == (initial with { InputId = "fixture-usb" }) && !Directory.Exists(folder),
                    "selecting a microphone changes only its pending stable ID " + name);
                window.Dual.IsChecked = true;
                Expect(window.Value.Dual && window.Value.Language == "auto" && window.Value.InputId == "fixture-usb" &&
                    window.Missing().Select(f => f.Id).SequenceEqual(new[] { VoiceStore.Engine.Id, "qwen", "nano8" }),
                    "dual model download shares one engine " + name);
                var row = (DockPanel)window.Rows.Children[2];
                row.Children.OfType<RadioButton>().Single().IsChecked = true;
                Expect(!window.Value.Dual && window.Value.Language == "auto" && window.Value.Model == "nano8" &&
                    !Directory.Exists(folder), "selecting a model performs no download or write " + name);
            }
            finally { window.Close(); }
            var saved = initial with { InputId = "fixture-usb", Model = "nano8", Language = "en", Dual = true, Seconds = 120 };
            var reordered = new VoiceSettings(style, saved, [new("fixture-usb", "USB Mic", 0), inputs[0]], inputs[0].Name);
            try
            {
                Expect(reordered.InputDevice.SelectedIndex == 1 && reordered.Value == (saved with { Language = "auto" }),
                    "microphone selection survives device renumbering " + name);
            }
            finally { reordered.Close(); }
            var disconnected = new VoiceSettings(style, saved, [inputs[0]], inputs[0].Name);
            try
            {
                Expect(disconnected.Value == (saved with { Language = "auto" }) && disconnected.InputDevice.SelectedIndex != 0 &&
                    disconnected.InputDevice.SelectedItem?.ToString() == (english ? "Selected microphone disconnected" :
                        "已选麦克风未连接"), "disconnected microphone is visible and never silently replaced " + name);
                disconnected.InputDevice.SelectedIndex = 0;
                Expect(disconnected.Value == (saved with { InputId = null, Language = "auto" }) && !Directory.Exists(folder),
                    "return to following the system preserves all other settings " + name);
            }
            finally { disconnected.Close(); }
        }
    }
}
