import AppKit
import Carbon.HIToolbox

struct KeyChord: Codable, Hashable {
    static let names = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ".map(String.init)
    private static let codes = [
        kVK_ANSI_0, kVK_ANSI_1, kVK_ANSI_2, kVK_ANSI_3, kVK_ANSI_4, kVK_ANSI_5, kVK_ANSI_6, kVK_ANSI_7, kVK_ANSI_8, kVK_ANSI_9,
        kVK_ANSI_A, kVK_ANSI_B, kVK_ANSI_C, kVK_ANSI_D, kVK_ANSI_E, kVK_ANSI_F, kVK_ANSI_G, kVK_ANSI_H,
        kVK_ANSI_I, kVK_ANSI_J, kVK_ANSI_K, kVK_ANSI_L, kVK_ANSI_M, kVK_ANSI_N, kVK_ANSI_O, kVK_ANSI_P,
        kVK_ANSI_Q, kVK_ANSI_R, kVK_ANSI_S, kVK_ANSI_T, kVK_ANSI_U, kVK_ANSI_V, kVK_ANSI_W, kVK_ANSI_X, kVK_ANSI_Y, kVK_ANSI_Z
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

enum LocalShortcut: String, CaseIterable {
    case appearance = "W", revise = "R", workspace = "Q"
}

struct Shortcuts: Codable, Equatable {
    private static let storage = "Luobi.keys.v1"
    var write = KeyChord("1")
    var recent = KeyChord("2")
    var workspace = KeyChord("3")
    var scan = KeyChord("4")
    var save = KeyChord("S")
    static let defaultVoice = KeyChord("A", UInt32(controlKey | shiftKey))
    var voiceOverride: KeyChord?
    var voice: KeyChord { voiceOverride ?? Self.defaultVoice }
    var localVoice: KeyChord? { (global + [save]).contains(voice) ? nil : voice }
    var global: [KeyChord] { [write, recent, workspace, scan] }
    var all: [KeyChord] { global + [save, voice] }

    // An older custom binding takes priority. Keep the menu/button route for
    // the local command and omit its shortcut from labels until it is free.
    func local(_ action: LocalShortcut) -> KeyChord? {
        let chord = KeyChord(action.rawValue)
        return all.contains(chord) ? nil : chord
    }
    func hint(_ action: LocalShortcut) -> String {
        local(action).map { "  " + $0.label } ?? ""
    }

    func problem(_ style: Appearance, keeping current: Shortcuts? = nil) -> String? {
        if !all.allSatisfy(\.valid) {
            return style.l("每项至少选择 Ctrl、Option 或 Cmd 中的一种。", "Each shortcut needs Ctrl, Option or Cmd.")
        }
        let legacyVoice = voiceOverride == nil && current?.voiceOverride == nil && current != nil &&
            current?.localVoice == nil && localVoice == nil && current?.all.firstIndex(of: voice) == all.firstIndex(of: voice)
        if Set(all).count != all.count - (legacyVoice ? 1 : 0) {
            return style.l("快捷键重复，请为每项选择不同的组合。", "Assign a different shortcut to each action.")
        }
        if all.contains(where: { $0.mask == UInt32(cmdKey) && "ACVXZQWHME1".contains($0.name) }) {
            return style.l("请避开编辑和窗口常用快捷键。", "Choose a shortcut that won’t override standard editing or window commands.")
        }
        for (i, key) in all.enumerated() where current?.all[i] != key {
            if LocalShortcut.allCases.contains(where: { KeyChord($0.rawValue) == key }) {
                return style.l("\(key.label) 已用于面板操作，请换一个组合。",
                               "\(key.label) is used by a panel command. Choose another shortcut.")
            }
        }
        return nil
    }

    static func decode(_ data: Data?) -> Shortcuts {
        if let data = data, data.count <= 2048, let value = try? JSONDecoder().decode(Self.self, from: data),
           value.problem(.standard, keeping: value) == nil { return value }
        return Shortcuts()
    }
    static func load() -> Shortcuts { decode(UserDefaults.standard.data(forKey: storage)) }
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

@MainActor
final class ShortcutEditor: NSWindowController {
    private let style: Appearance
    private let original: Shortcuts
    private let apply: (Shortcuts) -> String?
    private let note = NSTextField(wrappingLabelWithString: "")
    private var groups: [NSSegmentedControl] = []
    private var menus: [NSPopUpButton] = []

    init(style: Appearance, current: Shortcuts, apply: @escaping (Shortcuts) -> String?) {
        self.style = style
        original = current
        self.apply = apply
        let panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 540, height: 448),
                            styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.title = style.l("快捷键", "Keyboard Shortcuts")
        panel.level = .floating
        panel.isReleasedWhenClosed = false
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.titlebarAppearsTransparent = true
        panel.backgroundColor = style.paper
        panel.center()
        let view = ShortcutPaper(frame: NSRect(x: 0, y: 0, width: 540, height: 448))
        panel.contentView = view
        let heading = NSTextField(labelWithString: panel.title)
        heading.font = .systemFont(ofSize: 21, weight: .semibold)
        heading.textColor = style.ink
        heading.frame = NSRect(x: 24, y: 398, width: 490, height: 30)
        view.addSubview(heading)
        let labels = [style.l("快写", "Quick Note"), style.l("最近记录", "Recent Notes"),
                      style.l("工作台", "Workspace"), style.l("屏幕取词", "Capture Text"), style.l("快写内保存", "Save Quick Note"),
                      style.l("窗口内听写", "Dictate in Editor")]
        for (index, name) in labels.enumerated() {
            let y = CGFloat(354 - index * 44)
            let label = NSTextField(labelWithString: name)
            label.textColor = style.ink
            label.frame = NSRect(x: 24, y: y + 2, width: 126, height: 22)
            view.addSubview(label)
            let group = ModifierGroup(labels: ["Ctrl", "Option", "Cmd", "Shift"], trackingMode: .selectAny,
                                      target: nil, action: nil)
            group.style = style
            group.frame = NSRect(x: 151, y: y, width: 276, height: 28)
            group.segmentDistribution = .fillEqually
            group.setAccessibilityLabel(name)
            view.addSubview(group)
            groups.append(group)
            let menu = KeyMenu(frame: NSRect(x: 439, y: y, width: 79, height: 28), pullsDown: false)
            menu.style = style
            menu.addItems(withTitles: KeyChord.names)
            menu.setAccessibilityLabel(name)
            view.addSubview(menu)
            menus.append(menu)
        }
        note.font = .systemFont(ofSize: 12)
        note.textColor = style.secondary
        note.frame = NSRect(x: 24, y: 62, width: 492, height: 50)
        view.addSubview(note)
        func action(_ title: String, x: CGFloat, width: CGFloat, selector: Selector, primary: Bool = false) {
            let button = NSButton(title: title, target: self, action: selector)
            button.frame = NSRect(x: x, y: 17, width: width, height: 32)
            button.isBordered = false
            button.wantsLayer = true
            button.layer?.cornerRadius = 10
            button.layer?.backgroundColor = primary ? style.accent.cgColor : style.layer.cgColor
            button.attributedTitle = NSAttributedString(string: title, attributes: [
                .font: NSFont.systemFont(ofSize: 13, weight: .medium), .foregroundColor: primary ? style.onAccent : style.ink
            ])
            view.addSubview(button)
        }
        action(style.l("恢复默认", "Restore Defaults"), x: 24, width: 139, selector: #selector(resetKeys))
        action(style.l("取消", "Cancel"), x: 325, width: 86, selector: #selector(dismiss))
        action(style.l("应用", "Apply"), x: 421, width: 95, selector: #selector(commit), primary: true)
        display(current)
    }
    required init?(coder: NSCoder) { fatalError() }

    func display(_ value: Shortcuts) {
        for (i, key) in value.all.enumerated() {
            menus[i].selectItem(withTitle: key.name)
            menus[i].needsDisplay = true
            for (j, mask) in KeyChord.modifiers.enumerated() {
                groups[i].setSelected(key.mask & mask != 0, forSegment: j)
            }
            groups[i].needsDisplay = true
        }
        note.stringValue = style.l("前四项为全局快捷键。Ctrl 加数字可能与切换桌面冲突。面板预留 ⌃Q、⌃W、⌃R，旧版自定义键优先。",
                                   "The first four are global. Ctrl + number may switch desktops. Panels reserve ⌃Q, ⌃W and ⌃R. Existing custom keys take priority.")
        if value.localVoice == nil {
            note.stringValue = style.l("原有快捷键与听写重复。请更改听写快捷键，或点编辑器内的麦克风。", "An existing shortcut overrides dictation. Change the dictation shortcut or click the microphone in the editor.")
        }
    }
    func read() -> Shortcuts {
        let keys: [KeyChord] = groups.enumerated().map { i, group in
            var mask: UInt32 = 0
            for (j, bit) in KeyChord.modifiers.enumerated() where group.isSelected(forSegment: j) { mask |= bit }
            return KeyChord(menus[i].titleOfSelectedItem ?? "", mask)
        }
        return Shortcuts(write: keys[0], recent: keys[1], workspace: keys[2], scan: keys[3], save: keys[4],
                         voiceOverride: keys[5] == Shortcuts.defaultVoice ? nil : keys[5])
    }
    @objc func resetKeys() { display(Shortcuts()) }
    @objc private func dismiss() { close() }
    @objc func commit() {
        let value = read()
        if let problem = value.problem(style, keeping: original) ?? apply(value) { note.stringValue = problem }
        else { close() }
    }
}
