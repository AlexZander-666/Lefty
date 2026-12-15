import AppKit
import ScreenCaptureKit
import Vision

final class DraftTools: NSView, NSTextFieldDelegate {
    struct Suggestion {
        let range: NSRange?
        let text: String
        let label: String
    }

    private unowned let desk: Desk
    private let title = NSTextField(labelWithString: "")
    private let closeButton = NSButton()
    let query = NSTextField()
    let replacement = NSTextField()
    private let list = NSScrollView()
    private let rowHeight: CGFloat = 35
    private let choices = NSView()
    private let note = NSTextField(labelWithString: "")
    private var operations: [NSButton] = []
    private var lines: [String] = []
    private(set) var suggestions: [Suggestion] = []
    private var stamp = 0

    init(desk: Desk) {
        self.desk = desk
        super.init(frame: .zero)
        wantsLayer = true
        layer?.cornerRadius = 12
        title.font = .systemFont(ofSize: 13, weight: .semibold)
        closeButton.title = ""
        closeButton.target = self
        closeButton.action = #selector(dismiss)
        closeButton.isBordered = false
        note.font = .systemFont(ofSize: 12)
        for index in 0..<3 {
            let button = NSButton(title: "", target: self, action: #selector(operation(_:)))
            button.tag = index
            button.wantsLayer = true
            button.layer?.cornerRadius = 8
            button.isBordered = false
            operations.append(button)
            addSubview(button)
        }
        for field in [query, replacement] {
            field.delegate = self
            field.target = self
            field.action = #selector(confirmOnlyResult)
            field.bezelStyle = .roundedBezel
            field.usesSingleLineMode = true
        }
        list.drawsBackground = false
        list.hasVerticalScroller = true
        list.autohidesScrollers = true
        list.verticalLineScroll = rowHeight
        list.documentView = choices
        for item in [title, closeButton, query, replacement, list, note] as [NSView] { addSubview(item) }
    }
    required init?(coder: NSCoder) { fatalError() }

    override func layout() {
        super.layout()
        let width = bounds.width
        title.frame = NSRect(x: 14, y: 216, width: width - 58, height: 20)
        closeButton.frame = NSRect(x: width - 40, y: 214, width: 30, height: 26)
        let edit = desk.mode == .correction
        let slot = (width - 18) / 3
        for (index, button) in operations.enumerated() {
            button.frame = NSRect(x: 12 + CGFloat(index) * slot, y: 178, width: slot - 6, height: 28)
        }
        query.frame = NSRect(x: 12, y: edit ? 144 : 178, width: edit ? width / 2 - 16 : width - 24, height: 26)
        replacement.frame = NSRect(x: width / 2 + 4, y: 144, width: width / 2 - 16, height: 26)
        let listHeight = rowHeight * (edit ? 3 : 4)
        list.frame = NSRect(x: 10, y: query.frame.minY - 9 - listHeight, width: width - 20, height: listHeight)
        note.frame = NSRect(x: 14, y: list.frame.maxY - 28, width: width - 28, height: 22)
        let height = max(listHeight, CGFloat(choices.subviews.count) * rowHeight)
        choices.frame = NSRect(x: 0, y: 0, width: list.contentSize.width, height: height)
        for (index, item) in choices.subviews.enumerated() {
            item.frame = NSRect(x: 3, y: height - CGFloat(index + 1) * rowHeight,
                                width: choices.frame.width - 7, height: rowHeight - 2)
        }
    }

    func applyAppearance() {
        let style = desk.style
        let edit = desk.mode == .correction
        title.stringValue = edit ? style.l("回改   点预览确认", "Revise   Choose a change") :
            style.l("屏幕取词   点选插入", "Capture Text   Choose to insert")
        title.textColor = style.ink
        layer?.backgroundColor = style.layer.cgColor
        note.textColor = style.secondary
        let closeLabel = style.l("关闭", "Close")
        closeButton.image = NSImage(systemSymbolName: "xmark", accessibilityDescription: closeLabel)
        closeButton.contentTintColor = style.ink
        closeButton.setAccessibilityLabel(closeLabel)
        let actions = [style.l("补逗号", "Comma"), style.l("加括号", "Wrap"), style.l("撤去末段", "Trim End")]
        for (i, button) in operations.enumerated() {
            button.isHidden = !edit
            button.layer?.backgroundColor = style.paper.cgColor
            button.attributedTitle = NSAttributedString(string: actions[i], attributes: [
                .font: NSFont.systemFont(ofSize: 13), .foregroundColor: style.ink
            ])
        }
        replacement.isHidden = !edit
        replacement.placeholderString = style.l("改为", "Replace with")
        query.placeholderString = edit ? style.l("原文", "Find") : style.l("输入原文、英文或拼音首字母", "Search text or Pinyin initials")
        for field in [query, replacement] {
            field.textColor = style.ink
            field.backgroundColor = style.paper
            field.setAccessibilityLabel(field.placeholderString ?? "")
        }
        if edit { display(suggestions) } else { update() }
    }

    func begin(lines: [String]) {
        self.lines = lines
        stamp = desk.revision
        let edit = desk.mode == .correction
        if edit {
            query.stringValue = (desk.editor.string as NSString).substring(with: desk.editor.selectedRange())
        }
        applyAppearance()
        window?.makeFirstResponder(edit && !query.stringValue.isEmpty ? replacement : query)
    }

    func reset() {
        stamp = -1
        lines.removeAll()
        query.stringValue = ""
        replacement.stringValue = ""
        suggestions.removeAll()
        choices.subviews = []
    }

    func controlTextDidChange(_ obj: Notification) { update() }
    @objc private func dismiss() { desk.present(.draft) }
    @objc private func confirmOnlyResult() {
        if suggestions.count == 1 || desk.mode == .words { apply(at: 0) }
    }
    @objc private func choose(_ sender: NSButton) {
        guard sender.superview === choices else { return }
        apply(at: sender.tag)
    }
    func apply(at index: Int) {
        guard suggestions.indices.contains(index), stamp == desk.revision else { return }
        let choice = suggestions[index]
        dismiss()
        desk.insert(choice.text, replacing: choice.range)
    }

    // Use grapheme boundaries, preferring a nearby space to a cut through a word.
    static func previewContext(_ text: String, before: Bool) -> String {
        let part = before ? text.suffix(12) : text.prefix(12)
        guard part.startIndex != text.startIndex || part.endIndex != text.endIndex else { return text }
        if before {
            let start = part.prefix(5).firstIndex(where: \.isWhitespace) ?? part.startIndex
            return "…" + String(part[start...])
        }
        let end = part.suffix(5).lastIndex(where: \.isWhitespace) ?? part.endIndex
        return String(part[..<end]) + "…"
    }

    private func preview(range: NSRange, replacement: String) -> Suggestion {
        let old = desk.editor.string as NSString
        let prefix = Self.previewContext(old.substring(to: range.location), before: true)
        let suffix = Self.previewContext(old.substring(from: NSMaxRange(range)), before: false)
        let label = "\(range.location + 1)    \(prefix)\(old.substring(with: range))\(suffix)   →   \(prefix)\(replacement)\(suffix)"
        return Suggestion(range: range, text: replacement, label: label.replacingOccurrences(of: "\n", with: "↵"))
    }

    static func punctuation(in text: String, range: NSRange, wrap: Bool, english: Bool) -> String {
        let source = text as NSString
        let selected = source.substring(with: range)
        if !english { return wrap ? "（" + selected + "）" : "，" }
        func word(_ char: Character?) -> Bool {
            guard let char = char else { return false }
            return char.isLetter || char.isNumber
        }
        let before = word(source.substring(to: range.location).last)
        let after = word(source.substring(from: NSMaxRange(range)).first)
        if !wrap { return after ? ", " : "," }
        return (before ? " (" : "(") + selected + (after ? ") " : ")")
    }

    @objc private func operation(_ sender: NSButton) {
        let text = desk.editor.string
        guard !text.isEmpty else { return }
        var range = desk.editor.selectedRange()
        var value = ""
        switch sender.tag {
        case 0, 1:
            if sender.tag == 0 { range.length = 0 }
            else if range.length == 0 {
                let source = text as NSString
                range = source.lineRange(for: range)
                while range.length > 0 && [10, 13].contains(Int(source.character(at: NSMaxRange(range) - 1))) {
                    range.length -= 1
                }
            }
            value = Self.punctuation(in: text, range: range, wrap: sender.tag == 1, english: desk.style.english)
        default:
            let end = text.lastIndex(where: { !$0.isNewline }) ?? text.startIndex
            let start = text[..<end].lastIndex(where: \.isNewline).map { text.index(after: $0) } ?? text.startIndex
            range = NSRange(start..<text.endIndex, in: text)
        }
        display([preview(range: range, replacement: value)])
    }

    func update() {
        let key = query.stringValue
        var found: [Suggestion] = []
        if desk.mode == .words {
            let text = lines.joined(separator: "\n")
            let tokens = text.split(whereSeparator: { !$0.isNumber && !$0.isLetter }).map(String.init)
            var seen = Set<String>()
            let values = (key.isEmpty ? [text] : []) + lines + tokens
            for value in values where !value.isEmpty && seen.insert(value).inserted {
                if !key.isEmpty && !Self.matches(value, query: key) { continue }
                let label = value.contains("\n") ? desk.style.l("插入全部识别文字", "Insert all text") : value
                found.append(Suggestion(range: nil, text: value, label: label))
                if found.count == 40 { break }
            }
        } else if !key.isEmpty && !replacement.stringValue.isEmpty {
            let text = desk.editor.string as NSString
            var start = 0
            while start < text.length && found.count < 30 {
                let range = text.range(of: key, options: [], range: NSRange(location: start, length: text.length - start))
                if range.location == NSNotFound { break }
                found.append(preview(range: range, replacement: replacement.stringValue))
                start = NSMaxRange(range)
            }
        }
        display(found)
    }

    static func matches(_ value: String, query: String) -> Bool {
        if value.localizedCaseInsensitiveContains(query) { return true }
        let latin = value.applyingTransform(.toLatin, reverse: false) ?? value
        let words = latin.folding(options: .diacriticInsensitive, locale: nil).split(whereSeparator: \.isWhitespace)
        let initials = String(words.compactMap(\.first))
        return initials.localizedCaseInsensitiveContains(query) || words.joined().localizedCaseInsensitiveContains(query)
    }

    private func display(_ items: [Suggestion]) {
        suggestions = items
        choices.subviews = []
        note.isHidden = !items.isEmpty
        note.stringValue = desk.mode == .correction && (query.stringValue.isEmpty || replacement.stringValue.isEmpty)
            ? desk.style.l("填写原文和新词，或选择上方操作。", "Enter both words or choose an action.")
            : desk.style.l("没有匹配项，请换个关键词。", "No matches. Try another keyword.")
        for (i, candidate) in items.enumerated() {
            let button = NSButton(title: candidate.label, target: self, action: #selector(choose(_:)))
            button.toolTip = candidate.label
            button.isBordered = false
            button.alignment = .left
            button.cell?.lineBreakMode = .byTruncatingTail
            button.tag = i
            choices.addSubview(button)
        }
        needsLayout = true
        layoutSubtreeIfNeeded()
        // Align the top of the first row, including its two-point gutter.
        list.contentView.scroll(to: NSPoint(x: 0, y: max(0, choices.bounds.height - list.contentSize.height)))
        list.reflectScrolledClipView(list.contentView)
    }
}

enum ScreenWords {
    static func recognize(_ image: CGImage, english: Bool = false) throws -> [String] {
        let request = VNRecognizeTextRequest()
        request.recognitionLevel = .accurate
        request.recognitionLanguages = english ? ["en-US", "zh-Hans", "zh-Hant"] : ["zh-Hans", "zh-Hant", "en-US"]
        try VNImageRequestHandler(cgImage: image, options: [:]).perform([request])
        return (request.results ?? []).compactMap { $0.topCandidates(1).first?.string }
    }

    static func capture(_ id: CGDirectDisplayID, region: CGRect, scale: CGFloat) async throws -> CGImage {
        guard !region.isEmpty, region.width * region.height * scale * scale <= 24_000_000 else {
            throw CocoaError(.fileReadTooLarge)
        }
        if #available(macOS 14, *) {
            let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            guard let display = content.displays.first(where: { $0.displayID == id }) else {
                throw CocoaError(.fileReadUnknown)
            }
            let own = content.applications.filter { $0.processID == ProcessInfo.processInfo.processIdentifier }
            let filter = SCContentFilter(display: display, excludingApplications: own, exceptingWindows: [])
            let config = SCStreamConfiguration()
            config.sourceRect = region
            config.width = Int(region.width * scale)
            config.height = Int(region.height * scale)
            config.showsCursor = false
            return try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: config)
        } else {
            // macOS 13 predates the single-frame ScreenCaptureKit API.
            let pixels = region.applying(CGAffineTransform(scaleX: scale, y: scale))
            guard let image = CGDisplayCreateImage(id, rect: pixels) else { throw CocoaError(.fileReadUnknown) }
            return image
        }
    }
}

