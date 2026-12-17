import AppKit
import Carbon.HIToolbox

struct KeyChord: Codable, Hashable {
    static let names = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ".map(String.init) + (1...20).map { "F\($0)" }
    private static let codes = [
        kVK_ANSI_0, kVK_ANSI_1, kVK_ANSI_2, kVK_ANSI_3, kVK_ANSI_4, kVK_ANSI_5, kVK_ANSI_6, kVK_ANSI_7, kVK_ANSI_8, kVK_ANSI_9,
        kVK_ANSI_A, kVK_ANSI_B, kVK_ANSI_C, kVK_ANSI_D, kVK_ANSI_E, kVK_ANSI_F, kVK_ANSI_G, kVK_ANSI_H,
        kVK_ANSI_I, kVK_ANSI_J, kVK_ANSI_K, kVK_ANSI_L, kVK_ANSI_M, kVK_ANSI_N, kVK_ANSI_O, kVK_ANSI_P,
        kVK_ANSI_Q, kVK_ANSI_R, kVK_ANSI_S, kVK_ANSI_T, kVK_ANSI_U, kVK_ANSI_V, kVK_ANSI_W, kVK_ANSI_X, kVK_ANSI_Y, kVK_ANSI_Z,
        kVK_F1, kVK_F2, kVK_F3, kVK_F4, kVK_F5, kVK_F6, kVK_F7, kVK_F8, kVK_F9, kVK_F10,
        kVK_F11, kVK_F12, kVK_F13, kVK_F14, kVK_F15, kVK_F16, kVK_F17, kVK_F18, kVK_F19, kVK_F20
    ]
    static let modifiers = [UInt32(controlKey), UInt32(optionKey), UInt32(cmdKey), UInt32(shiftKey)]
    let name: String
    let mask: UInt32

    init(_ name: String, _ mask: UInt32 = UInt32(controlKey)) {
        self.name = name
        self.mask = mask
    }

    var valid: Bool {
        let allowed = Self.modifiers.reduce(0, |)
        return Self.names.contains(name) && mask & ~allowed == 0 && mask & ~UInt32(shiftKey) != 0
    }
    var code: UInt32 { UInt32(Self.codes[Self.names.firstIndex(of: name) ?? 0]) }
    static func name(for code: UInt16) -> String? {
        codes.firstIndex { UInt16($0) == code }.map { names[$0] }
    }
    var id: UInt32 { (mask << 8) | code }
    var label: String {
        var text = ""
        for (i, symbol) in ["⌃", "⌥", "⌘", "⇧"].enumerated() where mask & Self.modifiers[i] != 0 {
            text += symbol
        }
        return text + name
    }
    func matches(_ key: UInt16, _ flags: NSEvent.ModifierFlags) -> Bool {
        let options: [NSEvent.ModifierFlags] = [.control, .option, .command, .shift]
        return UInt32(key) == code && options.enumerated().allSatisfy { index, modifier in
            flags.contains(modifier) == (mask & Self.modifiers[index] != 0)
        }
    }
}

enum LeftyCommand: String, CaseIterable, Codable {
    case write, recent, workspace, scan, editClipboard, pinClipboard, pinText, arrangePins, whiteboard
    case recordGIF, recordAPNG, recordScreen, settings, tutorial, voicePacks, updates
    case save, showWorkspace, copyRecent, clearRecent, voice, appearance
    case revise, simulate, pin, undo, clear, hide, guide, restore
    case comma, wrap, trim, pinCapture, copyImage, copyText, annotate, readTable, restoreText
    case stitch, splitRows, splitColumns, saveCapture, readQR, downloadLink, faves

    enum Scope { case global, quick, recent, editors, correction, capture }

    static let captureTools: [Self] = [.recordGIF, .recordAPNG, .recordScreen, .editClipboard, .pinClipboard,
                                       .pinText, .arrangePins, .whiteboard]
    var isCaptureEntry: Bool { self == .scan || Self.captureTools.contains(self) }
    static let header: [Self] = [.voice, .pin, .write]
    static let home: [Self] = header + [.scan, .simulate, .downloadLink, .faves, .settings]
    var inMore: Bool {
        parent == nil && self != .workspace && self != .hide && self != .settings
    }

    var scope: Scope {
        switch self {
        case .write, .recent, .workspace, .scan, .editClipboard, .pinClipboard, .pinText, .arrangePins,
             .whiteboard, .recordGIF, .recordAPNG, .recordScreen, .settings, .tutorial, .voicePacks, .updates, .downloadLink, .faves:
            return .global
        case .showWorkspace: return .quick
        case .copyRecent, .clearRecent: return .recent
        case .voice, .appearance, .save, .revise, .simulate, .pin, .undo, .clear, .hide, .guide, .restore:
            return .editors
        case .comma, .wrap, .trim: return .correction
        case .pinCapture, .copyImage, .copyText, .annotate, .readTable, .restoreText,
             .stitch, .splitRows, .splitColumns, .saveCapture, .readQR: return .capture
        }
    }
    // No Command chords. Control-Option is reserved here for local actions
    // so Carbon never registers the VoiceOver modifier across applications.
    var defaultKey: KeyChord? {
        let shift = UInt32(controlKey | shiftKey)
        let option = UInt32(controlKey | optionKey)
        switch self {
        case .write: return KeyChord("1")
        case .recent: return KeyChord("2")
        case .workspace: return KeyChord("3")
        case .scan: return KeyChord("4")
        case .editClipboard: return KeyChord("E", shift)
        case .pinClipboard: return KeyChord("V", shift)
        case .pinText: return KeyChord("D", shift)
        case .arrangePins: return KeyChord("G", shift)
        case .whiteboard: return KeyChord("2", shift)
        case .recordGIF: return KeyChord("Z", shift)
        case .recordAPNG: return KeyChord("X", shift)
        case .recordScreen: return KeyChord("3", shift)
        case .settings: return KeyChord("Q", shift)
        case .faves: return nil
        case .tutorial: return KeyChord("1", shift)
        case .voicePacks: return KeyChord("W", shift)
        case .updates: return KeyChord("5", shift)
        case .save: return KeyChord("S")
        case .showWorkspace: return KeyChord("Q")
        case .copyRecent: return KeyChord("D")
        case .clearRecent: return KeyChord("2", option)
        case .voice: return KeyChord("W")
        case .appearance: return KeyChord("R")
        case .revise: return KeyChord("E")
        case .simulate: return KeyChord("F")
        case .pin: return KeyChord("G")
        case .undo: return KeyChord("Z")
        case .clear: return KeyChord("X", option)
        case .hide: return KeyChord("X")
        case .guide: return KeyChord("5")
        case .restore: return KeyChord("R", shift)
        case .comma: return KeyChord("C", option)
        case .wrap: return KeyChord("W", option)
        case .trim: return KeyChord("T", option)
        case .pinCapture: return KeyChord("T", shift)
        case .copyImage: return KeyChord("C", shift)
        case .copyText: return KeyChord("S", shift)
        case .annotate: return KeyChord("A", option)
        case .readTable: return KeyChord("F", option)
        case .restoreText: return KeyChord("R", option)
        case .stitch: return KeyChord("4", shift)
        case .splitRows: return KeyChord("3", option)
        case .splitColumns: return KeyChord("4", option)
        case .saveCapture: return KeyChord("S", option)
        case .readQR: return KeyChord("Q", option)
        case .downloadLink: return KeyChord("B", shift)
        }
    }

