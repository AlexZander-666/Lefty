import AppKit
import ApplicationServices
import Carbon.HIToolbox

// Non-activating confirmation keeps the selected text field in the foreground.
private final class TypingPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

@MainActor
final class SimulatedTyping: NSObject {
    private var controls: NSPanel?
    private var operation: Task<Void, Never>?
    var isActive: Bool { controls != nil || operation != nil }
    private static weak var awaiting: SimulatedTyping?
    private static var generation: UInt32 = 0
    private var keyRef: EventHotKeyRef?
    private var keyID: UInt32 = 0
    private var promptKey: KeyChord?

    // An id belongs to one visible request. Never install the confirmation
    // in the permanent global map or accept a stale event from a prior draft.
    private func arm(_ key: KeyChord?) {
        guard let key, key.valid, Self.awaiting == nil else { return }
        Self.generation = (Self.generation &+ 1) & 0x3fff_ffff
        keyID = 0x8000_0000 | Self.generation
        let id = EventHotKeyID(signature: 0x4C756F42, id: keyID)
        guard RegisterEventHotKey(key.code, key.mask, id, GetApplicationEventTarget(), 0, &keyRef) == noErr else {
            keyRef = nil
            return
        }
        Self.awaiting = self
        promptKey = key
    }

    private func disarm() {
        if let keyRef { UnregisterEventHotKey(keyRef) }
        keyRef = nil
        promptKey = nil
        if Self.awaiting === self { Self.awaiting = nil }
    }

    static func handleConfirmation(_ id: UInt32) -> Bool {
        guard let owner = awaiting, owner.keyID == id, owner.keyRef != nil,
              owner.controls?.isVisible == true, owner.startButton.isEnabled else { return false }
        owner.confirm()
        return true
    }
    private var draft = ""
    private var notify: ((String) -> Void)?
    private var style = Appearance.standard
    private let startButton = NSButton(title: "", target: nil, action: nil)
    private let hint = NSTextField(wrappingLabelWithString: "")

    static func rejection(_ text: String, style: Appearance = .standard) -> String? {
        if text.isEmpty || text.utf16.count > 4096 {
            return style.l("请先写下 1 至 4096 个字符。", "Enter 1 to 4,096 characters first.")
        }
        if text.contains(where: { String($0).utf16.count > 20 }) {
            return style.l("请先移除过长的组合字符。", "Remove unusually long character sequences first.")
        }
        if text.rangeOfCharacter(from: .controlCharacters.union(.newlines)) != nil {
            return style.l("仅模拟单行文字，请先移除换行、制表符和控制字符。",
                           "Use one line of text without tabs, line breaks or control characters.")
        }
        return nil
    }

    func start(text: String, style: Appearance, owner: NSWindow, confirmationKey: KeyChord?, status: @escaping (String) -> Void) {
        cancel()
        self.style = style
        if let error = Self.rejection(text, style: style) { status(error); return }
        guard AXIsProcessTrusted() else {
            status(style.l("请先在系统设置的「隐私与安全性 → 辅助功能」中允许左助。",
                           "Allow Lefty in System Settings → Privacy & Security → Accessibility."))
            return
        }
        draft = text
        notify = status
        arm(confirmationKey)
        let panel = confirmation(at: owner.frame.origin)
        panel.setFrame(panel.constrainFrameRect(panel.frame, to: owner.screen), display: true)
        controls = panel
        panel.orderFrontRegardless()
        operation = Task { [weak self] in
            try? await Task.sleep(nanoseconds: 30_000_000_000)
            if !Task.isCancelled {
                self?.finish(style.l("选择超时，已取消模拟输入。", "Selection timed out. Typing canceled."))
            }
        }
    }

