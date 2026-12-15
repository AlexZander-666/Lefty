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
    case revise, simulate, pin, undo, clear, copy, hide, guide, restore
    case comma, wrap, trim, pinCapture, copyImage, copyText, annotate, readTable, restoreText
    case stitch, splitRows, splitColumns, saveCapture, readQR

    enum Scope { case global, quick, recent, editors, correction, capture }
    var menuOnly: Bool {
        switch self {
        case .voicePacks, .tutorial, .updates, .restore:
            return true
        default: return false
        }
    }

    static let captureTools: [Self] = [.recordGIF, .recordAPNG, .recordScreen, .editClipboard, .pinClipboard,
                                       .pinText, .arrangePins, .whiteboard]
    var isCaptureEntry: Bool { self == .scan || Self.captureTools.contains(self) }
    static let header: [Self] = [.appearance, .pin, .settings]
    var inMore: Bool {
        parent == nil && self != .workspace && self != .save && !isCaptureEntry && !Self.header.contains(self)
    }

    var scope: Scope {
        switch self {
        case .write, .recent, .workspace, .scan, .editClipboard, .pinClipboard, .pinText, .arrangePins,
             .whiteboard, .recordGIF, .recordAPNG, .recordScreen, .settings, .tutorial, .voicePacks, .updates:
            return .global
        case .showWorkspace: return .quick
        case .copyRecent, .clearRecent: return .recent
        case .voice, .appearance, .save, .revise, .simulate, .pin, .undo, .clear, .copy, .hide, .guide, .restore:
            return .editors
        case .comma, .wrap, .trim: return .correction
        case .pinCapture, .copyImage, .copyText, .annotate, .readTable, .restoreText,
             .stitch, .splitRows, .splitColumns, .saveCapture, .readQR: return .capture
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
        case .recordScreen: return l("打开系统录屏工具", "macOS Recording")
        case .settings: return l("常用功能与快捷键", "Favorites & Shortcuts")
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
        case .copy: return l("复制草稿", "Copy Draft")
        case .hide: return l("收起工作台", "Hide Workspace")
        case .guide: return l("使用指南", "Quick Guide")
        case .restore: return l("恢复默认外观", "Reset Appearance")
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
        case .settings: return "gearshape"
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
        case .copy: return "doc.on.doc"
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
        }
    }
}