    var parent: LeftyCommand? {
        switch scope {
        case .quick: return .write
        case .recent: return .recent
        case .correction: return .revise
        case .capture: return .scan
        default: return nil
        }
    }
    func name(_ style: Appearance) -> String {
        let l = style.l
        switch self {
        case .write: return l("说写就写", "Jot It Down")
        case .recent: return l("最近", "Memory Lane")
        case .workspace: return l("闪现", "Peekaboo")
        case .scan: return l("截个der", "Snap It")
        case .editClipboard: return l("改改这张", "Touch It Up")
        case .pinClipboard: return l("贴张图", "Stick a Pic")
        case .pinText: return l("贴句话", "Stick a Note")
        case .arrangePins: return l("排排坐", "Line ’Em Up")
        case .whiteboard: return l("随便画", "Doodle Away")
        case .recordGIF: return l("GIF 来五秒", "GIF Me 5s")
        case .recordAPNG: return l("APNG 来五秒", "APNG in 5s")
        case .recordScreen: return l("开录", "Roll Camera")
        case .settings: return l("一键搞定", "Hotkeys")
        case .faves: return l("好喜欢", "My Faves")
        case .tutorial: return l("动画教程", "Animated Tour")
        case .voicePacks: return l("语音设置", "Voice Settings")
        case .updates: return l("有新活吗", "What’s New?")
        case .save: return l("保存", "Save")
        case .showWorkspace: return l("回去开工", "Back to Work")
        case .copyRecent: return l("复制所选", "Copy Selected")
        case .clearRecent: return l("清空最近", "Clear Recent")
        case .voice: return l("听我说", "Talk to Type")
        case .appearance: return l("皮肤", "Make It Mine")
        case .revise: return l("改个字", "Fix a Typo")
        case .simulate: return l("不让粘贴？", "Type for Me")
        case .pin: return l("钉住", "Pin It")
        case .undo: return l("当我没说", "Take It Back")
        case .clear: return l("清空这稿", "Clear This Draft")
        case .hide: return l("躲一下", "Hide Away")
        case .guide: return l("咋用啊", "How Do I…?")
        case .restore: return l("打回原形", "Back to Basics")
        case .comma: return l("逗一下", "Add a Pause")
        case .wrap: return l("括起来", "Wrap It Up")
        case .trim: return l("去掉尾巴", "Trim the Tail")
        case .pinCapture: return l("贴这儿", "Stick It Here")
        case .copyImage: return l("抄张图", "Copy Pic")
        case .copyText: return l("全抄走", "Grab All Text")
        case .annotate: return l("圈圈画画", "Mark It Up")
        case .readTable: return l("表格搬家", "Grab the Table")
        case .restoreText: return l("字回来", "Back to Text")
        case .stitch: return l("一截到底", "The Long Shot")
        case .splitRows: return l("上下分家", "Top & Bottom")
        case .splitColumns: return l("左右分家", "Side by Side")
        case .saveCapture: return l("存张图", "Save a Pic")
        case .readQR: return l("扫个码", "Crack the QR")
        case .downloadLink: return l("链接下载", "Download from Link")
        }
    }

    // macOS has a single typing guide. Its menu label never dispatches the confirmation itself.
    func menuName(_ style: Appearance) -> String {
        self == .simulate ? style.l("真敲了啊", "Go for It") : name(style)
    }

    // Keep the literal descriptions searchable in both languages, independent of the UI locale.
    func matches(_ query: String) -> Bool {
        let term = query.trimmingCharacters(in: .whitespacesAndNewlines)
        if term.isEmpty { return true }
        var en = Appearance.standard
        en.english = true
        var labels = [name(.standard), name(en), description(.standard), description(en)]
        switch self {
        case .settings: labels += ["好喜欢 · 一键搞定", "My Faves & Hotkeys", "常用功能", "Favorites", "Keyboard shortcuts"]
        case .faves: labels += ["常用功能", "Favorites"]
        case .write: labels.append("随手一记")
        case .recent: labels.append("刚写了啥")
        case .save: labels.append("存好顺便抄")
        case .scan: labels.append("咔嚓")
        case .appearance: labels += ["换身行头", "Language and theme"]
        case .simulate: labels += ["替我敲", "模拟手动输入", menuName(.standard), menuName(en)]
        case .pin: labels += ["钉住它", "置顶", "Pin Window"]
        case .voicePacks: labels += ["调调嗓子", "语音输入设置", "Mic Check"]
        case .tutorial: labels += ["带我飞", "Show Me Around"]
        case .copyRecent: labels += ["抄这条", "复制所选记录", "Copy This One"]
        case .clearRecent: labels += ["忘个精光", "Wipe the Slate"]
        case .voice: labels += ["离线听写", "语音转文字", "Offline dictation"]
        case .workspace: labels += ["打开工作台", "Open Workspace", "开工收工", "Clock In / Out"]
        case .recordScreen: labels += ["录屏", "Record screen"]
        case .stitch: labels += ["长图", "滚动长截图", "Scrolling capture"]
        default: break
        }
        return labels.contains { $0.localizedCaseInsensitiveContains(term) }
    }

    func description(_ style: Appearance) -> String {
        let l = style.l
        switch self {
        case .write: return l("快写", "Quick Note")
        case .recent: return l("最近记录", "Recent Notes")
        case .workspace: return l("显示或收起工作台", "Toggle Workspace")
        case .scan: return l("截图", "Capture")
        case .editClipboard: return l("编辑剪贴板图片", "Edit Clipboard Image")
        case .pinClipboard: return l("置顶剪贴板图片", "Pin Clipboard Image")
        case .pinText: return l("置顶剪贴板文字", "Pin Clipboard Text")
        case .arrangePins: return l("整理全部贴图", "Arrange Pins")
        case .whiteboard: return l("全屏画板", "Whiteboard")
        case .recordGIF: return l("框选录制 5 秒 GIF", "Record 5s GIF")
        case .recordAPNG: return l("框选录制 5 秒 APNG", "Record 5s APNG")
        case .recordScreen: return l("框选区域后录制屏幕", "Select a region to record")
        case .settings: return l("功能与快捷键", "Features & Shortcuts")
        case .faves: return l("管理首页常用功能", "Manage workspace favorites")
        case .tutorial: return l("新手教程", "Getting Started")
        case .voicePacks: return l("离线听写设置", "Dictation Settings")
        case .updates: return l("检查更新", "Check for Updates")
        case .save: return l("保存并复制", "Save & Copy")
        case .showWorkspace: return l("返回工作台", "Open Workspace")
        case .copyRecent: return l("复制选中记录", "Copy Selected Note")
        case .clearRecent: return l("清空最近记录", "Clear Recent Notes")
        case .voice: return l("开始或结束听写", "Toggle Dictation")
        case .appearance: return l("语言与主题", "Language & Theme")
        case .revise: return l("回改", "Revise")
        case .simulate: return l("模拟键盘输入", "Simulate Typing")
        case .pin: return l("切换窗口置顶", "Toggle Always on Top")
        case .undo: return l("撤销", "Undo")
        case .clear: return l("清空草稿", "Clear Draft")
        case .hide: return l("收起工作台", "Hide Workspace")
        case .guide: return l("使用指南", "Quick Guide")
        case .restore: return l("恢复默认外观和布局", "Reset appearance and layout")
        case .comma: return l("补逗号", "Comma")
        case .wrap: return l("加括号", "Wrap")
        case .trim: return l("撤去末段", "Trim End")
        case .pinCapture: return l("置顶原图", "Pin Capture")
        case .copyImage: return l("复制截图", "Copy Image")
        case .copyText: return l("复制全文", "Copy Text")
        case .annotate: return l("标注、拼接与导出", "Annotate & Export")
        case .readTable: return l("识别表格 · Markdown", "Read Table · Markdown")
        case .restoreText: return l("返回文字识别", "Restore Text Recognition")
        case .stitch: return l("向下滚动，3 秒后续接", "Scroll to Stitch in 3s")
        case .splitRows: return l("上下切分并置顶", "Pin Top & Bottom")
        case .splitColumns: return l("左右切分并置顶", "Pin Left & Right")
        case .saveCapture: return l("存储截图", "Save Capture")
        case .readQR: return l("识别二维码", "Read QR Codes")
        case .downloadLink: return l("下载视频、音频或字幕", "Download video, audio or subtitles")
        }
    }

