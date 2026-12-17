import AppKit
import ImageIO
import QuartzCore

@MainActor
enum LuobiMark {
    // Same 28 × 12 bitmap as src/Luobi/Wordmark.cs, including the accent and descenders.
    private static let letters = [
        "         ##                 ",
        "        ##    ###           ",
        "##           ##   ##        ",
        "##     ###   ##   ##  ##  ##",
        "##    ## ## #### #### ##  ##",
        "##    #####  ##   ##  ##  ##",
        "##    ##     ##   ##  ##  ##",
        "##### ## ##  ##   ##  ##  ##",
        "#####  ###   ##   ###  #####",
        "                          ##",
        "                      ##  ##",
        "                       #### "
    ]

    static func wordmark(_ ink: NSColor) -> CGImage? {
        guard let context = CGContext(data: nil, width: 28, height: 12, bitsPerComponent: 8, bytesPerRow: 112,
                                      space: CGColorSpaceCreateDeviceRGB(),
                                      bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        context.clear(CGRect(x: 0, y: 0, width: 28, height: 12))
        context.setFillColor(ink.cgColor)
        for (y, row) in letters.enumerated() {
            for (x, cell) in row.enumerated() where cell == "#" {
                context.fill(CGRect(x: x, y: 11 - y, width: 1, height: 1))
            }
        }
        return context.makeImage()
    }

    static func brand(_ side: CGFloat, ink: NSColor, label: String) -> NSImage? {
        guard let bolt = image(side, label: label), let name = wordmark(ink) else { return image(side, label: label) }
        let height = min(24, side)
        let width = (height * 28 / 12).rounded()
        let size = NSSize(width: side + 5 + width, height: side)
        let art = NSImage(size: size, flipped: false) { _ in
            guard let context = NSGraphicsContext.current?.cgContext else { return false }
            context.saveGState()
            context.interpolationQuality = .none
            bolt.draw(in: NSRect(x: 0, y: 0, width: side, height: side))
            context.draw(name, in: CGRect(x: side + 5, y: (side - height) / 2, width: width, height: height))
            context.restoreGState()
            return true
        }
        art.accessibilityDescription = "Lefty"
        return art
    }

    static let pixels: CGImage? = {
        guard let url = Bundle.main.url(forResource: "Mark", withExtension: "png"),
              let source = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        return CGImageSourceCreateImageAtIndex(source, 0, nil)
    }()

    static func image(_ side: CGFloat, label: String) -> NSImage? {
        guard let pixels else { return NSImage(systemSymbolName: "bolt.fill", accessibilityDescription: label) }
        // A template uses only alpha and would erase the eyes, feet and shading.
        let image = NSImage(cgImage: pixels, size: NSSize(width: side, height: side))
        image.isTemplate = false
        image.accessibilityDescription = label
        return image
    }
}

private final class QuickWindow: NSPanel {
    weak var owner: Quick?
    override var canBecomeKey: Bool { true }
    override func sendEvent(_ event: NSEvent) {
        if let owner = owner {
            if event.type == .keyDown, owner.key(event.keyCode, modifiers: event.modifierFlags, repeated: event.isARepeat) { return }
            if event.type == .scrollWheel && owner.mode == .recent {
                if event.phase.contains(.began) { owner.resetWheel() }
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

extension NSTextView {
    // Sizing a capped viewport only needs the first screenful. Let TextKit
    // reuse existing line fragments instead of laying out the entire draft.
    @MainActor func draftBottom(through limit: CGFloat) -> CGFloat? {
        guard let manager = layoutManager, let container = textContainer else { return nil }
        let bounds = CGRect(x: 0, y: 0, width: container.containerSize.width, height: limit)
        manager.ensureLayout(forBoundingRect: bounds, in: container)
        return max(manager.usedRect(for: container).maxY, manager.extraLineFragmentRect.maxY)
    }
}

// A shared, in-memory list. Saving a workspace draft must not create or show
// the Quick Note window, clear that other draft, or synthesize a paste.
@MainActor
final class RecentNotes {
    enum SaveResult { case saved, blank, failed(String) }
    let limit = 50
    private(set) var history: [String] = []
    var copy: (String) -> Bool = { text in
        let board = NSPasteboard.general
        board.clearContents()
        return board.setString(text, forType: .string)
    }

    func save(_ text: String, style: Appearance) -> SaveResult {
        guard text.rangeOfCharacter(from: .whitespacesAndNewlines.inverted) != nil else { return .blank }
        guard text.utf16.count <= 32767 else {
            return .failed(style.l("每条最多 32,767 个 UTF-16 单元，请拆分后再存。",
                                   "Split this note into parts of at most 32,767 UTF-16 units."))
        }
        guard copy(text) else {
            return .failed(style.l("无法写入剪贴板，请重试。", "Could not write to the clipboard. Try again."))
        }
        history.insert(text, at: 0)
        if history.count > limit { history.removeLast() }
        return .saved
    }

    func clear() { history.removeAll() }
}

@MainActor
final class Quick: NSObject, NSTextViewDelegate {
    enum Mode { case write, recent }
    private let window = QuickWindow(contentRect: NSRect(x: 0, y: 0, width: 590, height: 60),
                                     styleMask: [.borderless], backing: .buffered, defer: false)
    private let glass = NSVisualEffectView()
    private let tint = NSView()
    private let highlight = CAGradientLayer()
    private let mark = NSButton()
    private let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: 520, height: 32))
    private let hint = QuickHint(labelWithString: "")
    private let feedback = NSTextField(labelWithString: "")
    lazy var voice = VoiceControl(editor: editor) { [weak self] text in
        guard let self, self.mode == .write, self.feedback.stringValue != text else { return }
        self.feedback.stringValue = text
        if self.window.isVisible { self.resize(center: false) }
    }
    private var recentView: NSView?
    let recentCount = NSTextField(labelWithString: "")
    private var rows: [NSButton] = []
    private var wheelDelta: CGFloat = 0
    private(set) var style: Appearance
    private(set) var mode = Mode.write
    private let notes: RecentNotes
    private let workspace: Desk?
    private(set) var revisionTools: DraftTools?
    private(set) var revision = 0
    private(set) var layoutPass = 0
    let simulatedTyping = SimulatedTyping()
    var history: [String] { notes.history }
    private(set) var selected = 0
    let editor = NSTextView(frame: NSRect(x: 0, y: 0, width: 520, height: 32))
    var panel: NSPanel { window }
    var hasDraft: Bool { !editor.string.isEmpty || !history.isEmpty }
    var shortcuts: Shortcuts {
        didSet {
            simulatedTyping.cancel()
            closeRevision(relayout: false)
            updateHint()
            if mode == .write { resize(center: false) }
            if mode == .recent && window.isVisible { prepare(.recent, refresh: true) }
        }
    }
    var openStudio: (() -> Void)?
    var openWorkspace: (() -> Void)?

    init(style: Appearance, shortcuts: Shortcuts = Shortcuts(), notes: RecentNotes? = nil, workspace: Desk? = nil) {
        self.style = style
        self.shortcuts = shortcuts
        self.workspace = workspace
        self.notes = notes ?? RecentNotes()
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
        glass.roundSurface(21, clip: true)
        glass.layer?.borderWidth = 1
        tint.wantsLayer = true
        tint.autoresizingMask = [.width, .height]
        glass.addSubview(tint)
        highlight.startPoint = CGPoint(x: 0.5, y: 1)
        highlight.endPoint = CGPoint(x: 0.5, y: 0)
        tint.layer?.addSublayer(highlight)
        mark.isBordered = false
        mark.title = ""
        mark.imagePosition = .imageOnly
        mark.target = self
        mark.action = #selector(saveNote)
        glass.addSubview(mark)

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
        for child in [scroll, hint, feedback, voice.strip] as [NSView] { glass.addSubview(child) }
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(updateGlass(_:)),
            name: NSWorkspace.accessibilityDisplayOptionsDidChangeNotification, object: nil)
        apply(style)
    }

    func apply(_ value: Appearance) {
        style = value
        window.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        mark.image = LuobiMark.brand(21, ink: style.ink, label: "Lefty")
        editor.textColor = style.ink
        editor.insertionPointColor = style.ink
        hint.textColor = style.secondary
        updateHint()
        feedback.textColor = style.secondary
        prepare(mode, refresh: true)
    }

    private func updateHint() {
        window.title = style.l("左助 · ", "Lefty · ") + shortcuts.displayName(.write, style)
        editor.setAccessibilityLabel(window.title)
        let mic = shortcuts.enabled(.voice)
        if !mic { voice.cancel(); voice.button.removeFromSuperview() }
        else if voice.button.superview == nil { glass.addSubview(voice.button) }
        voice.configure(style, shortcuts, owner: self, action: #selector(dictate))
        voice.button.menu = workspace?.commandMenu(.voice)
        mark.menu = workspace?.commandMenu(.save)
        let canSave = shortcuts.enabled(.save)
        mark.isEnabled = canSave
        mark.toolTip = canSave ? shortcuts.displayName(.save, style) + shortcuts.hint(.save, all: true) : nil
        mark.setAccessibilityLabel(canSave ? shortcuts.displayName(.save, style) : window.title)
        mark.setAccessibilityHelp(mark.toolTip)
        hint.stringValue = style.l("此刻想记下什么？", "What’s on your mind?")
        var help = style.l("Esc 收起。", "Escape hides the note. ")
        if canSave {
            help += style.l("点左侧图标保存并复制。", "Click the left icon to save and copy. ") + shortcuts.hint(.save)
        }
        if shortcuts.enabled(.showWorkspace), let key = shortcuts[.showWorkspace].first {
            help += style.l("按 \(key.label) 打开工作台。", "Press \(key.label) for the workspace.")
        }
        editor.setAccessibilityHelp(help)
    }

    @objc private func saveNote() { submit() }

    // Change the compositor material on a mode or system preference change,
    // never while measuring characters or drawing the insertion point.
    @objc private func updateGlass(_ note: Notification? = nil) {
        let frosted = PaperGlass.allowed
        let blending: NSVisualEffectView.BlendingMode = frosted ? .behindWindow : .withinWindow
        if glass.blendingMode != blending { glass.blendingMode = blending }
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        glass.layer?.borderColor = (frosted ? style.edge.withAlphaComponent(0.78) : style.secondary).cgColor
        highlight.isHidden = !frosted
        highlight.colors = [NSColor.white.withAlphaComponent(style.dark ? 0.075 : 0.16).cgColor,
                            NSColor.white.withAlphaComponent(0).cgColor]
        tint.layer?.backgroundColor = style.paper.withAlphaComponent(frosted ? (mode == .write ? 0.86 : 0.72) : 1).cgColor
        CATransaction.commit()
    }

    func prepare(_ next: Mode, refresh: Bool = false) {
        simulatedTyping.cancel()
        closeRevision(relayout: false)
        if mode != next { voice.leaveEditor() }
        mode = next
        updateGlass()
        if !refresh || mode != .recent || !history.indices.contains(selected) { selected = 0 }
        wheelDelta = 0
        if !voice.active || mode == .recent { feedback.stringValue = "" }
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
        resize(center: !refresh || !window.isVisible)
        if mode == .recent { buildRecents() }
    }

    private var writingHeight: CGFloat {
        min(132, max(32, ceil(editor.draftBottom(through: 132) ?? 0) + 8))
    }

    private func resize(center: Bool, measuredHeight: CGFloat? = nil) {
        layoutPass &+= 1
        let monitor = (center ? nil : window.screen) ?? NSScreen.underPointer
        let area = monitor?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 720)
        let width = min(590, max(260, area.width - 18))
        let lineCount = max(1, min(5, history.count))
        let statusHeight: CGFloat = voice.strip.isHidden ? (feedback.stringValue.isEmpty ? 0 : 21) : 42
        feedback.isHidden = !voice.strip.isHidden
        voice.strip.frame = NSRect(x: 12, y: 6, width: width - 24, height: 40)
        let inset: CGFloat = shortcuts.enabled(.voice) ? 138 : 104
        var height: CGFloat = 32
        if mode == .write {
            let editorWidth = width - inset - 20
            if editor.frame.width != editorWidth {
                editor.setFrameSize(NSSize(width: editorWidth, height: editor.frame.height))
                height = writingHeight
            } else { height = measuredHeight ?? writingHeight }
        }
        let extra: CGFloat = revisionTools == nil ? 0 : 260
        let total = (mode == .write ? height + 28 + extra : 61 + CGFloat(lineCount * 42)) + statusHeight
        let old = window.frame
        let x = center ? area.midX - width / 2 : old.minX
        let y = center ? area.midY - total / 2 + area.height * 0.10 : old.maxY - total
        let frame = NSRect(x: round(max(area.minX, min(x, area.maxX - width))),
                           y: round(max(area.minY, min(y, area.maxY - total))), width: width, height: total)
        if old != frame { window.setFrame(frame, display: false) }
        if old.size != frame.size || highlight.frame.isEmpty {
            tint.frame = glass.bounds
            CATransaction.begin()
            CATransaction.setDisableActions(true)
            highlight.frame = NSRect(x: 0, y: total - 18, width: width, height: 18)
            CATransaction.commit()
            window.invalidateShadow()
        }
        if mode == .write {
            mark.frame = NSRect(x: 20, y: total - 41, width: 75, height: 21)
            voice.button.frame = NSRect(x: 99, y: total - 46, width: 32, height: 32)
            revisionTools?.frame = NSRect(x: 12, y: 12 + statusHeight, width: width - 24, height: 250)
            scroll.frame = NSRect(x: inset, y: 14 + statusHeight + extra, width: width - inset - 20, height: height)
            if editor.minSize != scroll.contentSize { editor.minSize = scroll.contentSize }
            hint.frame = NSRect(x: inset + 5, y: scroll.frame.maxY - 30, width: width - inset - 26, height: 27)
        } else { recentView?.frame.origin.y = statusHeight }
        feedback.frame = NSRect(x: 12, y: 10, width: width - 24, height: 19)
    }

    func show(_ next: Mode) {
        prepare(next)
        if let workspace { window.placeBeside(workspace.panel, matchLevel: false) }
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
        simulatedTyping.cancel()
        closeRevision(relayout: false)
        if window.isVisible { window.orderOut(nil) }
        voice.leaveEditor()
        glass.state = .inactive
        recentView?.removeFromSuperview()
        recentView = nil
        rows.removeAll()
    }

    func textDidChange(_ notification: Notification) {
        revision += 1
        simulatedTyping.cancel()
        guard mode == .write, !voice.applying || (window.isVisible && revisionTools == nil) else { return }
        let wasRevising = revisionTools != nil
        closeRevision(relayout: false)
        let marked = editor.hasMarkedText()
        let hideHint = marked || !editor.string.isEmpty
        if hint.isHidden != hideHint { hint.isHidden = hideHint }
        guard !marked else { return }
        let clearFeedback = !voice.active && !feedback.stringValue.isEmpty
        if clearFeedback { feedback.stringValue = "" }
        let height = writingHeight
        guard wasRevising || clearFeedback || height != scroll.frame.height else { return }
        resize(center: false, measuredHeight: height)
        editor.scrollRangeToVisible(editor.selectedRange())
    }

    @objc private func dictate() {
        guard mode == .write else { return }
        simulatedTyping.cancel()
        closeRevision()
        voice.toggle()
    }

    func closeRevision(relayout: Bool = true) {
        guard let tools = revisionTools else { return }
        revisionTools = nil
        tools.reset()
        tools.removeFromSuperview()
        if !voice.applying && window.firstResponder !== editor { window.makeFirstResponder(editor) }
        if relayout { resize(center: false) }
    }

    func replace(_ range: NSRange, with text: String) {
        guard mode == .write, range.location != NSNotFound, NSMaxRange(range) <= editor.string.utf16.count,
              !editor.hasMarkedText() else { return }
        editor.breakUndoCoalescing()
        editor.insertText(text, replacementRange: range)
        editor.breakUndoCoalescing()
    }

    private func inform(_ text: String) {
        feedback.stringValue = text
        resize(center: false)
    }

    private func runEditorAction(_ action: LeftyCommand) {
        if action.scope == .correction { revisionTools?.run(action); return }
        simulatedTyping.cancel()
        let wasRevising = revisionTools != nil
        closeRevision()
        switch action {
        case .voice: dictate()
        case .save: saveNote()
        case .clear:
            if !editor.string.isEmpty { replace(NSRange(location: 0, length: editor.string.utf16.count), with: "") }
        case .undo: editor.undoManager?.undo()
        case .pin: window.level = window.level == .floating ? .normal : .floating
        case .hide: hide()
        case .revise:
            guard !wasRevising, let workspace else { return }
            let tools = DraftTools(desk: workspace, quick: self)
            revisionTools = tools
            glass.addSubview(tools)
            resize(center: false)
            tools.begin(lines: [])
        case .simulate:
            voice.cancel()
            simulatedTyping.start(text: editor.string, style: style, owner: window,
                                  confirmationKey: shortcuts.typingConfirmation) { [weak self] in self?.inform($0) }
        case .guide, .restore:
            openWorkspace?()
            workspace?.runShortcut(action)
        default: break
        }
    }

    func key(_ code: UInt16, modifiers: NSEvent.ModifierFlags, repeated: Bool = false) -> Bool {
        let flags = modifiers.intersection([.command, .control, .option, .shift])
        if mode == .write && code != 53 && flags.subtracting(.shift).isEmpty { return false }
        if code == 53 && flags.isEmpty && voice.cancel() { return true }
        if mode == .write && (editor.hasMarkedText() || (window.firstResponder as? NSTextView)?.hasMarkedText() == true) {
            return false
        }
        guard window.attachedSheet == nil else { return false }
        if code == 53 && flags.isEmpty && revisionTools != nil { closeRevision(); return true }
        if code == 53 && flags.isEmpty { hide(); return true }
        if shortcuts.matches(.appearance, code, flags) { if !repeated { openStudio?() }; return true }
        if shortcuts.matches(.showWorkspace, code, flags) { if !repeated { openWorkspace?() }; return true }
        if mode == .write {
            guard !flags.isEmpty, let action = LeftyCommand.allCases.first(where: {
                ($0.scope == .editors || ($0.scope == .correction && revisionTools != nil)) &&
                    shortcuts.matches($0, code, flags)
            }) else { return false }
            if !repeated { runEditorAction(action) }
            return true
        }
        if shortcuts.matches(.copyRecent, code, flags) { if !repeated { copySelected() }; return true }
        if shortcuts.matches(.clearRecent, code, flags) {
            if !repeated && !history.isEmpty { confirmClear() }
            return true
        }
        guard flags.isEmpty else { return false }
        switch code {
        case 125: move(1)
        case 126: move(-1)
        case 115: move(-selected) // Home
        case 119: move(history.count - 1 - selected) // End
        case 116: move(-rows.count) // Page Up
        case 121: move(rows.count) // Page Down
        case 36, 76:
            guard shortcuts.enabled(.copyRecent) else { return false }
            if !repeated { copySelected() }
        default: return false
        }
        return true
    }

    func submit() {
        guard mode == .write, shortcuts.enabled(.save), !editor.hasMarkedText() else { return }
        guard !voice.active else {
            inform(style.l("请先完成听写或按 Esc 取消。", "Finish dictation or press Esc to cancel."))
            return
        }
        switch notes.save(editor.string, style: style) {
        case .blank:
            window.makeFirstResponder(editor)
            if !voice.active && !feedback.stringValue.isEmpty { inform("") }
        case .failed(let error):
            inform(error)
        case .saved:
            editor.string = ""
            editor.undoManager?.removeAllActions()
            hide()
        }
    }

    // Only five buttons exist regardless of the number or size of the notes.
    private func buildRecents() {
        guard let view = recentView else { return }
        view.frame = glass.bounds
        let width = view.frame.width
        let top = view.frame.height - 40
        let copyName = shortcuts.displayName(.copyRecent, style)
        let copyHelp = copyName + shortcuts.hint(.copyRecent, all: true, extra: ["↩"])
        let title = NSTextField(labelWithString: shortcuts.displayName(.recent, style))
        title.textColor = style.ink
        title.font = .systemFont(ofSize: 15, weight: .semibold)
        title.lineBreakMode = .byTruncatingTail
        recentCount.frame = NSRect(x: (width - 84) / 2, y: top, width: 84, height: 23)
        recentCount.alignment = .center
        recentCount.font = .monospacedDigitSystemFont(ofSize: 15, weight: .medium)
        recentCount.textColor = style.secondary
        recentCount.setAccessibilityLabel(style.l("当前记录和总数", "Current note and total"))
        recentCount.stringValue = ""
        recentCount.removeFromSuperview()
        view.addSubview(recentCount)
        title.frame = NSRect(x: 22, y: top, width: max(0, recentCount.frame.minX - 28), height: 23)
        view.addSubview(title)
        let clearName = shortcuts.displayName(.clearRecent, style)
        let clearButton = NSButton(title: clearName, target: self, action: #selector(confirmClear))
        clearButton.image = NSImage(systemSymbolName: "trash", accessibilityDescription: clearName)
        clearButton.imagePosition = .imageOnly
        clearButton.contentTintColor = style.ink
        clearButton.setAccessibilityLabel(clearName)
        clearButton.menu = workspace?.commandMenu(.clearRecent)
        clearButton.toolTip = clearName + shortcuts.hint(.clearRecent, all: true)
        clearButton.setAccessibilityHelp(LeftyCommand.clearRecent.description(style) + shortcuts.hint(.clearRecent, all: true))
        clearButton.isBordered = false
        clearButton.isEnabled = !history.isEmpty
        clearButton.frame = NSRect(x: width - 86, y: top, width: 32, height: 25)
        if shortcuts.enabled(.clearRecent) && !history.isEmpty { view.addSubview(clearButton) }
        let close = NSButton(title: "×", target: self, action: #selector(closeList))
        close.font = .systemFont(ofSize: 18)
        close.setAccessibilityLabel(style.l("关闭", "Close"))
        close.toolTip = style.l("关闭  Esc", "Close  Esc")
        close.isBordered = false
        close.contentTintColor = style.ink
        close.frame = NSRect(x: width - 50, y: top, width: 32, height: 25)
        view.addSubview(close)
        if history.isEmpty {
            let empty = NSTextField(labelWithString: style.l("暂无记录", "No notes yet"))
            empty.frame = NSRect(x: 10, y: 20, width: width - 20, height: 24)
            empty.textColor = style.secondary
            empty.alignment = .center
            view.addSubview(empty)
            feedback.stringValue = ""
            return
        }
        for slot in 0..<min(history.count, 5) {
            let button = NSButton(title: "", target: self, action: #selector(choose(_:)))
            button.isBordered = false
            button.isEnabled = shortcuts.enabled(.copyRecent)
            button.menu = workspace?.commandMenu(.copyRecent)
            if button.isEnabled {
                button.toolTip = copyHelp
                button.setAccessibilityHelp(copyHelp)
            }
            button.roundSurface(14)
            button.alignment = .left
            button.cell?.lineBreakMode = .byTruncatingTail
            button.frame = NSRect(x: 12, y: top - 46 - CGFloat(slot * 42), width: width - 24, height: 39)
            rows.append(button)
            view.addSubview(button)
        }
        refreshRows()
    }

    private func refreshRows(clearFeedback: Bool = true) {
        recentCount.stringValue = "\(history.isEmpty ? 0 : selected + 1) / \(history.count)"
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
        if clearFeedback && !feedback.stringValue.isEmpty {
            feedback.stringValue = ""
            resize(center: false)
        }
    }

    fileprivate func resetWheel() { wheelDelta = 0 }

    func wheel(_ delta: CGFloat, precise: Bool) {
        guard mode == .recent, delta != 0 else { return }
        if precise {
            if wheelDelta * delta < 0 { resetWheel() }
            wheelDelta += delta
            guard abs(wheelDelta) >= 22 else { return }
        }
        move(delta < 0 ? 1 : -1)
    }

    private func move(_ delta: Int) {
        resetWheel()
        guard !history.isEmpty else { return }
        let next = max(0, min(history.count - 1, selected + delta))
        guard next != selected else { return }
        selected = next
        refreshRows()
    }

    @objc private func choose(_ sender: NSButton) {
        guard rows.contains(sender) else { return }
        selected = sender.tag
        copySelected()
    }
    private func copySelected() {
        guard shortcuts.enabled(.copyRecent), history.indices.contains(selected) else { return }
        if notes.copy(history[selected]) { hide() }
        else {
            refreshRows(clearFeedback: false)
            feedback.stringValue = style.l("复制失败，请重试。", "Could not copy. Try again.")
            resize(center: false)
        }
    }

    @objc private func closeList() { hide() }
    @objc private func confirmClear() {
        guard shortcuts.enabled(.clearRecent) else { return }
        let alert = NSAlert()
        alert.window.appearance = window.appearance
        alert.messageText = style.l("清空全部最近记录？", "Clear all recent notes?")
        alert.addButton(withTitle: style.l("取消", "Cancel"))
        alert.addButton(withTitle: style.l("清空", "Clear"))
        if alert.runModal() == .alertSecondButtonReturn { clear() }
    }
    func clear() {
        notes.clear()
        prepare(.recent)
    }
}
