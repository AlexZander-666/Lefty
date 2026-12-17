import AppKit
import ScreenCaptureKit
import Vision

// These keys are consumed only by the region overlay or the focused capture
// surface. Standard text responders keep all letter keys and editing commands.
struct CaptureSelectionKeys {
    enum Target { case area, window, display, scroll }
    var target = Target.area
    var delayed = false

    mutating func choose(_ key: String, shortcuts: Shortcuts) -> Bool {
        switch key {
        case "A": target = .area
        case "W": target = .window
        case "F": target = .display
        case "D": delayed.toggle()
        case "S", "L":
            guard shortcuts.enabled(.stitch) else { return false }
            target = .scroll
        case "R": return shortcuts.enabled(.recordScreen)
        default: return false
        }
        return true
    }

    static func result(_ key: String, flags: NSEvent.ModifierFlags) -> LeftyCommand? {
        let mods = flags.intersection([.command, .control, .shift, .option])
        if mods == .command || mods == .control {
            switch key {
            case "C": return .copyImage
            case "T": return .pinCapture
            case "S": return .saveCapture
            default: return nil
            }
        }
        guard mods.isEmpty else { return nil }
        switch key {
        case "C", "Return": return .copyImage
        case "P": return .pinCapture
        case "E": return .annotate
        case "O": return .scan
        case "S": return .saveCapture
        case "T": return .readTable
        case "Q": return .readQR
        case "L": return .stitch
        default: return nil
        }
    }

    // The result panel has its own letter keys while it holds focus. Keep the
    // labels tied to that dispatcher rather than assigning menu accelerators.
    static func resultHints(_ action: LeftyCommand) -> [String] {
        var labels: [String] = []
        for key in ["C", "Return", "P", "E", "O", "S", "T", "Q", "L"] where result(key, flags: []) == action {
            labels.append(key == "Return" ? "↩" : key)
        }
        for key in ["C", "T", "S"] {
            if result(key, flags: .command) == action { labels.append("⌘" + key) }
            if result(key, flags: .control) == action { labels.append("⌃" + key) }
        }
        return labels
    }

    func status(_ style: Appearance, animation: CaptureAnimation.Format?) -> String {
        var items: [String] = []
        if let animation { items.append(animation == .gif ? "GIF · 5s" : "APNG · 5s") }
        if delayed { items.append(style.l("延时 3 秒", "Delay 3s")) }
        return items.joined(separator: "    ")
    }
}

final class DraftTools: NSView, NSTextFieldDelegate {
    struct Suggestion {
        let range: NSRange?
        let text: String
        let label: String
    }

    private unowned let desk: Desk
    // Quick Note mounts its own revision view. It never borrows the workspace's text or capture state.
    private weak var quick: Quick?
    private var editing: Bool { quick != nil || desk.mode == .correction }
    private var editor: NSTextView { quick?.editor ?? desk.editor }
    private var revision: Int { quick?.revision ?? desk.revision }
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
    private var showingCodes = false
    private var pins: [CapturePin] = []
    var hasCapture: Bool { capture != nil }
    var hasPins: Bool { !pins.isEmpty }
    private static let reviseButtons: [LeftyCommand] = [.comma, .wrap, .trim]
    private static let captureButtons: [LeftyCommand] = [.pinCapture, .copyImage, .copyText]
    private static let captureMenu: [LeftyCommand] = [.annotate, .saveCapture, .readTable, .readQR, .restoreText,
                                                      .stitch, .splitRows, .splitColumns]
    override var acceptsFirstResponder: Bool { hasCapture }

    func captureKey(_ event: NSEvent) -> Bool {
        guard hasCapture, desk.mode == .words, desk.panel.firstResponder === self,
              desk.panel.attachedSheet == nil, !desk.editor.hasMarkedText() else { return false }
        let key = event.keyCode == 36 || event.keyCode == 76 ? "Return" : KeyChord.name(for: event.keyCode)
        guard let key, let action = CaptureSelectionKeys.result(key, flags: event.modifierFlags) else { return false }
        if event.isARepeat { return true }
        if action == .scan {
            guard desk.shortcuts.enabled(.scan) else { return true }
            if showingTable || showingCodes { run(.restoreText) }
            window?.makeFirstResponder(query)
        } else { run(action) }
        return true
    }

    func available(_ command: LeftyCommand) -> Bool {
        guard desk.shortcuts.enabled(command), stamp == revision else { return false }
        if command.scope == .correction { return editing }
        guard quick == nil, command.scope == .capture, desk.mode == .words else { return false }
        switch command {
        case .copyText: return !captureText.isEmpty
        case .readTable: return hasCapture && !showingTable
        case .readQR: return hasCapture && !showingTable && !showingCodes
        case .restoreText: return hasCapture && (showingTable || showingCodes)
        case .stitch: return hasCapture && captureRegion != nil
        default: return hasCapture
        }
    }

