import AppKit
import QuartzCore

@MainActor
enum LuobiMark {
    private static let asset = Bundle.main.url(forResource: "Mark", withExtension: "png").flatMap { NSImage(contentsOf: $0) }
    static var installed: Bool { asset != nil }
    static func template(_ side: CGFloat, label: String) -> NSImage? {
        let image = asset?.copy() as? NSImage ?? NSImage(systemSymbolName: "pencil.tip", accessibilityDescription: label)
        image?.size = NSSize(width: side, height: side)
        image?.isTemplate = true
        return image
    }
}

private final class QuickWindow: NSPanel {
    weak var owner: Quick?
    override var canBecomeKey: Bool { true }
    override func sendEvent(_ event: NSEvent) {
        if let owner = owner {
            if event.type == .leftMouseDown || event.type == .rightMouseDown { owner.cancelLaunch() }
            if event.type == .keyDown, owner.key(event.keyCode, modifiers: event.modifierFlags, repeated: event.isARepeat) { return }
            if event.type == .scrollWheel && owner.mode == .recent {
                if event.momentumPhase.isEmpty {
                    owner.wheel(event.scrollingDeltaY, precise: event.hasPreciseScrollingDeltas)
                }
                return
            }
        }
        super.sendEvent(event)
    }
}

private final class QuickHint: NSTextField {
    override func hitTest(_ point: NSPoint) -> NSView? { nil }
}

