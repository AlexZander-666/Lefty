using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    private static void SaveTour(Tour tour, string name)
    {
        var view = (FrameworkElement)tour.Content;
        view.UpdateLayout();
        var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
        image.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(Path.Combine(snapshots!, name + ".png"));
        encoder.Save(stream);
    }

    private static async Task TourChecks()
    {
        CheckTourSceneKeys();
        CheckTourShortcutUpdates();
        bool translation = Features.TranslationAvailable;
        Expect(Tour.Count == (translation ? 12 : 11), "lesson count matches the installed edition");
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static bool IconButton(Button button, string name)
        {
            string? glyph = button.Content is TextBlock text ? text.Text : button.Content as string;
            return glyph is { Length: > 0 and <= 2 } && glyph != name &&
                AutomationProperties.GetName(button) == name && button.ToolTip as string == name;
        }
        static byte[] Frame(TourScene scene, double progress)
        {
            scene.Progress = progress;
            scene.UpdateLayout();
            int width = (int)scene.ActualWidth, height = (int)scene.ActualHeight;
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            image.Render(scene);
            var pixels = new byte[width * height * 4];
            image.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }
        using (var session = new DesktopSession(AppearanceProfile.Default))
        {
            session.ShowEntry();
            var quick = Application.Current.Windows.OfType<Quick>().Single(q => q.IsVisible);
            quick.Entry.Text = "未保存的快写";
            session.OpenTutorial();
            var first = session.Tutorial!;
            await first.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            Expect(first.IsVisible && !quick.IsVisible && session.Launch == null,
                "manual tutorial opens without the launch animation");
            session.OpenTutorial();
            Expect(first == session.Tutorial && first.Opacity == 1, "reopening retains one visible tour");
            Click(first.Switch);
            Expect(first.Title == "Lefty · " + Features.Name(Feature.Tutorial, true) && first.Description.Text.Contains("tray"),
                "language switch uses the tray fallback for unregistered keys");
            Expect(first.Description.Text.Contains(Features.Name(Feature.FileSearch, true)) && first.Description.Text.Contains("drag") &&
                first.Position.Text == $"1 / {Tour.Count}", "start with the workspace header and icon reordering");
            Click(first.Contents);
            Expect(first.Topics.IsVisible && first.Topics.Children.Count == Tour.Count &&
                first.HandleKey(Key.Escape) && first.IsVisible && !first.Topics.IsVisible && first.Step == 0,
                "Escape dismisses only the tour contents");
            Click(first.Contents);
            var titles = first.Topics.Children.Cast<Button>().Select(b => ((TextBlock)b.Content).Text).ToArray();
            Expect(titles.Select((title,i) => title.StartsWith($"{i+1:00}    ",StringComparison.Ordinal)).All(ok => ok) &&
                titles.Any(t => t.Contains("Translate your draft")) == translation,
                "the contents are consecutive and offer translation only in the full edition");
            Click((Button)first.Topics.Children[Tour.Count - 2]);
            Expect(first.Page == TourPage.Typing && first.Step == Tour.Count - 2 &&
                first.HandleKey(Key.Left) && first.Page == (translation ? TourPage.Translation : TourPage.Recording),
                "topics and keyboard navigation agree on the lesson before typing");
            Click(first.Contents);
            Click((Button)first.Topics.Children[(int)TourPage.Recent]);
            Click(first.Switch);
            Expect(first.Page == TourPage.Recent && !first.Topics.IsVisible && first.Description.Text.Contains("50") &&
                first.Title == "左助 · " + Features.Name(Feature.Tutorial, false),
                "the contents jump to the requested lesson and language changes keep it");
            Click(first.Skip);
            Expect(session.Tutorial == null && quick.Entry.IsVisible && quick.Entry.Text == "未保存的快写",
                "skip restores the previous quick draft");
            session.ShowRecent();
            session.OpenTutorial();
            Expect(session.Tutorial!.Step == 0 && session.Tutorial.HandleKey(Key.Escape) &&
                session.Tutorial == null && quick.Recent.IsVisible, "Escape restores recent entries");
            session.OpenTutorial();
            session.DispatchShortcut(session.Map.Global().Single(item => item.Hotkey == session.Map.Entry).Id);
            Expect(session.Tutorial == null && quick.Entry.IsVisible && !quick.Recent.IsVisible,
                "entry shortcut interrupts tutorial without restoring history");
        }

        foreach (bool english in new[] { false, true })
        {
            var style = Appearance.Default with { English = english };
            var compact = KeyMap.Default.WithPins([Feature.Voice]).WithRemoval(true);
            var help = new Tour(style, compact, _ => true, motion: true);
            try
            {
                help.HandleKey(Key.Right);
                Expect(help.Page == TourPage.Arrange && help.Description.Text.Contains(Features.Name(Feature.Favorites,english)) &&
                    help.Description.Text.Contains(english ? "Restore all features" : "恢复全部功能") &&
                    !help.Description.Text.Contains(Features.Name(Feature.Simulate,english)),
                    "arranging favorites is independent of typing and explains removal mode");
                for (int i = 1; i < (int)TourPage.VoiceModels; i++) help.HandleKey(Key.Right);
                Expect(!help.Replay.IsEnabled && help.Description.Text.Contains(Features.Name(Feature.VoiceSettings,english)),
                    "removed voice settings route to recovery");
                help.HandleKey(Key.Right);
                Expect(help.Replay.IsEnabled && help.Description.Text.Contains("Ctrl+W"), "retained microphone can still dictate");
                help.HandleKey(Key.Right);
                Expect(!help.Description.Text.Contains("Ctrl+4") && help.Description.Text.Contains(Features.Name(Feature.Favorites, english)) &&
                    !help.Replay.IsEnabled && !help.Scene.HasAnimatedProperties, "removed capture shows how to restore it");
                help.HandleKey(Key.Right);
                Expect(!help.Replay.IsEnabled && help.Description.Text.Contains(Features.Name(Feature.Scroll,english)) &&
                    !help.Description.Text.Contains("Ctrl+Shift+4"), "removed scrolling routes to recovery");
                help.HandleKey(Key.Right);
                Expect(!help.Replay.IsEnabled && help.Description.Text.Contains(Features.Name(Feature.Record,english)),
                    "removed recording routes to recovery");
                help.HandleKey(Key.Right);
                if (translation)
                {
                    Expect(help.Page == TourPage.Translation && help.Description.Text.Contains(Features.Name(Feature.Translate, english)) &&
                        !help.Replay.IsEnabled, "translation tutorial routes to recovery when removed");
                    help.HandleKey(Key.Right);
                }
                Expect(help.Page == TourPage.Typing && !help.Description.Text.Contains(KeyMap.Default.Hint(Feature.Simulate)) &&
                    help.Description.Text.Contains(Features.Name(Feature.Favorites, english)),
                    "removed typing does not suggest its inactive confirmation key");
                help.HandleKey(Key.Right);
                Expect(help.Page == TourPage.Appearance && help.Step == Tour.Count - 1 && !help.Replay.IsEnabled &&
                    help.Description.Text.Contains(Features.Name(Feature.Appearance,english)),
                    "appearance follows typing and remains the last lesson even in recovery mode");
            }
            finally { help.Close(); }

            var captureOnly = new Tour(style, KeyMap.Default.WithPins([Feature.Scan]).WithRemoval(true), _ => true, motion: false);
            try
            {
                for (int i = 0; i < (int)TourPage.Capture; ++i) captureOnly.HandleKey(Key.Right);
                string guide = captureOnly.Description.Text;
                Expect(captureOnly.Replay.IsEnabled && guide.Contains("Ctrl+4") && guide.Contains(english ? "O Grab Text" : "O 薅文字") &&
                    !guide.Contains(Features.Name(Feature.PinCapture, english)) && !guide.Contains(Features.Name(Feature.Scroll, english)) &&
                    !guide.Contains(Features.Name(Feature.CopyCapture, english)) &&
                    !guide.Contains("X "), "capture guide hides removed output and scrolling commands");
            }
            finally { captureOnly.Close(); }

            var custom = KeyMap.Default
                .WithKeys(Feature.CopyNote, [new(Key.F11, ModifierKeys.Alt)])
                .WithKeys(Feature.Voice, [new(Key.F8, ModifierKeys.Alt), new(Key.F3, ModifierKeys.Alt)])
                .WithKeys(Feature.Scroll, [new(Key.F9, ModifierKeys.Alt)])
                .WithKeys(Feature.Edit, [new(Key.F2, ModifierKeys.Alt)])
                .WithKeys(Feature.Deliver, [new(Key.F5, ModifierKeys.Alt)])
                .WithKeys(Feature.Translate, [new(Key.F7, ModifierKeys.Alt)])
                .WithKeys(Feature.Appearance, [new(Key.F6, ModifierKeys.Alt)]);
            var cleared = custom;
            foreach (var feature in new[] { Feature.Entry, Feature.Save, Feature.Pick, Feature.Simulate,
                Feature.Voice, Feature.Edit, Feature.Deliver, Feature.Translate, Feature.Appearance, Feature.Scroll, Feature.CopyNote })
                cleared = cleared.WithKeys(feature, []);

            foreach (var keys in new[] { custom, cleared })
            {
                bool unbound = keys == cleared;
                var tour = new Tour(style, keys, _ => true, motion: false);
                try
                {
                    for (int step = 0; step < Tour.Count; ++step)
                    {
                        tour.HandleKey(step == 0 ? Key.Left : Key.Right);
                        string text = tour.Description.Text;
                        if (!translation) Expect(tour.Page != TourPage.Translation &&
                            !text.Contains("Alt+F7") && !text.Contains(Features.Name(Feature.Translate,english)) &&
                            !text.Contains(english ? "translat" : "互译",StringComparison.OrdinalIgnoreCase),
                            "Lite omits translation even with a saved translation binding");
                        Expect(!text.Contains("Ctrl+E") && !text.Contains("Ctrl+R") && !text.Contains("Ctrl+D") &&
                            !text.Contains("None") && !text.Contains("Alt+F3"), "tour omits stale or secondary bindings");
                        if (tour.Page == TourPage.Dictation) Expect(text.Contains("Alt+F8") != unbound &&
                            !text.Contains("Ctrl+W") && !text.Contains("Alt+F2") && !text.Contains("回改") && !text.Contains("Revise"),
                            "dictation uses the configured microphone shortcut");
                        if (tour.Page == TourPage.Scroll) Expect(text.Contains("Alt+F9") != unbound &&
                            !text.Contains("Ctrl+Shift+4") && text.Contains("Enter") && text.Contains("Esc") &&
                            (!unbound || text.Contains(Features.Name(Feature.More,english))),
                            "scrolling lesson follows configured and cleared keys");
                        if (tour.Page == TourPage.Translation) Expect(text.Contains("Alt+F7") != unbound && !text.Contains("Alt+F5") &&
                            !text.Contains("Ctrl+Q") && text.Contains(english ? "is off" : "已关闭") &&
                            text.Contains(Features.Name(Feature.Translate, english)),
                            "tour explains how to enable translation only when off and ignores old delivery keys");
                        if (tour.Page == TourPage.Appearance) Expect(text.Contains("Alt+F6") != unbound &&
                            text.Contains(english ? "language and theme" : "语言和主题") &&
                            !text.Contains(english ? "accent" : "强调色"), "tour follows language and theme settings");
                        if (!unbound) continue;
                        if (tour.Page == TourPage.QuickNote) Expect(!text.Contains("Ctrl+S") && text.Contains(english ? "tray" : "托盘"),
                            "cleared quick entry uses the tray");
                        if (tour.Page == TourPage.Translation) Expect(text.Contains(Features.Name(Feature.Translate, english)),
                            "cleared translation key uses the button");
                        if (tour.Page == TourPage.Typing) Expect(text.Contains(Features.Name(Feature.Shortcuts, english)) &&
                            !text.Contains(KeyMap.Default.Hint(Feature.Simulate)),
                            "cleared confirmation key requires configuration");
                    }
                }
                finally { tour.Close(); }
            }
        }

        foreach (bool english in new[] { false, true })
        foreach (string theme in new[] { "light", "dark", "ivory" })
        {
            var style = Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" };
            var map = KeyMap.Default with
            {
                Entry = new Chord(Key.D2, ModifierKeys.Control), Recent = new Chord(Key.D1, ModifierKeys.Control),
                Save = new Chord(Key.B, ModifierKeys.Control | ModifierKeys.Shift)
            };
            var tour = new Tour(style, map, id => id != 'O', motion: theme == "light")
                { ShowActivated = false, Opacity = 0, Topmost = false };
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            tour.Loaded += (_, _) => loaded.TrySetResult();
            tour.Show();
            try
            {
                await loaded.Task.WaitAsync(TimeSpan.FromSeconds(4));
                string tutorialName = Features.Name(Feature.Tutorial,english);
                Expect(tour.Brand.IsVisible && tour.Brand.Inlines.FirstInline is System.Windows.Documents.InlineUIContainer
                        { Child: System.Windows.Shapes.Path icon } && icon.Data == FeatureIcons.For(Feature.Tutorial) &&
                    icon.Stroke == (Brush)tour.Resources["Ink"] && tour.Brand.ToolTip as string == tutorialName &&
                    AutomationProperties.GetName(tour.Brand) == tutorialName &&
                    tour.TutorialHeader.ActualWidth > 180 && tour.TutorialHeader.IsHitTestVisible,
                    "the wide draggable tutorial header shows its named feature icon without a text label");
                Expect(!tour.Back.IsEnabled && tour.Description.Text.Contains("Ctrl+3") &&
                    tour.Description.Text.Contains(Features.Name(Feature.FileSearch,english)), "tour opens on workspace controls");
                Expect(IconButton(tour.Switch, english ? "View tour in Chinese" : "用英文查看教程") &&
                    IconButton(tour.Skip, english ? "Skip tour" : "跳过教程") &&
                    IconButton(tour.Back, english ? "Back" : "上一步") &&
                    IconButton(tour.Contents, english ? "Topics" : "目录") &&
                    IconButton(tour.Replay, english ? "Replay animation" : "重播动画") &&
                    IconButton(tour.Next, english ? "Next" : "下一步"),
                    "tour controls expose a localized tooltip and accessible name for each symbol");
                Expect(tour.Description.Text.Contains(english ? "hold" : "长按") &&
                    tour.Description.Text.Contains(english ? "empty" : "空白"),
                    "workspace explains both multi-select gestures");
                Expect(tour.Scene.HasAnimatedProperties == (theme == "light"), "tour respects reduced motion");
                if (theme == "dark" && !english)
                {
                    Click(tour.Replay);
                    await Task.Delay(260);
                    double t = tour.Scene.Progress;
                    await Task.Delay(180);
                    Expect(t > 0 && tour.Scene.Progress > t && tour.Step == 0, "explicit replay advances the animation without changing steps");
                }
                tour.HandleKey(Key.Right);
                Expect(tour.Page == TourPage.Arrange && tour.Description.Text.Contains(Features.Name(Feature.Favorites,english)) &&
                    tour.Description.Text.Contains(Features.Name(Feature.More,english)) &&
                    tour.Description.Text.Contains(english ? "Unstar" : "取消星标") &&
                    tour.Description.Text.Contains(english ? "Drag" : "拖") &&
                    tour.Description.Text.Contains(english ? "names" : "名称") &&
                    tour.Description.Text.Contains(english ? "release" : "松手") &&
                    !tour.Description.Text.Contains(Features.Name(Feature.Simulate,english)),
                    "teach starring, unstarring and dragging between the menu and workspace");
                tour.HandleKey(Key.Right);
                Expect(tour.Description.Text.Contains("Ctrl+2") && tour.Description.Text.Contains("Ctrl+Shift+B"),
                    "tour uses active and customized keys");
                Click(tour.Back);
                Click(tour.Back);
                Expect(tour.Step == 0, "keyboard navigation goes back");
                Click(tour.Contents);
                tour.UpdateLayout();
                Expect(!tour.Scene.HasAnimatedProperties && tour.Topics.IsVisible && !tour.Next.IsVisible &&
                    IconButton(tour.Contents, english ? "Back to lesson" : "返回教程") &&
                    tour.Topics.Children.Cast<Button>().All(button =>
                        button.IsVisible && button.TranslatePoint(new Point(),tour.Topics).Y +
                        button.ActualHeight <= tour.Topics.ActualHeight + 1),
                    "all topics fit in the menu and pause the illustration");
                if (english) EnglishSurface(tour,"tour topics");
                if (snapshots != null) SaveTour(tour,$"tour-{(english ? "en" : "zh")}-{theme}-topics");
                Click(tour.Contents);
                for (int i = 0; i < Tour.Count; i++)
                {
                    var name = $"tour-{(english ? "en" : "zh")}-{theme}-{i+1}";
                    tour.UpdateLayout();
                    Expect(tour.Step == i && tour.Position.Text == $"{i+1} / {Tour.Count}" &&
                        tour.Heading.TextAlignment == TextAlignment.Center && tour.Heading.ToolTip == tour.Description &&
                        Math.Abs(tour.Meter.TranslatePoint(new Point(tour.Meter.ActualWidth / 2, 0), tour.Lesson).X -
                            tour.Lesson.ActualWidth / 2) <= 1 && tour.Next.IsVisible && tour.Skip.IsVisible,
                        $"tour navigation and centered layout {name}");
                    if (english) EnglishSurface(tour, name);
                    string text = tour.Description.Text;
                    if (tour.Page == TourPage.QuickNote) Expect(text.Contains(Features.Name(Feature.Entry, english)),
                        "quick note instructions name the active command");
                    if (tour.Page is TourPage.Workspace or TourPage.Arrange)
                        Expect(new[] { Feature.Avatar, Feature.Voice, Feature.Pin, Feature.Entry, Feature.FileSearch }
                                .All(f => tour.Scene.ShowsHeaderIcon(f) && !tour.Scene.ShowsFooterIcon(f)) &&
                            new[] { Feature.Scan, Feature.StartTyping, Feature.LinkDownload, Feature.Favorites, Feature.Shortcuts }
                                .All(f => tour.Scene.ShowsFooterIcon(f) && !tour.Scene.ShowsHeaderIcon(f)) &&
                            !tour.Scene.ShowsHeaderIcon(Feature.Translate) && tour.Scene.ShowsFooterIcon(Feature.Translate) == translation &&
                            !tour.Scene.ShowsHeaderIcon(Feature.Simulate) && !tour.Scene.ShowsFooterIcon(Feature.Simulate) &&
                            !tour.Scene.ShowsHeaderIcon(Feature.ImageTools) && !tour.Scene.ShowsFooterIcon(Feature.ImageTools),
                            "the illustrated workspace puts each active tool on its edition's toolbar");
                    if (tour.Page == TourPage.Recent) Expect(text.Contains(Features.Name(Feature.Recent, english)),
                        "recent note instructions name the active command");
                    if (tour.Page == TourPage.VoiceModels) Expect(text.Contains(Features.Name(Feature.VoiceSettings,english)) &&
                        text.Contains("Qwen3-ASR") && text.Contains("Nano Q8") && text.Contains(english ? "Download" : "下载") &&
                        text.Contains(english ? "China mirror" : "国内链接") && text.Contains(english ? "Original source" : "国外链接") &&
                        text.Contains(english ? "import automatically" : "自动导入") &&
                        text.Contains(english ? "Apply" : "应用"), "tour covers model selection, source choice, import and apply");
                    if (tour.Page == TourPage.Dictation) Expect(text.Contains(Features.Name(Feature.Voice, english)) &&
                        text.Contains(english ? "detected automatically" : "自动识别语言") &&
                        text.Contains(english ? "transcribe offline" : "离线转写") &&
                        !tour.Description.Text.Contains("Ctrl+E") && tour.Description.Text.Contains("Ctrl+Z") &&
                        !tour.Description.Text.Contains("Ctrl+Q"), "tour describes offline dictation and editable results");
                    if (tour.Page == TourPage.Capture) Expect(text.Contains(Features.Name(Feature.Scan, english)) &&
                        text.Contains(english ? "color" : "颜色") &&
                        !text.Contains("Ctrl+4") && text.Contains("F1") &&
                        text.Contains("Shift+Enter") && text.Contains("Esc") &&
                        text.Contains(english ? "Grab Text" : "薅文字") && text.Contains(english ? "mosaic" : "马赛克") &&
                        text.Contains("Ctrl+S") && text.Contains("PNG") && text.Contains("X") &&
                        text.Contains(english ? "tray" : "托盘"), "inline annotations, PNG export and capture fallback");
                    if (tour.Page == TourPage.Scroll) Expect(text.Contains("Ctrl+Shift+4") && text.Contains("Enter") && text.Contains("Ctrl+S") &&
                        text.Contains(english ? "color" : "彩色") &&
                        text.Contains("Esc") && text.Contains(english ? "right" : "右") && text.Contains(english ? "down" : "下"),
                        "scroll down to append with a right-hand preview and edit the result directly");
                    if (tour.Page == TourPage.Recording) Expect(text.Contains("FFmpeg") && text.Contains("R") &&
                        text.Contains(english ? "Enter once" : "一次 Enter") && text.Contains("…") && text.Contains("■") &&
                        text.Contains(english ? "settings" : "设置") && text.Contains(english ? "Stop and save" : "停止并保存") &&
                        !text.Contains(english ? "Starting in" : "倒计时"), "Enter starts recording directly, dots open settings");
                    if (tour.Page == TourPage.Translation) Expect(tour.Description.Text.Contains(Features.Name(Feature.Translate, english)) &&
                        tour.Description.Text.Contains("Ctrl+Q") && !tour.Description.Text.Contains("Ctrl+D"),
                        "tour shows the translation shortcut without the retired delivery shortcut");
                    if (tour.Page == TourPage.Typing) Expect(tour.Scene.ActionKey == "Ctrl+5" &&
                        text.Contains(english ? "Press Ctrl+5 to type" : "按 Ctrl+5 进行输入") &&
                        !text.Contains("30") && !text.Contains(Features.Name(Feature.Simulate,english)) &&
                        text.Contains(Features.Name(Feature.StartTyping, english)),
                        "tour identifies the typing button and its separate confirmation key");
                    if (tour.Page == TourPage.Appearance) Expect(text.Contains("Ctrl+R") &&
                        text.Contains(english ? "Ivory" : "米白") &&
                        text.Contains(Features.Name(Feature.Appearance, english)) &&
                        IconButton(tour.Next, english ? "Finish" : "完成"), "last lesson uses the local appearance shortcut and finish icon");
                    if (tour.Page is TourPage.Workspace or TourPage.Arrange or TourPage.VoiceModels or
                        TourPage.Capture or TourPage.Scroll or TourPage.Recording)
                    {
                        var start = Frame(tour.Scene, 0);
                        var middle = Frame(tour.Scene, .5);
                        var end = Frame(tour.Scene, 1);
                        Expect(!start.SequenceEqual(middle) && !middle.SequenceEqual(end) && !start.SequenceEqual(end),
                            "distinct animation and reduced-motion frames " + name);
                        if (tour.Page == TourPage.Capture)
                        {
                            int width = (int)tour.Scene.ActualWidth;
                            int row = (int)(tour.Scene.ActualHeight * .75) * width;
                            Expect(end[(row + 4)*4 + 3] == 0 && end[(row + width/2)*4 + 3] > 0 &&
                                end[(row + width-5)*4 + 3] == 0, "capture toolbar fits with margins " + name);
                        }
                        if (tour.Page == TourPage.Scroll)
                        {
                            int width = (int)tour.Scene.ActualWidth;
                            int PreviewHeight(byte[] frame)
                            {
                                int rows = 0;
                                for (int y = 0; y < (int)tour.Scene.ActualHeight; y++)
                                    if (frame[(y * width + (int)(width * .8))*4 + 3] > 0) rows++;
                                return rows;
                            }
                            Expect(PreviewHeight(start) < PreviewHeight(middle) && PreviewHeight(middle) < PreviewHeight(end),
                                "the right-hand preview grows with the captured content " + name);
                        }
                    }
                    if (snapshots != null)
                    {
                        double[] frames = tour.Page switch
                        {
                            TourPage.Capture => [.15, .35, .55, .62, .75, 1.0],
                            TourPage.Scroll => [.15, .35, .55, .75, .82, .93, 1.0],
                            TourPage.Arrange or TourPage.Recording => [.15, .35, .55, .75, 1.0],
                            _ => [.35, 1.0]
                        };
                        foreach (var progress in frames)
                        {
                            tour.Scene.Progress = progress;
                            var suffix = progress switch { 1 => "", .35 => "-mid", _ => $"-{progress*100:00}" };
                            SaveTour(tour,name + suffix);
                        }
                    }
                    Click(tour.Next);
                }
                Expect(!tour.IsVisible && !tour.Scene.HasAnimatedProperties, "finish closes tour and releases animation");
            }
            finally { if (tour.IsVisible) tour.Close(); }
        }
    }
}