    var symbol: String {
        switch self {
        case .write: return "square.and.pencil"
        case .recent: return "clock"
        case .workspace: return "macwindow"
        case .scan: return "text.viewfinder"
        case .editClipboard: return "photo"
        case .pinClipboard: return "pin"
        case .pinText: return "text.bubble"
        case .arrangePins: return "square.grid.2x2"
        case .whiteboard: return "rectangle.and.pencil.and.ellipsis"
        case .recordGIF: return "film"
        case .recordAPNG: return "photo.stack"
        case .recordScreen: return "record.circle"
        case .settings: return "command"
        case .faves: return "star"
        case .tutorial: return "graduationcap"
        case .voicePacks: return "waveform"
        case .updates: return "arrow.down.circle"
        case .voice: return "mic"
        case .appearance: return "paintpalette"
        case .revise: return "pencil"
        case .simulate: return "keyboard"
        case .pin: return "pin.circle"
        case .undo: return "arrow.uturn.backward"
        case .clear: return "trash"
        case .hide: return "minus"
        case .guide: return "questionmark.circle"
        case .restore: return "arrow.counterclockwise"
        case .save: return "tray.and.arrow.down"
        case .showWorkspace: return "arrow.uturn.left"
        case .copyRecent: return "doc.on.clipboard"
        case .clearRecent: return "trash.circle"
        case .comma: return "text.insert"
        case .wrap: return "parentheses"
        case .trim: return "delete.left"
        case .pinCapture: return "pin.fill"
        case .copyImage: return "photo.on.rectangle"
        case .copyText: return "doc.text"
        case .annotate: return "pencil.tip"
        case .readTable: return "tablecells"
        case .restoreText: return "textformat"
        case .stitch: return "arrow.down.square"
        case .splitRows: return "rectangle.split.1x2"
        case .splitColumns: return "rectangle.split.2x1"
        case .saveCapture: return "square.and.arrow.down"
        case .readQR: return "qrcode"
        case .downloadLink: return "arrow.down.to.line"
        }
    }
}

enum CommandEdit: Int, CaseIterable {
    case rename, shortcut, restore

    @MainActor
    static func menu(for command: LeftyCommand, style: Appearance, keys: Shortcuts,
                     target: AnyObject, selector: Selector) -> NSMenu {
        let menu = NSMenu()
        for operation in allCases {
            let name: String, symbol: String
            switch operation {
            case .rename: name = style.l("重命名…", "Rename…"); symbol = "pencil"
            case .shortcut: name = style.l("设置快捷键…", "Set Shortcut…"); symbol = "keyboard"
            case .restore:
                guard keys.customName(command, style) != nil else { continue }
                name = style.l("恢复默认名称", "Restore Default Name")
                symbol = "arrow.counterclockwise"
            }
            let item = menu.addItem(withTitle: name, action: selector, keyEquivalent: "")
            item.image = NSImage(systemSymbolName: symbol, accessibilityDescription: name)
            item.tag = operation.rawValue
            item.representedObject = command.rawValue
            item.target = target
        }
        return menu
    }
}

struct Shortcuts: Codable, Equatable {
    private static let storage = "Luobi.keys.v2"
    // Keep v2's array format on disk, but discard aliases before validation,
    // handoff to Carbon and the next save. Persist clears as empty arrays.
    private struct Bindings: Codable, Equatable {
        private static let originalDefaults: Set<LeftyCommand> = [
            .write, .recent, .workspace, .scan, .save, .voice, .appearance, .revise, .showWorkspace, .simulate
        ]
        var byName: [String: KeyChord]
        init() {
            byName = Dictionary(uniqueKeysWithValues: LeftyCommand.allCases.compactMap { command in
                command.defaultKey.map { (command.rawValue, $0) }
            })
        }
        init(from decoder: Decoder) throws {
            let saved = try [String: [KeyChord]](from: decoder)
            byName = saved.compactMapValues { $0.first }
            var occupied = Set(byName.values)
            // Older builds omitted cleared keys. Absence of a formerly
            // assigned shortcut is therefore a deliberate clear.
            for action in LeftyCommand.allCases where !Self.originalDefaults.contains(action) &&
                saved[action.rawValue] == nil {
                if let key = action.defaultKey, occupied.insert(key).inserted { byName[action.rawValue] = key }
            }
        }
        func encode(to encoder: Encoder) throws {
            var saved = byName.mapValues { [$0] }
            for action in LeftyCommand.allCases where saved[action.rawValue] == nil {
                saved[action.rawValue] = []
            }
            try saved.encode(to: encoder)
        }
    }
    private var bindings = Bindings()
    // Keep names separate from identifiers used for placement, dispatch and global registration.
    private var customNames: [String: String]?

    private func nameKey(_ command: LeftyCommand, _ style: Appearance) -> String {
        (style.english ? "en." : "zh.") + command.rawValue
    }

    func customName(_ command: LeftyCommand, _ style: Appearance) -> String? {
        customNames?[nameKey(command, style)]
    }

    private static func validTitle(_ name: String) -> Bool {
        !name.isEmpty && name.count <= 40 && name.utf8.count <= 200 &&
            name.rangeOfCharacter(from: .controlCharacters.union(.newlines)) == nil
    }

    func displayName(_ command: LeftyCommand, _ style: Appearance, inMore: Bool = false) -> String {
        customName(command, style) ?? (inMore ? command.menuName(style) : command.name(style))
    }

    mutating func rename(_ command: LeftyCommand, in style: Appearance, to title: String) {
        let text = title.trimmingCharacters(in: .whitespacesAndNewlines)
        let key = nameKey(command, style)
        var names = customNames ?? [:]
        if text.isEmpty || text == command.name(style) { names.removeValue(forKey: key) }
        else { names[key] = text }
        customNames = names.isEmpty ? nil : names
    }