@MainActor
final class RegionSelection {
    struct Area {
        let display: CGDirectDisplayID
        let rect: CGRect
        let scale: CGFloat
    }

    private final class Overlay: NSPanel {
        override var canBecomeKey: Bool { true }
        weak var selection: RegionSelection?
        override func cancelOperation(_ sender: Any?) { selection?.cancel() }
        override func keyDown(with event: NSEvent) {
            if event.keyCode == 53 { selection?.cancel() }
            else { super.keyDown(with: event) }
        }
    }

    private final class Picker: NSView {
        var start: NSPoint?
        var region = NSRect.zero
        override var acceptsFirstResponder: Bool { true }
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
        override func resetCursorRects() { addCursorRect(bounds, cursor: .crosshair) }
        override func draw(_ dirtyRect: NSRect) {
            let shade = NSBezierPath(rect: bounds)
            shade.windingRule = .evenOdd
            if !region.isEmpty { shade.appendRect(region) }
            NSColor.black.withAlphaComponent(0.19).setFill()
            shade.fill()
            NSColor.white.setStroke()
            NSBezierPath(rect: region).stroke()
        }
        override func mouseDown(with event: NSEvent) { start = event.locationInWindow }
        override func mouseDragged(with event: NSEvent) {
            guard let start = start else { return }
            let end = event.locationInWindow
            region = NSRect(x: min(start.x, end.x), y: min(start.y, end.y), width: abs(end.x - start.x),
                            height: abs(end.y - start.y)).integral.intersection(bounds)
            needsDisplay = true
        }
        override func rightMouseDown(with event: NSEvent) { (window as? Overlay)?.selection?.cancel() }
        override func mouseUp(with event: NSEvent) {
            mouseDragged(with: event)
            guard let selection = (window as? Overlay)?.selection else { return }
            guard region.width >= 6, region.height >= 6, let screen = window?.screen,
                  let display = screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber else {
                selection.cancel()
                return
            }
            selection.finish(Area(display: display.uint32Value, rect: RegionSelection.sourceRect(region, height: bounds.height),
                                  scale: screen.backingScaleFactor))
        }
    }

