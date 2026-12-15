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
        closeButton.image = NSImage(systemSymbolName: "xmark", accessibilityDescription: "关闭")
        closeButton.title = ""
        closeButton.target = self
        closeButton.action = #selector(dismiss)
        closeButton.isBordered = false
        note.font = .systemFont(ofSize: 12)
        note.textColor = .secondaryLabelColor
        for (index, label) in ["补逗号", "加括号", "撤去末段"].enumerated() {
            let button = NSButton(title: label, target: self, action: #selector(operation(_:)))
            button.tag = index
            button.bezelStyle = .rounded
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
        list.documentView = choices
        for item in [title, closeButton, query, replacement, list, note] as [NSView] { addSubview(item) }
    }
    required init?(coder: NSCoder) { fatalError() }

    override func layout() {
        super.layout()
        let width = bounds.width
        layer?.backgroundColor = NSColor.labelColor.withAlphaComponent(0.045).cgColor
        title.frame = NSRect(x: 14, y: 216, width: width - 58, height: 20)
        closeButton.frame = NSRect(x: width - 40, y: 214, width: 30, height: 26)
        let edit = desk.mode == .correction
        for (index, button) in operations.enumerated() {
            button.frame = NSRect(x: 10 + CGFloat(index) * 90, y: 177, width: 90, height: 31)
        }
        query.frame = NSRect(x: 12, y: edit ? 144 : 178, width: edit ? width / 2 - 16 : width - 24, height: 26)
        replacement.frame = NSRect(x: width / 2 + 4, y: 144, width: width / 2 - 16, height: 26)
        list.frame = NSRect(x: 10, y: 10, width: width - 20, height: edit ? 125 : 159)
        note.frame = NSRect(x: 14, y: list.frame.maxY - 28, width: width - 28, height: 22)
        let height = max(list.frame.height, CGFloat(choices.subviews.count) * 35)
        choices.frame = NSRect(x: 0, y: 0, width: list.contentSize.width, height: height)
        for (index, item) in choices.subviews.enumerated() {
            item.frame = NSRect(x: 3, y: height - CGFloat(index + 1) * 35, width: choices.frame.width - 7, height: 33)
        }
    }

    func begin(lines: [String]) {
        self.lines = lines
        stamp = desk.revision
        let edit = desk.mode == .correction
        title.stringValue = edit ? "回改   点预览确认" : "屏幕取词   点选插入"
        for button in operations { button.isHidden = !edit }
        replacement.isHidden = !edit
        replacement.placeholderString = "改为"
        query.placeholderString = edit ? "原文" : "输入原文、英文或拼音首字母"
        if edit {
            query.stringValue = (desk.editor.string as NSString).substring(with: desk.editor.selectedRange())
        }
        update()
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

    private func preview(range: NSRange, replacement: String) -> Suggestion {
        let old = desk.editor.string as NSString
        let prefix = String(old.substring(to: range.location).suffix(12))
        let suffix = String(old.substring(from: NSMaxRange(range)).prefix(12))
        let label = "\(range.location + 1)    \(prefix)\(old.substring(with: range))\(suffix)   →   \(prefix)\(replacement)\(suffix)"
        return Suggestion(range: range, text: replacement, label: label.replacingOccurrences(of: "\n", with: "↵"))
    }

    @objc private func operation(_ sender: NSButton) {
        let text = desk.editor.string
        guard !text.isEmpty else { return }
        var range = desk.editor.selectedRange()
        var value = ""
        switch sender.tag {
        case 0: value = "，"; range.length = 0
        case 1:
            if range.length == 0 { range = (text as NSString).lineRange(for: range) }
            value = "（" + (text as NSString).substring(with: range) + "）"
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
                let label = value.contains("\n") ? "插入全部识别文字" : value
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
            ? "填写原文和新词，或选择上方操作。" : "没有匹配项，请换个关键词。"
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
        if let first = choices.subviews.first { first.scrollToVisible(first.bounds) }
    }
}

enum ScreenWords {
    static func recognize(_ image: CGImage) throws -> [String] {
        let request = VNRecognizeTextRequest()
        request.recognitionLevel = .accurate
        request.recognitionLanguages = ["zh-Hans", "zh-Hant", "en-US"]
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
            inform("请在「隐私与安全性」中允许屏幕录制后重试。")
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
                    let lines = try await Task.detached { try ScreenWords.recognize(image) }.value
                    guard token == self.scanGeneration && version == self.revision && !self.panel.isVisible else { return }
                    self.show()
                    if lines.isEmpty { self.inform("没有识别到文字，请缩小范围。") }
                    else { self.present(.words, lines: lines) }
                } catch {
                    guard token == self.scanGeneration && !self.panel.isVisible else { return }
                    self.show()
                    self.inform("取词失败，请检查屏幕录制权限或缩小范围。")
                }
            }
        }
    }
}