    func matches(_ command: LeftyCommand, query: String) -> Bool {
        if command.matches(query) { return true }
        let term = query.trimmingCharacters(in: .whitespacesAndNewlines)
        return ["zh.", "en."].contains { customNames?[$0 + command.rawValue]?.localizedCaseInsensitiveContains(term) == true }
    }
    var favorites = LeftyCommand.home
    private var headerOrder: [LeftyCommand]? = LeftyCommand.header
    private var moreOrder: [LeftyCommand]?
    private var settingsOrder: [LeftyCommand]?
    private var keptInMore: [LeftyCommand]?
    // nil is an unmigrated profile, [] an explicit clear. This chord is
    // registered only while awaiting an external typing confirmation.
    private var confirmationOverride: [KeyChord]?
    var typingConfirmation: KeyChord? {
        get {
            if let confirmationOverride { return confirmationOverride.first }
            let candidate = KeyChord("5")
            return LeftyCommand.allCases.contains { $0.scope == .global && self[$0].contains(candidate) } ? nil : candidate
        }
        set { confirmationOverride = newValue.map { [$0] } ?? [] }
    }
    private var headerSlots: [LeftyCommand] {
        var seen = Set<LeftyCommand>()
        var slots = (headerOrder ?? LeftyCommand.header).filter { ($0.inMore || $0 == .settings) && seen.insert($0).inserted }
        // An empty or reduced profile must always have a visible recovery route.
        if !slots.contains(.settings) && !favorites.contains(.settings) { slots.append(.settings) }
        return slots
    }
    var header: [LeftyCommand] {
        headerSlots.filter { $0 == .settings || favorites.contains($0) }
    }
    var toolbar: [LeftyCommand] {
        let top = Set(header)
        return favorites.filter { ($0.inMore || $0 == .settings) && !top.contains($0) }
    }
    private func ordered(_ saved: [LeftyCommand]?) -> [LeftyCommand] {
        var seen = Set<LeftyCommand>()
        return ((saved ?? []) + LeftyCommand.allCases).filter { seen.insert($0).inserted }
    }
    var moreTools: [LeftyCommand] {
        ordered(moreOrder).filter { $0.inMore && enabled($0) && !favorites.contains($0) }
    }
    var commandRows: [LeftyCommand] { ordered(settingsOrder) }
    enum Location { case header, toolbar, more }

    // A placement edit never changes availability, registration or a contextual binding.
    // Keep a reduced profile's moved actions enabled until explicit removal.
    mutating func place(_ commands: [LeftyCommand], in location: Location, before target: LeftyCommand? = nil) {
        var seen = Set<LeftyCommand>()
        let tools = commands.filter { enabled($0) && ($0.inMore || ($0 == .settings && location != .more))
            && seen.insert($0).inserted }
        guard !tools.isEmpty, target.map({ !seen.contains($0) }) ?? true else { return }
        func insert(into list: [LeftyCommand], tools: [LeftyCommand]) -> [LeftyCommand] {
            var result = list.filter { !tools.contains($0) }
            let at = target.flatMap { result.firstIndex(of: $0) } ?? result.count
            result.insert(contentsOf: tools, at: at)
            return result
        }
        var retained = keptInMore ?? []
        switch location {
        case .more:
            let removed = favorites.filter { seen.contains($0) || $0.parent.map(seen.contains) == true }
            if favoritesOnly {
                for item in removed where !retained.contains(item) { retained.append(item) }
            }
            favorites.removeAll { removed.contains($0) }
            moreOrder = insert(into: ordered(moreOrder), tools: tools)
        case .header, .toolbar:
            retained.removeAll { tools.contains($0) }
            if location == .header {
                headerOrder = insert(into: headerSlots, tools: tools)
                for tool in tools where !favorites.contains(tool) { favorites.append(tool) }
            } else {
                headerOrder = headerSlots.filter { !seen.contains($0) }
                favorites = insert(into: favorites, tools: tools)
            }
        }
        keptInMore = retained.isEmpty ? nil : retained
        for tool in tools { anchors.removeValue(forKey: tool.rawValue) }
    }
    mutating func moveIcon(_ source: LeftyCommand, to target: LeftyCommand) {
        let top = header.contains(target)
        let order = top ? header : toolbar
        guard source != target, let to = order.firstIndex(of: target), toolbar.contains(source) || header.contains(source) else { return }
        let at = to + ((order.firstIndex(of: source) ?? order.count) < to ? 1 : 0)
        place([source], in: top ? .header : .toolbar, before: at < order.count ? order[at] : nil)
    }
    mutating func sortRows(_ commands: [LeftyCommand], before target: LeftyCommand?, filter: String) {
        let all = commandRows
        let visible = all.filter { matches($0, query: filter) }
        let group = visible.filter(commands.contains)
        guard !group.isEmpty, target.map({ !group.contains($0) }) ?? true else { return }
        var revised = visible.filter { !group.contains($0) }
        let index = target.flatMap { revised.firstIndex(of: $0) } ?? revised.count
        revised.insert(contentsOf: group, at: index)
        var indexInRows = 0
        settingsOrder = all.map { item in
            guard visible.contains(item) else { return item }
            defer { indexInRows += 1 }
            return revised[indexInRows]
        }
        let stars = group.filter(favorites.contains)
        guard !stars.isEmpty else { return }
        let next = revised.dropFirst(index + group.count).first(where: favorites.contains)
        favorites.removeAll(where: stars.contains)
        let slot = next.flatMap { favorites.firstIndex(of: $0) } ?? favorites.count
        favorites.insert(contentsOf: stars, at: slot)
    }
    mutating func resetPositions() {
        anchors.removeAll()
        headerOrder = LeftyCommand.header
        moreOrder = nil
        settingsOrder = nil
    }
    mutating func restoreHome() {
        // Placement is independent of availability. Keep reduced profiles reduced, including child commands.
        let available = LeftyCommand.allCases.filter(enabled)
        favorites = LeftyCommand.home.filter(available.contains)
        let retained = available.filter { !favorites.contains($0) }
        keptInMore = favoritesOnly && !retained.isEmpty ? retained : nil
        followShape = true
        resetPositions()
    }
    mutating func syncLayout(_ current: Shortcuts, since original: Shortcuts) {
        let pending = favorites.filter { !original.favorites.contains($0) }
        let off = original.favorites.filter { !favorites.contains($0) }
        favorites = current.favorites.filter { !off.contains($0) }
        for tool in pending where !favorites.contains(tool) { toggleFavorite(tool) }
        headerOrder = current.headerOrder
        moreOrder = current.moreOrder
        keptInMore = current.keptInMore
        anchors = current.anchors
    }
    var favoritesOnly = false { didSet { if !favoritesOnly { keptInMore = nil } } }
    var followShape = true
    var anchors: [String: CGPoint] = [:]
    mutating func toggleFavorite(_ command: LeftyCommand) {
        let removing = favorites.contains(command)
        keptInMore?.removeAll { $0 == command || (removing && $0.parent == command) }
        if keptInMore?.isEmpty == true { keptInMore = nil }
        if removing {
            favorites.removeAll { $0 == command || $0.parent == command }
        } else {
            if let parent = command.parent, !favorites.contains(parent) { favorites.append(parent) }
            favorites.append(command)
        }
    }
    func enabled(_ command: LeftyCommand) -> Bool {
        !favoritesOnly || command == .settings || favorites.contains(command) || keptInMore?.contains(command) == true
    }
    subscript(_ command: LeftyCommand) -> [KeyChord] {
        get { bindings.byName[command.rawValue].map { [$0] } ?? [] }
        set { bindings.byName[command.rawValue] = newValue.first }
    }
    var localVoice: KeyChord? { enabled(.voice) ? self[.voice].first : nil }
    var global: [KeyChord] {
        LeftyCommand.allCases.filter { $0.scope == .global && enabled($0) }.compactMap { bindings.byName[$0.rawValue] }
    }
    func globalCommand(_ id: UInt32) -> LeftyCommand? {
        LeftyCommand.allCases.first { enabled($0) && $0.scope == .global && bindings.byName[$0.rawValue]?.id == id }
    }
    func matches(_ command: LeftyCommand, _ key: UInt16, _ flags: NSEvent.ModifierFlags) -> Bool {
        enabled(command) && bindings.byName[command.rawValue]?.matches(key, flags) == true
    }
    // Display bindings only. Carbon and the focused window remain the sole dispatchers.
    func hint(_ command: LeftyCommand, all: Bool = false, extra: [String] = [],
              registered: Set<UInt32>? = nil) -> String {
        guard enabled(command) else { return "" }
        let keys = self[command].filter { $0.valid }
        func missing(_ key: KeyChord) -> Bool {
            command.scope == .global && registered?.contains(key.id) == false
        }
        if !all {
            let primary = keys.first { !missing($0) }?.label ?? extra.first ?? keys.first?.label
            return (primary.map { "  " + $0 } ?? "") + (keys.contains(where: missing) ? "  ⚠︎" : "")
        }
        var labels = keys.map { $0.label + (missing($0) ? " ⚠︎" : "") }
        for label in extra where !labels.contains(label) { labels.append(label) }
        return labels.isEmpty ? "" : "  " + labels.joined(separator: " / ")
    }

