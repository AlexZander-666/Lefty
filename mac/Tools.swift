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
    private var words: [CapturedWord] = []
    private(set) var captureText = ""
    private var capture: NSImage?
    private var captureRegion: RegionSelection.Area?
    private var captureScale: CGFloat = 1
    private var recognizing = false
    struct TableRequest {
        let id = UUID()
        let generation: Int
        let filter: String
        let selection: NSRange
    }
    private var pendingTable: TableRequest?
    private var showingTable = false
    private var pins: [CapturePin] = []
    var hasCapture: Bool { capture != nil }
    var captureActions: [Bool] { operations.map(\.isEnabled) }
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
        for index in 0..<4 {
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
        NotificationCenter.default.addObserver(self, selector: #selector(releaseCaptures),
            name: NSApplication.willTerminateNotification, object: nil)
    }
    required init?(coder: NSCoder) { fatalError() }

    override func layout() {
        super.layout()
        let width = bounds.width
        title.frame = NSRect(x: 14, y: 216, width: width - 58, height: 20)
        closeButton.frame = NSRect(x: width - 40, y: 214, width: 30, height: 26)
        let edit = desk.mode == .correction
        let slot = (width - (edit ? 18 : 56)) / (edit ? 3 : 4)
        for (index, button) in operations.enumerated() {
            if button.isHidden { button.frame = .zero; continue }
            button.frame = NSRect(x: 12 + CGFloat(index) * slot, y: edit ? 178 : 213, width: slot - 6, height: 28)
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
        title.isHidden = !edit
        title.stringValue = style.l("回改   点预览确认", "Revise   Choose a change")
        title.textColor = style.ink
        layer?.backgroundColor = style.layer.cgColor
        note.textColor = style.secondary
        let closeLabel = style.l("关闭", "Close")
        closeButton.image = NSImage(systemSymbolName: "xmark", accessibilityDescription: closeLabel)
        closeButton.contentTintColor = style.ink
        closeButton.setAccessibilityLabel(closeLabel)
        let actions = edit
            ? [style.l("补逗号", "Comma"), style.l("加括号", "Wrap"), style.l("撤去末段", "Trim End")]
            : [style.l("置顶原图", "Pin"), style.l("复制截图", "Copy Image"), style.l("复制全文", "Copy Text"),
               style.l("编辑 ▾", "Edit ▾")]
        for (i, button) in operations.enumerated() {
            button.isHidden = !actions.indices.contains(i)
            guard !button.isHidden else { button.isEnabled = false; continue }
            button.isEnabled = edit || (i == 2 ? !captureText.isEmpty : hasCapture)
            button.setAccessibilityLabel(actions[i])
            button.toolTip = actions[i]
            button.layer?.backgroundColor = style.paper.cgColor
            button.attributedTitle = NSAttributedString(string: actions[i], attributes: [
                .font: NSFont.systemFont(ofSize: 13), .foregroundColor: button.isEnabled ? style.ink : style.secondary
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
        setLines(lines)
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
        capture = nil
        captureRegion = nil
        captureScale = 1
        recognizing = false
        pendingTable = nil
        showingTable = false
        words.removeAll()
        captureText = ""
        query.stringValue = ""
        replacement.stringValue = ""
        suggestions.removeAll()
        choices.subviews = []
    }

    func attachCapture(_ image: CGImage, scale: CGFloat, recognizing: Bool = false, region: RegionSelection.Area? = nil) {
        guard desk.mode == .words, stamp == desk.revision, scale > 0 else { return }
        let size = NSSize(width: CGFloat(image.width) / scale, height: CGFloat(image.height) / scale)
        capture = NSImage(cgImage: image, size: size)
        captureRegion = region
        captureScale = scale
        pendingTable = nil
        showingTable = false
        self.recognizing = recognizing
        applyAppearance()
    }

    func finishCapture(_ lines: [String]?) {
        guard recognizing, hasCapture, desk.mode == .words, stamp == desk.revision else { return }
        recognizing = false
        setLines(lines ?? [])
        applyAppearance()
        if lines == nil {
            desk.inform(desk.style.l("文字识别失败，原图仍可使用。", "Recognition failed. The image is still available."))
        }
    }

    @objc private func releaseCaptures(_ notification: Notification) {
        reset()
        for pin in pins { pin.close() }
        pins.removeAll()
    }

    private func captureOperation(_ index: Int) {
        let style = desk.style
        switch index {
        case 0:
            guard let capture else { return }
            pinImage(capture)
        case 1, 2:
            let item: NSPasteboardWriting
            if index == 1 {
                guard let capture else { return }
                item = capture
            } else {
                guard !captureText.isEmpty else { return }
                item = captureText as NSString
            }
            let board = NSPasteboard.general
            board.clearContents()
            desk.inform(board.writeObjects([item]) ? style.l("已复制。", "Copied.") :
                style.l("复制失败，请重试。", "Copy failed. Try again."))
        case 3:
            let menu = NSMenu()
            let items = [(style.l("标注、拼接与导出…", "Annotate, stitch & export…"), #selector(editCapture)),
                         (style.l("识别表格 · Markdown", "Read Table · Markdown"), #selector(readTable)),
                         (style.l("返回文字识别", "Return to Text Recognition"), #selector(restoreText)),
                         (style.l("向下滚动，3 秒后续接", "Scroll down to stitch in 3 seconds"), #selector(extendCapture)),
                         (style.l("上下切分并置顶", "Pin top and bottom halves"), #selector(splitRows)),
                         (style.l("左右切分并置顶", "Pin left and right halves"), #selector(splitColumns))]
            for (title, action) in items {
                if action == #selector(extendCapture) && captureRegion == nil { continue }
                if action == #selector(readTable) && showingTable { continue }
                if action == #selector(restoreText) && !showingTable { continue }
                menu.addItem(withTitle: title, action: action, keyEquivalent: "").target = self
            }
            menu.popUp(positioning: nil, at: .zero, in: operations[index])
        default: break
        }
    }

    func pinImage(_ image: NSImage) {
        guard pins.count < 5 else {
            desk.inform(desk.style.l("已置顶 5 张图，请先关闭一张。", "Close one of the five pinned images first."))
            return
        }
        let pin = CapturePin(image: image, style: desk.style, screen: desk.panel.screen)
        pin.onClose = { [weak self] closed in self?.pins.removeAll { $0 === closed } }
        pins.append(pin)
        pin.makeKeyAndOrderFront(nil)
    }

    func arrangePins() {
        let area = (desk.panel.screen ?? NSScreen.main)?.visibleFrame ?? desk.panel.frame
        for (index, pin) in pins.enumerated() {
            let offset = CGFloat(index) * 35
            pin.setFrameTopLeftPoint(NSPoint(x: min(area.maxX - pin.frame.width, area.minX + offset),
                                             y: max(area.minY + pin.frame.height, area.maxY - offset)))
            pin.orderFront(nil)
        }
    }

    @objc private func editCapture() {
        guard let image = capture?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return }
        pendingTable = nil
        desk.editImage(image, scale: captureScale)
    }

    @objc private func restoreText() {
        guard showingTable, let image = capture?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return }
        desk.readImage(image, scale: captureScale, region: captureRegion)
    }

    @objc private func readTable() {
        guard let image = capture?.cgImage(forProposedRect: nil, context: nil, hints: nil),
              let request = beginTable() else { return }
        let english = desk.style.english
        desk.inform(desk.style.l("正在本机识别表格…", "Reading the table locally…"))
        Task { [weak self] in
            let lines = await Task.detached { try? ScreenWords.table(image, english: english) }.value
            self?.finishTable(request, lines: lines)
        }
    }

    func beginTable() -> TableRequest? {
        guard hasCapture, stamp == desk.revision, desk.mode == .words, !showingTable, pendingTable == nil else { return nil }
        let request = TableRequest(generation: desk.scanGeneration, filter: query.stringValue, selection: desk.editor.selectedRange())
        pendingTable = request
        return request
    }

    func finishTable(_ request: TableRequest, lines: [String]?) {
        guard pendingTable?.id == request.id else { return }
        pendingTable = nil
        guard hasCapture, stamp == desk.revision, desk.mode == .words, request.generation == desk.scanGeneration,
              query.stringValue == request.filter, desk.editor.selectedRange() == request.selection else { return }
        guard let lines, lines.count >= 3 else {
            desk.inform(desk.style.l("未找到对齐的单行表格，已保留原结果。", "No aligned table found. Original results kept."))
            return
        }
        // A slower automatic OCR completion cannot replace the chosen view.
        recognizing = false
        showingTable = true
        query.stringValue = ""
        setLines(lines)
        applyAppearance()
        desk.inform(desk.style.l("首行为表头，请核对后点选插入。", "First row is the header. Review before inserting."))
    }

    @objc private func splitRows() { split(horizontal: true) }
    @objc private func splitColumns() { split(horizontal: false) }
    private func split(horizontal: Bool) {
        guard pins.count <= 3 else {
            desk.inform(desk.style.l("请先腾出两张贴图的位置。", "Make room for two pins first."))
            return
        }
        guard let image = capture?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return }
        let rect = CGRect(x: 0, y: 0, width: image.width, height: image.height)
        let length = horizontal ? image.height : image.width
        let parts = rect.divided(atDistance: CGFloat(length / 2), from: horizontal ? .minYEdge : .minXEdge)
        guard length > 1, let first = image.cropping(to: parts.slice), let second = image.cropping(to: parts.remainder) else { return }
        for part in [first, second] {
            let size = NSSize(width: CGFloat(part.width) / captureScale, height: CGFloat(part.height) / captureScale)
            pinImage(NSImage(cgImage: part, size: size))
        }
        arrangePins()
    }

    @objc private func extendCapture() {
        guard let area = captureRegion, let original = capture,
              let image = original.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return }
        pendingTable = nil
        let generation = desk.scanGeneration
        desk.panel.orderOut(nil)
        Task { [weak self] in
            guard let self else { return }
            @MainActor func stillCurrent() -> Bool {
                self.desk.scanGeneration == generation && self.capture === original && self.stamp == self.desk.revision &&
                    !self.desk.panel.isVisible
            }
            try? await Task.sleep(nanoseconds: 3_000_000_000)
            guard stillCurrent() else { return }
            let next = try? await ScreenWords.capture(area.display, region: area.rect, scale: area.scale)
            guard stillCurrent() else { return }
            let merged = await Task.detached { () -> CGImage? in
                guard let next, let overlap = CapturePixels.overlap(image, next) else { return nil }
                return CapturePixels.stitch(image, next, overlap: overlap)
            }.value
            guard stillCurrent() else { return }
            self.desk.show()
            if let merged { self.desk.readImage(merged, scale: area.scale, region: area) }
            else {
                self.desk.inform(self.desk.style.l("无法续接。请保留重叠内容，避开固定栏或缩小选区。",
                    "Could not stitch. Leave some overlap, avoid fixed bars or select a smaller area."))
            }
        }
    }

    func controlTextDidChange(_ obj: Notification) {
        pendingTable = nil
        update()
    }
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
        if desk.mode == .words { captureOperation(sender.tag); return }
        guard desk.mode == .correction else { return }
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

    // Build the ordered, unique list once per capture. Transliteration is only
    // needed on a direct-search miss and lives no longer than the results panel.
    private struct CapturedWord {
        let value: String
        private var phonetic: (initials: String, joined: String)?

        init(_ value: String) { self.value = value }

        mutating func matches(_ key: String) -> Bool {
            if value.localizedCaseInsensitiveContains(key) { return true }
            if phonetic == nil {
                let latin = value.applyingTransform(.toLatin, reverse: false) ?? value
                let parts = latin.folding(options: .diacriticInsensitive, locale: nil).split(whereSeparator: \.isWhitespace)
                phonetic = (String(parts.compactMap(\.first)), parts.joined(separator: ""))
            }
            guard let phonetic else { return false }
            return phonetic.initials.localizedCaseInsensitiveContains(key) || phonetic.joined.localizedCaseInsensitiveContains(key)
        }
    }

    private func setLines(_ lines: [String]) {
        words.removeAll()
        captureText = lines.joined(separator: "\n")
        if showingTable {
            // Preserve every row in the preview, including repeated values.
            words = lines.map { CapturedWord($0) }
            return
        }
        var seen = Set<String>()
        for line in lines where !line.isEmpty && seen.insert(line).inserted {
            words.append(CapturedWord(line))
        }
        for token in captureText.split(whereSeparator: { !$0.isNumber && !$0.isLetter }) {
            let value = String(token)
            if seen.insert(value).inserted { words.append(CapturedWord(value)) }
        }
    }

    func update() {
        let key = query.stringValue
        var found: [Suggestion] = []
        if desk.mode == .words {
            func add(_ value: String) {
                let insertAll = showingTable ? desk.style.l("插入完整 Markdown 表格", "Insert Markdown table")
                    : desk.style.l("插入全部识别文字", "Insert all text")
                let label = value.contains("\n") ? insertAll : value
                found.append(Suggestion(range: nil, text: value, label: label))
            }
            if key.isEmpty && !captureText.isEmpty { add(captureText) }
            for index in words.indices {
                if key.isEmpty {
                    if words[index].value == captureText { continue }
                } else if !words[index].matches(key) { continue }
                add(words[index].value)
                if !showingTable && found.count == 40 { break }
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

    private func display(_ items: [Suggestion]) {
        suggestions = items
        choices.subviews = []
        note.isHidden = !items.isEmpty
        note.stringValue = desk.mode == .correction && (query.stringValue.isEmpty || replacement.stringValue.isEmpty)
            ? desk.style.l("填写原文和新词，或选择上方操作。", "Enter both words or choose an action.")
            : desk.style.l("没有匹配项，请换个关键词。", "No matches. Try another keyword.")
        if recognizing {
            note.stringValue = desk.style.l("正在本机识别，已可置顶或复制截图。", "Reading text locally. Pin or copy the image now.")
        } else if desk.mode == .words && words.isEmpty && hasCapture {
            note.stringValue = desk.style.l("未识别到文字，仍可置顶或复制截图。", "No text found. You can still pin or copy the image.")
        }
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
    static func qrCodes(_ image: CGImage) throws -> [String] {
        let codes = VNDetectBarcodesRequest()
        codes.symbologies = [.qr]
        try VNImageRequestHandler(cgImage: image, options: [:]).perform([codes])
        return (codes.results ?? []).compactMap { $0.payloadStringValue }.filter { !$0.isEmpty }
    }

    private static func textRequest(_ english: Bool) -> VNRecognizeTextRequest {
        let request = VNRecognizeTextRequest()
        request.recognitionLevel = .accurate
        request.recognitionLanguages = english ? ["en-US", "zh-Hans", "zh-Hant"] : ["zh-Hans", "zh-Hant", "en-US"]
        return request
    }

    static func table(_ image: CGImage, english: Bool) throws -> [String]? {
        let request = textRequest(english)
        request.usesLanguageCorrection = false
        try VNImageRequestHandler(cgImage: image, options: [:]).perform([request])
        guard let results = request.results, (4...1024).contains(results.count) else { return nil }
        var cells: [CaptureTable.Cell] = []
        for item in results {
            guard let text = item.topCandidates(1).first else { return nil }
            let box = VNImageRectForNormalizedRect(item.boundingBox, image.width, image.height)
            cells.append(.init(text: text.string, box: box))
        }
        return CaptureTable.markdown(cells)
    }

    static func recognize(_ image: CGImage, english: Bool = false) throws -> [String] {
        let request = textRequest(english)
        let codes = (try? qrCodes(image)) ?? []
        do {
            try VNImageRequestHandler(cgImage: image, options: [:]).perform([request])
            let text = (request.results ?? []).compactMap { $0.topCandidates(1).first?.string }
            // Payloads are plain text. Never resolve a link or invoke another app.
            return text + codes.filter { !text.contains($0) }
        } catch {
            if codes.isEmpty { throw error }
            return codes
        }
    }

    // Keep the source rectangle in display points. Only the output raster changes.
    static func outputSize(_ width: Int, _ height: Int, maxEdge: Int? = nil) -> (width: Int, height: Int) {
        let edge = max(width, height)
        guard let maxEdge, maxEdge > 0, edge > maxEdge else { return (width, height) }
        return (max(1, width * maxEdge / edge), max(1, height * maxEdge / edge))
    }

    static func capture(_ id: CGDirectDisplayID, region: CGRect, scale: CGFloat, cursor: Bool = false,
                        maxEdge: Int? = nil) async throws -> CGImage {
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
            let size = outputSize(Int(region.width * scale), Int(region.height * scale), maxEdge: maxEdge)
            config.width = size.width
            config.height = size.height
            config.showsCursor = cursor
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
        var delayed = false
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
        var shortcut = false
        var instructions = ""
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
            if start == nil {
                let text = instructions as NSString
                let attributes: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 14, weight: .medium),
                                                                 .foregroundColor: NSColor.white]
                let size = text.size(withAttributes: attributes)
                let origin = CGPoint(x: bounds.midX - size.width / 2, y: bounds.height - size.height - 40)
                NSColor.black.withAlphaComponent(0.8).setFill()
                NSBezierPath(roundedRect: CGRect(origin: origin, size: size).insetBy(dx: -12, dy: -7),
                             xRadius: 9, yRadius: 9).fill()
                text.draw(at: origin, withAttributes: attributes)
            }
        }
        override func mouseDown(with event: NSEvent) {
            start = event.locationInWindow
            shortcut = event.modifierFlags.contains(.command) || event.modifierFlags.contains(.option)
            if event.modifierFlags.contains(.command) { region = bounds }
            else if event.modifierFlags.contains(.option) { region = windowArea(event.locationInWindow) ?? .zero }
            needsDisplay = true
        }
        private func windowArea(_ local: CGPoint) -> CGRect? {
            guard let id = window?.screen?.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber,
                  let entries = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID)
                    as? [[String: Any]] else { return nil }
            let display = CGDisplayBounds(id.uint32Value)
            for entry in entries {
                guard entry[kCGWindowLayer as String] as? Int == 0,
                      let pid = entry[kCGWindowOwnerPID as String] as? Int32,
                      pid != ProcessInfo.processInfo.processIdentifier,
                      let dictionary = entry[kCGWindowBounds as String] as? [String: Any],
                      let frame = CGRect(dictionaryRepresentation: dictionary as CFDictionary) else { continue }
                let relative = frame.offsetBy(dx: -display.minX, dy: -display.minY)
                let area = RegionSelection.sourceRect(relative, height: bounds.height).intersection(bounds)
                if area.contains(local) { return area }
            }
            return nil
        }
        override func mouseDragged(with event: NSEvent) {
            guard !shortcut, let start else { return }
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
                                  scale: screen.backingScaleFactor, delayed: event.modifierFlags.contains(.shift)))
        }
    }

    private var windows: [Overlay] = []
    private var result: ((Area?) -> Void)?

    static func sourceRect(_ region: CGRect, height: CGFloat) -> CGRect {
        CGRect(x: region.minX, y: height - region.maxY, width: region.width, height: region.height)
    }

    func begin(style: Appearance, animation: CaptureAnimation.Format?, _ receive: @escaping (Area?) -> Void) {
        result = receive
        for screen in NSScreen.screens {
            let window = Overlay(contentRect: screen.frame, styleMask: [.borderless], backing: .buffered, defer: false)
            window.selection = self
            window.setFrame(screen.frame, display: false)
            let picker = Picker(frame: NSRect(origin: .zero, size: screen.frame.size))
            let prefix = animation.map { $0 == .gif ? "GIF · 5s    " : "APNG · 5s    " } ?? ""
            picker.instructions = prefix + style.l("拖动框选   ⌥点窗口区域   ⌘点整屏   ⇧延时 3 秒   Esc 取消",
                                           "Drag to select    ⌥ Click window    ⌘ Click display    ⇧ Delay 3s    Esc Cancel")
            window.contentView = picker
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
    func readImage(_ image: CGImage, scale: CGFloat, region: RegionSelection.Area? = nil) {
        scanGeneration += 1
        let token = scanGeneration
        let preferEnglish = style.english
        present(.words)
        tools.attachCapture(image, scale: scale, recognizing: true, region: region)
        Task { [weak self] in
            let lines = await Task.detached { try? ScreenWords.recognize(image, english: preferEnglish) }.value
            guard let self, token == self.scanGeneration else { return }
            self.tools.finishCapture(lines)
        }
    }

    func editImage(_ image: CGImage, scale: CGFloat, board: Bool = false) {
        simulatedTyping.cancel()
        voice.cancel()
        let editor = CaptureEditor(image, style: style, board: board)
        guard let edited = editor.run() else { return }
        show()
        readImage(edited, scale: scale)
    }

    @objc func scan() { chooseCapture(animation: nil) }

    func chooseCapture(animation: CaptureAnimation.Format?) {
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
        region.begin(style: style, animation: animation) { [weak self] area in
            guard let self = self else { return }
            self.selection = nil
            guard let area = area else { self.show(); return }
            Task {
                do {
                    try await Task.sleep(nanoseconds: area.delayed ? 3_000_000_000 : 120_000_000)
                    guard token == self.scanGeneration && !self.panel.isVisible else { return }
                    if let animation {
                        try await CaptureAnimation.record(area, format: animation, style: self.style) {
                            self.scanGeneration == token && !self.panel.isVisible
                        }
                        if token == self.scanGeneration && !self.panel.isVisible { self.show() }
                        return
                    }
                    let image = try await ScreenWords.capture(area.display, region: area.rect, scale: area.scale)
                    guard token == self.scanGeneration && version == self.revision && !self.panel.isVisible else { return }
                    self.show()
                    self.readImage(image, scale: area.scale, region: area)
                } catch {
                    guard token == self.scanGeneration && !self.panel.isVisible else { return }
                    self.show()
                    self.inform(animation == nil
                        ? self.style.l("取词失败，请检查屏幕录制权限或缩小范围。", "Check Screen Recording access or select a smaller area.")
                        : self.style.l("动图录制或导出失败，请检查选区、权限及保存位置。",
                                       "Recording or export failed. Check the area, permissions and save location."))
                }
            }
        }
    }
}