@MainActor
final class Quick: NSObject, NSTextViewDelegate {
    enum Mode { case write, recent }
    private let window = QuickWindow(contentRect: NSRect(x: 0, y: 0, width: 590, height: 60),
                                     styleMask: [.borderless], backing: .buffered, defer: false)
    private let glass = NSVisualEffectView()
    private let tint = NSView()
    private let highlight = CAGradientLayer()
    private let mark = NSImageView()
    private var launch: LaunchMark?
    var launching: Bool { launch != nil }
    private let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: 520, height: 32))
    private let hint = QuickHint(labelWithString: "")
    private let feedback = NSTextField(labelWithString: "")
    lazy var voice = VoiceControl(editor: editor) { [weak self] text in
        guard let self else { return }
        self.feedback.stringValue = text
        self.resize(center: false)
    }
    private var recentView: NSView?
    private var rows: [NSButton] = []
    private var wheelDelta: CGFloat = 0
    private(set) var style: Appearance
    private(set) var mode = Mode.write
    private(set) var history: [String] = []
    private(set) var selected = 0
    let editor = NSTextView(frame: NSRect(x: 0, y: 0, width: 520, height: 32))
    var panel: NSPanel { window }
    var hasDraft: Bool { !editor.string.isEmpty || !history.isEmpty }
    var shortcuts = Shortcuts() {
        didSet {
            updateHint()
            if mode == .recent && window.isVisible { prepare(.recent) }
        }
    }
    private let limit = 50
    var openStudio: (() -> Void)?
    var openWorkspace: (() -> Void)?
    var copy: (String) -> Bool = { text in
        let board = NSPasteboard.general
        board.clearContents()
        return board.setString(text, forType: .string)
    }

    init(style: Appearance) {
        self.style = style
        super.init()
        window.owner = self
        window.level = .floating
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = true
        window.isReleasedWhenClosed = false
        window.isRestorable = false
        window.hidesOnDeactivate = false
        window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        window.contentView = glass
        glass.material = .popover
        glass.blendingMode = .behindWindow
        glass.wantsLayer = true
        glass.layer?.cornerRadius = 16
        glass.layer?.cornerCurve = .continuous
        glass.layer?.masksToBounds = true
        glass.layer?.borderWidth = 1
        tint.wantsLayer = true
        tint.autoresizingMask = [.width, .height]
        glass.addSubview(tint)
        highlight.startPoint = CGPoint(x: 0.5, y: 1)
        highlight.endPoint = CGPoint(x: 0.5, y: 0)
        tint.layer?.addSublayer(highlight)
        mark.image = LuobiMark.template(21, label: "Zephyr")
        glass.addSubview(mark)
        glass.addSubview(voice.button)

        editor.delegate = self
        editor.drawsBackground = false
        editor.allowsUndo = true
        editor.isRichText = false
        editor.isVerticallyResizable = true
        editor.isHorizontallyResizable = false
        editor.minSize = .zero
        editor.maxSize = NSSize(width: CGFloat.greatestFiniteMagnitude, height: CGFloat.greatestFiniteMagnitude)
        editor.textContainer?.containerSize = editor.maxSize
        editor.textContainer?.widthTracksTextView = true
        editor.autoresizingMask = [.width]
        editor.font = .systemFont(ofSize: 19)
        editor.textContainerInset = NSSize(width: 0, height: 3)
        editor.isAutomaticQuoteSubstitutionEnabled = false
        editor.isAutomaticDashSubstitutionEnabled = false
        editor.isAutomaticTextReplacementEnabled = false
        editor.isAutomaticSpellingCorrectionEnabled = false
        scroll.drawsBackground = false
        scroll.documentView = editor
        hint.font = editor.font
        hint.lineBreakMode = .byTruncatingTail
        feedback.font = .systemFont(ofSize: 12)
        feedback.alignment = .center
        for child in [scroll, hint, feedback] as [NSView] { glass.addSubview(child) }
        apply(style)
    }

    func apply(_ value: Appearance) {
        style = value
        window.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        window.title = style.l("纸波纹快写", "Zephyr Quick Note")
        let opacity: CGFloat = NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency ? 1 : 0.60
        tint.layer?.backgroundColor = style.paper.withAlphaComponent(opacity).cgColor
        glass.layer?.borderColor = style.edge.withAlphaComponent(0.72).cgColor
        highlight.colors = [NSColor.white.withAlphaComponent(style.dark ? 0.075 : 0.16).cgColor,
                            NSColor.white.withAlphaComponent(0).cgColor]
        mark.contentTintColor = style.ink
        editor.textColor = style.ink
        editor.insertionPointColor = style.ink
        editor.setAccessibilityLabel(window.title)
        hint.textColor = style.secondary
        updateHint()
        feedback.textColor = style.secondary
        prepare(mode)
    }

    private func updateHint() {
        voice.configure(style, shortcuts, owner: self, action: #selector(dictate))
        let key = shortcuts.save.label
        hint.stringValue = style.l("此刻想记下什么？", "What’s on your mind?")
        let route = shortcuts.local(.workspace).map { style.l("按 \($0.label) 打开工作台。", "Press \($0.label) for the workspace.") } ?? ""
        editor.setAccessibilityHelp(style.l("按 \(key) 暂存，Esc 收起。", "Save with \(key). Escape hides the note. ") + route)
    }

    private func trim() {
        if history.count > limit { history.removeLast(history.count - limit) }
        selected = min(selected, max(0, history.count - 1))
    }

    func prepare(_ next: Mode) {
        voice.cancel()
        mode = next
        selected = 0
        wheelDelta = 0
        feedback.stringValue = ""
        recentView?.removeFromSuperview()
        recentView = nil
        rows.removeAll()
        scroll.isHidden = mode != .write
        mark.isHidden = mode != .write
        voice.button.isHidden = mode != .write
        hint.isHidden = mode != .write || !editor.string.isEmpty
        if mode == .recent {
            let view = NSView()
            glass.addSubview(view)
            recentView = view
        }
        resize(center: true)
        if mode == .recent { buildRecents() }
    }

    private func resize(center: Bool) {
        let monitor = NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
        let area = monitor?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 720)
        let width = min(590, max(260, area.width - 18))
        let lineCount = max(1, min(5, history.count))
        let statusHeight: CGFloat = feedback.stringValue.isEmpty ? 0 : 21
        var height: CGFloat = 32
        if mode == .write {
            editor.setFrameSize(NSSize(width: width - 104, height: editor.frame.height))
            if let manager = editor.layoutManager, let container = editor.textContainer {
                manager.ensureLayout(for: container)
                height = min(132, max(32, ceil(manager.usedRect(for: container).height) + 8))
            }
        }
        let total = mode == .write ? height + 28 + statusHeight : 88 + CGFloat(lineCount * 42)
        let old = window.frame
        let x = center ? area.midX - width / 2 : old.minX
        let y = center ? area.midY - total / 2 + area.height * 0.10 : old.maxY - total
        let frame = NSRect(x: round(x), y: round(max(area.minY, min(y, area.maxY - total))), width: width, height: total)
        window.setFrame(frame, display: false)
        tint.frame = glass.bounds
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        highlight.frame = NSRect(x: 0, y: total - 18, width: width, height: 18)
        CATransaction.commit()
        window.invalidateShadow()
        if mode == .write {
            mark.frame = NSRect(x: 20, y: total - 41, width: 21, height: 21)
            voice.button.frame = NSRect(x: 45, y: total - 46, width: 32, height: 32)
            scroll.frame = NSRect(x: 84, y: 14 + statusHeight, width: width - 104, height: height)
            editor.minSize = scroll.contentSize
            hint.frame = NSRect(x: 89, y: scroll.frame.maxY - 30, width: width - 110, height: 27)
        }
        feedback.frame = NSRect(x: 12, y: 10, width: width - 24, height: 19)
    }

    func show(_ next: Mode, logo: LaunchMark? = nil) {
        cancelLaunch()
        if let logo { prepareLaunch(logo) }
        prepare(next)
        glass.state = .active
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        window.makeKeyAndOrderFront(nil)
        if next == .write {
            window.makeFirstResponder(editor)
            editor.scrollRangeToVisible(editor.selectedRange())
        } else { window.makeFirstResponder(nil) }
    }

    func hide() {
        voice.cancel()
        window.orderOut(nil)
        cancelLaunch()
        glass.state = .inactive
        recentView?.removeFromSuperview()
        recentView = nil
        rows.removeAll()
    }

    func prepareLaunch(_ logo: LaunchMark) {
        launch = logo
        window.alphaValue = 0
        window.ignoresMouseEvents = true
    }

    // Keep the real editor as first responder so the triggering key, including
    // IME input, continues through the regular event and undo paths.
    func cancelLaunch() {
        guard let logo = launch else { return }
        launch = nil
        logo.stop()
        window.ignoresMouseEvents = false
        window.alphaValue = 1
    }

    func textDidChange(_ notification: Notification) {
        cancelLaunch()
        guard mode == .write else { return }
        hint.isHidden = !editor.string.isEmpty
        if !voice.active { feedback.stringValue = "" }
        resize(center: false)
        editor.scrollRangeToVisible(editor.selectedRange())
    }

    @objc private func dictate() { if mode == .write { voice.toggle() } }

    func key(_ code: UInt16, modifiers: NSEvent.ModifierFlags, repeated: Bool = false) -> Bool {
        cancelLaunch()
        let flags = modifiers.intersection([.command, .control, .option, .shift])
        if code == 53 && flags.isEmpty && voice.cancel() { return true }
        if mode == .write && shortcuts.localVoice?.matches(code, flags) == true {
            if !repeated { dictate() }
            return true
        }
        if mode == .write && editor.hasMarkedText() { return false }
        if code == 53 && flags.isEmpty { hide(); return true }
        if shortcuts.local(.appearance)?.matches(code, flags) == true { openStudio?(); return true }
        if shortcuts.local(.workspace)?.matches(code, flags) == true { openWorkspace?(); return true }
        if mode == .write {
            if shortcuts.save.matches(code, flags) {
                submit()
                return true
            }
            return false
        }
        guard flags.isEmpty else { return false }
        switch code {
        case 125: move(1)
        case 126: move(-1)
        case 36, 76: copySelected()
        default: return false
        }
        return true
    }

    func submit() {
        let text = editor.string
        if text.utf16.count > 32767 {
            feedback.stringValue = style.l("每条最多 32,767 个 UTF-16 单元，请拆分后再存。",
                                           "Split this note into parts of at most 32,767 UTF-16 units.")
        } else if text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            feedback.stringValue = style.l("请先写点内容。", "Write something first.")
        } else {
            history.insert(text, at: 0)
            trim()
            editor.string = ""
            editor.undoManager?.removeAllActions()
            hide()
            return
        }
        resize(center: false)
    }

    // Only five buttons exist regardless of the number or size of the notes.
    private func buildRecents() {
        guard let view = recentView else { return }
        view.frame = glass.bounds
        let width = view.frame.width
        let top = view.frame.height - 40
        let title = NSTextField(labelWithString: style.l("最近", "Recent") + "    \(history.count) / \(limit)")
        title.textColor = style.ink
        title.font = .systemFont(ofSize: 15, weight: .semibold)
        title.frame = NSRect(x: 22, y: top, width: width - 142, height: 23)
        view.addSubview(title)
        let clearButton = NSButton(title: style.l("清空", "Clear"), target: self, action: #selector(confirmClear))
        clearButton.isBordered = false
        clearButton.isEnabled = !history.isEmpty
        clearButton.frame = NSRect(x: width - 112, y: top, width: 55, height: 25)
        view.addSubview(clearButton)
        let close = NSButton(title: "×", target: self, action: #selector(closeList))
        close.font = .systemFont(ofSize: 18)
        close.setAccessibilityLabel(style.l("关闭", "Close"))
        close.isBordered = false
        close.contentTintColor = style.ink
        close.frame = NSRect(x: width - 50, y: top, width: 32, height: 25)
        view.addSubview(close)
        if history.isEmpty {
            let key = shortcuts.save.label
            let empty = NSTextField(labelWithString: style.l("还没有记录。快写后按 \(key) 保存。", "No notes yet. Save one with \(key)."))
            empty.frame = NSRect(x: 10, y: 43, width: width - 20, height: 24)
            empty.textColor = style.secondary
            empty.alignment = .center
            view.addSubview(empty)
            feedback.stringValue = ""
            return
        }
        for slot in 0..<min(history.count, 5) {
            let button = NSButton(title: "", target: self, action: #selector(choose(_:)))
            button.isBordered = false
            button.wantsLayer = true
            button.layer?.cornerRadius = 11
            button.alignment = .left
            button.cell?.lineBreakMode = .byTruncatingTail
            button.frame = NSRect(x: 12, y: top - 46 - CGFloat(slot * 42), width: width - 24, height: 39)
            rows.append(button)
            view.addSubview(button)
        }
        refreshRows()
    }

    private func refreshRows() {
        let start = min(max(0, selected - rows.count / 2), history.count - rows.count)
        for (slot, button) in rows.enumerated() {
            let index = start + slot
            let active = index == selected
            let text = String(history[index].prefix(160)).components(separatedBy: .whitespacesAndNewlines)
                .filter { !$0.isEmpty }.joined(separator: " ")
            button.tag = index
            button.layer?.backgroundColor = active ? style.accent.cgColor : NSColor.clear.cgColor
            button.attributedTitle = NSAttributedString(string: "   " + text, attributes: [
                .font: NSFont.systemFont(ofSize: 15, weight: active ? .medium : .regular),
                .foregroundColor: active ? style.onAccent : style.ink
            ])
        }
        feedback.stringValue = style.l("滚轮或 ↑ ↓ 选择，回车或点按复制", "Scroll or use ↑ ↓ to select. Return or click to copy.")
    }

    func wheel(_ delta: CGFloat, precise: Bool) {
        guard delta != 0 else { return }
        if precise {
            wheelDelta += delta
            guard abs(wheelDelta) >= 22 else { return }
            wheelDelta = 0
        }
        move(delta < 0 ? 1 : -1)
    }

    private func move(_ delta: Int) {
        guard !history.isEmpty else { return }
        selected = max(0, min(history.count - 1, selected + delta))
        refreshRows()
    }

    @objc private func choose(_ sender: NSButton) {
        guard rows.contains(sender) else { return }
        selected = sender.tag
        copySelected()
    }
    private func copySelected() {
        guard history.indices.contains(selected) else { return }
        if copy(history[selected]) { hide() }
        else { feedback.stringValue = style.l("复制失败，请重试。", "Could not copy. Try again.") }
    }

    @objc private func closeList() { hide() }
    @objc private func confirmClear() {
        let alert = NSAlert()
        alert.window.appearance = window.appearance
        alert.messageText = style.l("清空全部最近记录？", "Clear all recent notes?")
        alert.addButton(withTitle: style.l("取消", "Cancel"))
        alert.addButton(withTitle: style.l("清空", "Clear"))
        if alert.runModal() == .alertSecondButtonReturn { clear() }
    }
    func clear() {
        history.removeAll()
        prepare(.recent)
    }
}