    private var windows: [Overlay] = []
    private var result: ((Area?) -> Void)?

    static func sourceRect(_ region: CGRect, height: CGFloat) -> CGRect {
        CGRect(x: region.minX, y: height - region.maxY, width: region.width, height: region.height)
    }

    func begin(_ receive: @escaping (Area?) -> Void) {
        result = receive
        for screen in NSScreen.screens {
            let window = Overlay(contentRect: screen.frame, styleMask: [.borderless], backing: .buffered, defer: false)
            window.selection = self
            window.setFrame(screen.frame, display: false)
            window.contentView = Picker(frame: NSRect(origin: .zero, size: screen.frame.size))
            window.level = .statusBar
            window.hidesOnDeactivate = false
            window.isReleasedWhenClosed = false
            window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
            window.isOpaque = false
            window.backgroundColor = .clear
            window.hasShadow = false
            windows.append(window)
            window.makeKeyAndOrderFront(nil)
            window.makeFirstResponder(window.contentView)
        }
        if windows.isEmpty { cancel() }
    }

    func cancel() { finish(nil) }
    private func finish(_ area: Area?) {
        for window in windows { window.orderOut(nil) }
        windows.removeAll()
        let receive = result
        result = nil
        receive?(area)
    }
}

extension Desk {
    @objc func scan() {
        if let selection = selection { selection.cancel(); return }
        guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
            show()
            inform(style.l("请在「隐私与安全性」中允许屏幕录制后重试。", "Allow Screen Recording in Privacy & Security."))
            return
        }
        simulatedTyping.cancel()
        show()
        hide()
        let token = scanGeneration
        let version = revision
        let region = RegionSelection()
        selection = region
        region.begin { [weak self] area in
            guard let self = self else { return }
            self.selection = nil
            guard let area = area else { self.show(); return }
            Task {
                do {
                    try await Task.sleep(nanoseconds: 120_000_000)
                    guard token == self.scanGeneration && !self.panel.isVisible else { return }
                    let image = try await ScreenWords.capture(area.display, region: area.rect, scale: area.scale)
                    let preferEnglish = self.style.english
                    let lines = try await Task.detached { try ScreenWords.recognize(image, english: preferEnglish) }.value
                    guard token == self.scanGeneration && version == self.revision && !self.panel.isVisible else { return }
                    self.show()
                    if lines.isEmpty { self.inform(self.style.l("没有识别到文字，请缩小范围。", "No text found. Try a smaller area.")) }
                    else { self.present(.words, lines: lines) }
                } catch {
                    guard token == self.scanGeneration && !self.panel.isVisible else { return }
                    self.show()
                    self.inform(self.style.l("取词失败，请检查屏幕录制权限或缩小范围。", "Check Screen Recording access or select a smaller area."))
                }
            }
        }
    }
}