    func run(_ command: LeftyCommand) {
        guard available(command) else { return }
        if let index = Self.reviseButtons.firstIndex(of: command) { operation(operations[index]); return }
        if let index = Self.captureButtons.firstIndex(of: command) { operation(operations[index]); return }
        switch command {
        case .annotate: editCapture()
        case .saveCapture:
            guard let image = capture?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return }
            do { try CaptureEditor.savePNG(image) }
            catch { desk.inform(desk.style.l("存储失败。", "Save failed.")) }
        case .readQR: readCodes()
        case .readTable: readTable()
        case .restoreText: restoreText()
        case .stitch: extendCapture()
        case .splitRows: splitRows()
        case .splitColumns: splitColumns()
        default: break
        }
    }
    var captureActions: [Bool] { operations.map(\.isEnabled) }
    private(set) var suggestions: [Suggestion] = []
    private var stamp = 0

    init(desk: Desk, quick: Quick? = nil) {
        self.desk = desk
        self.quick = quick
        super.init(frame: .zero)
        roundSurface(16)
        title.font = .systemFont(ofSize: 13, weight: .semibold)
        closeButton.title = ""
        closeButton.target = self
        closeButton.action = #selector(dismiss)
        closeButton.isBordered = false
        note.font = .systemFont(ofSize: 12)
        for index in 0..<4 {
            let button = NSButton(title: "", target: self, action: #selector(operation(_:)))
            button.tag = index
            button.roundSurface(11)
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
        let edit = editing
        let count = operations.filter { !$0.isHidden }.count
        let slot = (width - (edit ? 18 : 56)) / CGFloat(max(1, count))
        var index = 0
        for button in operations {
            if button.isHidden { button.frame = .zero; continue }
            button.frame = NSRect(x: 12 + CGFloat(index) * slot, y: edit ? 178 : 213, width: slot - 6, height: 28)
            index += 1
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
        let edit = editing
        title.isHidden = !edit
        title.stringValue = desk.shortcuts.displayName(.revise, style)
        title.textColor = style.ink
        layer?.backgroundColor = style.layer.cgColor
        note.textColor = style.secondary
        let closeLabel = style.l("关闭", "Close")
        closeButton.image = NSImage(systemSymbolName: "xmark", accessibilityDescription: closeLabel)
        closeButton.contentTintColor = style.ink
        closeButton.setAccessibilityLabel(closeLabel)
        closeButton.toolTip = closeLabel + "  Esc"
        let actions = edit ? Self.reviseButtons : Self.captureButtons
        for (i, button) in operations.enumerated() {
            let action = actions.indices.contains(i) ? actions[i] : nil
            let menuVisible = !edit && Self.captureMenu.contains { desk.shortcuts.enabled($0) }
            button.isHidden = action.map { !desk.shortcuts.enabled($0) } ?? !menuVisible
            guard !button.isHidden else { button.isEnabled = false; continue }
            button.isEnabled = action.map { available($0) } ?? Self.captureMenu.contains { available($0) }
            let label = action.map { desk.shortcuts.displayName($0, style) } ?? style.l("编辑 ▾", "Edit ▾")
            button.menu = action.map { desk.commandMenu($0) }
            let fixed = action.map { hasCapture ? CaptureSelectionKeys.resultHints($0) : [] } ?? []
            let hint = action.map { desk.shortcuts.hint($0, extra: fixed) } ?? ""
            let all = action.map { desk.shortcuts.hint($0, all: true, extra: fixed) } ?? ""
            button.setAccessibilityLabel(label)
            button.toolTip = label + all
            button.setAccessibilityHelp((action?.description(style) ?? label) + all)
            button.image = NSImage(systemSymbolName: action?.symbol ?? "ellipsis", accessibilityDescription: label)
            button.imagePosition = button.image == nil ? .noImage : .imageOnly
            button.contentTintColor = button.isEnabled ? style.ink : style.secondary
            button.cell?.lineBreakMode = .byTruncatingMiddle
            button.layer?.backgroundColor = style.paper.cgColor
            button.attributedTitle = NSAttributedString(string: label + hint, attributes: [
                .font: NSFont.systemFont(ofSize: 13), .foregroundColor: button.isEnabled ? style.ink : style.secondary
            ])
        }
        replacement.isHidden = !edit
        replacement.placeholderString = style.l("改为", "Replace with")
        query.placeholderString = edit ? style.l("原文", "Find") : style.l("输入原文、英文或拼音首字母", "Search text or Pinyin initials")
        query.toolTip = !edit && hasCapture && desk.shortcuts.enabled(.scan) ? style.l("搜索  O", "Search  O") : nil
        for field in [query, replacement] {
            field.textColor = style.ink
            field.backgroundColor = style.paper
            field.setAccessibilityLabel(field.placeholderString ?? "")
        }
        if edit { display(suggestions) } else { update() }
    }

    func begin(lines: [String]) {
        setLines(lines)
        stamp = revision
        let edit = editing
        if edit {
            query.stringValue = (editor.string as NSString).substring(with: editor.selectedRange())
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
        showingCodes = false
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
        showingCodes = false
        self.recognizing = recognizing
        applyAppearance()
        if region != nil { window?.makeFirstResponder(self) }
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

    @objc private func runMenuCommand(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String, let action = LeftyCommand(rawValue: id) else { return }
        run(action)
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
            desk.inform(board.writeObjects([item]) ? "" :
                style.l("复制失败，请重试。", "Copy failed. Try again."))
        case 3:
            let menu = NSMenu()
            for action in Self.captureMenu where available(action) {
                let fixed = CaptureSelectionKeys.resultHints(action)
                let name = desk.shortcuts.displayName(action, style)
                let item = menu.addItem(withTitle: name + desk.shortcuts.hint(action, extra: fixed),
                                        action: #selector(runMenuCommand(_:)), keyEquivalent: "")
                item.toolTip = name + desk.shortcuts.hint(action, all: true, extra: fixed)
                item.target = self
                item.image = NSImage(systemSymbolName: action.symbol, accessibilityDescription: name)
                item.representedObject = action.rawValue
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
        pin.onClose = { [weak self] closed in
            self?.pins.removeAll { $0 === closed }
            self?.desk.releaseUnusedTools()
        }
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
        guard showingTable || showingCodes,
              let image = capture?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return }
        desk.readImage(image, scale: captureScale, region: captureRegion)
    }

    private func readCodes() {
        guard let image = capture?.cgImage(forProposedRect: nil, context: nil, hints: nil),
              let request = beginTable() else { return }
        desk.inform(desk.style.l("正在识别二维码…", "Reading QR codes…"))
        Task { [weak self] in
            let codes = await Task.detached { try? ScreenWords.qrCodes(image) }.value
            self?.finishTable(request, lines: codes, qr: true)
        }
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

    func finishTable(_ request: TableRequest, lines: [String]?, qr: Bool = false) {
        guard pendingTable?.id == request.id else { return }
        pendingTable = nil
        guard hasCapture, stamp == desk.revision, desk.mode == .words, request.generation == desk.scanGeneration,
              query.stringValue == request.filter, desk.editor.selectedRange() == request.selection else { return }
        guard let lines, lines.count >= (qr ? 1 : 3) else {
            desk.inform(qr ? desk.style.l("未识别到二维码", "No QR code found") :
                desk.style.l("未找到对齐的单行表格，已保留原结果。", "No aligned table found. Original results kept."))
            return
        }
        // A slower automatic OCR completion cannot replace the chosen view.
        recognizing = false
        showingTable = !qr
        showingCodes = qr
        query.stringValue = ""
        setLines(lines)
        applyAppearance()
        desk.inform("")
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
    @objc private func dismiss() {
        if let quick { quick.closeRevision() } else { desk.present(.draft) }
    }
    @objc private func confirmOnlyResult() {
        if suggestions.count == 1 || !editing { apply(at: 0) }
    }
    @objc private func choose(_ sender: NSButton) {
        guard sender.superview === choices else { return }
        apply(at: sender.tag)
    }
    func apply(at index: Int) {
        guard suggestions.indices.contains(index), stamp == revision else { return }
        let choice = suggestions[index]
        if let quick {
            guard quick.revisionTools === self, let range = choice.range else { return }
            dismiss()
            quick.replace(range, with: choice.text)
            return
        }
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
        let old = editor.string as NSString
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
        guard !sender.isHidden, sender.isEnabled else { return }
        if !editing && desk.mode == .words { captureOperation(sender.tag); return }
        guard editing else { return }
        let text = editor.string
        guard !text.isEmpty else { return }
        var range = editor.selectedRange()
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
        if showingTable || showingCodes {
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
        if !editing && desk.mode == .words {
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
            let text = editor.string as NSString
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
        note.stringValue = editing && (query.stringValue.isEmpty || replacement.stringValue.isEmpty)
            ? "" : desk.style.l("没有匹配项", "No matches")
        if recognizing {
            note.stringValue = desk.style.l("正在识别…", "Recognizing text…")
        } else if desk.mode == .words && words.isEmpty && hasCapture {
            note.stringValue = desk.style.l("未识别到文字", "No text found")
        }
        for (i, candidate) in items.enumerated() {
            let button = NSButton(title: candidate.label, target: self, action: #selector(choose(_:)))
            button.toolTip = candidate.label
            button.isBordered = false
            button.alignment = .left
            button.cell?.lineBreakMode = .byTruncatingTail
            if !editing {
                button.wantsLayer = true
                button.layer?.backgroundColor = desk.style.paper.cgColor
                button.roundSurface(10)
                button.layer?.borderWidth = NSWorkspace.shared.accessibilityDisplayShouldIncreaseContrast ? 1 : 0
                button.layer?.borderColor = desk.style.ink.cgColor
                button.attributedTitle = NSAttributedString(string: "  " + candidate.label, attributes: [
                    .foregroundColor: desk.style.ink, .font: NSFont.systemFont(ofSize: 13)
                ])
                button.setAccessibilityLabel(candidate.label)
            }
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

    static func recognize(_ image: CGImage, english: Bool = false, includeCodes: Bool = true) throws -> [String] {
        let request = textRequest(english)
        let codes = includeCodes ? (try? qrCodes(image)) ?? [] : []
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

final class CaptureControls: NSView {
    private(set) var buttons: [StudioButton] = []
    private let tools = NSMenu()
    var choose: ((String) -> Void)?
    var launch: ((LeftyCommand) -> Void)?

    init(style: Appearance, shortcuts: Shortcuts, recording: Bool, registered: Set<UInt32>? = nil,
         maxWidth: CGFloat = .greatestFiniteMagnitude) {
        super.init(frame: .zero)
        appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        wantsLayer = true
        layer?.backgroundColor = style.paper.cgColor
        roundSurface(15)
        layer?.borderWidth = NSWorkspace.shared.accessibilityDisplayShouldIncreaseContrast ? 2 : 1
        layer?.borderColor = (NSWorkspace.shared.accessibilityDisplayShouldIncreaseContrast ? style.ink : style.edge).cgColor
        let l = style.l
        var entries = [("A", l("框选", "Area")), ("W", l("窗口", "Window")), ("F", l("整屏", "Display")),
                       ("D", l("延时", "Delay"))]
        if !recording {
            if shortcuts.enabled(.stitch) { entries.append(("S", shortcuts.displayName(.stitch, style))) }
            if shortcuts.enabled(.recordScreen) { entries.append(("R", shortcuts.displayName(.recordScreen, style))) }
            for action in LeftyCommand.captureTools where action != .recordScreen && shortcuts.enabled(action) {
                let name = shortcuts.displayName(action, style)
                let item = tools.addItem(withTitle: name + shortcuts.hint(action, registered: registered),
                                         action: #selector(run(_:)), keyEquivalent: "")
                item.toolTip = name + shortcuts.hint(action, all: true, registered: registered)
                item.representedObject = action.rawValue
                item.target = self
                item.image = NSImage(systemSymbolName: action.symbol, accessibilityDescription: name)
            }
            if !tools.items.isEmpty { entries.append(("tools", l("工具 ▴", "Tools ▴"))) }
        }
        var x: CGFloat = 5, y: CGFloat = 5, right: CGFloat = 0
        let symbols = ["A": "viewfinder", "W": "macwindow", "F": "display", "D": "timer",
                       "S": LeftyCommand.stitch.symbol, "R": LeftyCommand.recordScreen.symbol, "tools": "ellipsis"]
        for entry in entries {
            let (key, title) = entry
            let button = StudioButton(frame: .zero)
            button.title = key == "tools" ? title : title + "  " + key
            button.symbolName = symbols[key]
            button.target = self
            button.action = #selector(click(_:))
            button.style = style
            button.setAccessibilityLabel(title)
            button.identifier = NSUserInterfaceItemIdentifier(key)
            switch key {
            case "tools": button.toolTip = l("拍点啥", "Screen Grabs")
            case "S": button.toolTip = button.title + " / L"
            case "R": button.toolTip = button.title + shortcuts.hint(.recordScreen, all: true, registered: registered)
            default: button.toolTip = button.title
            }
            let width: CGFloat = 40
            if x > 5 && x + width + 5 > maxWidth { x = 5; y += 32 }
            button.frame = CGRect(x: x, y: y, width: width, height: 30)
            right = max(right, button.frame.maxX)
            x = button.frame.maxX + 2
            button.isBordered = false
            addSubview(button)
            buttons.append(button)
        }
        frame.size = CGSize(width: right + 5, height: y + 35)
        update(CaptureSelectionKeys())
    }

    required init?(coder: NSCoder) { fatalError() }

    func update(_ keys: CaptureSelectionKeys) {
        let selected: String
        switch keys.target {
        case .area: selected = "A"
        case .window: selected = "W"
        case .display: selected = "F"
        case .scroll: selected = "S"
        }
        for button in buttons {
            let key = button.identifier?.rawValue
            button.primary = selected == key || (keys.delayed && key == "D")
        }
    }

    @objc private func click(_ sender: NSButton) {
        guard let key = sender.identifier?.rawValue else { return }
        if key == "tools" { tools.popUp(positioning: nil, at: CGPoint(x: 0, y: sender.bounds.maxY), in: sender) }
        else { choose?(key) }
    }

    @objc private func run(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String, let action = LeftyCommand(rawValue: id) else { return }
        launch?(action)
    }
}

// Overlay geometry is in display-local AppKit points. Convert the final rectangle only once.
struct CaptureBoxDrag {
    static let minimum: CGFloat = 6
    private let initial: CGRect
    private let start: CGPoint
    private let horizontal: Int
    private let vertical: Int

    init(_ region: CGRect, at point: CGPoint) {
        start = point
        initial = !region.isEmpty && region.insetBy(dx: -5, dy: -5).contains(point) ? region : .zero
        func edge(_ position: CGFloat, _ low: CGFloat, _ high: CGFloat) -> Int {
            let tolerance = min(5, (high - low) / 3)
            if position <= low + tolerance { return -1 }
            if position >= high - tolerance { return 1 }
            return 0
        }
        horizontal = edge(point.x, region.minX, region.maxX)
        vertical = edge(point.y, region.minY, region.maxY)
    }

    func rect(to end: CGPoint, within bounds: CGRect) -> CGRect {
        if initial.isEmpty {
            return CGRect(x: min(start.x, end.x), y: min(start.y, end.y),
                          width: abs(end.x - start.x), height: abs(end.y - start.y)).integral.intersection(bounds)
        }
        let dx = (end.x - start.x).rounded(), dy = (end.y - start.y).rounded()
        if horizontal == 0 && vertical == 0 {
            return initial.offsetBy(dx: max(bounds.minX - initial.minX, min(dx, bounds.maxX - initial.maxX)),
                                    dy: max(bounds.minY - initial.minY, min(dy, bounds.maxY - initial.maxY)))
        }
        let x1 = horizontal < 0 ? max(bounds.minX, min(initial.maxX - Self.minimum, initial.minX + dx)) : initial.minX
        let x2 = horizontal > 0 ? min(bounds.maxX, max(initial.minX + Self.minimum, initial.maxX + dx)) : initial.maxX
        let y1 = vertical < 0 ? max(bounds.minY, min(initial.maxY - Self.minimum, initial.minY + dy)) : initial.minY
        let y2 = vertical > 0 ? min(bounds.maxY, max(initial.minY + Self.minimum, initial.maxY + dy)) : initial.maxY
        return CGRect(x: x1, y: y1, width: x2 - x1, height: y2 - y1)
    }
}

@MainActor
final class RegionSelection {
    struct Area {
        let display: CGDirectDisplayID
        let rect: CGRect
        let scale: CGFloat
        var delayed = false
        var scroll = false
        var movie = false
    }

    private final class Overlay: NSPanel {
        override var canBecomeKey: Bool { true }
        weak var selection: RegionSelection?
        override func cancelOperation(_ sender: Any?) { selection?.cancel() }
        override func sendEvent(_ event: NSEvent) {
            if event.type == .keyDown {
                if event.keyCode == 53 { selection?.cancel(); return }
                if selection?.handle(event) == true { return }
            }
            super.sendEvent(event)
        }
    }

    private final class Picker: NSView {
        var controls: CaptureControls?
        private let options = StudioButton(frame: .zero)
        func installOptions(style: Appearance, safe: CGRect) {
            options.style = style
            options.identifier = NSUserInterfaceItemIdentifier("recordOptions")
            options.isBordered = false
            options.setSymbol("ellipsis", label: style.l("打开 macOS 录屏设置", "Open macOS recording options"))
            options.frame = CGRect(x: safe.maxX - 54, y: safe.minY + 60, width: 44, height: 32)
            options.isHidden = true
            options.target = self
            options.action = #selector(openSettings)
            addSubview(options)
        }
        @objc private func openSettings() { selection?.recordingOptions() }
        func showMovieOptions(_ active: Bool) {
            options.isHidden = !active
            if active {
                for b in controls?.buttons ?? [] where ["R","S","tools"].contains(b.identifier?.rawValue ?? "") {
                    b.isEnabled = false
                }
            }
            needsDisplay = true
        }
        var gesture: CaptureBoxDrag?
        var region = NSRect.zero
        var shortcut = false
        var delayed = false
        private var selection: RegionSelection? { (window as? Overlay)?.selection }
        private var adjusting: Bool { selection?.editing === self && gesture == nil }
        var status: String {
            guard let selection else { return "" }
            var keys = selection.keys
            keys.delayed = keys.delayed || delayed
            let status = keys.status(selection.style, animation: selection.animation)
            guard selection.movie else { return status }
            return [selection.style.l("无声 MP4 · 影片/Lefty · … 系统设置", "Silent MP4 · Movies/Lefty · … Options"),
                    status].filter { !$0.isEmpty }.joined(separator: "    ")
        }
        override var acceptsFirstResponder: Bool { true }
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
        override func resetCursorRects() {
            addCursorRect(bounds, cursor: .crosshair)
            guard adjusting else { return }
            addCursorRect(region, cursor: .openHand)
            for x in [region.minX, region.maxX] {
                addCursorRect(CGRect(x: x - 5, y: region.minY, width: 10, height: region.height), cursor: .resizeLeftRight)
            }
            for y in [region.minY, region.maxY] {
                addCursorRect(CGRect(x: region.minX, y: y - 5, width: region.width, height: 10), cursor: .resizeUpDown)
            }
        }
        override func draw(_ dirtyRect: NSRect) {
            let shade = NSBezierPath(rect: bounds)
            shade.windingRule = .evenOdd
            if !region.isEmpty { shade.appendRect(region) }
            NSColor.black.withAlphaComponent(0.19).setFill()
            shade.fill()
            if !region.isEmpty {
                // A completely transparent area in a nonopaque window can pass clicks
                // through to the app underneath. The overlay is removed before capture.
                NSColor.black.withAlphaComponent(0.015).setFill()
                NSBezierPath(rect: region).fill()
                let border = NSBezierPath(rect: region)
                NSColor.black.withAlphaComponent(0.55).setStroke()
                border.lineWidth = 3
                border.stroke()
                NSColor.white.setStroke()
                border.lineWidth = 1
                border.stroke()
            }
            if adjusting {
                for x in [region.minX, region.midX, region.maxX] {
                    for y in [region.minY, region.midY, region.maxY] where x != region.midX || y != region.midY {
                        let dot = NSBezierPath(ovalIn: CGRect(x: x - 3.5, y: y - 3.5, width: 7, height: 7))
                        NSColor.black.setFill()
                        dot.fill()
                        dot.stroke()
                    }
                }
            }
            var hint = gesture == nil ? status : ""
            if adjusting, let selection {
                let scale = window?.backingScaleFactor ?? 1
                let size = "\(Int(region.width * scale)) × \(Int(region.height * scale)) px"
                let keys = selection.movie
                    ? selection.style.l("回车开始录屏   Esc 取消", "Return to record   Esc to cancel")
                    : selection.style.l("回车确认   Esc 取消", "Return to capture   Esc to cancel")
                hint = [size, hint, keys].filter { !$0.isEmpty }.joined(separator: "    ")
            }
            if !hint.isEmpty {
                let text = hint as NSString
                let attributes: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 14, weight: .medium),
                                                                 .foregroundColor: NSColor.white]
                let size = text.size(withAttributes: attributes)
                let y = adjusting && region.midY > bounds.midY ? 40 : bounds.height - size.height - 40
                let origin = CGPoint(x: bounds.midX - size.width / 2, y: y)
                NSColor.black.withAlphaComponent(0.8).setFill()
                NSBezierPath(roundedRect: CGRect(origin: origin, size: size).insetBy(dx: -12, dy: -7),
                             xRadius: 13, yRadius: 13).fill()
                text.draw(at: origin, withAttributes: attributes)
            }
        }
        override func mouseDown(with event: NSEvent) {
            guard let selection else { return }
            let accept = adjusting && event.clickCount == 2 && region.contains(event.locationInWindow)
            selection.prepare(self)
            gesture = CaptureBoxDrag(region, at: event.locationInWindow)
            let target = selection.keys.target
            let display = event.modifierFlags.contains(.command) || target == .display
            let single = event.modifierFlags.contains(.option) || target == .window
            shortcut = display || single || accept
            if display { region = bounds }
            else if single { region = windowArea(event.locationInWindow) ?? .zero }
            window?.invalidateCursorRects(for: self)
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
            guard !shortcut, let gesture else { return }
            region = gesture.rect(to: event.locationInWindow, within: bounds)
            needsDisplay = true
        }
        override func rightMouseDown(with event: NSEvent) { (window as? Overlay)?.selection?.cancel() }
        override func mouseUp(with event: NSEvent) {
            guard gesture != nil, let selection else { return }
            mouseDragged(with: event)
            gesture = nil
            guard region.width >= CaptureBoxDrag.minimum, region.height >= CaptureBoxDrag.minimum else {
                selection.cancel()
                return
            }
            delayed = delayed || event.modifierFlags.contains(.shift)
            // Never start recording on mouse-up, including a window/display
            // shortcut or a double click. The user must explicitly press Return.
            if !selection.movie && (shortcut || selection.animation != nil || selection.keys.target != .area) {
                confirm()
                return
            }
            selection.editing = self
            window?.invalidateCursorRects(for: self)
            needsDisplay = true
        }
        func confirm() {
            guard let selection, gesture == nil else { return }
            guard let screen = window?.screen,
                  let display = screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber else {
                selection.cancel()
                return
            }
            selection.finish(Area(display: display.uint32Value, rect: RegionSelection.sourceRect(region, height: bounds.height),
                                  scale: screen.backingScaleFactor, delayed: delayed || selection.keys.delayed,
                                  scroll: !selection.movie && selection.keys.target == .scroll,
                                  movie: selection.movie))
        }
    }

    private var windows: [Overlay] = []
    private weak var editing: Picker?
    private func prepare(_ picker: Picker) {
        for window in windows { (window.contentView as? Picker)?.controls?.isHidden = true }
        if let old = editing, old !== picker {
            editing = nil
            old.region = .zero
            old.delayed = false
            old.needsDisplay = true
            old.window?.invalidateCursorRects(for: old)
        }
    }
    private var result: ((Area?) -> Void)?
    private var keys = CaptureSelectionKeys()
    private var style = Appearance.standard
    private var shortcuts = Shortcuts()
    private var animation: CaptureAnimation.Format?
    private var snapshotOnly = false
    private var movie = false
    var runTool: ((LeftyCommand) -> Void)?
    var openRecordingOptions: (() -> Void)?

    private func recordingOptions() {
        guard result != nil, movie, shortcuts.enabled(.recordScreen) else { return }
        let open = openRecordingOptions
        cancel()
        open?()
    }

    private func launch(_ action: LeftyCommand) {
        guard result != nil, animation == nil, !movie, !snapshotOnly, shortcuts.enabled(action), LeftyCommand.captureTools.contains(action) else { return }
        let run = runTool
        cancel()
        run?(action)
    }

    private func handle(_ event: NSEvent) -> Bool {
        guard !event.isARepeat, event.modifierFlags.intersection([.command, .option, .control, .shift]).isEmpty,
              !windows.contains(where: { ($0.contentView as? Picker)?.gesture != nil }) else { return false }
        if let editing {
            if event.keyCode == 36 || event.keyCode == 76 { editing.confirm() }
            else if KeyChord.name(for: event.keyCode) == "R" { choose("R") }
            return true
        }
        guard let name = KeyChord.name(for: event.keyCode) else { return false }
        return choose(name)
    }

    @discardableResult
    private func choose(_ name: String) -> Bool {
        guard (animation == nil && !snapshotOnly && !movie) || ["A", "W", "F", "D"].contains(name),
              keys.choose(name, shortcuts: shortcuts) else { return false }
        if name == "R" {
            movie = true
            keys.target = .area
        }
        for window in windows {
            guard let picker = window.contentView as? Picker else { continue }
            picker.controls?.update(keys)
            picker.showMovieOptions(movie)
        }
        return true
    }

    static func sourceRect(_ region: CGRect, height: CGFloat) -> CGRect {
        CGRect(x: region.minX, y: height - region.maxY, width: region.width, height: region.height)
    }

    func begin(style: Appearance, animation: CaptureAnimation.Format?, shortcuts: Shortcuts, registered: Set<UInt32>? = nil,
               snapshotOnly: Bool = false, movie: Bool = false,
               _ receive: @escaping (Area?) -> Void) {
        guard !movie || (animation == nil && shortcuts.enabled(.recordScreen)) else { receive(nil); return }
        self.style = style
        self.animation = animation
        self.snapshotOnly = snapshotOnly
        self.movie = movie
        self.shortcuts = shortcuts
        keys = CaptureSelectionKeys()
        result = receive
        for screen in NSScreen.screens {
            let window = Overlay(contentRect: screen.frame, styleMask: [.borderless], backing: .buffered, defer: false)
            window.selection = self
            window.worksWhenModal = true
            if #unavailable(macOS 14) { window.sharingType = .none }
            window.setFrame(screen.frame, display: false)
            let picker = Picker(frame: NSRect(origin: .zero, size: screen.frame.size))
            let safe = screen.visibleFrame.offsetBy(dx: -screen.frame.minX, dy: -screen.frame.minY)
            let controls = CaptureControls(style: style, shortcuts: shortcuts, recording: animation != nil || snapshotOnly || movie,
                                           registered: registered, maxWidth: safe.width - 18)
            controls.setFrameOrigin(CGPoint(x: max(0, safe.maxX - controls.frame.width - 9), y: safe.minY + 12))
            controls.choose = { [weak self] key in self?.choose(key) }
            controls.launch = { [weak self] action in self?.launch(action) }
            picker.addSubview(controls)
            picker.controls = controls
            picker.installOptions(style: style, safe: safe)
            picker.showMovieOptions(movie)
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
    // Exercise the same event path as the full-screen picker without displaying
    // a window, accessing screen pixels or invoking a capture callback.
    static func checkAdjustment() -> Bool {
        let selection = RegionSelection()
        selection.snapshotOnly = true
        guard !selection.choose("R"), !selection.choose("S"), !selection.choose("L"),
              selection.choose("W"), selection.choose("A") else { return false }
        let frame = CGRect(x: 0, y: 0, width: 400, height: 300)
        let window = Overlay(contentRect: frame, styleMask: [.borderless], backing: .buffered, defer: false)
        let picker = Picker(frame: frame)
        window.contentView = picker
        window.selection = selection
        selection.windows = [window]
        func drag(_ from: CGPoint, _ to: CGPoint) {
            guard let down = NSEvent.mouseEvent(with: .leftMouseDown, location: from, modifierFlags: [], timestamp: 1,
                windowNumber: window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1),
                  let up = NSEvent.mouseEvent(with: .leftMouseUp, location: to, modifierFlags: [], timestamp: 1.5,
                windowNumber: window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 0) else { return }
            picker.mouseDown(with: down)
            picker.mouseUp(with: up)
        }
        drag(CGPoint(x: 40, y: 40), CGPoint(x: 240, y: 180))
        guard selection.editing === picker, selection.windows.count == 1, !window.isVisible, picker.status.isEmpty else { return false }
        picker.delayed = true
        guard picker.status == "延时 3 秒" else { return false }
        picker.delayed = false
        drag(CGPoint(x: 90, y: 90), CGPoint(x: 100, y: 110))
        drag(CGPoint(x: 250, y: 200), CGPoint(x: 280, y: 220))
        guard picker.region == CGRect(x: 50, y: 60, width: 230, height: 160) else { return false }
        selection.snapshotOnly = false
        let previous = picker.region
        guard selection.choose("R"), selection.movie, picker.region == previous, picker.status.contains("MP4"),
              !selection.choose("S") else { return false }
        drag(CGPoint(x: 100, y: 120), CGPoint(x: 120, y: 130))
        guard selection.editing === picker, selection.windows.count == 1 else { return false }
        var settings = 0, cancelled = false
        selection.result = { cancelled = $0 == nil }
        selection.openRecordingOptions = { settings += 1 }
        selection.recordingOptions()
        selection.recordingOptions()
        return settings == 1 && cancelled && selection.windows.isEmpty && selection.editing == nil
    }

    private func finish(_ area: Area?) {
        editing = nil
        for window in windows { window.orderOut(nil) }
        windows.removeAll()
        let receive = result
        result = nil
        receive?(area)
    }
}

// An animation may still be collecting frames while an independent snapshot
// is requested. Neither activity owns the editor or the other one's token.
@MainActor
final class CaptureSession {
    private var movie: UUID?
    fileprivate var video: RegionMovie?
    private var still: UUID?
    private var delay: Timer?
    private var results: [SnapshotPanel] = []
    var recording: Bool { movie != nil }
    fileprivate var takingPhoto: Bool { still != nil }

    fileprivate func begin(movie: Bool) -> UUID? {
        guard movie ? !recording : !takingPhoto else { return nil }
        let id = UUID()
        if movie { self.movie = id } else { still = id }
        return id
    }

    fileprivate func current(_ id: UUID) -> Bool { movie == id || still == id }
    fileprivate func finish(_ id: UUID) {
        if movie == id { movie = nil; video = nil }
        if still == id { still = nil }
    }
    func cancel() {
        video?.stop()
        video = nil
        delay?.invalidate()
        delay = nil
        movie = nil
        still = nil
        let windows = results
        results.removeAll()
        for window in windows { window.close() }
    }
    fileprivate func present(_ image: CGImage, scale: CGFloat, desk: Desk) {
        let panel = SnapshotPanel(image: image, scale: scale, desk: desk)
        panel.dismissed = { [weak self] window in self?.results.removeAll { $0 === window } }
        results.append(panel)
        panel.makeKeyAndOrderFront(nil)
    }

    // Native save panels can run a nested modal loop.
    nonisolated static func deliver(_ body: @escaping @MainActor @Sendable () -> Void) {
        RunLoop.main.perform(inModes: [.default, .modalPanel]) {
            MainActor.assumeIsolated { body() }
        }
    }

    fileprivate func snapshot(_ area: RegionSelection.Area, id: UUID,
                              completion: @escaping @MainActor @Sendable (CGImage?) -> Void) {
        // A main-actor task awaiting the nested modal loop can be delayed until
        // the dialog closes. Arm the delay directly in both AppKit modes.
        let fireDate = Date(timeIntervalSinceNow: area.delayed ? 3 : 0.12)
        let timer = Timer(fire: fireDate, interval: 0, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, self.still == id else { return }
                self.delay = nil
                Task.detached { [weak self] in
                    let image = try? await ScreenWords.capture(area.display, region: area.rect, scale: area.scale)
                    CaptureSession.deliver { [weak self] in
                        guard let self, self.still == id else { return }
                        self.finish(id)
                        completion(image)
                    }
                }
            }
        }
        delay = timer
        RunLoop.main.add(timer, forMode: .default)
        RunLoop.main.add(timer, forMode: .modalPanel)
    }

    static func checkIsolation() -> Bool {
        let jobs = CaptureSession()
        guard let movie = jobs.begin(movie: true), let first = jobs.begin(movie: false),
              jobs.begin(movie: true) == nil, jobs.begin(movie: false) == nil else { return false }
        jobs.finish(first)
        guard jobs.current(movie), let next = jobs.begin(movie: false) else { return false }
        jobs.finish(first)
        jobs.finish(movie)
        guard jobs.current(next), !jobs.recording else { return false }
        let area = RegionSelection.Area(display: 0, rect: CGRect(x: 7,y: 13,width: 1920,height: 1080), scale: 2)
        guard RegionMovie.pixelSize(area) == (1920,1080), let videoID = jobs.begin(movie: true) else { return false }
        let video = RegionMovie()
        jobs.video = video
        jobs.finish(next)
        guard jobs.video === video && jobs.current(videoID) && !video.stopping else { return false }
        jobs.cancel()
        return !jobs.current(next) && video.stopping && jobs.video == nil && !jobs.recording
    }
}

// A busy editor keeps its current text, selection and tool view. The temporary
// panel offers explicit copy and pin operations, never an implicit insertion.
private final class SnapshotPanel: NSPanel {
    private weak var desk: Desk?
    private let preview = NSImageView()
    private let text = NSTextView()
    private let status = NSTextField(labelWithString: "")
    private var copyText: NSButton?
    private var generation = UUID()
    var dismissed: ((SnapshotPanel) -> Void)?

    convenience init(image: CGImage, scale: CGFloat, desk: Desk) {
        self.init(contentRect: NSRect(x: 0, y: 0, width: 490, height: 246),
                  styleMask: [.titled, .closable], backing: .buffered, defer: false)
        self.desk = desk
        let style = desk.style
        title = desk.shortcuts.displayName(.scan, style)
        isRestorable = false
        isReleasedWhenClosed = false
        worksWhenModal = true
        level = NSApp.modalWindow == nil ? .floating : .modalPanel
        appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        backgroundColor = style.paper
        contentView = StudioPaper(frame: CGRect(x: 0, y: 0, width: 490, height: 246))
        preview.frame = CGRect(x: 16, y: 71, width: 176, height: 135)
        preview.imageScaling = .scaleProportionallyUpOrDown
        preview.wantsLayer = true
        preview.layer?.backgroundColor = style.layer.cgColor
        preview.roundSurface(13)
        contentView?.addSubview(preview)
        status.frame = CGRect(x: 16, y: 214, width: 458, height: 20)
        status.font = .systemFont(ofSize: 13, weight: .medium)
        status.textColor = style.secondary
        contentView?.addSubview(status)
        let scroll = NSScrollView(frame: CGRect(x: 204, y: 71, width: 270, height: 135))
        scroll.roundSurface(13, clip: true)
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.backgroundColor = style.layer
        text.frame = CGRect(origin: .zero, size: scroll.contentSize)
        text.isEditable = false
        text.isSelectable = true
        text.font = .systemFont(ofSize: 14)
        text.textColor = style.ink
        text.backgroundColor = style.layer
        text.textContainerInset = NSSize(width: 6, height: 6)
        text.isVerticallyResizable = true
        text.isHorizontallyResizable = false
        text.maxSize = NSSize(width: CGFloat.greatestFiniteMagnitude, height: CGFloat.greatestFiniteMagnitude)
        text.textContainer?.containerSize = NSSize(width: scroll.contentSize.width, height: CGFloat.greatestFiniteMagnitude)
        text.textContainer?.widthTracksTextView = true
        text.autoresizingMask = [.width]
        scroll.documentView = text
        contentView?.addSubview(scroll)
        var right: CGFloat = 474
        for action in [LeftyCommand.copyText, .copyImage, .pinCapture, .annotate, .saveCapture] where desk.shortcuts.enabled(action) {
            let button = StudioButton(frame: CGRect(x: right-86, y: 17, width: 86, height: 36))
            right -= 93
            button.style = style
            button.isBordered = false
            button.primary = action == .copyImage
            button.identifier = NSUserInterfaceItemIdentifier(action.rawValue)
            button.target = self
            button.action = #selector(performAction(_:))
            let title = desk.shortcuts.customName(action, style) ??
                (action == .copyText ? style.l("复制文字", "Copy text") : action.name(style))
            button.menu = desk.commandMenu(action)
            button.setSymbol(action.symbol, label: title)
            button.toolTip = title + " · " + action.description(style)
            if action == .copyText { copyText = button }
            contentView?.addSubview(button)
        }
        center()
        displayImage(image, scale: scale)
    }
    private func displayImage(_ image: CGImage, scale: CGFloat) {
        guard let desk else { return }
        let id = UUID()
        generation = id
        let english = desk.style.english, codes = desk.shortcuts.enabled(.readQR)
        preview.image = NSImage(cgImage: image, size: NSSize(width: CGFloat(image.width)/scale, height: CGFloat(image.height)/scale))
        text.string = ""
        copyText?.isEnabled = false
        status.stringValue = desk.style.l("正在本机识别…", "Recognizing locally…")
        Task.detached { [weak self] in
            let lines = try? ScreenWords.recognize(image, english: english, includeCodes: codes)
            CaptureSession.deliver { [weak self] in
                guard let self, self.generation == id, let desk = self.desk else { return }
                self.text.string = lines?.joined(separator: "\n") ?? ""
                self.copyText?.isEnabled = !self.text.string.isEmpty
                self.status.stringValue = self.text.string.isEmpty ? desk.style.l("未识别到文字", "No text found") :
                    desk.style.l("选择部分文字，或复制全部", "Select a passage or copy all text")
            }
        }
    }
    @objc private func performAction(_ sender: NSButton) {
        guard let desk, let id = sender.identifier?.rawValue, let action = LeftyCommand(rawValue: id),
              desk.shortcuts.enabled(action), let image = preview.image else { return }
        let item: NSPasteboardWriting
        switch action {
        case .pinCapture: desk.tools.pinImage(image); return
        case .copyImage: item = image
        case .copyText:
            let range = text.selectedRange()
            item = (range.length == 0 ? text.string : (text.string as NSString).substring(with: range)) as NSString
        case .saveCapture:
            guard let source = image.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return }
            do { try CaptureEditor.savePNG(source) }
            catch { status.stringValue = desk.style.l("存储失败。", "Save failed.") }
            return
        case .annotate:
            guard let source = image.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return }
            let scale = CGFloat(source.width) / image.size.width
            orderOut(nil)
            CaptureEditor(source, style: desk.style).present(beside: desk.panel) { [weak self] edited in
                guard let self, self.dismissed != nil else { return }
                if let edited { self.displayImage(edited, scale: scale) }
                self.makeKeyAndOrderFront(nil)
            }
            return
        default: return
        }
        let board = NSPasteboard.general
        board.clearContents()
        status.stringValue = board.writeObjects([item]) ? desk.style.l("已复制", "Copied") :
            desk.style.l("复制失败，请重试。", "Copy failed. Try again.")
    }
    override func cancelOperation(_ sender: Any?) { close() }
    override func close() {
        generation = UUID()
        text.string = ""
        preview.image = nil
        super.close()
        dismissed?(self)
        dismissed = nil
    }
}

extension Desk {
    func readImage(_ image: CGImage, scale: CGFloat, region: RegionSelection.Area? = nil) {
        scanGeneration += 1
        let token = scanGeneration
        let preferEnglish = style.english
        let includeCodes = shortcuts.enabled(.readQR)
        present(.words)
        tools.attachCapture(image, scale: scale, recognizing: true, region: region)
        Task { [weak self] in
            let lines = await Task.detached {
                try? ScreenWords.recognize(image, english: preferEnglish, includeCodes: includeCodes)
            }.value
            guard let self, token == self.scanGeneration else { return }
            self.loadedTools?.finishCapture(lines)
        }
    }

    func editImage(_ image: CGImage, scale: CGFloat, board: Bool = false) {
        simulatedTyping.cancel()
        let generation = scanGeneration, version = revision, previous = mode
        CaptureEditor(image, style: style, board: board).present(beside: panel) { [weak self] edited in
            guard let self, let edited else { return }
            // Editing no longer blocks Home. Never replace a newer draft, result or active session.
            guard self.panel.isVisible, generation == self.scanGeneration, version == self.revision,
                  previous == self.mode, !VoiceControl.busy, self.selection == nil,
                  !self.simulatedTyping.isActive, !self.editor.hasMarkedText() else {
                self.captureSession.present(edited, scale: scale, desk: self)
                return
            }
            self.show()
            self.readImage(edited, scale: scale)
        }
    }

    @objc func scan() { chooseCapture(animation: nil) }

    var recordingActive: Bool { captureSession.video != nil }

    func chooseRecording() {
        if let video = captureSession.video { video.stop(); return }
        guard shortcuts.enabled(.recordScreen) else { return }
        chooseCapture(animation: nil, movie: true)
    }

    private func openSystemRecording() {
        guard shortcuts.enabled(.recordScreen), !captureSession.recording else { return }
        let utility = URL(fileURLWithPath: "/System/Applications/Utilities/Screenshot.app")
        NSWorkspace.shared.openApplication(at: utility, configuration: .init()) { [weak self] _, error in
            guard error != nil else { return }
            DispatchQueue.main.async {
                guard let self else { return }
                self.inform(self.style.l("无法启动录屏设置，请打开 macOS「截屏」。",
                                         "Could not open recording options. Open macOS Screenshot."))
            }
        }
    }

    func chooseCapture(animation: CaptureAnimation.Format?, movie: Bool = false) {
        guard selection == nil, !captureSession.takingPhoto,
              (!movie && animation == nil) || !captureSession.recording else { return }
        let owner = NSApp.keyWindow
        let independent = NSApp.modalWindow != nil || panel.attachedSheet != nil || VoiceControl.busy ||
            mode != .draft || simulatedTyping.isActive || captureSession.recording || (owner != nil && owner !== panel)
        guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
            if !independent { show() }
            inform(style.l("请在「隐私与安全性」中允许屏幕录制后重试。", "Allow Screen Recording in Privacy & Security."))
            return
        }
        // Hiding via Desk.hide() resets tools and the editor's generation.
        // Only order out an idle workspace, leaving other sessions untouched.
        let restore = !independent && panel.isVisible
        if restore { cancelLaunch(); panel.orderOut(nil) }
        if !NSApp.isActive {
            if #available(macOS 14, *) { NSApp.activate() }
            else { NSApp.activate(ignoringOtherApps: true) }
        }
        let token = scanGeneration
        let version = revision
        let region = RegionSelection()
        selection = region
        region.runTool = { [weak self] action in self?.runGlobal?(action) }
        region.openRecordingOptions = { [weak self] in self?.openSystemRecording() }
        region.begin(style: style, animation: animation, shortcuts: shortcuts, registered: registeredKeys,
                     snapshotOnly: independent, movie: movie) { [weak self, weak owner] area in
            guard let self = self else { return }
            self.selection = nil
            guard let area else {
                if restore && token == self.scanGeneration { self.show() }
                else if let owner, owner.isVisible, NSApp.isActive, NSApp.keyWindow == nil { owner.makeKey() }
                return
            }
            guard !area.movie || self.shortcuts.enabled(.recordScreen),
                  let id = self.captureSession.begin(movie: animation != nil || area.movie) else { return }
            if area.movie {
                let video = RegionMovie()
                self.captureSession.video = video
                Task {
                    defer { self.captureSession.finish(id) }
                    let message: String?
                    do {
                        let saved = try await video.record(area, style: self.style) { self.captureSession.current(id) }
                        if saved == nil { message = nil }
                        else if video.stopping {
                            message = self.style.l("录屏已保存到「影片/Lefty」。", "Recording saved in Movies/Lefty.")
                        } else {
                            message = self.style.l("录屏已中断。已录制内容保存在「影片/Lefty」。",
                                                   "Recording interrupted. Captured video saved in Movies/Lefty.")
                        }
                    } catch {
                        message = self.style.l("无法完成录屏。请检查选区、屏幕录制权限和影片目录，或用 … 打开系统录屏。",
                                               "Could not record. Check the area, Screen Recording permission and Movies folder, or open … for system options.")
                    }
                    guard self.captureSession.current(id) else { return }
                    if restore && token == self.scanGeneration && self.selection == nil && !self.panel.isVisible &&
                        NSApp.keyWindow == nil && NSApp.modalWindow == nil { self.show() }
                    if let message, token == self.scanGeneration && self.selection == nil { self.inform(message) }
                }
                return
            }
            if let animation {
                Task {
                    defer { self.captureSession.finish(id) }
                    do {
                        try await Task.sleep(nanoseconds: area.delayed ? 3_000_000_000 : 120_000_000)
                        guard self.captureSession.current(id) else { return }
                        try await CaptureAnimation.record(area, format: animation, style: self.style) {
                            self.captureSession.current(id)
                        } readyToSave: {
                            self.selection == nil && !self.captureSession.takingPhoto &&
                                NSApp.modalWindow == nil && self.panel.attachedSheet == nil
                        }
                        if restore && token == self.scanGeneration && self.captureSession.current(id) &&
                            self.selection == nil && !self.panel.isVisible && NSApp.keyWindow == nil { self.show() }
                    } catch {
                        guard self.captureSession.current(id) else { return }
                        if restore && token == self.scanGeneration && self.selection == nil { self.show() }
                        self.inform(self.style.l("动图录制或导出失败，请检查选区、权限及保存位置。",
                                                 "Recording or export failed. Check the area, permissions and save location."))
                    }
                }
                return
            }
            self.captureSession.snapshot(area, id: id) { [weak self] image in
                guard let self else { return }
                let separate = independent || token != self.scanGeneration || version != self.revision ||
                    self.panel.isVisible || NSApp.modalWindow != nil || self.panel.attachedSheet != nil ||
                    VoiceControl.busy || NSApp.keyWindow != nil
                guard let image else {
                    if restore && !separate { self.show() }
                    self.inform(self.style.l("取词失败，请检查屏幕录制权限或缩小范围。",
                                             "Check Screen Recording access or select a smaller area."))
                    return
                }
                if separate {
                    self.captureSession.present(image, scale: area.scale, desk: self)
                } else {
                    self.show()
                    self.readImage(image, scale: area.scale, region: area)
                    if area.scroll { self.tools.run(.stitch) }
                }
            }
        }
    }
}
