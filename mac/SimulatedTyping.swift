import AppKit
import ApplicationServices

// Non-activating confirmation keeps the selected text field in the foreground.
private final class TypingPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

@MainActor
final class SimulatedTyping: NSObject {
    private var controls: NSPanel?
    private var operation: Task<Void, Never>?
    private var draft = ""
    private var notify: ((String) -> Void)?
    private let startButton = NSButton(title: "确认输入", target: nil, action: nil)
    private let hint = NSTextField(labelWithString: "")

    static func rejection(_ text: String, pro: Bool) -> String? {
        if !pro { return "模拟键盘输入仅限 Pro。可在外观中开启 Pro 预览。" }
        if text.isEmpty || text.utf16.count > 4096 { return "请先写下 1 至 4096 个字符。" }
        if text.contains(where: { String($0).utf16.count > 20 }) { return "请先移除过长的组合字符。" }
        if text.rangeOfCharacter(from: .controlCharacters.union(.newlines)) != nil {
            return "仅模拟单行文字，请先移除换行、制表符和控制字符。"
        }
        return nil
    }

    func start(text: String, pro: Bool, owner: NSWindow, status: @escaping (String) -> Void) {
        cancel()
        if let error = Self.rejection(text, pro: pro) { status(error); return }
        guard AXIsProcessTrusted() else {
            status("请先在系统设置的「隐私与安全性 → 辅助功能」中允许落笔。")
            return
        }
        draft = text
        notify = status
        let frame = NSRect(x: owner.frame.minX, y: owner.frame.minY - 98, width: 370, height: 90)
        let panel = TypingPanel(contentRect: frame, styleMask: [.titled, .nonactivatingPanel],
                                backing: .buffered, defer: false)
        panel.isReleasedWhenClosed = false
        panel.isFloatingPanel = true
        panel.hidesOnDeactivate = false
        panel.level = .floating
        panel.title = "模拟键盘输入 · Pro"
        hint.stringValue = "先点目标输入框，再确认逐字输入 \(text.count) 个字符。"
        hint.frame = NSRect(x: 16, y: 53, width: 340, height: 22)
        startButton.target = self
        startButton.action = #selector(confirm)
        startButton.frame = NSRect(x: 247, y: 10, width: 110, height: 32)
        startButton.isEnabled = true
        let stop = NSButton(title: "停止", target: self, action: #selector(cancel))
        stop.frame = NSRect(x: 146, y: 10, width: 98, height: 32)
        panel.contentView?.addSubview(hint)
        panel.contentView?.addSubview(startButton)
        panel.contentView?.addSubview(stop)
        panel.setFrame(panel.constrainFrameRect(panel.frame, to: owner.screen), display: true)
        controls = panel
        panel.orderFrontRegardless()
        operation = Task { [weak self] in
            try? await Task.sleep(nanoseconds: 30_000_000_000)
            if !Task.isCancelled { self?.finish("选择超时，已取消模拟输入。") }
        }
    }

    @objc func cancel() { finish("模拟输入已停止，请核对目标内容。") }
    private func finish(_ result: String) {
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
            hint.stringValue = "无法核实目标，请选中其他应用的普通可编辑文本框。"
            return
        }
        operation?.cancel()
        startButton.isEnabled = false
        hint.stringValue = "正在逐字输入，切换焦点或点击停止可中断。"
        operation = Task { [weak self] in
            guard let self else { return }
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
            self.finish("模拟输入结束，请核对目标内容。")
        }
    }
}

@MainActor
func simulationChecks() throws {
    guard SimulatedTyping.rejection("草稿", pro: false) != nil,
          SimulatedTyping.rejection("中文 👋", pro: true) == nil,
          SimulatedTyping.rejection("a\rb", pro: true) != nil,
          SimulatedTyping.rejection("a\tb", pro: true) != nil,
          SimulatedTyping.rejection("a" + String(repeating: "\u{301}", count: 21), pro: true) != nil,
          SimulatedTyping.rejection(String(repeating: "a", count: 4097), pro: true) != nil else {
        throw NSError(domain: "TypingChecks", code: 1)
    }
    print("PASS Pro typing admission, length and control character checks")
}
