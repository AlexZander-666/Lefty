using System;
using System.IO;
using System.Linq;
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
        var initial = new VoiceOptions(folder, "qwen", "auto", false);
        VoiceInput[] inputs = [new("fixture-array", "Microphone Array", 1), new("fixture-usb", "USB Mic", 3)];
        foreach (bool english in new[] { false, true })
        foreach (var theme in new[] { "light", "ivory", "dark" })
        {
            var style = Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" };
            string name = $"voice-{(english ? "en" : "zh")}-{theme}";
            var window = new VoiceSettings(style, initial, inputs, inputs[0].Name);
            try
            {
                bool compact = theme == "dark";
                var size = compact ? new Size(390, 420) : new Size(window.Width, window.Height);
                var view = (FrameworkElement)window.Content;
                view.Measure(size);
                view.Arrange(new Rect(size));
                view.UpdateLayout();
                Expect(window.Title == (english ? "Offline dictation" : "离线语音输入") &&
                    window.FolderHint.Text.Contains(english ? "immediately" : "立即生效") &&
                    ((string)window.Download.ToolTip).Contains("GitHub") && window.Message.Text.Contains("MB") &&
                    window.Rows.Children.Count == 3 && window.Rows.ActualWidth > 240 &&
                    window.Apply.ActualWidth > 50 && window.Apply.TranslatePoint(new Point(), view).Y < size.Height - 30 &&
                    window.Value == initial && window.Download.IsEnabled && window.Meter.Visibility == Visibility.Collapsed &&
                    window.Missing().Select(f => f.Id).SequenceEqual(new[] { VoiceStore.Engine.Id, "qwen" }),
                    "voice setup and download plan " + name);
                Expect(window.InputDevice.SelectedIndex == 0 && window.InputDevice.Items.Count == 3 &&
                    window.InputDevice.SelectedItem?.ToString() == (english ? "Follow system default · Microphone Array" :
                        "跟随系统默认 · Microphone Array") &&
                    System.Windows.Automation.AutomationProperties.GetName(window.InputDevice) ==
                        (english ? "Microphone" : "麦克风") &&
                    window.InputDevice.ActualWidth > 180 &&
                    window.InputDevice.TranslatePoint(new Point(window.InputDevice.ActualWidth, 0), view).X <= size.Width,
                    "localized microphone selection follows the system without storing its current device " + name);
                foreach (var model in VoiceStore.Models)
                {
                    var rowPanel = (DockPanel)window.Rows.Children[1 + Array.IndexOf(VoiceStore.Models, model)];
                    var radio = rowPanel.Children.OfType<RadioButton>().Single();
                    var info = (StackPanel)radio.Content;
                    var link = ((TextBlock)info.Children[2]).Inlines.OfType<System.Windows.Documents.Hyperlink>().Single();
                    string recommendation = model.Id == "qwen" ? (english ? "Recommended for Chinese" : "中文推荐")
                        : (english ? "Recommended for English" : "英文推荐");
                    Expect(((TextBlock)info.Children[0]).Text.Contains(recommendation) &&
                        link.NavigateUri.AbsoluteUri == model.Url + "?download=true" && link.Focusable,
                        "model recommendation and direct download " + name);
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
                window.InputDevice.SelectedIndex = 2;
                Expect(window.Value == (initial with { InputId = "fixture-usb" }) && !Directory.Exists(folder),
                    "selecting a microphone changes only its pending stable ID " + name);
                window.English.IsChecked = true;
                window.Dual.IsChecked = true;
                Expect(window.Value.Dual && window.Value.Language == "en" && window.Value.InputId == "fixture-usb" &&
                    window.Missing().Select(f => f.Id).SequenceEqual(new[] { VoiceStore.Engine.Id, "qwen", "nano8" }),
                    "dual model download shares one engine " + name);
                window.Chinese.IsChecked = true;
                var row = (DockPanel)window.Rows.Children[2];
                row.Children.OfType<RadioButton>().Single().IsChecked = true;
                Expect(!window.Value.Dual && window.Value.Language == "zh" && window.Value.Model == "nano8" &&
                    !Directory.Exists(folder), "selecting a model performs no download or write " + name);
            }
            finally { window.Close(); }
            var saved = initial with { InputId = "fixture-usb", Model = "nano8", Language = "en", Dual = true };
            var reordered = new VoiceSettings(style, saved, [new("fixture-usb", "USB Mic", 0), inputs[0]], inputs[0].Name);
            try
            {
                Expect(reordered.InputDevice.SelectedIndex == 1 && reordered.Value == saved,
                    "microphone selection survives device renumbering " + name);
            }
            finally { reordered.Close(); }
            var disconnected = new VoiceSettings(style, saved, [inputs[0]], inputs[0].Name);
            try
            {
                Expect(disconnected.Value == saved && disconnected.InputDevice.SelectedIndex != 0 &&
                    disconnected.InputDevice.SelectedItem?.ToString() == (english ? "Selected microphone disconnected" :
                        "已选麦克风未连接"), "disconnected microphone is visible and never silently replaced " + name);
                disconnected.InputDevice.SelectedIndex = 0;
                Expect(disconnected.Value == (saved with { InputId = null }) && !Directory.Exists(folder),
                    "return to following the system preserves all other settings " + name);
            }
            finally { disconnected.Close(); }
        }
    }
}
