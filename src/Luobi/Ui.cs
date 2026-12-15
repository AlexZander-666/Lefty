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
        ("Text.App", "纸波纹", "Zephyr"),
        ("Text.Studio", "纸波纹 · 外观", "Zephyr · Appearance"),
        ("Text.Appearance", "外观", "Appearance"),
        ("Text.Customize", "外观与形状", "Appearance"),
        ("Text.Free", "免费版", "Free"),
        ("Text.Preview", "Pro 预览", "Pro preview"),
        ("Text.NoCharge", "本机预览，无需付费", "Local preview, no payment"),
        ("Text.Defaults", "恢复默认", "Reset"),
        ("Text.Apply", "应用", "Apply"),
        ("Text.Cancel", "取消", "Cancel"),
        ("Text.Stop", "停止", "Stop"),
        ("Text.Light", "明亮", "Light"),
        ("Text.Dark", "暗黑", "Dark"),
        ("Text.Ivory", "米白", "Ivory"),
        ("Text.Accent", "强调色", "Accent"),
        ("Text.Hex", "强调色 HEX", "Accent hex code"),
        ("Text.HexHint", "六位十六进制颜色，例如 #45807A", "Six hex digits, e.g. #45807A"),
        ("Text.Round", "圆角矩形", "Rounded rectangle"),
        ("Text.Oval", "椭圆", "Oval"),
        ("Text.Bubble", "对话框", "Speech bubble"),
        ("Text.Import", "导入素描", "Import sketch"),
        ("Text.ImageTypes", "PNG、JPG 或 BMP", "PNG, JPEG or BMP"),
        ("Text.Draw", "按住鼠标左键绘制轮廓", "Drag to draw a shape"),
        ("Text.UndoShape", "撤销更改", "Undo changes"),
        ("Text.UndoShapeHint", "撤销更改 · Ctrl+Z", "Undo changes · Ctrl+Z"),
        ("Text.Draft", "草稿", "Draft"),
        ("Text.Hint", "写下此刻的想法…", "Write a thought…"),
        ("Text.Hide", "收起", "Hide"),
        ("Text.HideHint", "收起到托盘  Esc", "Hide to tray  Esc"),
        ("Text.More", "更多", "More"),
        ("Text.MoreHint", "更多工具与外观", "More tools and appearance"),
        ("Text.Close", "关闭工具", "Close tools"),
        ("Text.Input", "输入方式", "Input methods"),
        ("Text.Pinyin", "拼音", "Pinyin"),
        ("Text.PinyinHint", "离线拼音  Ctrl+Shift+1", "Offline Pinyin  Ctrl+Shift+1"),
        ("Text.Ink", "手写", "Ink"),
        ("Text.InkHint", "本机手写  Ctrl+Shift+2", "Handwriting  Ctrl+Shift+2"),
        ("Text.Symbols", "符号", "Symbols"),
        ("Text.SymbolsHint", "符号与表情  Ctrl+Shift+3", "Symbols and emoji  Ctrl+Shift+3"),
        ("Text.Punctuation", "标点", "Punctuation"),
        ("Text.Math", "数学", "Math"),
        ("Text.Arrows", "箭头", "Arrows"),
        ("Text.Emoji", "表情", "Emoji"),
        ("Text.CustomizeHint", "自定义轮廓与颜色  Ctrl+,", "Language, theme and shape  Ctrl+,"),
        ("Text.Simulate", "模拟键盘输入 · Pro", "Simulate typing · Pro"),
        ("Text.SimulateHint", "在允许模拟输入的文本框逐字输入单行草稿", "Type one line into a field that permits automation"),
        ("Text.Pinned", "已置顶", "Pinned"),
        ("Text.PinHint", "置顶时可边浏览边写", "Keep Zephyr above other windows"),
        ("Text.Follow", "双光标", "Dual cursor"),
        ("Text.FollowHint", "点击参考窗口后尝试让键盘回到草稿", "Return keyboard focus to your draft after browsing"),
        ("Text.Drag", "拖出文字", "Drag text"),
        ("Text.DragHint", "按住，把草稿拖进网页或文档", "Drag your draft into a document or webpage"),
        ("Text.Search", "搜索", "Search"),
        ("Text.SearchHint", "用默认浏览器在必应搜索草稿或选中文字", "Search Bing for the selection or draft"),
        ("Text.Undo", "撤销", "Undo"),
        ("Text.UndoHint", "撤销  Ctrl+Z", "Undo  Ctrl+Z"),
        ("Text.Clear", "清空", "Clear"),
        ("Text.ClearHint", "清空草稿，可撤销", "Clear the draft. You can undo this."),
        ("Text.Guide", "使用指南", "Help"),
        ("Text.Comma", "补逗号", "Comma"),
        ("Text.Wrap", "加括号", "Brackets"),
        ("Text.Trim", "撤去末段", "Trim last"),
        ("Text.Old", "原文", "Find"),
        ("Text.New", "改为", "Replace with"),
        ("Text.OldHint", "原文可留空，自动找同类表达", "Optional. Leave blank to find similar expressions."),
        ("Text.NewHint", "输入新词，下面显示预览", "Enter a replacement to preview"),
        ("Text.Explain", "左边填原文，可留空。右边填新词，例如「四点」。", "Find on the left (optional). Enter a replacement on the right."),
        ("Text.Filter", "拼音首字母或原文", "Pinyin initials or text"),
        ("Text.Unbind", "解除", "Unlink"),
        ("Text.InputsHint", "拼音、手写与符号", "Pinyin, English, handwriting and symbols"),
        ("Text.OCR", "屏幕取词", "Capture text"),
        ("Text.OCRHint", "屏幕取词  Ctrl+Alt+O", "Capture text  Ctrl+Alt+O"),
        ("Text.Edit", "回改", "Revise"),
        ("Text.EditHint", "回改  Ctrl+E", "Revise  Ctrl+E"),
        ("Text.Target", "选择落点", "Pick target"),
        ("Text.TargetHint", "选择输入框  Ctrl+Alt+V", "Choose a text field  Ctrl+Alt+V"),
        ("Text.Write", "写入", "Insert"),
        ("Text.WriteHint", "只写入文字，不发送  Ctrl+Enter", "Insert text without sending  Ctrl+Enter"),
        ("Text.Copy", "复制", "Copy"),
        ("Text.CopyHint", "复制草稿到系统剪贴板", "Copy draft to clipboard"),
        ("Text.Pad", "手写区域", "Writing area"),
        ("Text.WriteHere", "用鼠标或笔在这里写字", "Write here with your mouse or pen"),
        ("Text.Recognize", "识别", "Read"),
        ("Text.Retry", "重新识别笔迹", "Recognize again"),
        ("Text.Erase", "重写", "Clear"),
        ("Text.Back", "撤笔", "Undo"),
        ("Text.InkLang", "手写识别语言", "Handwriting language"),
        ("Text.PinyinField", "全拼或简拼", "Pinyin or initials"),
        ("Text.PinyinHelp", "用 v 输入 ü，用单引号分隔音节，回车输入原文", "Use v for ü and apostrophes between syllables. Enter inserts the spelling."),
        ("Text.PinyinExample", "nihao  或  nh", "nihao  or  nh"),
        ("Text.Next", "下一页", "Next page"),
        ("Text.NextHint", "下一页  = 或 Page Down", "Next page  = or Page Down"),
        ("Text.Previous", "上一页", "Previous page"),
        ("Text.PreviousHint", "上一页  - 或 Page Up", "Previous page  - or Page Up"),
        ("Text.Language", "界面语言", "Language"),
        ("Text.Chinese", "简体中文", "Chinese"),
        ("Text.Theme", "主题", "Theme"),
        ("Text.EnglishMode", "英文", "English"),
        ("Text.EnglishInput", "英文直输  Ctrl+Shift+4", "English typing  Ctrl+Shift+4"),
        ("Text.Space", "空格", "Space"),
        ("Text.EnglishGuide", "直接键入英文，或点下方键盘。", "Type in English or use the keyboard below."),
    };

    private static readonly Dictionary<string,string> Messages = new()
    {
        ["打开纸波纹    Ctrl+Alt+L"] = "Open Zephyr    Ctrl+Alt+L",
        ["屏幕取词    Ctrl+Alt+O"] = "Capture text    Ctrl+Alt+O",
        ["恢复默认外观"] = "Restore default appearance",
        ["退出并清除草稿"] = "Quit and discard draft",
        ["纸波纹 · Ctrl+Alt+L 续写"] = "Zephyr · Ctrl+Alt+L to resume",
        ["退出将清除内存中的草稿，确定退出吗？"] = "Quit and discard the current draft?",
        ["置顶"] = "Pin",
        ["双光标 · 开"] = "Dual cursor · On",
        ["草稿已清空，可按 Ctrl+Z 撤销。"] = "Draft cleared. Press Ctrl+Z to undo.",
        ["先写下要复制的内容。"] = "Write something to copy first.",
        ["已复制草稿。请在目标处粘贴。"] = "Copied. Paste into the target field.",
        ["剪贴板正忙，请稍后重试。"] = "Clipboard busy. Try again shortly.",
        ["请选取 1 至 1,500 个字符进行搜索。"] = "Select 1–1,500 characters to search.",
        ["已在默认浏览器请求搜索，草稿保留。"] = "Search opened in your browser. Draft kept.",
        ["无法打开默认浏览器，草稿保留。"] = "Could not open the browser. Draft kept.",
        ["请单击要写入的文本框…"] = "Click the target text field…",
        ["取消选择"] = "Cancel",
        ["已取消选择。"] = "Selection cancelled.",
        ["已解除落点。"] = "Target unlinked.",
        ["15 秒内选择，Ctrl+Alt+L 取消。"] = "Select within 15 seconds. Ctrl+Alt+L cancels.",
        ["选择已超时，草稿保留。"] = "Selection timed out. Draft kept.",
        ["请点击文本框内部，或在框内按 Ctrl+Alt+V。"] = "Click inside the field or press Ctrl+Alt+V there.",
        ["目标窗口已切换，请重新选择。"] = "Window changed. Pick a target again.",
        ["请先在其他窗口选中输入框。"] = "Focus a text field in another window first.",
        ["无法核验此输入框。"] = "Could not verify this field.",
        ["请确认落点。写入不会代按回车。"] = "Check the target. Insert will not press Enter.",
        ["请先写下内容并选择落点。"] = "Write a draft and choose a target first.",
        ["无法激活目标窗口，请重选或拖出文字。"] = "Cannot activate this window. Pick again or drag text.",
        ["无法确认写入结果，请检查目标。"] = "Insert not confirmed. Check the target.",
        ["已写入，草稿保留。再次写入需重选。"] = "Inserted. Pick a target again to repeat.",
        ["按住「拖出文字」拖到输入框后松开。"] = "Hold Drag text and release over the target.",
        ["未接收文字，草稿保留。"] = "Drop not accepted. Draft kept.",
        ["已拖出，请在目标窗口核对。"] = "Dropped. Check the target window.",
        ["拖放未完成，请尝试复制。"] = "Drop failed. Try copying.",
        ["双光标已关闭。"] = "Dual cursor off.",
        ["点击参考窗口，键盘将回到草稿。"] = "Click a reference window to return typing to the draft.",
        ["参考窗口已切换，双光标已暂停。"] = "Reference changed. Dual cursor paused.",
        ["已暂停。按 Ctrl+Alt+L 回到草稿。"] = "Paused. Press Ctrl+Alt+L to resume.",
        ["键盘在纸波纹。点击「双光标」可关闭。"] = "Typing in Zephyr. Use Dual cursor to turn it off.",
        ["模拟键盘输入仅限 Pro。可在「外观与形状」开启 Pro 预览。"] = "Simulated typing requires Pro. Enable Pro preview in Appearance.",
        ["请先写下 1 至 4096 个字符。"] = "Enter 1–4,096 characters first.",
        ["仅模拟单行文字，请先移除换行、制表符和控制字符。"] = "One line only. Remove line breaks, tabs and control characters.",
        ["草稿含有无效字符，请修改后重试。"] = "Remove invalid characters and try again.",
        ["模拟输入已停止，请核对目标内容。"] = "Typing stopped. Check the target.",
        ["无法核实目标，请选择其他应用中的普通可编辑文本框。"] = "Cannot verify the target. Choose an editable field in another app.",
        ["模拟输入结束，请核对目标内容。"] = "Typing finished. Check the target.",
        ["Ctrl+Alt+K 已被占用，未开始模拟输入。"] = "Ctrl+Alt+K unavailable. Typing did not start.",
        ["30 秒内点选允许模拟输入的文本框，按 Ctrl+Alt+K 确认。"] = "Within 30 seconds, focus a field that permits typing automation and press Ctrl+Alt+K.",
        ["正在逐字输入，按 Ctrl+Alt+L 停止。"] = "Typing… Press Ctrl+Alt+L to stop.",
        ["已取消模拟输入。"] = "Typing cancelled.",
        ["纸波纹   /   使用指南"] = "Zephyr   /   Help",
        ["Ctrl+Alt+L   唤起、续写或收起。拖动标题栏可挪开小窗。"] = "Ctrl+Alt+L   Resume or hide. Drag the title bar to move.",
        ["Ctrl+,   外观与形状。可在托盘菜单恢复默认外观，不影响草稿。"] = "Ctrl+,   Change language, theme or shape. Restore the default from the tray without losing your draft.",
        ["Ctrl+Shift+1 拼音，Ctrl+Shift+2 手写，Ctrl+Shift+3 符号，Ctrl+Shift+4 英文。按 Esc 返回草稿。"] = "Ctrl+Shift+1 Pinyin, Ctrl+Shift+2 ink, Ctrl+Shift+3 symbols, Ctrl+Shift+4 English. Esc returns to your draft.",
        ["拼音支持全拼和首字母。空格选首项、数字选词，减号与等号翻页，回车输入原拼写。"] = "Enter Pinyin or initials. Space picks the first word, numbers select, − and = change pages. Enter keeps the spelling.",
        ["双光标   打开后在一个参考窗口浏览，鼠标松开时尝试把键盘交还草稿。进入其他编辑框时自动暂停。"] = "Dual cursor   Browse one reference window and return keyboard focus to Zephyr. Editing elsewhere pauses the mode.",
        ["Ctrl+Alt+V   在目标输入框按此键选定落点。回到纸波纹核对后按 Ctrl+Enter 写入。"] = "Ctrl+Alt+V   Choose a target text field, verify it, then press Ctrl+Enter to insert.",
        ["拖出文字   按住此按钮拖进支持文字拖放的网页或文档。"] = "Drag text   Hold and drag into a webpage or document that accepts drops.",
        ["模拟键盘输入 · Pro   选择允许自动输入的普通文本框后按 Ctrl+Alt+K 确认。仅输入单行文字，切换焦点或按 Ctrl+Alt+L 停止。"] = "Simulate typing · Pro   Focus a field that permits automation and press Ctrl+Alt+K. Single line only. Change focus or press Ctrl+Alt+L to stop.",
        ["Ctrl+Alt+O   框选取词，输入缩写筛选，点选插入。"] = "Ctrl+Alt+O   Select a region, filter recognized text and click to insert.",
        ["Ctrl+E   改词或给停顿补标点。Ctrl+Z 撤销。Esc 返回或收起。"] = "Ctrl+E   Preview revisions. Ctrl+Z undoes. Esc goes back or hides the panel.",
        ["搜索会把选中文字或整份草稿交给必应。复制会替换系统剪贴板。退出请右击托盘图标。"] = "Search sends the selection or draft to Bing. Copy replaces the clipboard. Right-click the tray icon to quit.",
        ["回改   /   点预览确认修改"] = "Revise   /   Select a preview to apply",
        ["停顿约 0.8 秒可留下分句位置。"] = "Pause for about 0.8 s to mark a phrase boundary.",
        ["没有匹配的停顿或末段，草稿未变。"] = "No matching pause or phrase. Draft unchanged.",
        ["未找到可替换的词。可以在左侧填写确切原文。"] = "No matches. Enter the exact text on the left.",
        ["仅显示前 30 处，可填写更长的原文缩小范围。"] = "Showing the first 30 matches. Enter more text to narrow the results.",
        ["草稿已变，请重新预览。"] = "Draft changed. Preview again.",
        ["已回改。Ctrl+Z 可撤销。"] = "Revision applied. Ctrl+Z to undo.",
        ["已取消取词。"] = "Capture cancelled.",
        ["正在本机识别…"] = "Recognizing locally…",
        ["无法读取该区域，请重新框选。"] = "Cannot read this area. Try selecting it again.",
        ["焦点或草稿已变，本次取词已取消。"] = "Focus or draft changed. Capture cancelled.",
        ["没有识别到文字，请缩小范围。"] = "No text found. Select a smaller area.",
        ["屏幕取词   /   输入原文、英文或拼音首字母"] = "Capture   /   Filter by text or Pinyin initials",
        ["点选插入，回车取首项，Esc 取消。"] = "Click to insert. Enter picks the first result. Esc cancels.",
        ["草稿已变，请重新取词。"] = "Draft changed. Capture again.",
        ["已插入，请核对识别结果。"] = "Inserted. Check the recognized text.",
        ["插入全部识别文字"] = "Insert all recognized text",
        ["没有匹配项，试试更短的关键词。"] = "No matches. Try a shorter query.",
        ["手写语言"] = "Ink language",
        ["请在 Windows 语言选项中安装「手写」，再点「识别」。"] = "Install Handwriting in Windows language options, then click Read.",
        ["停笔后自动识别…"] = "Recognizing after you pause…",
        ["停笔后点选候选字，插入草稿。"] = "Pause, then pick a candidate to insert it.",
        ["识别失败，请检查手写语言或点「识别」重试。"] = "Check your handwriting language or click Read to retry.",
        ["没有识别到文字，请重写或切换语言。"] = "Try writing again or switch language.",
        ["词库不可用，请使用系统输入法。"] = "Dictionary unavailable. Use your system keyboard.",
        ["输入全拼或首字母，ü 用 v 代替。"] = "Type Pinyin or initials. Use v for ü.",
        ["没有候选词，按回车输入原文。"] = "No candidates. Enter keeps your spelling.",
        ["空格首选　1–6 选词　− / = 翻页"] = "Space selects first. 1–6 to pick. − / = for pages.",
        ["自动黑白"] = "Automatic",
        ["雾蓝"] = "Mist",
        ["松绿"] = "Pine",
        ["丁香"] = "Lilac",
        ["陶红"] = "Clay",
        ["在上方一笔画出外形，松开时自动闭合。也可以拖入素描图片。"] = "Draw a shape in one stroke above or drop a sketch here.",
        ["免费版可选三种外形和深浅色。切换到 Pro 预览可手绘、导入素描和自定义颜色。"] = "Free includes three shapes and themes. Pro preview adds drawing, import and custom colors.",
        ["请输入六位颜色值，例如 #45807A。"] = "Enter a six-digit hex color, e.g. #45807A.",
        ["请按住鼠标左键，画出更大的轮廓。"] = "Drag to draw a larger outline.",
        ["选择一张素描"] = "Choose a sketch",
        ["素描图片"] = "Sketches",
        ["请一次拖入一张 PNG、JPG 或 BMP 图片。"] = "Drop a single PNG, JPEG or BMP.",
        ["正在本机提取外形…"] = "Tracing the outline locally…",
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
        ["轮廓过于复杂，请减少细节。"] = "Too many details. Simplify the outline.",
        ["轮廓内空间太小，请留出一块较宽的书写区域。"] = "Leave a wider area for writing.",
        ["轮廓数据无效，请重新绘制或导入。"] = "Invalid outline. Redraw or import again.",
        ["轮廓太窄，请画出有面积的形状。"] = "Too narrow. Draw a wider shape.",
        ["没有可用的 Windows OCR 语言。请在系统语言选项中安装中文或英文的光学字符识别功能。"] = "Install Chinese or English OCR in Windows language settings.",
        ["目标、焦点或选区已变，请重新选择输入框。"] = "Target, focus or selection changed. Pick again.",
        ["请画出完整的轮廓。"] = "Draw a complete outline.",
        ["请画出有宽度和高度的轮廓。"] = "Draw a shape with width and height.",
        ["请缩小图片，最长边不超过 8192 像素，总计不超过 2400 万像素。"] = "Reduce the image to 8,192 pixels per side and 24 megapixels total.",
        ["请选择 PNG、JPG 或 BMP 图片。"] = "Choose a PNG, JPEG or BMP.",
        ["图片过大，请选择不超过 16 MB 的素描。"] = "Choose a sketch up to 16 MB.",
        ["未识别到清晰的外形。请用纯色背景、闭合线条或透明底剪影。"] = "Use a closed outline on plain paper or a silhouette on transparency.",
        ["无法安全写入这个控件，请换一个输入框或手动复制。"] = "Unsupported target. Choose another field or copy.",
        ["无法读取 PNG 图像，请重新框选。"] = "Unreadable image. Capture again.",
        ["无法读取素描。请检查图片后重试，支持 PNG、JPG 和 BMP。"] = "Unreadable sketch. Try a different PNG, JPEG or BMP.",
        ["无法确认写入结果，请先检查目标，避免重复输入。"] = "Check the target before repeating. Insert not confirmed.",
        ["写入后将超过输入框或安全核验的长度限制。"] = "Result exceeds the field or verification limit.",
        ["PNG 图像损坏或无法解码，请重新框选。"] = "Invalid image. Capture again.",
        ["Windows OCR 识别失败，请检查系统语言功能或重新框选。"] = "Check your Windows OCR language or capture again.",
        ["配色或轮廓无效，请重新选择。"] = "Choose a valid color and shape.",
        ["轮廓超出范围，请重新绘制。"] = "Outline outside the canvas. Draw it again.",
        ["这个轮廓留给草稿的空间太小，请画得更宽一些或减少凹陷。"] = "Not enough space to write. Draw a wider outline with fewer indentations.",
        ["选区过大，请一次选择较少的内容。"] = "Capture a smaller area.",
        ["纸波纹 · 框选文字"] = "Zephyr · Capture text",
        ["拖动框选文字     ·     Esc 或右键取消"] = "Drag to select text     ·     Esc or right-click to cancel",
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
            // A popup has its own focus scope. Route commands to the original
            // editor so WPF handles selection, undo state and clipboard access.
            void Add(RoutedUICommand command, string zh, string en, string gesture) =>
                Items.Add(new MenuItem
                {
                    Header = english ? en : zh,
                    CommandTarget = field,
                    Command = command,
                    InputGestureText = gesture
                });

            Add(ApplicationCommands.Undo, "撤销", "Undo", "Ctrl+Z");
            Add(ApplicationCommands.Redo, "重做", "Redo", "Ctrl+Y");
            Items.Add(new Separator());
            Add(ApplicationCommands.Cut, "剪切", "Cut", "Ctrl+X");
            Add(ApplicationCommands.Copy, "复制", "Copy", "Ctrl+C");
            Add(ApplicationCommands.Paste, "粘贴", "Paste", "Ctrl+V");
            Items.Add(new Separator());
            Add(ApplicationCommands.SelectAll, "全选", "Select All", "Ctrl+A");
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
