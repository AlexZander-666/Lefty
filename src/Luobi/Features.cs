using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace Luobi;

[JsonConverter(typeof(JsonStringEnumConverter<Feature>))]
internal enum Feature
{
    Entry, Recent, Desk, Scan, Pick, Simulate, Save, Voice,
    Edit, OpenDesk, Appearance, Deliver, Copy, Pin, Follow, Drag, Search, Undo, Clear,
    StartTyping, VoiceSettings, ImageTools, Window, Monitor, Delay, Scroll, Record, Board,
    OpenImage, ClipboardImage, PinImage, PinText, HidePins, ShowPins, ClosePins,
    PinCapture, CopyCapture, CopyFull, Markup, Qr, Table, Paddle, Ocr, SaveImage,
    Comma, Wrap, Trim, Detach, More, Tutorial, Help, Updates, ResetAppearance,
    CopyNote, ClearRecent, Favorites, Shortcuts, Mold, Translate, MinerU, Uninstall, FileSearch, Logo, Avatar, Trick,
    LinkDownload
}

[Flags]
internal enum KeyScope { Workspace = 1, Quick = 2, History = 4, Both = Workspace | Quick, Global = 7, Confirm = 15 }

internal static class Features
{
    // Keep saved enum values, bindings and placements readable for paused tools.
    internal static bool MoldAvailable => false;
    internal static bool MinerUAvailable => false;
#if LEFTY_LITE
    internal static bool TranslationAvailable => false;
#else
    internal static bool TranslationAvailable => true;
#endif
    internal static bool Available(Feature f) => f switch
    {
        Feature.Translate => TranslationAvailable,
        Feature.Uninstall => false, // Legacy profile value only. Keep subsequent numeric IDs stable.
        Feature.Mold => MoldAvailable,
        Feature.Copy or Feature.Follow or Feature.Drag or Feature.Logo => false,
        Feature.MinerU => MinerUAvailable,
        Feature.Pick or Feature.Deliver or Feature.Help or Feature.Edit or Feature.OpenDesk or Feature.Undo or Feature.Clear
            or Feature.Window or Feature.Monitor or Feature.Delay
            or >= Feature.Board and <= Feature.ClosePins or >= Feature.Markup and <= Feature.SaveImage
            or Feature.Comma or Feature.Wrap or Feature.Trim or Feature.Detach => false,
        _ => true
    };
    internal static readonly Feature[] All = Enum.GetValues<Feature>().Where(Available).ToArray();
    // Both editions share a profile. Preserve a full-edition binding in Lite
    // without registering, displaying or dispatching the dormant command.
    internal static readonly Feature[] ProfileCommands = TranslationAvailable ? All :
        Enum.GetValues<Feature>().Where(f => f == Feature.Translate || Available(f)).ToArray();
    // Simulate is the temporary confirmation binding for StartTyping, never a second entry point.
    internal static readonly Feature[] Defaults =
    [
        Feature.FileSearch, Feature.Appearance, Feature.Pin, Feature.Translate, Feature.StartTyping, Feature.Simulate,
        Feature.Voice, Feature.Scan, Feature.Entry, Feature.Recent, Feature.Search, Feature.Favorites,
        Feature.Shortcuts
    ];
    internal static readonly Feature[] MenuOrder =
    [
        Feature.VoiceSettings, Feature.Scroll, Feature.Record, Feature.ImageTools, Feature.Save, Feature.LinkDownload, Feature.Avatar,
        Feature.Trick, Feature.Tutorial, Feature.Updates, Feature.ResetAppearance, Feature.ClearRecent
    ];
    internal static bool DefaultHeader(Feature f) => f is Feature.FileSearch or Feature.Appearance
        or Feature.Pin or Feature.Translate or Feature.StartTyping;
    internal static bool Placeable(Feature f) => CanPin(f) && !IsCapture(f)
        && f is not (Feature.More or Feature.Desk or Feature.CopyNote or Feature.Simulate);

    internal static KeyScope Context(Feature f) => f switch
    {
        Feature.Entry or Feature.Recent or Feature.Desk or Feature.Scan or Feature.Pick or
        Feature.Window or Feature.Monitor or Feature.Delay or Feature.Scroll or Feature.Record or
        Feature.Board or Feature.PinImage or Feature.PinText or Feature.Trick or Feature.LinkDownload => KeyScope.Global,
        Feature.Simulate => KeyScope.Confirm,
        Feature.Voice or Feature.Save or Feature.Appearance or Feature.Pin or
        Feature.Search or Feature.StartTyping or Feature.VoiceSettings or
        Feature.ImageTools or Feature.More or Feature.Tutorial or Feature.Updates or Feature.ResetAppearance or
        Feature.Favorites or Feature.Shortcuts or Feature.Translate or Feature.FileSearch => KeyScope.Both,
        Feature.OpenDesk => KeyScope.Quick,
        Feature.CopyNote or Feature.ClearRecent => KeyScope.History,
        _ => KeyScope.Workspace
    };

