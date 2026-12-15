using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static async Task StudioChecks()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var initial = Appearance.Default;
        var studio = new Studio(initial) { ShowActivated = false, Opacity = 0 };
        var view = (FrameworkElement)studio.Content;
        double normalWidth = studio.Width, normalHeight = studio.Height;
        async Task Render(string file, double width, double height)
        {
            studio.Width = width;
            studio.Height = height;
            await studio.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            view.UpdateLayout();
            Expect(studio.Preview.Data.Bounds.Width > 40 && studio.Apply.ActualWidth > 40,
                "studio layout " + file);
            if (snapshots == null) return;
            var image = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var fileStream = File.Create(Path.Combine(snapshots, file + ".png"));
            encoder.Save(fileStream);
        }
        try
        {
            studio.Show();
            await studio.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await Render("editor", normalWidth, normalHeight);
            double chineseWidth = studio.Import.ActualWidth;
            Click(studio.English);
            Click(studio.IvoryMode);
            await studio.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await Render("editor-en", normalWidth, normalHeight);
            EnglishSurface(studio, "editor-en");
            Expect(studio.Import.ActualWidth > chineseWidth + 10, "English import label expands with content");
            Expect(studio.Result.English && studio.Result.Ivory && studio.Apply.Content is "Apply" &&
                studio.Title == "Zephyr · Appearance", "studio switches language and ivory in place");
            Click(studio.Chinese);
            Click(studio.LightMode);
            Click(studio.DarkMode);
            studio.Hex.Text = "#2e619a";
            Click(studio.Oval);
            Expect(studio.Result.Dark && studio.Result.Accent == "#2E619A" && studio.Result.Outline.Length > 8,
                "live theme, accent and silhouette");
            await Render("editor-dark", normalWidth, normalHeight);
            Click(studio.Undo);
            Expect(studio.Result.Outline.Length == 0 && studio.Result.Dark, "undo shape preserves theme");
            studio.Hex.Text = "#GGGGGG";
            Expect(!studio.Apply.IsEnabled && studio.Result.Accent == "#2E619A", "invalid accent blocks apply");
            Click(studio.Reset);
            Expect(studio.Apply.IsEnabled && studio.Result == Appearance.Default, "reset restores usable default");
            studio.FinishStroke([new(8,8), new(208,8), new(208,108), new(8,108)]);
            var drawn = studio.Result;
            Expect(drawn.Outline.Length == 4 && drawn.Aspect == 2, "freehand auto-closes, preserves proportions");
            studio.FinishStroke([new(8,8), new(9,9)]);
            Expect(studio.Result == drawn && studio.Message.Text.Length > 0, "tiny stroke leaves last shape intact");
            await Render("editor-small", 390, 390);
            Click(studio.Bubble);
            await Render("editor-bubble", normalWidth, normalHeight);
            var bubble = studio.Result;
            var body = ShapeLayout.Fit(bubble, new Size(1280,720));
            Expect(body.Content.Width >= 450 && body.Content.Bottom < body.Height * .9, "bubble excludes tail from editor");
            string file = Path.Combine(Path.GetTempPath(), $"luobi-studio-{Guid.NewGuid():N}.png");
            try
            {
                File.WriteAllText(file, "not a sketch");
                await studio.ImportAsync(file);
                Expect(studio.Result == bubble && studio.Message.Text.Length > 0 && studio.Apply.IsEnabled,
                    "failed image import restores editor and preserves last shape");
                using (var bitmap = new System.Drawing.Bitmap(200,120))
                {
                    using var ink = System.Drawing.Graphics.FromImage(bitmap);
                    ink.FillEllipse(System.Drawing.Brushes.Black, 10, 10, 180, 100);
                    bitmap.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                }
                await studio.ImportAsync(file);
                Expect(studio.Result != bubble && studio.Result.Aspect is > 1.7 and < 1.9 &&
                    studio.Result.Outline.Length > 12 && studio.Message.Text == "", "offline PNG import updates preview");
                Click(studio.Undo);
                Expect(studio.Result == bubble, "one-step undo after image import");
            }
            finally { File.Delete(file); }
            studio.Hex.Text = "#aabbcc";
            studio.FinishStroke([new(0,0), new(160,0), new(170,90), new(0,80)]);
            var pro = studio.Result;
            Click(studio.Free);
            Expect(!studio.ProPreview && studio.SavedPro == pro && studio.Result.Accent == "#202020" &&
                studio.Result.Outline.Length == 0, "free mode parks advanced settings");
            await Render("editor-free", normalWidth, normalHeight);
            var free = studio.Result;
            studio.FinishStroke([new(8,8), new(208,8), new(208,108), new(8,108)]);
            await studio.ImportAsync(file);
            Click(studio.Undo);
            Expect(studio.Result == free && studio.Message.Text.Length == 0 && !studio.AllowDrop &&
                !studio.Hex.IsEnabled && !studio.Import.IsEnabled && !studio.Undo.IsEnabled,
                "free blocks advanced tools, drops and history");
            Click(studio.Oval);
            Click(studio.DarkMode);
            Expect(studio.Result.Dark && studio.Result.Outline.Length != 0 && Studio.IsPreset(studio.Result.Outline),
                "free retains built-in shapes and themes");
            Click(studio.Pro);
            Expect(studio.ProPreview && studio.SavedPro == null && studio.Result == pro && studio.Hex.IsEnabled,
                "Pro preview restores parked shape and accent");
            var restored = new Studio(free, false, pro);
            try
            {
                Click(restored.Pro);
                Expect(restored.Result == pro && restored.SavedPro == null, "restore Pro choices from previous session");
            }
            finally { restored.Close(); }
            Expect(initial.Outline.Length == 0 && !initial.Dark && initial.Accent == "#202020",
                "preview never mutates initial settings");
        }
        finally { studio.Close(); }
    }
}
