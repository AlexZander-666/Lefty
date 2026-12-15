import AppKit

final class DraftPanel: NSPanel {
    weak var desk: Desk?
    override var canBecomeKey: Bool { true }

    override func cancelOperation(_ sender: Any?) {
        guard let desk = desk else { return }
        if desk.voice.cancel() { return }
        if desk.mode == .draft { desk.hide() } else { desk.present(.draft) }
    }

    override func sendEvent(_ event: NSEvent) {
        if event.type == .keyDown, attachedSheet == nil, let desk {
            if event.keyCode == 53 && desk.voice.cancel() { return }
            if desk.shortcuts.localVoice?.matches(event.keyCode, event.modifierFlags) == true {
                if !event.isARepeat && (firstResponder as? NSTextView)?.hasMarkedText() != true { desk.dictate() }
                return
            }
        }
        if event.type == .keyDown, event.modifierFlags.intersection([.command, .control, .option, .shift]) == .control,
           attachedSheet == nil, let desk, !desk.editor.hasMarkedText(),
           (firstResponder as? NSTextView)?.hasMarkedText() != true,
           let action = LocalShortcut.allCases.first(where: {
               $0 != .workspace && desk.shortcuts.local($0)?.matches(event.keyCode, event.modifierFlags) == true
           }) {
            if !event.isARepeat { desk.runShortcut(action) }
            return
        }
        super.sendEvent(event)
    }

    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        if event.modifierFlags.intersection(.deviceIndependentFlagsMask) == .command,
           event.charactersIgnoringModifiers == "w", let desk { desk.hide(); return true }
        return super.performKeyEquivalent(with: event)
    }
}

private final class PaperView: NSView {
    var contour = NSBezierPath()
    var paper = NSColor.windowBackgroundColor
    var edge = NSColor.separatorColor
    override func draw(_ dirtyRect: NSRect) {
        paper.setFill()
        contour.fill()
        edge.setStroke()
        contour.lineWidth = 1
        contour.stroke()
    }
    override func hitTest(_ point: NSPoint) -> NSView? {
        contour.contains(convert(point, from: superview)) ? super.hitTest(point) : nil
    }
    override func mouseDown(with event: NSEvent) { window?.performDrag(with: event) }
}

private final class HintLabel: NSTextField {
    override func hitTest(_ point: NSPoint) -> NSView? { nil }
}

private final class DraftDrag: NSButton, NSDraggingSource {
    weak var editor: NSTextView?
    override func mouseDown(with event: NSEvent) {
        guard let text = editor?.string, !text.isEmpty else { return }
        let item = NSDraggingItem(pasteboardWriter: text as NSString)
        let icon = NSImage(systemSymbolName: "doc.text", accessibilityDescription: toolTip)
        item.setDraggingFrame(NSRect(x: 8, y: 4, width: 22, height: 24), contents: icon)
        beginDraggingSession(with: [item], event: event, source: self)
    }
    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext)
        -> NSDragOperation { .copy }
}

