using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

// Only application labels and messages are translated. Drafts, OCR results and
// candidate text never enter either lookup table.
internal static class Ui
{
    private static readonly (string Key, string Chinese, string English)[] Labels =
    {
        ("Text.App", "左助", "Lefty"),
        ("Text.Studio", "左助 · 语言与主题", "Lefty · Language and theme"),
        ("Text.Appearance", "语言与主题", "Language and theme"),
        ("Text.Customize", "语言与主题", "Language and theme"),
        ("Text.Defaults", "恢复默认", "Reset"),
        ("Text.Apply", "应用", "Apply"),
        ("Text.Cancel", "取消", "Cancel"),
        ("Text.Stop", "停止", "Stop"),
        ("Text.Light", "明亮", "Light"),
        ("Text.Dark", "暗黑", "Dark"),
        ("Text.Ivory", "浅灰", "Gray"),
        ("Text.UndoShape", "撤销更改", "Undo changes"),
        ("Text.Draft", "草稿", "Draft"),
        ("Text.Hint", "写下此刻的想法…", "Write a thought…"),
        ("Text.Hide", "收起", "Hide"),
        ("Text.HideHint", "收起到托盘", "Hide to tray"),
        ("Text.More", "更多", "More"),
        ("Text.Tip", "赏你了", "Tip"),
        ("Text.Alipay", "支付宝", "Alipay"),
        ("Text.WeChat", "微信支付", "WeChat Pay"),
        ("Text.Dismiss", "关闭", "Close"),
        ("Text.MoreHint", "更多", "More"),
        ("Text.Close", "关闭工具", "Close tools"),
        ("Text.Simulate", "模拟手动输入", "Simulate typing"),
        ("Text.SimulateHint", "在允许模拟输入的文本框逐字输入，原生多行框可保留换行", "Type into a permitted field. Native multiline controls keep line breaks."),
        ("Text.Pinned", "已置顶", "Pinned"),
        ("Text.Search", "搜索", "Search"),
        ("Text.SearchHint", "用默认浏览器在必应搜索选中文字，未选中时搜索整份草稿", "Search Bing in your browser for the selection or, if none, the entire draft"),
        ("Text.Undo", "撤销", "Undo"),
        ("Text.Clear", "清空", "Clear"),
        ("Text.ClearHint", "清空草稿，可撤销", "Clear the draft. You can undo this."),
        ("Text.Guide", "使用指南", "Help"),
        ("Text.Updates", "检查更新…", "Check for updates…"),
        ("Text.Tour", "新手教程", "Getting Started"),
        ("Text.Comma", "补逗号", "Comma"),
        ("Text.Wrap", "加括号", "Brackets"),
        ("Text.Trim", "撤去末段", "Trim last"),
        ("Text.Old", "原文", "Find"),
        ("Text.New", "改为", "Replace with"),
        ("Text.OldHint", "原文可留空，自动找同类表达", "Optional. Leave blank to find similar expressions."),
        ("Text.NewHint", "输入新词，下面显示预览", "Enter a replacement to preview"),
        ("Text.Filter", "拼音首字母或原文", "Pinyin initials or text"),
        ("Text.Unbind", "解除", "Unlink"),
        ("Text.Scan", "截图", "Capture"),
        ("Text.OCR", "屏幕取词", "Capture text"),
        ("Text.PinCapture", "置顶贴图", "Pin image"),
        ("Text.CopyCapture", "复制截图", "Copy image"),
        ("Text.CopyFull", "复制全文", "Copy all text"),
        ("Text.ImageTools", "截图与录屏", "Capture & record"),
        ("Text.Markup", "标注", "Annotate"),
        ("Text.SavePNG", "保存 PNG…", "Save PNG…"),
        ("Text.PictureMore", "工具 ▾", "Tools ▾"),
        ("Text.Edit", "回改", "Revise"),
        ("Text.Target", "选择落点", "Pick target"),
        ("Text.TargetHint", "选择输入框", "Choose a text field"),
        ("Text.Write", "写入", "Insert"),
        ("Text.WriteHint", "只写入文字，不发送", "Insert text without sending"),
        ("Text.Language", "界面语言", "Language"),
        ("Text.Chinese", "简体中文", "Chinese"),
        ("Text.Theme", "主题", "Theme"),
    };