    func problem(_ style: Appearance) -> String? {
        if let names = customNames, !names.values.allSatisfy(Self.validTitle) {
            return style.l("名称需在 40 个字符以内，不能包含换行或控制字符。",
                           "Use up to 40 characters without line breaks or control characters.")
        }
        guard bindings.byName.keys.allSatisfy({ LeftyCommand(rawValue: $0) != nil }),
              anchors.allSatisfy({ entry in
                  LeftyCommand(rawValue: entry.key) != nil &&
                      (0...1).contains(entry.value.x) && (0...1).contains(entry.value.y)
              }),
              Set(favorites).count == favorites.count,
              favorites.allSatisfy({ $0.parent.map(favorites.contains) ?? true }) else {
            return style.l("功能列表无效，请恢复默认。", "Invalid command list. Restore defaults.")
        }
        var taken: [KeyChord: LeftyCommand] = [:]
        for action in LeftyCommand.allCases {
            for key in self[action] {
                if !key.valid {
                    return style.l("「\(displayName(action, style))」需要 Ctrl、Option 或 Cmd。",
                                   "\(displayName(action, style)) needs Ctrl, Option or Cmd.")
                }
                if let other = taken[key] {
                    return style.l("\(key.label) 重复。请检查「\(displayName(other, style))」和「\(displayName(action, style))」。",
                                   "\(key.label) is assigned twice. Check \(displayName(other, style)) and \(displayName(action, style)).")
                }
                if key.mask == UInt32(cmdKey) && "ACVXZQWHME1".contains(key.name) ||
                   key.mask == UInt32(cmdKey | shiftKey) && "ZQ345".contains(key.name) {
                    return style.l("\(key.label) 已用于系统或编辑操作。", "\(key.label) is reserved for editing or macOS.")
                }
                taken[key] = action
            }
        }
        if let key = typingConfirmation {
            if !key.valid || key.mask == UInt32(cmdKey) && "ACVXZQWHME1".contains(key.name) ||
                key.mask == UInt32(cmdKey | shiftKey) && "ZQ345".contains(key.name) {
                return style.l("确认键无效或已由系统保留。", "Invalid or reserved confirmation key.")
            }
            if let action = taken[key], action.scope == .global {
                return style.l("确认键与「\(displayName(action, style))」冲突。", "Confirmation conflicts with \(displayName(action, style)).")
            }
        }
        return nil
    }

    // Migrate once in memory. An existing global/save binding wins over a newer panel default.
    private struct Legacy: Decodable {
        let write, recent, workspace, scan, save: KeyChord
        let voiceOverride: KeyChord?
    }
    static func decode(_ data: Data?) -> Shortcuts {
        let defaults = Shortcuts()
        guard let data, data.count <= 128 * 1024 else { return defaults }
        let decoder = JSONDecoder()
        // A retired enum case in favorites would otherwise invalidate the entire saved layout.
        var current = data
        if data.range(of: Data(#""copy""#.utf8)) != nil,
           var saved = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
            for key in ["bindings", "anchors"] {
                if var entries = saved[key] as? [String: Any] {
                    entries.removeValue(forKey: "copy")
                    saved[key] = entries
                }
            }
            if let names = saved["favorites"] as? [String] { saved["favorites"] = names.filter { $0 != "copy" } }
            current = (try? JSONSerialization.data(withJSONObject: saved)) ?? data
        }
        if var value = try? decoder.decode(Self.self, from: current) {
            // Earlier builds omitted an untouched header. Upgrade only their untouched default layout.
            if value.headerOrder == nil {
                if value.favorites == [.voice, .scan, .revise, .appearance, .pin] && !value.favoritesOnly &&
                    value.anchors.isEmpty && value.moreOrder == nil && value.followShape {
                    value.favorites = LeftyCommand.home
                    value.headerOrder = LeftyCommand.header
                } else {
                    value.headerOrder = [.appearance, .pin, .settings]
                }
            }
            if let names = value.customNames {
                let valid = names.filter { key, title in
                    (key.hasPrefix("en.") || key.hasPrefix("zh.")) &&
                        LeftyCommand(rawValue: String(key.dropFirst(3))) != nil && Self.validTitle(title)
                }
                value.customNames = valid.isEmpty ? nil : valid
            }
            // A prior confirmation binding takes precedence over the newly global download key.
            if let key = value.typingConfirmation, value[.downloadLink].contains(key) { value[.downloadLink] = [] }
            return value.problem(.standard) == nil ? value : defaults
        }
        guard let old = try? decoder.decode(Legacy.self, from: data) else { return defaults }
        var value = defaults
        value[.write] = [old.write]
        value[.recent] = [old.recent]
        value[.workspace] = [old.workspace]
        value[.scan] = [old.scan]
        value[.save] = [old.save]
        var original: Set<LeftyCommand> = [.write, .recent, .workspace, .scan, .save]
        if let voice = old.voiceOverride {
            value[.voice] = [voice]
            original.insert(.voice)
        }
        var occupied = Set(original.flatMap { value[$0] })
        for action in LeftyCommand.allCases where !original.contains(action) {
            if let key = value[action].first, !occupied.insert(key).inserted { value[action] = [] }
        }
        return value.problem(.standard) == nil ? value : defaults
    }
    static func load() -> Shortcuts {
        decode(UserDefaults.standard.data(forKey: storage) ?? UserDefaults.standard.data(forKey: "Luobi.keys.v1"))
    }
    func persist() {
        if let data = try? JSONEncoder().encode(self) { UserDefaults.standard.set(data, forKey: Self.storage) }
    }
}

// Keep existing registrations alive until every new chord succeeds. Reassigning
// two shortcuts can reuse both handles because the event identifies the chord.
struct RegisteredKeys<Handle> {
    private(set) var active: [UInt32: Handle] = [:]
    mutating func change(_ desired: Shortcuts, startup: Bool = false,
                         register: (KeyChord) -> Handle?, release: (Handle) -> Void) -> KeyChord? {
        var staged: [UInt32: Handle] = [:]
        for key in desired.global where active[key.id] == nil {
            if let handle = register(key) { staged[key.id] = handle }
            else if !startup {
                for handle in staged.values { release(handle) }
                return key
            }
        }
        let ids = Set(desired.global.map(\.id))
        for (id, handle) in active where !ids.contains(id) { release(handle) }
        active = active.filter { ids.contains($0.key) }
        active.merge(staged) { existing, _ in existing }
        return nil
    }
}

// Draw both the live and offscreen surfaces. On macOS 26 the native glass
// controls can depend on a window-server backdrop absent from cached views.
private final class ShortcutPaper: StudioPaper {
    override func mouseDown(with event: NSEvent) {
        let point = convert(event.locationInWindow, from: nil)
        if point.y >= bounds.maxY - 48 { window?.performDrag(with: event) }
        else { super.mouseDown(with: event) }
    }
}

private final class ShortcutHeading: NSTextField {
    override func hitTest(_ point: NSPoint) -> NSView? { nil }
}

@MainActor
private func drawKeyLabel(_ name: String, box: CGRect, ink: NSColor) {
    let attributes: [NSAttributedString.Key: Any] = [
        .font: NSFont.systemFont(ofSize: 13, weight: .medium), .foregroundColor: ink
    ]
    let text = name as NSString
    let size = text.size(withAttributes: attributes)
    text.draw(at: CGPoint(x: box.midX - size.width / 2, y: box.midY - size.height / 2), withAttributes: attributes)
}

private final class ModifierGroup: NSSegmentedControl {
    var style = Appearance.standard
    override func draw(_ dirtyRect: NSRect) {
        guard segmentCount != 0 else { return }
        let width = bounds.width / CGFloat(segmentCount)
        for i in 0..<segmentCount {
            let box = CGRect(x: CGFloat(i) * width, y: 0, width: width, height: bounds.height).insetBy(dx: 2, dy: 0)
            let selected = isSelected(forSegment: i)
            (selected ? style.ink : style.layer).setFill()
            NSBezierPath(roundedRect: box, xRadius: 10, yRadius: 10).fill()
            drawKeyLabel(label(forSegment: i) ?? "", box: box, ink: selected ? style.paper : style.ink)
        }
    }
}

private final class KeyMenu: NSPopUpButton {
    var style = Appearance.standard
    override func draw(_ dirtyRect: NSRect) {
        style.layer.setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 10, yRadius: 10).fill()
        drawKeyLabel(titleOfSelectedItem ?? "", box: bounds.offsetBy(dx: -9, dy: 0), ink: style.ink)
        drawKeyLabel("⌄", box: bounds.offsetBy(dx: 20, dy: -1), ink: style.secondary)
    }
}