@MainActor
final class Desk: NSObject, NSTextViewDelegate {
    enum Mode { case draft, correction, words }
    private(set) var mode = Mode.draft
    var style: Appearance
    let panel = DraftPanel(contentRect: NSRect(x: 0, y: 0, width: 492, height: 228),
                           styleMask: [.borderless], backing: .buffered, defer: false)
    private let paper = PaperView()
    let editor = NSTextView(frame: NSRect(x: 0, y: 0, width: 450, height: 110))
    private let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: 450, height: 110))
    private let hint = HintLabel(labelWithString: "")
    private let mark = NSImageView()
    private let brand = NSTextField(labelWithString: "")
    private let amount = NSTextField(labelWithString: "")
    private let message = NSTextField(wrappingLabelWithString: "")
    private let drag = DraftDrag()
    private let copyButton = NSButton()
    private let more = NSButton()
    private let fold = NSButton()
    private let scanButton = NSButton()
    private let editButton = NSButton()
    private var studio: AppearanceStudio?
    private var notice: DispatchWorkItem?
    var appearanceChanged: ((Appearance) -> Void)?
    var openTutorial: (() -> Void)?
    var shortcuts = Shortcuts() { didSet { configureTools() } }
    private var located = false
    private(set) var revision = 0
    let simulatedTyping = SimulatedTyping()
    var selection: RegionSelection?
    var scanGeneration = 0
    lazy var voice = VoiceControl(editor: editor) { [weak self] text in
        guard let self else { return }
        self.notice?.cancel()
        self.message.stringValue = text
        self.message.toolTip = text
        self.layoutDesk()
    }
    lazy var tools = DraftTools(desk: self)

    init(style: Appearance) {
        self.style = style
        super.init()
        panel.desk = self
        panel.contentView = paper
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.level = .floating
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]

        editor.delegate = self
        editor.isRichText = false
        editor.allowsUndo = true
        editor.drawsBackground = false
        editor.isVerticallyResizable = true
        editor.isHorizontallyResizable = false
        editor.minSize = .zero
        editor.maxSize = NSSize(width: CGFloat.greatestFiniteMagnitude, height: CGFloat.greatestFiniteMagnitude)
        editor.textContainer?.containerSize = editor.maxSize
        editor.textContainer?.widthTracksTextView = true
        editor.autoresizingMask = [.width]
        editor.font = .systemFont(ofSize: 18)
        editor.textContainerInset = NSSize(width: 0, height: 5)
        editor.isAutomaticQuoteSubstitutionEnabled = false
        editor.isAutomaticDashSubstitutionEnabled = false
        editor.isAutomaticTextReplacementEnabled = false
        scroll.drawsBackground = false
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.documentView = editor
        hint.font = editor.font
        brand.font = .systemFont(ofSize: 16, weight: .semibold)
        amount.font = .systemFont(ofSize: 12)
        message.font = .systemFont(ofSize: 12)
        message.maximumNumberOfLines = 3
        mark.image = LuobiMark.template(18, label: "Zephyr")
        for item in [mark, brand, amount, scroll, hint, message] as [NSView] { paper.addSubview(item) }
        for button in [more, fold, voice.button, scanButton, editButton] { paper.addSubview(button) }
        drag.isBordered = false
        drag.editor = editor
        paper.addSubview(drag)
        copyButton.isBordered = false
        copyButton.wantsLayer = true
        copyButton.layer?.cornerRadius = 15
        copyButton.target = self
        copyButton.action = #selector(copyDraft)
        paper.addSubview(copyButton)
        applyAppearance(style)
    }

    func applyAppearance(_ value: Appearance) {
        voice.cancel()
        simulatedTyping.cancel()
        let changed = style.english != value.english
        style = value
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.title = style.l("纸波纹", "Zephyr")
        brand.stringValue = panel.title
        brand.textColor = style.ink
        mark.contentTintColor = style.ink
        hint.stringValue = style.l("写下此刻的想法…", "Write down a thought…")
        for label in [amount, hint, message] { label.textColor = style.secondary }
        paper.paper = style.paper
        paper.edge = style.edge
        editor.setAccessibilityLabel(style.l("草稿", "Draft"))
        editor.textColor = style.ink
        editor.insertionPointColor = style.ink
        icon(more, "ellipsis", style.l("更多工具与外观", "More Tools & Appearance"), #selector(showMenu))
        icon(fold, "minus", style.l("收起  Esc", "Hide  Esc"), #selector(hide))
        configureTools()
        drag.title = style.l("拖出文字", "Drag Text")
        drag.toolTip = style.l("拖到支持文字拖放的输入框，松开后请核对", "Drag the draft to a text field and check the result.")
        copyButton.toolTip = style.l("复制整份草稿，再到输入框按 ⌘V 粘贴", "Copy the entire draft. Paste with ⌘V in the destination.")
        copyButton.layer?.backgroundColor = style.accent.cgColor
        copyButton.attributedTitle = NSAttributedString(string: style.l("复制", "Copy"), attributes: [
            .font: NSFont.systemFont(ofSize: 14, weight: .semibold), .foregroundColor: style.onAccent
        ])
        if changed {
            message.stringValue = ""
            message.toolTip = nil
        }
        if mode == .correction || mode == .words { tools.applyAppearance() }
        refresh()
        layoutDesk()
        appearanceChanged?(value)
    }

    private func icon(_ button: NSButton, _ symbol: String, _ label: String, _ action: Selector) {
        button.title = ""
        let config = NSImage.SymbolConfiguration(pointSize: 16, weight: .medium)
            .applying(NSImage.SymbolConfiguration(paletteColors: [style.ink]))
        button.image = NSImage(systemSymbolName: symbol, accessibilityDescription: label)?.withSymbolConfiguration(config)
        button.contentTintColor = style.ink
        button.isBordered = false
        button.toolTip = label
        button.target = self
        button.action = action
        button.setAccessibilityLabel(label)
    }

    private func configureTools() {
        voice.configure(style, shortcuts, owner: self, action: #selector(dictate))
        icon(editButton, "pencil", style.l("回改", "Revise") + shortcuts.hint(.revise), #selector(edit))
        icon(scanButton, "text.viewfinder", style.l("屏幕取词", "Capture Text") + "  " + shortcuts.scan.label, #selector(scan))
    }

    fileprivate func runShortcut(_ action: LocalShortcut) {
        switch action {
        case .appearance: customize()
        case .workspace: break // Only available in Quick Note.
        case .revise: edit()
        }
    }

    func layoutDesk() {
        let area = (located ? panel.screen : NSScreen.main)?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)
        let desired = CGSize(width: 492, height: mode == .draft ? 228 : 500)
        let size = style.size(for: desired, maxSize: area.size)
        let x = (located ? panel.frame.midX : area.midX) - size.width / 2
        let y = located ? panel.frame.maxY - size.height : area.midY - size.height / 2
        let origin = CGPoint(x: max(area.minX, min(x, area.maxX - size.width)),
                             y: max(area.minY, min(y, area.maxY - size.height)))
        panel.setFrame(CGRect(origin: origin, size: size).integral, display: false)
        located = true
        paper.contour = style.path(in: paper.bounds.insetBy(dx: 0.5, dy: 0.5))
        paper.needsDisplay = true
        panel.invalidateShadow()
        let body = style.content(in: paper.bounds).insetBy(dx: 17, dy: 13)
        let top = body.maxY - 30, left = body.minX, right = body.maxX
        let brandWidth: CGFloat = style.english ? 70 : 60
        mark.frame = NSRect(x: left + 4, y: top + 6, width: 18, height: 18)
        brand.frame = NSRect(x: left + 29, y: top + 3, width: brandWidth, height: 23)
        amount.frame = NSRect(x: left + 30 + brandWidth, y: top + 5, width: body.width - brandWidth - 101, height: 18)
        more.frame = NSRect(x: right - 66, y: top, width: 32, height: 30)
        fold.frame = NSRect(x: right - 32, y: top, width: 32, height: 30)
        for (i, item) in [voice.button, scanButton, editButton].enumerated() {
            item.frame = NSRect(x: left + CGFloat(i * 37), y: body.minY, width: 34, height: 32)
        }
        drag.frame = NSRect(x: right - 153, y: body.minY, width: 78, height: 32)
        copyButton.frame = NSRect(x: right - 70, y: body.minY, width: 70, height: 32)
        let tray = NSRect(x: left, y: body.minY + 43, width: body.width, height: 250)
        if mode != .draft { tools.frame = tray }
        let low = mode == .draft ? tray.minY : tray.maxY + 9
        let maxLabel = NSRect(x: left + 4, y: low, width: body.width - 8, height: 54)
        let measured = message.cell?.cellSize(forBounds: maxLabel).height ?? 18
        let messageHeight = message.stringValue.isEmpty ? 0 : min(54, max(18, ceil(measured) + 2))
        message.frame = NSRect(x: maxLabel.minX, y: low, width: maxLabel.width, height: messageHeight)
        let originY = low + (messageHeight == 0 ? 0 : messageHeight + 2)
        scroll.frame = NSRect(x: left, y: originY, width: body.width, height: max(35, top - originY - 10))
        scroll.tile()
        editor.minSize = NSSize(width: 0, height: scroll.contentSize.height)
        editor.setFrameSize(NSSize(width: scroll.contentSize.width,
                                  height: max(scroll.contentSize.height, editor.frame.height)))
        hint.frame = NSRect(x: left + 5, y: scroll.frame.maxY - 29, width: body.width - 10, height: 25)
    }

    @objc func show() {
        if let selection = selection { selection.cancel(); return }
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        layoutDesk()
        panel.makeKeyAndOrderFront(nil)
        panel.makeFirstResponder(editor)
    }
    @objc func hide() {
        simulatedTyping.cancel()
        scanGeneration += 1
        present(.draft)
        panel.orderOut(nil)
    }
    func toggle() {
        if panel.isKeyWindow && panel.isVisible { hide() } else { show() }
    }

    @objc private func showMenu() {
        let menu = NSMenu()
        for (title, action) in [(style.l("外观与形状", "Appearance & Shape") + shortcuts.hint(.appearance), #selector(customize)),
                                (style.l("离线听写…", "Offline Dictation…"), #selector(voicePacks)),
                                (style.l("模拟键盘输入", "Simulate Typing"), #selector(simulate)),
                                (panel.level == .floating ? style.l("取消置顶", "Unpin Window") : style.l("置顶", "Keep on Top"), #selector(pin)),
                                (style.l("撤销", "Undo"), #selector(undoDraft)), (style.l("清空草稿", "Clear Draft"), #selector(clearDraft)),
                                (style.l("新手教程", "Getting Started"), #selector(tutorial)),
                                (style.l("使用指南", "Quick Guide"), #selector(guide))] {
            menu.addItem(withTitle: title, action: action, keyEquivalent: "").target = self
        }
        menu.popUp(positioning: nil, at: .zero, in: more)
    }

    @objc func customize() {
        simulatedTyping.cancel()
        show()
        if studio?.window?.isVisible == true { studio?.showWindow(nil); return }
        studio = AppearanceStudio(style: style) { [weak self] value in
            guard let self = self else { return }
            self.applyAppearance(value)
            self.style.save()
        }
        studio?.window?.level = .floating
        studio?.showWindow(nil)
    }

    @objc func restore() {
        simulatedTyping.cancel()
        studio?.close()
        var restored = Appearance.standard
        restored.english = style.english
        located = false
        applyAppearance(restored)
        style.save()
        show()
    }
    @objc private func simulate() {
        present(.draft)
        simulatedTyping.start(text: editor.string, style: style, owner: panel) { [weak self] text in
            self?.inform(text)
        }
    }
    @objc private func pin() { panel.level = panel.level == .floating ? .normal : .floating }
    @objc private func edit() { present(mode == .correction ? .draft : .correction) }
    @objc fileprivate func dictate() {
        simulatedTyping.cancel()
        if mode != .draft { present(.draft) }
        voice.toggle()
    }
    @objc private func voicePacks() {
        simulatedTyping.cancel()
        voice.cancel()
        VoicePacks.present(style)
    }
    @objc private func tutorial() { openTutorial?() }
    @objc private func guide() {
        let help = NSAlert()
        help.messageText = panel.title
        help.informativeText = style.l("""
        \(shortcuts.write.label)  打开快写。按 \(shortcuts.save.label) 暂存，Esc 收起并保留未存内容。
        \(shortcuts.recent.label)  查看最近记录。右击菜单栏图标可自定义快捷键。
        \(shortcuts.workspace.label)  唤起或收起工作台。拖动空白处移动窗口。
        \(shortcuts.scan.label)  框选取词、置顶原图或复制截图与全文。滚轮缩放贴图，双击缩略或恢复，⇧⌘C 复制后关闭，Esc 关闭。
        回改\(shortcuts.hint(.revise))。点麦克风开始或结束离线听写，Esc 取消。
        外观与形状\(shortcuts.hint(.appearance))。Esc  关闭工具或收起窗口。

        最近记录最多保留 50 条。草稿与记录只保存在内存，退出时清除。复制或拖放后请核对目标和文字。

        「更多」中的模拟键盘输入需要辅助功能权限。只支持单行文字。先选择其他应用的普通文本框，再点「确认输入」。修改草稿、收起窗口或切换目标会中止，已输入的文字请自行核对。
        """, """
        \(shortcuts.write.label)   Open Quick Note. Save with \(shortcuts.save.label). Esc hides unfinished text.
        \(shortcuts.recent.label)   Show recent notes. Right-click the menu bar icon to customize shortcuts.
        \(shortcuts.workspace.label)   Show or hide the workspace. Drag the empty space to move the window.
        \(shortcuts.scan.label)   Capture text, pin an image or copy the image or full text. Scroll to zoom, double-click to shrink or restore. ⇧⌘C copies and closes a pin. Esc closes it.
        Revise\(shortcuts.hint(.revise)). Click the mic to start or stop dictation. Esc cancels.
        Appearance & Shape\(shortcuts.hint(.appearance)). Esc   Close tools or hide the window.

        Recent Notes holds up to 50 entries. Notes and drafts stay in memory until you quit. Check the destination and result after copying or dragging.

        Simulate Typing in More requires Accessibility access. Select a plain text field in another app and confirm to type one line. Editing, hiding or changing targets stops typing. Check any text already entered.
        """)
        help.addButton(withTitle: style.l("知道了", "Got It"))
        help.beginSheetModal(for: panel, completionHandler: nil)
    }

    func present(_ next: Mode, lines: [String] = []) {
        voice.cancel()
        if mode == .correction || mode == .words { tools.reset(); tools.removeFromSuperview() }
        mode = next
        message.stringValue = ""
        message.toolTip = nil
        if next == .correction || next == .words { paper.addSubview(tools) }
        layoutDesk()
        switch next {
        case .draft: panel.makeFirstResponder(editor)
        case .correction, .words: tools.begin(lines: lines)
        }
    }

    func inform(_ text: String) {
        notice?.cancel()
        message.stringValue = text
        message.toolTip = text
        layoutDesk()
        let clear = DispatchWorkItem { [weak self] in
            self?.message.stringValue = ""
            self?.message.toolTip = nil
            self?.layoutDesk()
        }
        notice = clear
        DispatchQueue.main.asyncAfter(deadline: .now() + 5, execute: clear)
    }

    func textDidChange(_ notification: Notification) {
        simulatedTyping.cancel()
        revision += 1
        if mode == .correction || mode == .words { present(.draft) }
        refresh()
    }

    func refresh() {
        let text = editor.string
        hint.isHidden = !text.isEmpty || editor.hasMarkedText()
        let count = text.count
        amount.stringValue = count == 0 ? "" : style.l("\(count) 字", count == 1 ? "1 character" : "\(count) characters")
        drag.isEnabled = !text.isEmpty
    }

    func insert(_ text: String, replacing range: NSRange? = nil) {
        let target = range ?? editor.selectedRange()
        guard target.location != NSNotFound, NSMaxRange(target) <= editor.string.utf16.count else { return }
        // Cancel before any programmatic edit too, including correction and
        // candidate insertion when the editor is not the first responder.
        simulatedTyping.cancel()
        editor.breakUndoCoalescing()
        editor.insertText(text, replacementRange: target)
        editor.breakUndoCoalescing()
        editor.scrollRangeToVisible(editor.selectedRange())
        refresh()
    }

    @objc func clearDraft() {
        present(.draft)
        if !editor.string.isEmpty { insert("", replacing: NSRange(location: 0, length: editor.string.utf16.count)) }
    }
    @objc func undoDraft() {
        simulatedTyping.cancel()
        present(.draft)
        editor.undoManager?.undo()
    }
    @objc private func copyDraft() {
        guard !editor.string.isEmpty else { inform(style.l("请先写下要复制的内容。", "Write something first.")); return }
        let board = NSPasteboard.general
        board.clearContents()
        inform(board.setString(editor.string, forType: .string)
               ? style.l("已复制。到目标输入框按 ⌘V 粘贴。", "Copied. Paste with ⌘V in the destination.")
               : style.l("复制失败，请重试。", "Copy failed. Try again."))
    }
}