struct Shortcuts: Codable, Equatable {
    private static let storage = "Luobi.keys.v2"
    private var bindings: [String: [KeyChord]] = [
        "write": [KeyChord("1")], "recent": [KeyChord("2")], "workspace": [KeyChord("3")],
        "scan": [KeyChord("4")], "save": [KeyChord("S")], "voice": [KeyChord("W")],
        "appearance": [KeyChord("R")], "revise": [KeyChord("E")], "showWorkspace": [KeyChord("Q")],
        "copy": [KeyChord("D")], "simulate": [KeyChord("F")]
    ]
    var favorites: [LeftyCommand] = [.voice, .scan, .revise]
    private var headerOrder: [LeftyCommand]?
    private var groupedCaptureIndex: Int?
    var header: [LeftyCommand] {
        let defaults = LeftyCommand.header
        guard let order = headerOrder, order.count == defaults.count, Set(order) == Set(defaults) else { return defaults }
        return order
    }
    var toolbar: [LeftyCommand] {
        var actions = favorites.filter { $0 == .scan || ($0.inMore && !$0.menuOnly) }
        if !actions.contains(.scan) && (enabled(.scan) || LeftyCommand.captureTools.contains(where: enabled)) {
            actions.insert(.scan, at: min(actions.count, max(0, groupedCaptureIndex ?? 0)))
        }
        return actions
    }
    mutating func moveIcon(_ source: LeftyCommand, to target: LeftyCommand) {
        let top = header.contains(source)
        var order = top ? header : toolbar
        guard source != target, let from = order.firstIndex(of: source), let to = order.firstIndex(of: target),
              (!top || (enabled(source) && enabled(target))) else { return }
        order.remove(at: from)
        order.insert(source, at: to)
        if top { headerOrder = order; return }
        // A recording-only setup still shows a grouped icon. Moving it must never enable OCR.
        if !favorites.contains(.scan), let index = order.firstIndex(of: .scan) {
            groupedCaptureIndex = index
            order.remove(at: index)
        }
        let slots = favorites.indices.filter { order.contains(favorites[$0]) }
        for (index, action) in zip(slots, order) { favorites[index] = action }
    }
    var favoritesOnly = false
    var followShape = true
    var anchors: [String: CGPoint] = [:]
    mutating func toggleFavorite(_ command: LeftyCommand) {
        if favorites.contains(command) {
            favorites.removeAll { $0 == command || $0.parent == command }
        } else {
            if let parent = command.parent, !favorites.contains(parent) { favorites.append(parent) }
            favorites.append(command)
        }
    }
    func enabled(_ command: LeftyCommand) -> Bool {
        !favoritesOnly || command == .settings || favorites.contains(command)
    }
    subscript(_ command: LeftyCommand) -> [KeyChord] {
        get { bindings[command.rawValue] ?? [] }
        set { bindings[command.rawValue] = newValue.isEmpty ? nil : newValue }
    }
    var localVoice: KeyChord? { enabled(.voice) ? self[.voice].first : nil }
    var global: [KeyChord] { LeftyCommand.allCases.filter { $0.scope == .global && enabled($0) }.flatMap { self[$0] } }
    func globalCommand(_ id: UInt32) -> LeftyCommand? {
        LeftyCommand.allCases.first { enabled($0) && $0.scope == .global && self[$0].contains { $0.id == id } }
    }
    func matches(_ command: LeftyCommand, _ key: UInt16, _ flags: NSEvent.ModifierFlags) -> Bool {
        enabled(command) && self[command].contains { $0.matches(key, flags) }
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
        guard bindings.keys.allSatisfy({ LeftyCommand(rawValue: $0) != nil }),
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
                    return style.l("「\(action.name(style))」需要 Ctrl、Option 或 Cmd。",
                                   "\(action.name(style)) needs Ctrl, Option or Cmd.")
                }
                if let other = taken[key] {
                    return style.l("\(key.label) 重复。请检查「\(other.name(style))」和「\(action.name(style))」。",
                                   "\(key.label) is assigned twice. Check \(other.name(style)) and \(action.name(style)).")
                }
                if key.mask == UInt32(cmdKey) && "ACVXZQWHME1".contains(key.name) ||
                   key.mask == UInt32(cmdKey | shiftKey) && "ZQ345".contains(key.name) {
                    return style.l("\(key.label) 已用于系统或编辑操作。", "\(key.label) is reserved for editing or macOS.")
                }
                taken[key] = action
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
        if let value = try? decoder.decode(Self.self, from: data) {
            return value.problem(.standard) == nil ? value : defaults
        }
        guard let old = try? decoder.decode(Legacy.self, from: data) else { return defaults }
        var value = defaults
        value[.write] = [old.write]
        value[.recent] = [old.recent]
        value[.workspace] = [old.workspace]
        value[.scan] = [old.scan]
        value[.save] = [old.save]
        var occupied = Set(value.global + value[.save])
        if let voice = old.voiceOverride { value[.voice] = [voice] }
        for action in [LeftyCommand.voice, .appearance, .revise, .showWorkspace, .copy, .simulate] {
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
private final class ShortcutPaper: NSView {
    override func draw(_ dirtyRect: NSRect) {
        (window?.backgroundColor ?? .windowBackgroundColor).setFill()
        dirtyRect.fill()
    }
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
            NSBezierPath(roundedRect: box, xRadius: 8, yRadius: 8).fill()
            drawKeyLabel(label(forSegment: i) ?? "", box: box, ink: selected ? style.paper : style.ink)
        }
    }
}

private final class KeyMenu: NSPopUpButton {
    var style = Appearance.standard
    override func draw(_ dirtyRect: NSRect) {
        style.layer.setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 8, yRadius: 8).fill()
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
    private let original: Shortcuts
    private let apply: (Shortcuts) -> String?
    private var draft: Shortcuts
    private var selected = LeftyCommand.write
    private let commands = CommandList()
    private let rows = CommandList()
    private let heading = NSTextField(labelWithString: "")
    private let scope = NSTextField(labelWithString: "")
    private let note = NSTextField(wrappingLabelWithString: "")
    private let mode = NSButton()
    private let restoreOne = NSButton()
    private let earlier = NSButton()
    private let later = NSButton()
    private let followShape = NSButton(checkboxWithTitle: "", target: nil, action: nil)
    private var groups: [NSSegmentedControl] = []
    private var menus: [NSPopUpButton] = []
    var closed: (() -> Void)?
    var manageVoice: (() -> Void)?