private final class CommandList: NSView {
    override var isFlipped: Bool { true }
}

@MainActor
final class ShortcutEditor: NSWindowController, NSWindowDelegate {
    private let style: Appearance
    private var original: Shortcuts
    private let apply: (Shortcuts) -> String?
    private var draft: Shortcuts
    private var selected = LeftyCommand.write
    private let commands = CommandList()
    private let rowHeight: CGFloat = 30
    private let search = NSSearchField(frame: NSRect(x: 112, y: 379, width: 146, height: 24))
    private let heading = ShortcutHeading(labelWithString: "")
    let renameField = NSTextField(frame: .zero)
    private let modifiers = ModifierGroup(labels: ["Ctrl", "Option", "Cmd", "Shift"], trackingMode: .selectAny,
                                          target: nil, action: nil)
    private let keyPicker = KeyMenu(frame: NSRect(x: 554, y: 276, width: 90, height: 29), pullsDown: false)
    private let clear = NSButton()
    private let note = NSTextField(wrappingLabelWithString: "")
    private let mode = NSButton()
    private let restoreOne = NSButton()
    private let earlier = NSButton()
    private let later = NSButton()
    private let editConfirmation = NSButton()
    private var settingConfirmation = false
    private var batch = ToolSelection()
    private var lastSwept: LeftyCommand?
    private let followShape = NSButton(checkboxWithTitle: "", target: nil, action: nil)
    var closed: (() -> Void)?
    var manageVoice: (() -> Void)?