    internal static Feature Capture(CaptureMode mode) => mode switch
    {
        CaptureMode.Scroll => Feature.Scroll,
        CaptureMode.Record => Feature.Record, _ => Feature.Scan
    };

    internal static bool CanPin(Feature f) => Available(f) && Enum.IsDefined(f);
    internal static bool IsCapture(Feature f) => f is >= Feature.PinCapture and <= Feature.SaveImage;
    internal static bool OnBar(Feature f) => Available(f) && Context(f) is not (KeyScope.Quick or KeyScope.History or KeyScope.Confirm)
        && !IsCapture(f) && f is not (Feature.Deliver or Feature.Detach or Feature.Desk or Feature.More);

    internal static string Scope(Feature f, bool english)
    {
        if (IsCapture(f)) return english ? "Capture results" : "截图结果中";
        if (f == Feature.Deliver) return english ? "Draft with verified target" : "草稿框内，需已选落点";
        return Context(f) switch
        {
            KeyScope.Global => english ? "Global" : "全局",
            KeyScope.Quick => english ? "Quick note" : "快写中",
            KeyScope.History => english ? "Recent notes" : "最近记录中",
            KeyScope.Confirm => english ? "Only while awaiting confirmation" : "仅在等待确认时",
            KeyScope.Both => english ? "Quick note and workspace" : "快写与工作台",
            _ => english ? "Workspace" : "工作台"
        };
    }

    [ThreadStatic] internal static KeyMap? ActiveLabels;

    internal static string Name(Feature f, bool english) =>
        ActiveLabels?.Label(f, english) ?? DefaultName(f, english);

    internal static string DefaultName(Feature f, bool english)
    {
        var (zh, en) = f switch
        {
            Feature.Entry => ("说写就写", "Jot It Down"),
            Feature.Recent => ("最近", "Memory Lane"),
            Feature.Desk => ("闪现", "Peekaboo"),
            Feature.Scan => ("截个der", "Snap It"),
            Feature.Simulate => ("真敲了啊", "Go for It"),
            Feature.Save => ("保存", "Save"),
            Feature.Voice => ("听我说", "Talk to Type"),
            Feature.Appearance => ("皮肤", "Make It Mine"),
            Feature.Pin => ("钉住", "Pin It"),
            Feature.Search => ("搜它", "Look It Up"),
            Feature.StartTyping => ("不让粘贴？", "Type for Me"),
            Feature.VoiceSettings => ("语音设置", "Voice Settings"),
            Feature.ImageTools => ("拍点啥", "Screen Grabs"),
            Feature.Scroll => ("一截到底", "The Long Shot"),
            Feature.Record => ("开录", "Roll Camera"),
            Feature.PinCapture => ("贴这儿", "Stick It Here"),
            Feature.CopyCapture => ("抄张图", "Copy Pic"),
            Feature.CopyFull => ("全抄走", "Grab All Text"),
            Feature.More => ("还有呢", "More Goodies"),
            Feature.Tutorial => ("动画教程", "Animated Tour"),
            Feature.Updates => ("有新活吗", "What’s New?"),
            Feature.ResetAppearance => ("打回原形", "Back to Basics"),
            Feature.CopyNote => ("复制所选", "Copy Selected"),
            Feature.ClearRecent => ("清空最近", "Clear Recent"),
            Feature.Favorites => ("好喜欢", "My Faves"),
            Feature.Shortcuts => ("一键搞定", "Hotkeys"),
            Feature.Translate => ("啥意思", "What’s That Mean?"),
            Feature.FileSearch => ("找个东西", "Where’s My File?"),
            Feature.Avatar => ("Lefty", "Lefty"),
            Feature.Trick => ("来个活", "Shuffle Lefty"),
            Feature.LinkDownload => ("链接下载", "Download from Link"),
            _ => (Description(f, false), Description(f, true))
        };
        return english ? en : zh;
    }