    private static readonly Dictionary<string,string> Messages = new()
    {
        ["恢复默认外观"] = "Restore default appearance",
        ["退出并清除草稿"] = "Quit and discard draft",
        ["退出将清除内存中的草稿，确定退出吗？"] = "Quit and discard the current draft?",
        ["置顶"] = "Pin",
        ["先写下要复制的内容。"] = "Write something to copy first.",
        ["剪贴板正忙，请稍后重试。"] = "Clipboard busy. Try again shortly.",
        ["请选取 1 至 1,500 个字符进行搜索。"] = "Select 1–1,500 characters to search.",
        ["无法打开默认浏览器。"] = "Could not open the browser.",
        ["请单击要写入的文本框…"] = "Click the target text field…",
        ["取消选择"] = "Cancel",
        ["已取消选择。"] = "Selection cancelled.",
        ["选择超时。"] = "Selection timed out.",
        ["请点击文本框内部。"] = "Click inside the text field.",
        ["目标窗口已切换，请重新选择。"] = "Window changed. Pick a target again.",
        ["请先在其他窗口选中输入框。"] = "Focus a text field in another window first.",
        ["无法核验此输入框。"] = "Could not verify this field.",
        ["请先写下内容并选择落点。"] = "Write a draft and choose a target first.",
        ["无法激活目标窗口，请重新选择。"] = "Cannot activate this window. Pick a target again.",
        ["无法确认写入结果，请检查目标。"] = "Insert not confirmed. Check the target.",
        ["请先写下 1 至 4096 个字符。"] = "Enter 1–4,096 characters first.",
        ["请先移除制表符和其他控制字符，换行可以保留。"] = "Remove tabs and other control characters. Line breaks are allowed.",
        ["无法确认目标支持多行，请选择 Windows 多行文本框。"] = "Choose a supported Windows multiline text field to keep line breaks.",
        ["草稿含有无效字符，请修改后重试。"] = "Remove invalid characters and try again.",
        ["模拟输入已停止，请核对目标内容。"] = "Typing stopped. Check the target.",
        ["无法核实目标，请选择其他应用中的普通可编辑文本框。"] = "Cannot verify the target. Choose an editable field in another app.",
        ["{simulate} 已被占用，未开始模拟输入。"] = "{simulate} unavailable. Typing did not start.",
        ["已取消模拟输入。"] = "Typing cancelled.",
        ["左助   /   使用指南"] = "Lefty   /   Help",
        ["{desk}   显示或收起工作台。左击托盘图标可回到工作台。拖动标题栏可移动窗口。"] = "{desk}   Show or hide the workspace. Click the tray icon to return to it. Drag the title bar to move.",
        ["在「好喜欢」中标星或排列工具。「一键搞定」中每个功能只能设置一个快捷键，也可以清空。"] = "Star or reorder tools in My Faves. In Hotkeys, assign or clear one shortcut per action.",
        ["已移除未选功能。打开托盘菜单中的「好喜欢」，重新标星并应用即可恢复。使用时如缺组件会提示下载。"] = "Star the tools you want in My Faves and click Apply. Lefty will offer to download missing components when you use a tool.",
        ["{appearance}   语言与主题。可在托盘菜单恢复默认外观，不影响草稿。"] = "{appearance}   Language and theme. Restore defaults from the tray without losing your draft.",
        ["{appearance}   更改界面语言或主题。"] = "{appearance}   Change the language or theme.",
        ["模拟手动输入   选择允许自动输入的文本框后按 {simulate} 确认。原生多行框可保留换行，切换焦点可停止。"] = "Simulate typing   Focus a permitted field and press {simulate}. Native multiline fields keep line breaks. Change focus to stop.",
        ["模拟手动输入   请先在「一键搞定」中设置「真敲了啊」。"] = "Simulate typing   Set a Confirm typing key in Hotkeys first.",
        ["{scan}   按 O 取词，输入缩写筛选，点选插入。"] = "{scan}   Press O to read text. Filter the results and click to insert.",
        ["框选后可置顶贴图、复制原图或识别全文。拖动贴图移动，滚轮缩放，Esc 关闭。"] = "Pin a capture, copy the image or copy all recognized text. Drag the pin to move it, scroll to zoom and press Esc to close.",
        ["双击贴图可缩略或还原。Ctrl+C 复制原图，Ctrl+Shift+C 复制成功后关闭。"] = "Double-click the image to toggle thumbnail view. Ctrl+C copies the original. Ctrl+Shift+C closes the pin after a successful copy.",
        ["搜索会把选中文字或整份草稿交给必应。"] = "Search sends the selection or draft to Bing.",
        ["右击左上角标志可恢复托盘图标或退出。"] = "Right-click the top-left logo to restore the tray icon or quit.",
        ["没有匹配的停顿或末段，草稿未变。"] = "No matching pause or phrase. Draft unchanged.",
        ["未找到可替换的词。可以在左侧填写确切原文。"] = "No matches. Enter the exact text on the left.",
        ["仅显示前 30 处，可填写更长的原文缩小范围。"] = "Showing the first 30 matches. Enter more text to narrow the results.",
        ["草稿已变，请重新预览。"] = "Draft changed. Preview again.",
        ["已取消取词。"] = "Capture cancelled.",
        ["未发现二维码，原识别结果已保留。"] = "No QR code found. Existing text is unchanged.",
        ["未能处理图片，请检查尺寸、文件或剪贴板。"] = "Check image dimensions, file access or the clipboard.",
        ["图片已保存。"] = "Image saved.",
        ["未找到对齐的表格，请只框选表格区域。"] = "No aligned grid found. Select only the table.",
        ["正在本机处理图片…"] = "Processing image on this device…",
        ["增强识别未返回文字，原结果已保留。"] = "Enhanced OCR returned no text. Existing text is unchanged.",
        ["未安装增强识别组件，仍可使用系统识别。"] = "Enhanced OCR is not installed. System OCR is still available.",
        ["正在本机识别…"] = "Recognizing locally…",
        ["无法读取该区域，请重新框选。"] = "Cannot read this area. Try selecting it again.",
        ["焦点或草稿已变，本次取词已取消。"] = "Focus or draft changed. Capture cancelled.",
        ["没有识别到文字。"] = "No text detected.",
        ["截图"] = "Capture",
        ["已复制截图"] = "Image copied",
        ["拖动移动，滚轮缩放，双击图片切换缩略图"] = "Drag to move, scroll to zoom, double-click the image to toggle thumbnail view",
        ["还原"] = "Restore",
        ["还原贴图"] = "Restore pin",
        ["剪贴板忙"] = "Clipboard busy",
        ["关闭贴图"] = "Close pin",
        ["放大"] = "Zoom in",
        ["缩小"] = "Zoom out",
        ["原始大小"] = "Actual size",
        ["无法置顶贴图，请重试。"] = "Could not pin the capture. Try again.",
        ["最多保留 5 张贴图，请先关闭一张。"] = "You can pin up to 5 images. Close one first.",
        ["草稿已变，请重新取词。"] = "Draft changed. Capture again.",
        ["插入全部识别文字"] = "Insert all recognized text",
        ["没有匹配项，试试更短的关键词。"] = "No matches. Try a shorter query.",
        ["外观已应用，但无法保存。请检查本地应用数据目录。"] = "Applied but could not save. Check the local app data folder.",
        ["不能向密码框写入。"] = "Password fields are blocked.",
        ["不支持限制数字或强制转换大小写的输入框。"] = "Numeric and case-converting fields are unsupported.",
        ["草稿为空、过长或含有不支持的字符。"] = "Draft empty, too long or contains unsupported characters.",
        ["窗口比例无效。"] = "Invalid aspect ratio.",
        ["窗口尺寸无效。"] = "Invalid window size.",
        ["此类输入框仅支持单行文本，请手动复制。"] = "This field accepts one line only. Try copying.",
        ["此类输入框仅支持空白时写入，已有内容将保留。"] = "Choose an empty field. Existing content was preserved.",
        ["单行输入框不能接收换行，请选择多行输入框。"] = "Choose a multiline field for line breaks.",
        ["该输入框为只读。"] = "This field is read-only.",
        ["该输入框只读或不支持写入。"] = "Read-only or unsupported field.",
        ["没有可用的 Windows OCR 语言。请在系统语言选项中安装中文或英文的光学字符识别功能。"] = "Install Chinese or English OCR in Windows language settings.",
        ["目标、焦点或选区已变，请重新选择输入框。"] = "Target, focus or selection changed. Pick again.",
        ["请缩小图片，最长边不超过 8192 像素，总计不超过 2400 万像素。"] = "Reduce the image to 8,192 pixels per side and 24 megapixels total.",
        ["请选择 PNG、JPG 或 BMP 图片。"] = "Choose a PNG, JPEG or BMP.",
        ["无法安全写入这个控件，请换一个输入框或手动复制。"] = "Unsupported target. Choose another field or copy.",
        ["未检测到可编辑文本框，请点入文字输入区域。"] = "No editable text field found. Click inside the input area.",
        ["此应用未提供可核验的文本写入接口。"] = "This app does not expose a verifiable text input interface.",
        ["无法核实该输入框是否为密码框，已停止写入。"] = "Could not verify password protection. Nothing was inserted.",
        ["无法读取 PNG 图像，请重新框选。"] = "Unreadable image. Capture again.",
        ["无法确认写入结果，请先检查目标，避免重复输入。"] = "Check the target before repeating. Insert not confirmed.",
        ["写入后将超过输入框或安全核验的长度限制。"] = "Result exceeds the field or verification limit.",
        ["PNG 图像损坏或无法解码，请重新框选。"] = "Invalid image. Capture again.",
        ["Windows OCR 识别失败，请检查系统语言功能或重新框选。"] = "Check your Windows OCR language or capture again.",
        ["配色或轮廓无效，请重新选择。"] = "Invalid appearance settings.",
        ["选区过大，请一次选择较少的内容。"] = "Capture a smaller area.",
        ["左助 · 框选区域"] = "Lefty · Capture region",
    };