    init(style: Appearance, current: Shortcuts, apply: @escaping (Shortcuts) -> String?) {
        self.style = style
        original = current
        draft = current
        self.apply = apply
        let frame = NSRect(x: 0, y: 0, width: 700, height: 420)
        let panel = NSPanel(contentRect: frame, styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.title = current.displayName(.faves, style) + style.l(" · ", " & ") + current.displayName(.settings, style)
        panel.isMovable = true
        panel.hidesOnDeactivate = false
        panel.delegate = self
        panel.level = .floating
        panel.isReleasedWhenClosed = false
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.titlebarAppearsTransparent = true
        panel.backgroundColor = style.paper
        panel.center()
        let view = ShortcutPaper(frame: frame)
        panel.contentView = view
        func list(_ content: NSView, _ rect: NSRect) {
            let scroll = NSScrollView(frame: rect)
            scroll.drawsBackground = false
            scroll.hasVerticalScroller = true
            scroll.autohidesScrollers = true
            scroll.documentView = content
            view.addSubview(scroll)
        }
        func text(_ label: NSTextField, _ rect: NSRect, _ size: CGFloat, secondary: Bool = false) {
            label.font = .systemFont(ofSize: size, weight: secondary ? .regular : .semibold)
            label.textColor = secondary ? style.secondary : style.ink
            label.frame = rect
            view.addSubview(label)
        }
        func button(_ title: String, _ x: CGFloat, _ y: CGFloat, _ width: CGFloat,
                    _ action: Selector, _ existing: NSButton? = nil) {
            let control = existing ?? NSButton()
            control.title = title
            control.target = self
            control.action = action
            control.bezelStyle = .rounded
            control.frame = NSRect(x: x, y: y, width: width, height: 32)
            view.addSubview(control)
        }
        let l = style.l
        text(ShortcutHeading(labelWithString: current.displayName(.faves, style)), NSRect(x: 20, y: 377, width: 90, height: 28), 18)
        search.placeholderString = l("搜新名或旧名", "New or old name")
        search.setAccessibilityLabel(l("搜索功能", "Find a tool"))
        search.sendsSearchStringImmediately = true
        search.target = self
        search.action = #selector(filterCommands)
        view.addSubview(search)
        list(commands, NSRect(x: 18, y: 67, width: 246, height: rowHeight * 10 + 4))
        text(heading, NSRect(x: 278, y: 377, width: 255, height: 28), 19)
        button(l("重新添加", "Reinstall Tool"), 542, 375, 143, #selector(restoreSelected), restoreOne)
        text(NSTextField(labelWithString: current.displayName(.settings, style)), NSRect(x: 278, y: 325, width: 110, height: 24), 15)
        button(l("前移", "Move Up"), 464, 323, 100, #selector(moveFavorite(_:)), earlier)
        button(l("后移", "Move Down"), 568, 323, 115, #selector(moveFavorite(_:)), later)
        modifiers.style = style
        modifiers.frame = NSRect(x: 278, y: 276, width: 265, height: 29)
        modifiers.segmentDistribution = .fillEqually
        modifiers.target = self
        modifiers.action = #selector(bindingChanged)
        view.addSubview(modifiers)
        keyPicker.style = style
        keyPicker.addItems(withTitles: ["—"] + KeyChord.names)
        keyPicker.target = self
        keyPicker.action = #selector(bindingChanged)
        view.addSubview(keyPicker)
        button(l("清除快捷键", "Clear shortcut"), 278, 228, 140, #selector(clearKey), clear)
        button("", 426, 228, 255, #selector(switchKey), editConfirmation)
        followShape.title = l("按钮贴合手绘轮廓", "Fit buttons to custom shapes")
        followShape.frame = NSRect(x: 278, y: 164, width: 244, height: 24)
        view.addSubview(followShape)
        button(l("重排按钮", "Reset Positions"), 534, 160, 148, #selector(resetPositions))
        text(note, NSRect(x: 278, y: 88, width: 398, height: 55), 13, secondary: true)
        button("", 12, 16, 157, #selector(toggleFavoritesOnly), mode)
        button(l("恢复默认", "Restore Defaults"), 172, 16, 150, #selector(resetKeys))
        button(l("管理语音包…", "Speech Files…"), 325, 16, 151, #selector(voiceFiles))
        button(l("取消", "Cancel"), 480, 16, 96, #selector(dismiss))
        button(l("应用", "Apply"), 577, 16, 105, #selector(commit))
        display(current)
    }
    required init?(coder: NSCoder) { fatalError() }
    func windowWillClose(_ notification: Notification) { closed?() }
    @objc private func voiceFiles() { manageVoice?() }

    // Keep the draft in place. On a small display use the edge that covers the least of Home.
    static func placement(_ size: NSSize, beside home: NSRect, in area: NSRect) -> NSRect {
        let gap: CGFloat = 12
        func candidate(_ x: CGFloat, _ y: CGFloat) -> NSRect {
            let origin = NSPoint(x: max(area.minX, min(x.rounded(), area.maxX - size.width)),
                                 y: max(area.minY, min(y.rounded(), area.maxY - size.height)))
            return NSRect(origin: origin, size: size)
        }
        let x = home.midX - size.width / 2
        let y = home.midY - size.height / 2
        let options = [candidate(home.maxX + gap, y), candidate(home.minX - gap - size.width, y),
                       candidate(x, home.minY - gap - size.height), candidate(x, home.maxY + gap)]
        func overlap(_ frame: NSRect) -> CGFloat {
            let covered = frame.intersection(home)
            return covered.isNull ? 0 : covered.width * covered.height
        }
        return options.min { overlap($0) < overlap($1) } ?? options[0]
    }

    func showBeside(_ home: NSWindow) {
        guard let window else { return }
        window.placeBeside(home)
        window.makeKeyAndOrderFront(nil)
    }

    func matchesAppearance(_ other: Appearance) -> Bool {
        style.english == other.english && style.dark == other.dark && style.ivory == other.ivory
    }

    func focusFavorites() {
        window?.makeFirstResponder(search)
        search.selectText(nil)
    }

    func focusHotkeys() { window?.makeFirstResponder(keyPicker) }

    func restoreHome(_ current: Shortcuts) {
        var pending = read()
        pending.restoreHome()
        original = current
        display(pending)
    }

    func display(_ value: Shortcuts) {
        batch.clear()
        endRename()
        draft = value
        followShape.state = value.followShape ? .on : .off
        refreshCommands()
        refreshBinding()
    }

    @objc private func filterCommands() {
        batch.clear()
        draft = read()
        endRename()
        settingConfirmation = false
        let matches = visibleCommands
        if !matches.contains(selected), let first = matches.first { selected = first }
        refreshCommands()
        refreshBinding()
        commands.scroll(.zero)
    }

    private var visibleCommands: [LeftyCommand] {
        draft.commandRows.filter { draft.matches($0, query: search.stringValue) }
    }

    private func endRename() {
        renameField.removeFromSuperview()
        heading.isHidden = false
    }

    @objc private func editRow(_ item: NSMenuItem) {
        guard let operation = CommandEdit(rawValue: item.tag), let id = item.representedObject as? String,
              let command = LeftyCommand(rawValue: id) else { return }
        edit(command, operation: operation)
    }

    func edit(_ command: LeftyCommand, operation: CommandEdit) {
        draft = read()
        endRename()
        selected = command
        settingConfirmation = false
        search.stringValue = ""
        if operation == .restore { draft.rename(command, in: style, to: "") }
        display(draft)
        if let index = visibleCommands.firstIndex(of: command) {
            commands.scrollToVisible(NSRect(x: 0, y: CGFloat(index) * rowHeight, width: 220, height: rowHeight))
        }
        switch operation {
        case .rename:
            heading.isHidden = true
            renameField.frame = heading.frame
            renameField.font = .systemFont(ofSize: 17)
            renameField.stringValue = draft.displayName(command, style)
            renameField.placeholderString = command.name(style)
            renameField.target = self
            renameField.action = #selector(commit)
            renameField.setAccessibilityLabel(style.l("功能名称", "Feature name"))
            renameField.toolTip = style.l("清空名称可恢复默认。按回车应用。", "Clear to restore the default. Press Return to apply.")
            window?.contentView?.addSubview(renameField)
            window?.makeFirstResponder(renameField)
            renameField.selectText(nil)
        case .shortcut:
            window?.makeFirstResponder(keyPicker)
        case .restore:
            note.stringValue = style.l("点「应用」恢复默认名称。", "Click Apply to restore the default name.")
        }
    }
    private func paintBatch(insertion: LeftyCommand? = nil) {
        for case let row as CommandDragRow in commands.subviews {
            let tool = LeftyCommand.allCases[row.tag]
            row.selectedTool = batch.items.contains(tool)
            row.showInsertion = insertion == tool
        }
    }
    private func dragCommand(_ command: LeftyCommand, _ event: NSEvent, _ final: Bool, _ sweep: Bool) {
        let rows = visibleCommands
        guard !rows.isEmpty else { return }
        let point = commands.convert(event.locationInWindow, from: nil)
        if !final { _ = commands.autoscroll(with: event) }
        guard commands.bounds.contains(point) else {
            if final { lastSwept = nil; paintBatch() }
            return
        }
        if sweep {
            let item = rows[min(rows.count - 1, Int(point.y / rowHeight))]
            batch.sweep(from: lastSwept ?? command, through: item, in: rows)
            lastSwept = final ? nil : item
            paintBatch()
            return
        }
        let group = batch.group(command, in: rows)
        let index = max(0, Int((point.y / rowHeight).rounded()))
        let target = rows.dropFirst(index).first { !group.contains($0) }
        if !final { paintBatch(insertion: target); return }
        draft = read()
        draft.sortRows(group, before: target, filter: search.stringValue)
        batch.clear()
        refreshCommands()
    }

    private func commandHelp(_ command: LeftyCommand) -> String {
        let l = style.l
        let whereActive: String
        switch command.scope {
        case .global: whereActive = l("全局", "Global")
        case .editors: whereActive = l("快写和工作台内", "Quick Note and Workspace")
        case .quick: whereActive = l("快写内", "Quick Note only")
        case .recent: whereActive = l("最近记录内", "Recent Notes only")
        case .correction: whereActive = l("回改面板内", "Revise panel only")
        case .capture: whereActive = l("截图结果内", "Capture results only")
        }
        return command.description(style) + " · " + whereActive +
            (draft.enabled(command) ? draft.hint(command) : l(" · 已移除", " · Removed"))
    }

    private func refreshCommands() {
        commands.subviews.forEach { $0.removeFromSuperview() }
        let all = visibleCommands
        commands.frame.size = NSSize(width: 225, height: CGFloat(max(1, all.count)) * rowHeight)
        if all.isEmpty {
            let empty = NSTextField(labelWithString: style.l("没有匹配项", "No matches"))
            empty.frame = NSRect(x: 4, y: 3, width: 218, height: 24)
            empty.textColor = style.secondary
            commands.addSubview(empty)
        }
        for (row, action) in all.enumerated() {
            guard let i = LeftyCommand.allCases.firstIndex(of: action) else { continue }
            let y = CGFloat(row) * rowHeight
            let check = NSButton(checkboxWithTitle: "", target: self, action: #selector(togglePin(_:)))
            let name = draft.displayName(action, style)
            check.setAccessibilityLabel(style.l("功能", "Feature") + " " + name)
            check.frame = NSRect(x: 2, y: y + 3, width: 22, height: 24)
            check.tag = i
            check.state = draft.favorites.contains(action) ? .on : .off
            commands.addSubview(check)
            let button = CommandDragRow(frame: .zero)
            for control in [check, button] {
                control.menu = CommandEdit.menu(for: action, style: style, keys: draft, target: self, selector: #selector(editRow(_:)))
            }
            button.target = self
            button.action = #selector(selectCommand(_:))
            button.selectionColor = style.ink
            button.selectedTool = batch.items.contains(action)
            button.clickTool = { [weak self, weak button] flags in
                guard let self, let button else { return }
                if self.batch.select(action, in: self.visibleCommands, flags: flags) { self.paintBatch() }
                else { self.selectCommand(button) }
            }
            button.dragTool = { [weak self] event, final, sweep in self?.dragCommand(action, event, final, sweep) }
            button.frame = NSRect(x: 26, y: y + 1, width: 198, height: rowHeight - 2)
            button.tag = i
            button.isBordered = false
            button.alignment = .left
            button.roundSurface(10)
            let active = selected == action
            button.layer?.backgroundColor = active ? style.layer.cgColor : NSColor.clear.cgColor
            let prefix = draft.favorites.firstIndex(of: action).map { "\($0 + 1) · " } ?? ""
            button.cell?.lineBreakMode = .byTruncatingMiddle
            button.attributedTitle = NSAttributedString(string: "  " + prefix + name + draft.hint(action), attributes: [
                .font: NSFont.systemFont(ofSize: 13, weight: active ? .semibold : .regular),
                .foregroundColor: draft.enabled(action) ? style.ink : style.secondary
            ])
            button.toolTip = name + draft.hint(action)
            var help = commandHelp(action)
            if draft.moreTools.contains(action) { help += style.l(" · 工作台「还有呢」菜单", " · Workspace More Goodies menu") }
            if action.isCaptureEntry && action != .scan {
                help += style.l(" · 截图右下角", " · Capture controls")
            }
            button.setAccessibilityLabel(name)
            button.setAccessibilityHelp(help)
            check.toolTip = button.toolTip
            check.setAccessibilityHelp(help)
            commands.addSubview(button)
        }
        let i = draft.favorites.firstIndex(of: selected)
        earlier.isEnabled = (i ?? 0) > 0
        later.isEnabled = i.map { $0 + 1 < draft.favorites.count } ?? false
        mode.title = draft.favoritesOnly ? style.l("恢复全部功能", "Restore All Tools") : style.l("移除不常用", "Remove Unused")
        heading.stringValue = draft.displayName(selected, style)
        restoreOne.isHidden = draft.enabled(selected)
        heading.toolTip = draft.displayName(selected, style) + draft.hint(selected)
        heading.setAccessibilityHelp(commandHelp(selected))
        editConfirmation.isHidden = selected != .simulate
        let confirmation = draft.typingConfirmation?.label ?? "—"
        editConfirmation.title = settingConfirmation ? style.l("改为编辑启动键", "Edit start shortcut") :
            style.l("编辑确认键  \(confirmation)", "Edit confirmation  \(confirmation)")
        if settingConfirmation { heading.stringValue = style.l("确认输入", "Confirm typing") }
        clear.isEnabled = settingConfirmation ? draft.typingConfirmation != nil : !draft[selected].isEmpty
        note.stringValue = ""
    }

    private func refreshBinding() {
        let key = settingConfirmation ? draft.typingConfirmation : draft[selected].first
        let mask = key?.mask ?? UInt32(controlKey)
        for (i, bit) in KeyChord.modifiers.enumerated() {
            modifiers.setSelected(mask & bit != 0, forSegment: i)
        }
        keyPicker.selectItem(withTitle: key?.name ?? "—")
        modifiers.setAccessibilityLabel(heading.stringValue)
        keyPicker.setAccessibilityLabel(heading.stringValue)
        let help = style.l("选新组合会替换原快捷键，选「—」可清除。", "Pick a new combination to replace the shortcut or choose — to clear it.")
        modifiers.setAccessibilityHelp(help)
        keyPicker.setAccessibilityHelp(help)
    }

    func read() -> Shortcuts {
        var value = draft
        if renameField.superview != nil { value.rename(selected, in: style, to: renameField.stringValue) }
        value.followShape = followShape.state == .on
        guard let name = keyPicker.titleOfSelectedItem, name != "—" else {
            if settingConfirmation { value.typingConfirmation = nil }
            else { value[selected] = [] }
            return value
        }
        var mask: UInt32 = 0
        for (i, bit) in KeyChord.modifiers.enumerated() where modifiers.isSelected(forSegment: i) { mask |= bit }
        if settingConfirmation { value.typingConfirmation = KeyChord(name, mask) }
        else { value[selected] = [KeyChord(name, mask)] }
        return value
    }
    @objc private func bindingChanged() {
        draft = read()
        refreshCommands()
    }
    @objc private func selectCommand(_ sender: NSButton) {
        draft = read()
        settingConfirmation = false
        selected = LeftyCommand.allCases[sender.tag]
        display(draft)
    }
    @objc private func togglePin(_ sender: NSButton) {
        draft = read()
        let command = LeftyCommand.allCases[sender.tag]
        let add = !draft.favorites.contains(command)
        for item in batch.group(command, in: visibleCommands) where draft.favorites.contains(item) != add {
            draft.toggleFavorite(item)
        }
        batch.clear()
        refreshCommands()
    }
    @objc private func moveFavorite(_ sender: NSButton) {
        guard let i = draft.favorites.firstIndex(of: selected) else { return }
        let j = i + (sender === earlier ? -1 : 1)
        guard draft.favorites.indices.contains(j) else { return }
        draft.favorites.swapAt(i, j)
        refreshCommands()
    }
    @objc func clearKey() {
        draft = read()
        if settingConfirmation { draft.typingConfirmation = nil }
        else { draft[selected] = [] }
        display(draft)
    }
    @objc func resetKeys() { settingConfirmation = false; display(Shortcuts()) }
    @objc func switchKey() {
        guard selected == .simulate else { return }
        draft = read()
        settingConfirmation.toggle()
        display(draft)
    }
    @objc private func resetPositions() {
        draft.resetPositions()
        refreshCommands()
    }
    func moved(_ action: LeftyCommand, to point: CGPoint?) { draft.anchors[action.rawValue] = point }
    func syncLayout(_ current: Shortcuts) {
        draft = read()
        draft.syncLayout(current, since: original)
        original = current
        batch.clear()
        refreshCommands()
    }
    @objc private func dismiss() { close() }

    private func confirmRemoval() -> Bool {
        let alert = NSAlert()
        alert.window.appearance = window?.appearance
        alert.messageText = style.l("将移除所有未勾选的功能。",
                                    "All unchecked features will be removed.")
        alert.informativeText = style.l("未勾选的功能和快捷键会停用。草稿和自定义设置保留，可随时恢复全部功能。",
                                        "Unchecked tools and shortcuts will be disabled. Drafts and settings are kept. You can restore all tools later.")
        alert.addButton(withTitle: style.l("取消", "Cancel"))
        alert.addButton(withTitle: style.l("确认移除", "Remove"))
        return alert.runModal() == .alertSecondButtonReturn
    }
    @objc private func toggleFavoritesOnly() {
        var value = read()
        value.favoritesOnly.toggle()
        save(value, confirm: value.favoritesOnly)
    }
    @objc func restoreSelected() {
        guard !draft.enabled(selected) else { return }
        draft.toggleFavorite(selected)
        refreshCommands()
        commit()
    }
    @objc func commit() {
        let value = read()
        save(value, confirm: value.favoritesOnly && original.favorites.contains { !value.favorites.contains($0) })
    }
    private func save(_ value: Shortcuts, confirm: Bool) {
        if let problem = value.problem(style) { note.stringValue = problem; return }
        guard !confirm || confirmRemoval() else { return }
        if let problem = apply(value) { note.stringValue = problem }
        else { close() }
    }
}