    // Stable descriptions double as search aliases and the accessible explanation.
    internal static string Description(Feature f, bool english)
    {
        var (zh, en) = f switch
        {
            Feature.Entry => ("快写", "Quick note"),
            Feature.Logo => ("Léfty", "Léfty"),
            Feature.Avatar => ("左撇子像素小人", "Left-handed pixel pal"),
            Feature.Trick => ("随机换装并播放动作", "Shuffle outfit and action"),
            Feature.LinkDownload => ("通过链接下载视频、音频或字幕", "Download video, audio or subtitles from a link"),
            Feature.Recent => ("最近记录", "Recent notes"),
            Feature.Desk => ("显示或收起工作台", "Toggle workspace"),
            Feature.Scan => ("截图", "Capture"),
            Feature.Pick => ("选择落点", "Pick target"),
            Feature.Simulate => ("确认模拟输入", "Confirm typing"),
            Feature.Save => ("保存并复制", "Save and copy"),
            Feature.Voice => ("开始或结束听写", "Start or stop dictation"),
            Feature.Edit => ("回改", "Revise"),
            Feature.OpenDesk => ("从快写打开工作台", "Open workspace"),
            Feature.Appearance => ("语言与主题", "Language and theme"),
            Feature.Deliver => ("确认写入", "Insert draft"),
            Feature.Copy => ("复制草稿", "Copy draft"),
            Feature.Pin => ("置顶", "Always on top"),
            Feature.Follow => ("双光标", "Dual cursor"),
            Feature.Drag => ("拖出文字", "Drag text"),
            Feature.Search => ("搜索", "Search the web"),
            Feature.Undo => ("撤销修改", "Undo draft edit"),
            Feature.Clear => ("清空草稿", "Clear draft"),
            Feature.StartTyping => ("模拟手动输入", "Simulate typing"),
            Feature.VoiceSettings => ("语音输入设置", "Voice settings"),
            Feature.ImageTools => ("截图与录屏", "Capture and record"),
            Feature.Window => ("窗口截图", "Capture window"),
            Feature.Monitor => ("整屏截图", "Capture monitor"),
            Feature.Delay => ("延时 3 秒", "3-second delay"),
            Feature.Scroll => ("滚动长截图", "Scrolling capture"),
            Feature.Record => ("区域录屏和动图", "Record video or animation"),
            Feature.Board => ("全屏画板", "Full-screen board"),
            Feature.OpenImage => ("打开图片…", "Open image…"),
            Feature.ClipboardImage => ("编辑剪贴板图片", "Edit clipboard image"),
            Feature.PinImage => ("置顶剪贴板图片", "Pin clipboard image"),
            Feature.PinText => ("置顶剪贴板文字", "Pin clipboard text"),
            Feature.HidePins => ("隐藏全部贴图", "Hide pins"),
            Feature.ShowPins => ("显示全部贴图", "Show pins"),
            Feature.ClosePins => ("关闭全部贴图", "Close all pins"),
            Feature.PinCapture => ("置顶截图", "Pin capture"),
            Feature.CopyCapture => ("复制截图", "Copy capture"),
            Feature.CopyFull => ("复制识别全文", "Copy recognized text"),
            Feature.Markup => ("标注截图", "Annotate capture"),
            Feature.Qr => ("识别二维码", "Read QR code"),
            Feature.Table => ("表格转 Markdown", "Table to Markdown"),
            Feature.Paddle => ("增强识别 · PaddleOCR", "Enhanced text · PaddleOCR"),
            Feature.Ocr => ("系统文字识别", "System OCR"),
            Feature.SaveImage => ("保存 PNG…", "Save PNG…"),
            Feature.Comma => ("补逗号", "Add commas"),
            Feature.Wrap => ("加括号", "Add brackets"),
            Feature.Trim => ("撤去末段", "Remove last segment"),
            Feature.Detach => ("解除落点", "Unbind target"),
            Feature.More => ("更多", "More"),
            Feature.Tutorial => ("新手教程", "Getting started"),
            Feature.Help => ("使用指南", "Help"),
            Feature.Updates => ("检查更新…", "Check for updates…"),
            Feature.ResetAppearance => ("恢复默认外观", "Restore default appearance"),
            Feature.CopyNote => ("复制所选记录", "Copy selected note"),
            Feature.ClearRecent => ("清空最近记录", "Clear recent notes"),
            Feature.Favorites => ("功能", "Features"),
            Feature.Shortcuts => ("快捷键", "Shortcuts"),
            Feature.Mold => ("捏一捏", "Mold"),
            Feature.Translate => ("中英互译", "Translate"),
            Feature.FileSearch => ("查找文件", "Find files"),
            Feature.MinerU => ("MinerU 云端文档解析", "MinerU cloud document parsing"),
            _ => throw new ArgumentOutOfRangeException(nameof(f))
        };
        return english ? en : zh;
    }
}