    static Ui()
    {
        foreach (var label in Labels) Messages[label.Chinese] = label.English;
    }

    internal static void Apply(Window window, bool english)
    {
        if (window.Resources["English"] is bool current && current == english) return;
        window.Resources["English"] = english;
        window.Language = System.Windows.Markup.XmlLanguage.GetLanguage(english ? "en-US" : "zh-CN");
        window.FontFamily = new System.Windows.Media.FontFamily(english ? "Segoe UI" : "Microsoft YaHei UI");
        foreach (var label in Labels)
            window.Resources[label.Key] = english ? label.English : label.Chinese;
        window.Resources["Text.Studio"] = (english ? "Lefty · " : "左助 · ") + Features.Name(Feature.Appearance, english);
        window.Resources["Text.Customize"] = window.Resources["Text.Appearance"] = Features.Name(Feature.Appearance, english);
        window.Resources["Text.Simulate"] = Features.Name(Feature.StartTyping, english);
        window.Resources["Text.More"] = Features.Name(Feature.More, english);
        window.Resources["Text.Scan"] = Features.Name(Feature.Scan, english);
        window.Resources["Text.Search"] = Features.Name(Feature.Search, english);
        window.Resources["Text.Tour"] = Features.Name(Feature.Tutorial, english);
        window.Resources["Text.ImageTools"] = Features.Name(Feature.ImageTools, english);
        ApplyEditingMenus(window, english);
    }