    init(style: Appearance, current: Shortcuts, apply: @escaping (Shortcuts) -> String?) {
        self.style = style
        original = current
        draft = current
        self.apply = apply
        let frame = NSRect(x: 0, y: 0, width: 700, height: 460)
        let panel = NSPanel(contentRect: frame, styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.title = LeftyCommand.settings.name(style)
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
        text(NSTextField(labelWithString: l("常用功能", "Favorites")), NSRect(x: 20, y: 417, width: 220, height: 28), 19)
        list(commands, NSRect(x: 18, y: 67, width: 246, height: 344))
        text(heading, NSRect(x: 278, y: 417, width: 255, height: 28), 19)
        button(l("重新添加", "Reinstall Tool"), 542, 415, 143, #selector(restoreSelected), restoreOne)
        text(scope, NSRect(x: 278, y: 390, width: 404, height: 24), 12, secondary: true)
        button(l("添加快捷键", "Add Shortcut"), 273, 349, 135, #selector(addKey))
        button(l("前移", "Move Up"), 470, 349, 100, #selector(moveFavorite(_:)), earlier)
        button(l("后移", "Move Down"), 568, 349, 115, #selector(moveFavorite(_:)), later)
        list(rows, NSRect(x: 276, y: 146, width: 412, height: 192))
        followShape.title = l("按钮贴合手绘轮廓", "Fit buttons to custom shapes")
        followShape.frame = NSRect(x: 278, y: 115, width: 244, height: 24)
        view.addSubview(followShape)
        button(l("重排按钮", "Reset Positions"), 534, 111, 148, #selector(resetPositions))
        text(note, NSRect(x: 278, y: 54, width: 398, height: 55), 13, secondary: true)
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

    func display(_ value: Shortcuts) {
        draft = value
        followShape.state = value.followShape ? .on : .off
        refreshCommands()
        refreshRows()
    }

    private func refreshCommands() {
        commands.subviews.forEach { $0.removeFromSuperview() }
        let all = LeftyCommand.allCases
        commands.frame.size = NSSize(width: 225, height: CGFloat(all.count * 34))
        for (i, action) in all.enumerated() {
            let y = CGFloat(i * 34)
            let check = NSButton(checkboxWithTitle: "", target: self, action: #selector(togglePin(_:)))
            check.setAccessibilityLabel(style.l("常用功能", "Favorite") + " " + action.name(style))
            check.frame = NSRect(x: 2, y: y + 5, width: 22, height: 24)
            check.tag = i
            check.state = draft.favorites.contains(action) ? .on : .off
            commands.addSubview(check)
            let name = action.name(style)
            let button = NSButton(title: name, target: self, action: #selector(selectCommand(_:)))
            button.frame = NSRect(x: 26, y: y + 2, width: 198, height: 30)
            button.tag = i
            button.isBordered = false
            button.alignment = .left
            button.wantsLayer = true
            button.layer?.cornerRadius = 7
            let active = selected == action
            button.layer?.backgroundColor = active ? style.layer.cgColor : NSColor.clear.cgColor
            let prefix = draft.favorites.firstIndex(of: action).map { "\($0 + 1) · " } ?? ""
            button.cell?.lineBreakMode = .byTruncatingMiddle
            button.attributedTitle = NSAttributedString(string: "  " + prefix + name + draft.hint(action), attributes: [
                .font: NSFont.systemFont(ofSize: 13, weight: active ? .semibold : .regular),
                .foregroundColor: draft.enabled(action) ? style.ink : style.secondary
            ])
            button.toolTip = name + draft.hint(action, all: true)
            if action.menuOnly { button.toolTip? += style.l(" · 工作台「更多」菜单", " · Workspace More menu") }
            if action.isCaptureEntry && action != .scan {
                button.toolTip? += style.l(" · 截图右下角", " · Capture controls")
            }
            commands.addSubview(button)
        }
        let i = draft.favorites.firstIndex(of: selected)
        earlier.isEnabled = (i ?? 0) > 0
        later.isEnabled = i.map { $0 + 1 < draft.favorites.count } ?? false
        mode.title = draft.favoritesOnly ? style.l("恢复全部功能", "Restore All Tools") : style.l("移除不常用", "Remove Unused")
        heading.stringValue = selected.name(style)
        restoreOne.isHidden = draft.enabled(selected)
        let l = style.l
        let whereActive: String
        switch selected.scope {
        case .global: whereActive = l("全局", "Global")
        case .editors: whereActive = l("快写和工作台内", "Quick Note and Workspace")
        case .quick: whereActive = l("快写内", "Quick Note only")
        case .recent: whereActive = l("最近记录内", "Recent Notes only")
        case .correction: whereActive = l("回改面板内", "Revise panel only")
        case .capture: whereActive = l("截图结果内", "Capture results only")
        }
        scope.stringValue = whereActive + (draft.enabled(selected) ? "" : l(" · 已移除", " · Removed"))
        note.stringValue = ""
    }

    private func refreshRows() {
        groups.removeAll()
        menus.removeAll()
        rows.subviews.forEach { $0.removeFromSuperview() }
        let keys = draft[selected]
        rows.frame.size = NSSize(width: 388, height: max(192, CGFloat(keys.count * 41)))
        if keys.isEmpty {
            let label = NSTextField(labelWithString: style.l("尚未设置快捷键", "No shortcuts assigned"))
            label.textColor = style.secondary
            label.frame = NSRect(x: 2, y: 8, width: 330, height: 24)
            rows.addSubview(label)
        }
        for (index, key) in keys.enumerated() {
            let y = CGFloat(index * 41 + 4)
            let group = ModifierGroup(labels: ["Ctrl", "Option", "Cmd", "Shift"], trackingMode: .selectAny,
                                      target: self, action: #selector(bindingChanged))
            group.style = style
            group.frame = NSRect(x: 0, y: y, width: 265, height: 29)
            group.segmentDistribution = .fillEqually
            group.setAccessibilityLabel(selected.name(style))
            for (j, mask) in KeyChord.modifiers.enumerated() { group.setSelected(key.mask & mask != 0, forSegment: j) }
            rows.addSubview(group)
            groups.append(group)
            let menu = KeyMenu(frame: NSRect(x: 273, y: y, width: 70, height: 29), pullsDown: false)
            menu.style = style
            menu.addItems(withTitles: KeyChord.names)
            menu.selectItem(withTitle: key.name)
            menu.target = self
            menu.action = #selector(bindingChanged)
            menu.setAccessibilityLabel(selected.name(style))
            rows.addSubview(menu)
            menus.append(menu)
            let remove = NSButton(title: "−", target: self, action: #selector(removeKey(_:)))
            remove.tag = index
            remove.frame = NSRect(x: 348, y: y, width: 38, height: 29)
            remove.setAccessibilityLabel(style.l("移除快捷键", "Remove shortcut") + " " + key.label)
            rows.addSubview(remove)
        }
        rows.scroll(.zero)
    }

    func read() -> Shortcuts {
        var value = draft
        value.followShape = followShape.state == .on
        value[selected] = groups.enumerated().map { i, group in
            var mask: UInt32 = 0
            for (j, bit) in KeyChord.modifiers.enumerated() where group.isSelected(forSegment: j) { mask |= bit }
            return KeyChord(menus[i].titleOfSelectedItem ?? "", mask)
        }
        return value
    }
    @objc private func bindingChanged() {
        draft = read()
        refreshCommands()
    }
    @objc private func selectCommand(_ sender: NSButton) {
        draft = read()
        selected = LeftyCommand.allCases[sender.tag]
        display(draft)
    }
    @objc private func togglePin(_ sender: NSButton) {
        draft = read()
        draft.toggleFavorite(LeftyCommand.allCases[sender.tag])
        refreshCommands()
    }
    @objc private func moveFavorite(_ sender: NSButton) {
        guard let i = draft.favorites.firstIndex(of: selected) else { return }
        let j = i + (sender === earlier ? -1 : 1)
        guard draft.favorites.indices.contains(j) else { return }
        draft.favorites.swapAt(i, j)
        refreshCommands()
    }
    @objc func addKey() {
        draft = read()
        draft[selected].append(KeyChord("A", 0))
        refreshRows()
        if let group = groups.last {
            group.scrollToVisible(group.bounds)
            window?.makeFirstResponder(group)
        }
    }
    @objc func removeKey(_ sender: NSButton) {
        draft = read()
        guard draft[selected].indices.contains(sender.tag) else { return }
        draft[selected].remove(at: sender.tag)
        refreshCommands()
        refreshRows()
    }
    @objc func resetKeys() { display(Shortcuts()) }
    @objc private func resetPositions() {
        draft.anchors.removeAll()
        note.stringValue = ""
    }
    func moved(_ action: LeftyCommand, to point: CGPoint?) { draft.anchors[action.rawValue] = point }
    func reordered(_ source: LeftyCommand, to target: LeftyCommand) {
        draft.moveIcon(source, to: target)
        refreshCommands()
    }
    @objc private func dismiss() { close() }

    private func confirmRemoval() -> Bool {
        let alert = NSAlert()
        alert.window.appearance = window?.appearance
        alert.messageText = style.l("这样会移除所有‘常用功能’以外的所有功能哦",
                                    "This will remove every tool outside Favorites.")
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