    private func confirmation(at origin: NSPoint) -> NSPanel {
        let frame = NSRect(x: origin.x, y: origin.y - 145, width: 388, height: 104)
        let panel = TypingPanel(contentRect: frame, styleMask: [.titled, .nonactivatingPanel],
                                backing: .buffered, defer: false)
        panel.isReleasedWhenClosed = false
        panel.isFloatingPanel = true
        panel.hidesOnDeactivate = false
        panel.level = .floating
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.backgroundColor = style.paper
        panel.titlebarAppearsTransparent = true
        panel.title = LeftyCommand.simulate.name(style)
        panel.titleVisibility = .hidden
        if let chord = promptKey {
            hint.stringValue = style.l("按 \(chord.label) 进行输入", "Press \(chord.label) to type")
        } else {
            hint.stringValue = style.l("点 ✓ 进行输入", "Click ✓ to type")
        }
        hint.textColor = style.ink
        hint.frame = NSRect(x: 18, y: 52, width: 352, height: 42)
        startButton.title = style.l("确认输入", "Confirm typing")
        startButton.image = NSImage(systemSymbolName: "checkmark", accessibilityDescription: startButton.title)
        startButton.imagePosition = .imageOnly
        startButton.contentTintColor = style.onAccent
        startButton.toolTip = startButton.title
        startButton.setAccessibilityLabel(startButton.title)
        startButton.target = self
        startButton.action = #selector(confirm)
        startButton.frame = NSRect(x: 232, y: 12, width: 140, height: 32)
        startButton.isBordered = false
        startButton.wantsLayer = true
        startButton.layer?.backgroundColor = style.accent.cgColor
        startButton.roundSurface(15)
        startButton.attributedTitle = NSAttributedString(string: startButton.title,
            attributes: [.foregroundColor: style.onAccent, .font: NSFont.systemFont(ofSize: 13, weight: .medium)])
        startButton.alphaValue = 1
        startButton.isEnabled = true
        let stop = NSButton(title: style.l("停止", "Stop"), target: self, action: #selector(cancel))
        stop.frame = NSRect(x: 130, y: 12, width: 94, height: 32)
        stop.isBordered = false
        stop.image = NSImage(systemSymbolName: "stop.fill", accessibilityDescription: stop.title)
        stop.imagePosition = .imageOnly
        stop.toolTip = stop.title
        stop.setAccessibilityLabel(stop.title)
        stop.contentTintColor = style.ink
        panel.contentView?.addSubview(hint)
        panel.contentView?.addSubview(startButton)
        panel.contentView?.addSubview(stop)
        return panel
    }

    @objc func cancel() {
        finish(style.l("模拟输入已停止，请核对目标内容。", "Typing stopped. Check the target field."))
    }
    private func finish(_ result: String) {
        disarm()
        operation?.cancel()
        operation = nil
        controls?.close()
        controls = nil
        draft = ""
        let update = notify
        notify = nil
        update?(result)
    }

    private static func field(for pid: pid_t) -> AXUIElement? {
        guard pid != ProcessInfo.processInfo.processIdentifier,
              NSWorkspace.shared.frontmostApplication?.processIdentifier == pid else { return nil }
        let app = AXUIElementCreateApplication(pid)
        guard AXUIElementSetMessagingTimeout(app, 0.25) == .success else { return nil }
        func read(_ element: AXUIElement, _ name: String) -> CFTypeRef? {
            var result: CFTypeRef?
            return AXUIElementCopyAttributeValue(element, name as CFString, &result) == .success ? result : nil
        }
        guard let raw = read(app, kAXFocusedUIElementAttribute),
              CFGetTypeID(raw) == AXUIElementGetTypeID() else { return nil }
        let field = raw as! AXUIElement
        guard AXUIElementSetMessagingTimeout(field, 0.25) == .success else { return nil }
        var editable = DarwinBoolean(false)
        var owner: pid_t = 0
        var subrole: CFTypeRef?
        let subroleStatus = AXUIElementCopyAttributeValue(field, kAXSubroleAttribute as CFString, &subrole)
        guard subroleStatus == .noValue || subroleStatus == .attributeUnsupported ||
              (subroleStatus == .success && subrole is String && subrole as? String != kAXSecureTextFieldSubrole)
              else { return nil }
        guard AXUIElementGetPid(field, &owner) == .success, owner == pid,
              let role = read(field, kAXRoleAttribute) as? String,
              role == kAXTextFieldRole || role == kAXTextAreaRole,
              read(field, kAXEnabledAttribute) as? Bool == true,
              read(field, kAXFocusedAttribute) as? Bool == true,
              AXUIElementIsAttributeSettable(field, kAXValueAttribute as CFString, &editable) == .success,
              editable.boolValue else { return nil }
        return field
    }

    @objc private func confirm() {
        guard let pid = NSWorkspace.shared.frontmostApplication?.processIdentifier,
              let initial = Self.field(for: pid) else {
            hint.stringValue = style.l("无法核实目标，请选中其他应用的普通可编辑文本框。",
                                       "Choose a regular, editable text field in another app.")
            return
        }
        disarm()
        operation?.cancel()
        startButton.isEnabled = false
        startButton.alphaValue = 0.5
        hint.stringValue = style.l("正在输入…", "Typing…")
        operation = Task { [weak self] in
            guard let self else { return }
            for _ in 0..<50 {
                if NSEvent.modifierFlags.intersection([.command,.control,.option,.shift]).isEmpty { break }
                guard !Task.isCancelled, let current = Self.field(for: pid), CFEqual(initial, current) else {
                    if !Task.isCancelled { self.cancel() }
                    return
                }
                try? await Task.sleep(nanoseconds: 30_000_000)
            }
            for character in self.draft {
                try? await Task.sleep(nanoseconds: 45_000_000)
                if Task.isCancelled { return }
                let units = Array(String(character).utf16)
                guard units.count <= 20, let current = Self.field(for: pid), CFEqual(initial, current),
                      NSEvent.modifierFlags.intersection([.command, .control, .option, .shift]).isEmpty,
                      NSWorkspace.shared.frontmostApplication?.processIdentifier == pid,
                      let down = CGEvent(keyboardEventSource: nil, virtualKey: 0, keyDown: true),
                      let up = CGEvent(keyboardEventSource: nil, virtualKey: 0, keyDown: false) else {
                    self.cancel()
                    return
                }
                for event in [down, up] {
                    event.flags = []
                    event.keyboardSetUnicodeString(stringLength: units.count, unicodeString: units)
                    event.postToPid(pid)
                }
            }
            // Posting events does not prove what the destination accepted.
            self.finish("")
        }
    }

    // Inspect only a local, hidden panel. No permission check or event is sent.
    fileprivate static func checkConfirmation(_ style: Appearance) -> Bool {
        let fixture = SimulatedTyping()
        fixture.style = style
        fixture.promptKey = KeyChord("5")
        let panel = fixture.confirmation(at: .zero)
        guard let view = panel.contentView else { return false }
        let valid = !panel.canBecomeKey && !panel.canBecomeMain && !panel.isVisible &&
            panel.title == LeftyCommand.simulate.name(style) && fixture.hint.stringValue == style.l("按 ⌃5 进行输入", "Press ⌃5 to type") &&
            fixture.startButton.imagePosition == .imageOnly && fixture.startButton.image != nil &&
            fixture.startButton.title == style.l("确认输入", "Confirm typing") &&
            fixture.startButton.target === fixture && fixture.startButton.action == #selector(SimulatedTyping.confirm) &&
            fixture.startButton.keyEquivalent.isEmpty &&
            view.subviews.allSatisfy { view.bounds.contains($0.frame) }
        var results: [String] = []
        fixture.notify = { results.append($0) }
        fixture.controls = panel
        fixture.draft = "sample"
        fixture.finish("")
        fixture.cancel()
        return valid && results == [""] && fixture.controls == nil && fixture.draft.isEmpty && fixture.notify == nil
    }
}

@MainActor
func simulationChecks() throws {
    guard SimulatedTyping.rejection("") != nil,
          SimulatedTyping.rejection("中文 👋") == nil,
          SimulatedTyping.rejection("a\rb") != nil,
          SimulatedTyping.rejection("a\tb") != nil,
          SimulatedTyping.rejection("a" + String(repeating: "\u{301}", count: 21)) != nil,
          SimulatedTyping.rejection(String(repeating: "a", count: 4097)) != nil else {
        throw NSError(domain: "TypingChecks", code: 1)
    }
    print("PASS typing admission, length and control character checks")
    for english in [false, true] {
        var style = Appearance.standard
        style.english = english
        guard SimulatedTyping.rejection("Test", style: style) == nil,
              let denied = SimulatedTyping.rejection("test\n", style: style),
              denied.contains(style.l("单行", "one line")) else {
            throw NSError(domain: "TypingChecks", code: 2)
        }
        for theme in 0...2 {
            style.dark = theme == 1
            style.ivory = theme == 2
            guard SimulatedTyping.checkConfirmation(style) else { throw NSError(domain: "TypingChecks", code: 3) }
        }
    }
    print("PASS bilingual, non-activating confirmation layouts in three themes")
}
