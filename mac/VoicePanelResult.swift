import AppKit

// A changed selection, an IME composition or an overfull draft must not turn
// a background transcription into an edit in the user's current window.
@MainActor
final class VoiceResultPanel: NSWindowController, NSWindowDelegate {
    private static var results: [VoiceResultPanel] = []
    static var hasPending: Bool { !results.isEmpty }

    static func retainResult(_ text: String, style: Appearance) {
        let panel = VoiceResultPanel(text, style: style)
        if let previous = results.last?.window {
            panel.window?.cascadeTopLeft(from: NSPoint(x: previous.frame.minX + 18, y: previous.frame.maxY - 18))
        }
        results.append(panel)
        panel.window?.orderFront(nil)
    }

    private let style: Appearance
    private let note = NSTextField(wrappingLabelWithString: "")
    private let contents = NSTextView(frame: .zero)

    init(_ text: String, style: Appearance) {
        self.style = style
        let bounds = NSRect(x: 0, y: 0, width: 468, height: 300)
        let panel = NSPanel(contentRect: bounds, styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.delegate = self
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.title = style.l("听写结果", "Dictation result")
        panel.backgroundColor = style.paper
        panel.center()
        let paper = StudioPaper(frame: bounds)
        panel.contentView = paper
        note.frame = NSRect(x: 22, y: 242, width: 424, height: 38)
        note.textColor = style.secondary
        note.stringValue = style.l("无法安全写入原草稿。你可以复制下方的听写结果。",
                                   "The original draft couldn’t be updated safely. You can copy the transcript below.")
        paper.addSubview(note)
        let scroll = NSScrollView(frame: NSRect(x: 22, y: 68, width: 424, height: 166))
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.backgroundColor = style.layer
        scroll.roundSurface(13, clip: true)
        contents.frame = scroll.contentView.bounds
        contents.autoresizingMask = [.width]
        contents.minSize = NSSize(width: 0, height: scroll.contentSize.height)
        contents.maxSize = NSSize(width: CGFloat.greatestFiniteMagnitude, height: CGFloat.greatestFiniteMagnitude)
        contents.isEditable = false
        contents.isRichText = false
        contents.isVerticallyResizable = true
        contents.textContainer?.containerSize = NSSize(width: scroll.contentSize.width, height: CGFloat.greatestFiniteMagnitude)
        contents.textContainer?.widthTracksTextView = true
        contents.textContainerInset = NSSize(width: 8, height: 10)
        contents.font = .systemFont(ofSize: 15)
        contents.backgroundColor = style.layer
        contents.textColor = style.ink
        contents.string = text
        contents.setAccessibilityLabel(panel.title)
        scroll.documentView = contents
        paper.addSubview(scroll)
        for primary in [false, true] {
            let button = StudioButton(frame: NSRect(x: primary ? 350 : 246, y: 18, width: 96, height: 32))
            button.style = style
            button.primary = primary
            button.isBordered = false
            button.setSymbol(primary ? "doc.on.doc" : "xmark", label: primary ? style.l("复制", "Copy") : style.l("关闭", "Close"))
            button.target = self
            button.action = primary ? #selector(copyText) : #selector(dismiss)
            button.keyEquivalent = primary ? "\r" : "\u{1b}"
            paper.addSubview(button)
        }
    }

    required init?(coder: NSCoder) { fatalError() }
    @objc private func dismiss() { window?.performClose(nil) }
    @objc private func copyText() {
        let board = NSPasteboard.general
        board.clearContents()
        if board.setString(contents.string, forType: .string) { dismiss() }
        else { note.stringValue = style.l("复制失败，听写内容已保留。", "Copy failed. The transcript is still here.") }
    }
    func windowWillClose(_ notification: Notification) {
        contents.string = ""
        Self.results.removeAll { $0 === self }
    }
}

@MainActor
func verifyVoiceTarget() -> Bool {
    let original = Quick(style: .standard)
    let other = Quick(style: .standard)
    for item in [original, other] {
        item.editor.string = "a👋b"
        item.editor.setSelectedRange(NSRange(location: 1, length: 2))
    }
    let editor = original.editor
    let target = VoiceTarget(editor)
    guard !target.deliver("x", into: other.editor), other.editor.string == "a👋b",
          !target.deliver("x\0y", into: editor) else { return false }
    editor.setSelectedRange(NSRange(location: 0, length: 0))
    guard !target.deliver("x", into: editor) else { return false }
    editor.setSelectedRange(target.range)
    editor.isEditable = false
    guard !target.deliver("x", into: editor) else { return false }
    editor.isEditable = true
    editor.setSelectedRange(target.range)
    let prior = original.panel.firstResponder
    guard target.deliver("听写", into: editor), editor.string == "a听写b",
          original.panel.firstResponder === prior, !original.panel.isVisible else { return false }
    editor.setSelectedRange(target.range)
    guard !target.deliver("stale", into: editor) else { return false }
    let result = VoiceResultPanel("test", style: .standard)
    return result.window?.isVisible == false && !VoiceResultPanel.hasPending
}