    // Include collapsed drawers and nested controls before their first layout.
    // Preserve explicit menus, including Quick's intentional ContextMenu="{x:Null}".
    private static void ApplyEditingMenus(DependencyObject root, bool english)
    {
        if (root is TextBox field)
        {
            var source = DependencyPropertyHelper.GetValueSource(field, FrameworkElement.ContextMenuProperty);
            if (source.BaseValueSource == BaseValueSource.Default || field.ContextMenu is EditingMenu)
                field.ContextMenu = new EditingMenu(field, english);
            return;
        }
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject element) ApplyEditingMenus(element, english);
    }

    private sealed class EditingMenu : ContextMenu
    {
        internal EditingMenu(TextBox field, bool english)
        {
            CaptureEditor.StyleMenu(this, Appearance.Default);
            // The same editor can switch themes while its popup is closed.
            // Resolve the current brushes when the popup is actually used.
            Opened += (_, _) =>
            {
                foreach (string name in new[] { "Paper", "Ink", "Secondary", "Edge", "Hover" })
                    if (field.TryFindResource(name) is System.Windows.Media.Brush brush) Resources[name] = brush;
            };
            // A popup has its own focus scope. Route commands to the original
            // editor so WPF handles selection, undo state and clipboard access.
            void Add(RoutedUICommand command, string zh, string en) =>
                Items.Add(new MenuItem
                {
                    Header = english ? en : zh,
                    CommandTarget = field,
                    Command = command,
                    // WPF supplies the command's default gesture if this is empty.
                    InputGestureText = " "
                });

            Add(ApplicationCommands.Undo, "撤销", "Undo");
            Add(ApplicationCommands.Redo, "重做", "Redo");
            Items.Add(new Separator());
            Add(ApplicationCommands.Cut, "剪切", "Cut");
            Add(ApplicationCommands.Copy, "复制", "Copy");
            Add(ApplicationCommands.Paste, "粘贴", "Paste");
            Items.Add(new Separator());
            Add(ApplicationCommands.SelectAll, "全选", "Select All");
        }
    }

    internal static string Translate(string message, bool english)
    {
        if (!english) return message;
        if (message.StartsWith("框选尺寸过大。", System.StringComparison.Ordinal))
            return "The selection is too large. Select a smaller area.";
        return Messages.TryGetValue(message, out var text) ? text : message;
    }

    internal static string T(this FrameworkElement owner, string message) =>
        Translate(message, owner.TryFindResource("English") is true);
}
