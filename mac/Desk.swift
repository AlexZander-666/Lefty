import AppKit

extension NSScreen {
    @MainActor static var underPointer: NSScreen? {
        NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
    }
}

extension NSWindow {
    @MainActor func placeBeside(_ home: NSWindow, matchLevel: Bool = true) {
        guard !isVisible, home.isVisible, let screen = home.screen else { return }
        if matchLevel { level = home.level }
        setFrameOrigin(ShortcutEditor.placement(frame.size, beside: home.frame, in: screen.visibleFrame).origin)
    }
}

final class DraftPanel: NSPanel {
    weak var desk: Desk?
    override var canBecomeKey: Bool { true }

    override func cancelOperation(_ sender: Any?) {
        guard let desk = desk else { return }
        if desk.voice.cancel() { return }
        if desk.mode == .draft { desk.hide() } else { desk.present(.draft) }
    }

    override func sendEvent(_ event: NSEvent) {
        if event.type == .keyDown || event.type == .leftMouseDown || event.type == .rightMouseDown {
            desk?.cancelLaunch()
        }
        if event.type == .leftMouseDown, let desk, desk.hasSelectedTools,
           !(contentView?.hitTest(event.locationInWindow) is FavoriteButton) {
            let button = contentView?.hitTest(event.locationInWindow) is NSButton
            desk.cancelIconMove()
            if button { return }
        }
        if event.type == .keyDown, attachedSheet == nil, let desk {
            if event.keyCode == 53 && desk.cancelIconMove() { return }
            if event.keyCode == 53 && desk.voice.cancel() { return }
            if desk.loadedTools?.captureKey(event) == true { return }
            if !event.modifierFlags.intersection([.control, .option, .command]).isEmpty,
               !desk.editor.hasMarkedText(), (firstResponder as? NSTextView)?.hasMarkedText() != true,
               let action = LeftyCommand.allCases.first(where: {
                   desk.handles($0) && desk.shortcuts.matches($0, event.keyCode, event.modifierFlags)
               }) {
                if !event.isARepeat { desk.runShortcut(action) }
                return
            }
        }
        super.sendEvent(event)
    }

    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        guard attachedSheet == nil else { return super.performKeyEquivalent(with: event) }
        if event.type == .keyDown && desk?.loadedTools?.captureKey(event) == true { return true }
        if event.modifierFlags.intersection(.deviceIndependentFlagsMask) == .command,
           event.charactersIgnoringModifiers == "w", let desk { desk.hide(); return true }
        return super.performKeyEquivalent(with: event)
    }
}

private final class PaperView: NSView {
    private let glass = PaperGlass(frame: .zero)
    private(set) var contour = NSBezierPath()
    private var contourShape: DraftShape?
    private var contourBounds = CGRect.null
    var paper = NSColor.windowBackgroundColor {
        didSet { glass.configure(paper, enabled: contourShape == .round) }
    }
    var edge = NSColor.separatorColor

    func updateContour(_ shape: DraftShape) {
        guard contourBounds != bounds || contourShape != shape else { return }
        if glass.superview == nil { addSubview(glass, positioned: .below, relativeTo: nil) }
        // Use the same circular arc as the hit path. A custom outline must
        // never acquire a rectangular backdrop outside the user's drawing.
        glass.configure(paper, enabled: shape == .round)
        if shape == .round {
            glass.frame = bounds.insetBy(dx: 1, dy: 1)
            glass.layer?.cornerRadius = max(0, min(25, (bounds.height - 1) * 0.13) - 0.5)
        }
        contourBounds = bounds
        contourShape = shape
        contour = shape.path(in: bounds.insetBy(dx: 0.5, dy: 0.5))
        needsDisplay = true
        window?.invalidateShadow()
    }

    override func draw(_ dirtyRect: NSRect) {
        paper.setFill()
        contour.fill()
        edge.setStroke()
        contour.lineJoinStyle = .round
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

@MainActor
final class Desk: NSObject, NSTextViewDelegate {
    enum Mode { case draft, correction, words }
    private(set) var mode = Mode.draft
    var style: Appearance
    let panel = DraftPanel(contentRect: NSRect(x: 0, y: 0, width: 492, height: 228),
                           styleMask: [.borderless], backing: .buffered, defer: false)
    private let paper = PaperView()
    var paperContour: NSBezierPath { paper.contour }
    private var launch: LaunchMark?
    var launching: Bool { launch != nil }
    let editor = NSTextView(frame: NSRect(x: 0, y: 0, width: 450, height: 110))
    private let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: 450, height: 110))
    private let hint = HintLabel(labelWithString: "")
    let mark = NSButton()
    var openAvatar: (() -> Void)?
    var layoutRestored: ((Shortcuts) -> Void)?
    private let message = NSTextField(wrappingLabelWithString: "")
    let tip = StudioButton(frame: .zero)
    let more = NSButton()
    let languageTheme = FavoriteButton()
    let pinWindow = FavoriteButton()
    let settings = FavoriteButton()
    private var headerButtons: [LeftyCommand: FavoriteButton] = [:]
    private var selectedTools = ToolSelection()
    private var toolPopover: NSPopover?
    private(set) var downloadPanel: LinkDownloadPanel?
    private let fold = NSButton()
    let resizeHandle = WorkspaceResizeHandle()
    private var manualContentSize: CGSize?
    private var previousRequest = CGSize.zero
    private var previousWorkArea = CGRect.zero
    private var pendingScreenCheck = false
    private var layingOut = false
    private(set) var favoriteButtons: [FavoriteButton] = []
    private var customLayout: FavoriteLayout?
    private(set) var outerCount = 0
    private(set) var innerToolbarHeight: CGFloat = 0
    private var previewAnchors: [String: CGPoint]?
    var hasIconPreview: Bool { previewAnchors != nil }
    var movedFavorite: ((LeftyCommand, CGPoint?) -> Void)?
    var reordered: ((LeftyCommand, LeftyCommand) -> Void)?
    private let overflow = NSButton()
    private var studio: AppearanceStudio?
    private var tipPanel: TipSheet?
    private var guidePanel: NSPanel?
    private var notice: DispatchWorkItem?
    var appearanceChanged: ((Appearance) -> Void)?
    var runGlobal: ((LeftyCommand) -> Void)?
    var editCommand: ((LeftyCommand, CommandEdit) -> Void)?
    private(set) var registeredKeys: Set<UInt32>?
    func updateShortcuts(_ value: Shortcuts, registered: Set<UInt32>) {
        let changed = registeredKeys != registered
        registeredKeys = registered
        if shortcuts != value { shortcuts = value }
        else if changed { configureTools(); layoutDesk() }
    }
    var shortcuts: Shortcuts {
        didSet {
            var before = oldValue
            before.anchors = shortcuts.anchors
            if before == shortcuts { layoutDesk(); return }
            if !shortcuts.enabled(.simulate) { simulatedTyping.cancel() }
            if !shortcuts.enabled(.appearance) { studio?.close(); studio = nil }
            if (mode == .correction && !shortcuts.enabled(.revise)) ||
               (mode == .words && !shortcuts.enabled(.scan)) {
                scanGeneration += 1
                present(.draft)
            } else if mode != .draft {
                tools.applyAppearance()
            }
            releaseUnusedTools()
            configureTools()
            layoutDesk()
        }
    }
    private var located = false
    private let notes: RecentNotes
    private(set) var revision = 0
    let simulatedTyping = SimulatedTyping()
    var selection: RegionSelection?
    var scanGeneration = 0
    let captureSession = CaptureSession()
    lazy var voice = VoiceControl(editor: editor) { [weak self] text in
        guard let self, self.message.stringValue != text else { return }
        self.notice?.cancel()
        self.message.stringValue = text
        self.message.toolTip = text.isEmpty ? nil : text
        if self.panel.isVisible && self.needsVoiceLayout {
            self.layoutDesk()
        }
    }
    private var needsVoiceLayout: Bool {
        message.isHidden == voice.strip.isHidden || message.frame.height != messageHeight(width: message.frame.width)
    }
    private(set) var loadedTools: DraftTools?
    var tools: DraftTools {
        if let loadedTools { return loadedTools }
        let value = DraftTools(desk: self)
        loadedTools = value
        return value
    }
    func releaseUnusedTools() {
        guard shortcuts.favoritesOnly, mode == .draft, loadedTools?.hasPins == false else { return }
        loadedTools = nil
    }

    init(style: Appearance, shortcuts: Shortcuts = Shortcuts(), notes: RecentNotes? = nil) {
        self.style = style
        self.shortcuts = shortcuts
        self.notes = notes ?? RecentNotes()
        super.init()
        panel.desk = self
        panel.contentView = paper
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.level = .floating
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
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
        message.font = .systemFont(ofSize: 12)
        message.alignment = .center
        message.maximumNumberOfLines = 3
        mark.isBordered = false
        mark.imagePosition = .imageOnly
        mark.title = ""
        mark.target = self
        mark.action = #selector(showAvatar)
        tip.isBordered = false
        tip.target = self
        tip.action = #selector(showTip)
        for item in [mark, scroll, hint, message, voice.strip] as [NSView] { paper.addSubview(item) }
        for button in [languageTheme, pinWindow, settings, more, fold, tip, overflow, resizeHandle] { paper.addSubview(button) }
        applyAppearance(style)
        let center = NotificationCenter.default
        center.addObserver(self, selector: #selector(lostFocus(_:)), name: NSWindow.didResignKeyNotification, object: panel)
        center.addObserver(self, selector: #selector(screenChanged(_:)), name: NSWindow.didChangeScreenNotification, object: panel)
        center.addObserver(self, selector: #selector(screenChanged(_:)), name: NSApplication.didChangeScreenParametersNotification, object: nil)
    }

    func applyAppearance(_ value: Appearance) {
        simulatedTyping.cancel()
        let changed = style.english != value.english
        style = value
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.title = style.l("左助", "Lefty")
        mark.image = LuobiMark.brand(18, ink: style.ink, label: "Lefty")
        mark.toolTip = style.l("Lefty · 小左换装", "Lefty · Shuffle Pet")
        mark.setAccessibilityLabel(mark.toolTip)
        hint.stringValue = style.l("写下此刻的想法…", "Write down a thought…")
        for label in [hint, message] { label.textColor = style.secondary }
        paper.paper = style.paper
        paper.edge = style.edge
        paper.needsDisplay = true
        editor.setAccessibilityLabel(style.l("草稿", "Draft"))
        editor.textColor = style.ink
        editor.insertionPointColor = style.ink
        tip.style = style
        tip.setSymbol("heart.fill", label: style.l("赏你了", "Tip"))
        tip.setAccessibilityHelp(style.l("使用支付宝或微信自愿打赏", "Leave a tip with Alipay or WeChat Pay"))
        icon(more, "ellipsis", style.l("还有呢", "More Goodies"), #selector(showMenu))
        resizeHandle.configure(style, owner: self)
        configureTools()
        if changed {
            message.stringValue = ""
            message.toolTip = nil
        }
        if mode == .correction || mode == .words { tools.applyAppearance() }
        refresh()
        layoutDesk()
        appearanceChanged?(value)
    }

    private func icon(_ button: NSButton, _ symbol: String, _ label: String, _ action: Selector,
                      command: LeftyCommand? = nil) {
        let label = command.flatMap { shortcuts.customName($0, style) } ?? label
        button.title = ""
        let config = NSImage.SymbolConfiguration(pointSize: 16, weight: .medium)
            .applying(NSImage.SymbolConfiguration(paletteColors: [style.ink]))
        button.image = NSImage(systemSymbolName: symbol, accessibilityDescription: label)?.withSymbolConfiguration(config)
        button.contentTintColor = style.ink
        button.isBordered = false
        let keys = command.map { shortcuts.hint($0, all: true, registered: registeredKeys) } ?? ""
        button.toolTip = label + keys
        button.setAccessibilityHelp(command.map { $0.description(style) + keys } ?? button.toolTip)
        button.target = self
        button.action = action
        button.setAccessibilityLabel(label)
    }

    private var toolbar: [LeftyCommand] { shortcuts.toolbar }
    func commandMenu(_ command: LeftyCommand) -> NSMenu {
        CommandEdit.menu(for: command, style: style, keys: shortcuts, target: self, selector: #selector(customizeTool(_:)))
    }

    @objc private func customizeTool(_ item: NSMenuItem) {
        guard let operation = CommandEdit(rawValue: item.tag), let id = item.representedObject as? String,
              let command = LeftyCommand(rawValue: id) else { return }
        toolPopover?.close()
        cancelIconMove()
        editCommand?(command, operation)
    }
    @objc private func lostFocus(_ notification: Notification) { cancelIconMove() }
    @discardableResult
    func cancelIconMove(clearSelection: Bool = true) -> Bool {
        let buttons = favoriteButtons + Array(headerButtons.values)
        let pending = buttons.contains { $0.trackingIcon } || !selectedTools.items.isEmpty
        buttons.forEach { $0.cancelPress() }
        if clearSelection {
            selectedTools.clear()
            buttons.forEach { $0.selectedTool = false }
        }
        clearDropTargets()
        if previewAnchors != nil { previewAnchors = nil; placeFavorites() }
        return pending
    }

    private var homeTools: [(LeftyCommand, FavoriteButton)] {
        let top = shortcuts.header.compactMap { command in headerButtons[command].map { (command, $0) } }
        return top + Array(zip(toolbar, favoriteButtons))
    }
    private var visibleTools: [LeftyCommand] {
        homeTools.filter { !$0.1.isHidden && $0.1.isEnabled && $0.0.inMore }.map { $0.0 }
    }
    fileprivate var hasSelectedTools: Bool { !selectedTools.items.isEmpty }
    private func homeTool(at point: CGPoint) -> (LeftyCommand, FavoriteButton)? {
        homeTools.first { _, button in
            !button.isHidden && button.isEnabled && (button.region?.contains(point) ?? button.frame.contains(point))
        }
    }
    private func showToolSelection() {
        for (tool, button) in homeTools { button.selectedTool = selectedTools.items.contains(tool) }
    }
    func selectTool(_ tool: LeftyCommand, flags: NSEvent.ModifierFlags) -> Bool {
        if !tool.inMore && !selectedTools.items.isEmpty { cancelIconMove(); return true }
        let consumed = selectedTools.select(tool, in: visibleTools, flags: flags)
        showToolSelection()
        return consumed
    }
    func sweepTools(from source: LeftyCommand, at point: CGPoint) {
        let destination = homeTool(at: point)?.0
        selectedTools.sweep(from: source, through: destination ?? source, in: visibleTools)
        showToolSelection()
    }
    func clearDropTargets() {
        for (_, button) in homeTools { button.dropTarget = false }
        more.contentTintColor = style.ink
        more.layer?.backgroundColor = NSColor.clear.cgColor
    }
    private func commitPlacement(_ value: Shortcuts, source: LeftyCommand, target: LeftyCommand?) {
        guard value != shortcuts, value.problem(style) == nil,
              LeftyCommand.allCases.allSatisfy({ value.enabled($0) == shortcuts.enabled($0) }) else { return }
        shortcuts = value
        reordered?(source, target ?? source)
    }
    func sortMenu(_ group: [LeftyCommand], before target: LeftyCommand?) {
        let active = shortcuts.moreTools.filter(group.contains)
        guard let first = active.first else { return }
        var next = shortcuts
        next.place(active, in: .more, before: target)
        commitPlacement(next, source: first, target: target)
    }
    func dragFromMenu(_ commands: [LeftyCommand], screen: CGPoint, final: Bool) {
        let point = paper.convert(panel.convertPoint(fromScreen: screen), from: nil)
        let active = menuRows.filter(commands.contains)
        dropTools(active, at: point, final: final, fromMenu: true)
    }
    func reorder(_ source: LeftyCommand, at point: CGPoint, final: Bool) {
        let group = selectedTools.group(source, in: visibleTools)
        dropTools(group, at: point, final: final, fromMenu: false)
    }
    private func dropTools(_ group: [LeftyCommand], at point: CGPoint, final: Bool, fromMenu: Bool) {
        clearDropTargets()
        guard let source = group.first, paper.bounds.contains(point), panel.attachedSheet == nil,
              !tip.frame.contains(point), !fold.frame.contains(point), !mark.frame.contains(point) else { return }
        var next = shortcuts
        if more.frame.contains(point) {
            guard !fromMenu, source != .settings else { return }
            if !final { more.layer?.backgroundColor = style.layer.cgColor; return }
            next.place(group, in: .more)
            commitPlacement(next, source: source, target: nil)
            return
        }
        let destination = homeTool(at: point)
        guard !group.contains(where: { $0 == destination?.0 }) else { return }
        let top = destination.map { shortcuts.header.contains($0.0) } ??
            (point.y >= style.content(in: paper.bounds).midY)
        if !final { destination?.1.dropTarget = true; return }
        let order = top ? shortcuts.header : toolbar
        var before = destination?.0
        if let item = before, let pos = order.firstIndex(of: item), order.prefix(pos).contains(where: group.contains) {
            before = order.dropFirst(pos + 1).first { !group.contains($0) }
        }
        next.place(group, in: top ? .header : .toolbar, before: before)
        commitPlacement(next, source: source, target: destination?.0)
    }

    @objc private func openSettings() { runShortcut(.settings) }
    @objc private func showAvatar() { openAvatar?() }
    @objc private func showTip() {
        guard panel.attachedSheet == nil else { return }
        cancelIconMove()
        simulatedTyping.cancel()
        if let tipPanel, tipPanel.isVisible { tipPanel.makeKeyAndOrderFront(nil); return }
        let sheet = TipSheet(style: style, available: workArea.size)
        tipPanel = sheet
        sheet.closed = { [weak self] in self?.tipPanel = nil }
        sheet.placeBeside(panel)
        sheet.makeKeyAndOrderFront(nil)
    }
    private func configureTools() {
        toolPopover?.close()
        cancelIconMove()
        for button in favoriteButtons + Array(headerButtons.values) + [pinWindow, languageTheme, settings] {
            button.region = nil
            button.isHidden = true
            button.removeFromSuperview()
        }
        more.isHidden = false
        more.roundSurface(8)
        icon(fold, "minus", shortcuts.displayName(.hide, style), #selector(hide))
        fold.menu = commandMenu(.hide)
        icon(settings, LeftyCommand.settings.symbol, LeftyCommand.settings.name(style), #selector(openSettings), command: .settings)
        icon(languageTheme, "paintpalette", LeftyCommand.appearance.name(style), #selector(customize), command: .appearance)
        updatePinIcon()
        customLayout = nil
        previewAnchors = nil
        if !shortcuts.enabled(.voice) { voice.cancel() }
        voice.configure(style, shortcuts, owner: self, action: #selector(dictate))
        func makeTool(_ action: LeftyCommand, index: Int) -> FavoriteButton {
            let button: FavoriteButton
            switch action {
            case .appearance: button = languageTheme
            case .pin: button = pinWindow
            case .settings: button = settings
            case .voice: button = voice.button
            default: button = FavoriteButton()
            }
            button.isHidden = false
            button.configureMove(action, in: self)
            button.menu = commandMenu(action)
            button.moveTool = { [weak self] point, final in
                guard let self else { return }
                var anchors = self.shortcuts.anchors
                anchors[action.rawValue] = point
                if final {
                    self.previewAnchors = nil
                    self.shortcuts.anchors = anchors
                    self.movedFavorite?(action, point)
                } else {
                    self.previewAnchors = anchors
                    self.placeFavorites()
                }
            }
            if ![LeftyCommand.voice, .appearance, .pin, .settings].contains(action) {
                let symbol = NSImage(systemSymbolName: action.symbol, accessibilityDescription: nil) == nil ? "star" : action.symbol
                icon(button, symbol, action.name(style), #selector(favorite(_:)), command: action)
            }
            button.tag = index
            paper.addSubview(button)
            return button
        }
        headerButtons = Dictionary(uniqueKeysWithValues: shortcuts.header.enumerated().map {
            ($0.element, makeTool($0.element, index: $0.offset))
        })
        favoriteButtons = toolbar.enumerated().map { makeTool($0.element, index: $0.offset) }
        icon(overflow, "chevron.down", style.l("还有呢", "More Goodies"), #selector(showOverflow))
    }

    private func outerRegions(_ layout: FavoriteLayout, count: Int) -> [FavoriteLayout.Region] {
        let saved = previewAnchors ?? shortcuts.anchors
        var anchors: [Int: CGPoint] = [:]
        for (i, action) in toolbar.prefix(count).enumerated() { anchors[i] = saved[action.rawValue] }
        return layout.regions(count: count, anchors: anchors)
    }

    private func placeFavorites(_ resolved: [FavoriteLayout.Region]? = nil) {
        guard let layout = customLayout, outerCount > 0 else { return }
        let regions = resolved ?? outerRegions(layout, count: outerCount)
        guard regions.count == outerCount else { return }
        for (i, region) in regions.enumerated() {
            let item = favoriteButtons[i]
            item.isHidden = false
            item.frame = region.cell.bounds.integral
            item.region = region
        }
    }

    @objc private func favorite(_ sender: NSButton) {
        guard let command = homeTools.first(where: { $0.1 === sender })?.0 else { return }
        runShortcut(command)
    }
    fileprivate func handles(_ action: LeftyCommand) -> Bool {
        switch action.scope {
        case .editors: return true
        case .correction: return mode == .correction
        case .capture: return mode == .words && tools.available(action)
        default: return false
        }
    }
    func runShortcut(_ action: LeftyCommand) {
        guard shortcuts.enabled(action), panel.attachedSheet == nil else { return }
        if action.scope == .capture || action.scope == .correction {
            if handles(action) { tools.run(action) }
            return
        }
        switch action {
        case .save:
            guard !editor.hasMarkedText() else { return }
            simulatedTyping.cancel()
            switch notes.save(editor.string, style: style) {
            case .blank:
                if mode == .draft { panel.makeFirstResponder(editor) }
            case .saved:
                if !voice.active { inform("") }
            case .failed(let error): inform(error)
            }
        case .voice: dictate()
        case .appearance: customize()
        case .revise: edit()
        case .simulate: simulate()
        case .pin: pin()
        case .undo: undoDraft()
        case .clear: clearDraft()
        case .hide: hide()
        case .guide: guide()
        case .restore: restore()
        case .downloadLink: showDownload(compact: false)
        default: if action.scope == .global { runGlobal?(action) }
        }
    }

    func showDownload(compact: Bool) {
        simulatedTyping.cancel()
        if let active = downloadPanel, active.busy || active.backgrounded || active.attachedSheet != nil {
            active.reveal()
            return
        }
        downloadPanel?.close()
        let next = LinkDownloadPanel(style: style, compact: compact, settings: .load())
        downloadPanel = next
        next.placeBeside(panel)
        next.makeKeyAndOrderFront(nil)
        next.makeFirstResponder(next.initialFirstResponder)
    }

    private var workArea: CGRect {
        ((located ? panel.screen : nil) ?? NSScreen.underPointer)?.visibleFrame ??
            NSRect(x: 0, y: 0, width: 1280, height: 800)
    }

    @objc private func screenChanged(_ notification: Notification) {
        if notification.name == NSWindow.didChangeScreenNotification {
            settleScreenMove()
        } else if panel.isVisible && workArea != previousWorkArea {
            layoutDesk()
        }
    }

    private func settleScreenMove() {
        guard !pendingScreenCheck, panel.isVisible else { return }
        let area = workArea
        guard area != previousWorkArea else { return }
        // WindowServer owns performDrag and may never send mouseUp. Moving the
        // panel back inside the new display mid-drag fights the pointer.
        guard NSEvent.pressedMouseButtons & 1 != 0 else { layoutDesk(); return }
        if area.size == previousWorkArea.size {
            previousWorkArea = area
            return
        }
        pendingScreenCheck = true
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.08) { [weak self] in
            guard let self else { return }
            self.pendingScreenCheck = false
            self.settleScreenMove()
        }
    }

    func setWorkspaceSize(_ size: CGSize, corner: CGPoint? = nil) {
        guard size.width.isFinite, size.height.isFinite else { return }
        let screen = workArea
        let requested = CGSize(width: min(screen.width, max(352, size.width.rounded())),
                               height: min(screen.height, max(167, size.height.rounded())))
        // The grip sends the final position again on mouseUp. Rounded and
        // clamped drag samples can also describe the same layout.
        if corner != nil && manualContentSize == requested && previousWorkArea == screen { return }
        manualContentSize = requested
        layoutDesk(corner: corner)
    }

    @objc func resetWorkspaceSize() {
        manualContentSize = nil
        layoutDesk()
    }

    private func draftHeight(width: CGFloat, limit: CGFloat) -> CGFloat {
        guard !editor.string.isEmpty else { return 0 }
        if let container = editor.textContainer, abs(container.containerSize.width - width) < 0.5,
           !editor.hasMarkedText(), let bottom = editor.draftBottom(through: limit) {
            return ceil(bottom + 2 * editor.textContainerInset.height)
        }
        // A shape or toolbar change may need a different width before its
        // text view exists at that size. Measure the proposed width only then.
        let font = editor.font ?? NSFont.systemFont(ofSize: 18)
        let padding = editor.textContainer?.lineFragmentPadding ?? 5
        let box = CGSize(width: max(1, width - 2 * padding), height: limit)
        let text = editor.string as NSString
        let rect = text.boundingRect(with: box, options: [.usesLineFragmentOrigin, .usesFontLeading],
                                     attributes: [.font: font], context: nil)
        let lineHeight = editor.layoutManager?.defaultLineHeight(for: font) ?? 22
        let trailing = editor.string.last?.isNewline == true ? lineHeight : 0
        return ceil(rect.height + trailing + editor.textContainerInset.height * 2)
    }

    private func messageHeight(width: CGFloat) -> CGFloat {
        if !voice.strip.isHidden { return 40 }
        guard !message.stringValue.isEmpty else { return 0 }
        let bounds = NSRect(x: 0, y: 0, width: width, height: 54)
        let measured = message.cell?.cellSize(forBounds: bounds).height ?? 18
        return min(54, max(18, ceil(measured) + 2))
    }

    func layoutDesk(typing: Bool = false, corner: CGPoint? = nil) {
        guard !layingOut else { return }
        layingOut = true
        defer { layingOut = false }
        let area = workArea
        // On unusually short displays the panel and any required warning take
        // precedence. Favorites remain available in More.
        let compactTools = mode != .draft && area.height < 469
        func metrics(_ outside: Int) -> WorkspaceSizing {
            let remaining = compactTools ? 0 : favoriteButtons.count - outside
            return WorkspaceSizing(count: remaining, expanded: mode != .draft)
        }
        var measured: (width: CGFloat, height: CGFloat)?
        func requested(_ sizing: WorkspaceSizing) -> CGSize {
            let base = sizing.requestedSize(screen: area.size, manual: manualContentSize, textHeight: 0)
            if manualContentSize != nil { return base }
            let width = base.width - 34 - sizing.editorInset
            let height: CGFloat
            if let measured, measured.width == width { height = measured.height }
            else {
                height = draftHeight(width: width, limit: min(840, area.height))
                measured = (width, height)
            }
            return sizing.requestedSize(screen: area.size, manual: nil, textHeight: height)
        }
        if typing && previousWorkArea == area && previousRequest == requested(metrics(outerCount)) { return }
        // Try the smallest center first. Every retry moves more buttons
        // inside, so the layout cannot oscillate at a wrapping boundary.
        let custom = mode == .draft && shortcuts.followShape && !style.current.shape.isPreset
        outerCount = custom ? favoriteButtons.count : 0
        var sizing = metrics(outerCount)
        var size = CGSize.zero
        var regions: [FavoriteLayout.Region] = []
        while true {
            sizing = metrics(outerCount)
            let desired = requested(sizing)
            previousRequest = desired
            previousWorkArea = area
            let proposed = style.size(for: desired, maxSize: area.size, minimumHeight: sizing.minimumHeight)
            size = CGSize(width: min(area.width, ceil(proposed.width)), height: min(area.height, ceil(proposed.height)))
            guard outerCount > 0 else { customLayout = nil; break }
            let bounds = CGRect(origin: .zero, size: size)
            let interior = style.content(in: bounds)
            guard interior != bounds else { outerCount = 0; continue }
            let canvas = bounds.insetBy(dx: 0.5, dy: 0.5)
            if customLayout?.canvas != canvas || customLayout?.protected != [interior] {
                customLayout = FavoriteLayout(shape: style.current.shape, canvas: canvas, protected: [interior])
            }
            guard let layout = customLayout else { outerCount = 0; continue }
            regions = outerRegions(layout, count: outerCount)
            if regions.count == outerCount { break }
            outerCount = regions.count
        }
        let automaticX = (located ? panel.frame.midX : area.midX) - size.width / 2
        let x = corner?.x ?? (located && manualContentSize != nil ? panel.frame.minX : automaticX)
        let y = (corner?.y ?? (located ? panel.frame.maxY : area.midY + size.height / 2)) - size.height
        let origin = CGPoint(x: max(area.minX, min(x.rounded(), area.maxX - size.width)),
                             y: max(area.minY, min(y.rounded(), area.maxY - size.height)))
        let frame = CGRect(origin: origin, size: size)
        if panel.frame != frame { panel.setFrame(frame, display: false) }
        located = true
        paper.updateContour(style.visibleShape)
        let content = style.content(in: paper.bounds)
        let strip = sizing.toolbar(in: content.size)
        innerToolbarHeight = strip.height
        let body = content.insetBy(dx: 17, dy: 13)
        let top = body.maxY - 30, left = body.minX, right = body.maxX
        mark.frame = NSRect(x: left + 4, y: top + 6, width: 65, height: 18)
        tip.frame = NSRect(x: right - 32, y: top, width: 32, height: 30)
        fold.frame = NSRect(x: tip.frame.minX - 34, y: top, width: 32, height: 30)
        more.frame = NSRect(x: fold.frame.minX - 34, y: top, width: 32, height: 30)
        var next = mark.frame.maxX + 8
        let limit = WorkspaceSizing.headerCapacity(start: next, end: more.frame.minX)
        var shown = Array(shortcuts.header.prefix(limit))
        if shortcuts.header.contains(.settings), !shown.contains(.settings), !shown.isEmpty {
            shown[shown.count - 1] = .settings
        }
        for (tool, button) in headerButtons { button.isHidden = !shown.contains(tool) }
        for action in shown {
            guard let button = headerButtons[action] else { continue }
            button.frame = NSRect(x: next, y: top, width: 32, height: 30)
            next += 34
        }
        func slot(_ index: Int) -> CGRect {
            NSRect(x: left + CGFloat(index % strip.columns) * 37, y: body.minY + CGFloat(index / strip.columns) * 37,
                   width: 34, height: 32)
        }
        // One physical button per action. Only the remaining suffix can
        // occupy an inner slot or appear in the overflow list.
        for (i, item) in favoriteButtons.enumerated() where i >= outerCount {
            if item.region != nil { item.region = nil }
            let inner = i - outerCount
            item.isHidden = inner >= strip.count
            if !item.isHidden { item.frame = slot(inner) }
        }
        placeFavorites(regions)
        overflow.isHidden = !strip.overflow
        overflow.frame = slot(strip.count)
        resizeHandle.frame = sizing.hasToolbar
            ? NSRect(x: right - 26, y: body.minY + 2, width: 28, height: 28)
            : NSRect(x: right - 10, y: body.minY - 7, width: 22, height: 22)
        let textWidth = body.width - sizing.editorInset
        let tray = NSRect(x: left, y: body.minY + strip.height, width: textWidth, height: 250)
        if mode != .draft { tools.frame = tray }
        let low = mode == .draft ? tray.minY : tray.maxY + 9
        let maxLabel = NSRect(x: left + 4, y: low, width: textWidth - 8, height: 54)
        let messageHeight = self.messageHeight(width: maxLabel.width)
        message.frame = NSRect(x: maxLabel.minX, y: low, width: maxLabel.width, height: messageHeight)
        message.isHidden = !voice.strip.isHidden
        voice.strip.frame = NSRect(x: maxLabel.minX, y: low, width: maxLabel.width, height: 40)
        let originY = low + (messageHeight == 0 ? 0 : messageHeight + 2)
        scroll.frame = NSRect(x: left, y: originY, width: textWidth, height: max(35, top - originY - 10))
        scroll.tile()
        let minimum = NSSize(width: 0, height: scroll.contentSize.height)
        if editor.minSize != minimum { editor.minSize = minimum }
        let initial = NSSize(width: scroll.contentSize.width, height: max(scroll.contentSize.height, editor.frame.height))
        if editor.frame.size != initial { editor.setFrameSize(initial) }
        if !editor.hasMarkedText(), let layout = editor.layoutManager, let container = editor.textContainer {
            layout.ensureLayout(for: container)
            let textBottom = max(layout.usedRect(for: container).maxY, layout.extraLineFragmentRect.maxY)
            let height = ceil(textBottom + 2 * editor.textContainerInset.height)
            let desired = NSSize(width: scroll.contentSize.width, height: max(height, scroll.contentSize.height))
            if editor.frame.size != desired { editor.setFrameSize(desired) }
        }
        hint.frame = NSRect(x: left + 5, y: scroll.frame.maxY - 29, width: textWidth - 10, height: 25)
        if panel.firstResponder === editor && !editor.hasMarkedText() {
            editor.scrollRangeToVisible(editor.selectedRange())
        }
    }

    func prepareLaunch(_ logo: LaunchMark) {
        launch = logo
        panel.alphaValue = 0
        panel.ignoresMouseEvents = true
    }

    // Leave the editor focused so the first keystroke follows the usual IME and undo paths.
    func cancelLaunch() {
        guard let logo = launch else { return }
        launch = nil
        logo.stop()
        panel.ignoresMouseEvents = false
        panel.alphaValue = 1
    }

    @objc func show() {
        if let selection = selection { selection.cancel(); return }
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        if let sheet = panel.attachedSheet { sheet.makeKeyAndOrderFront(nil); return }
        layoutDesk()
        panel.makeKeyAndOrderFront(nil)
        panel.makeFirstResponder(editor)
    }
    @objc func hide() {
        cancelIconMove()
        simulatedTyping.cancel()
        scanGeneration += 1
        if panel.isVisible { panel.orderOut(nil) }
        voice.leaveEditor()
        // Opening Quick Note also calls hide() on an already hidden workspace.
        // Release any capture state now, but defer measuring the draft to show().
        resetTools(for: .draft)
        cancelLaunch()
    }
    func toggle() {
        if panel.isKeyWindow && panel.isVisible { hide() } else { show() }
    }

    @objc private func chooseTool(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String, let action = LeftyCommand(rawValue: id) else { return }
        runShortcut(action)
    }
    private func addTool(_ action: LeftyCommand, to menu: NSMenu, inMore: Bool = false) {
        let name = shortcuts.displayName(action, style, inMore: inMore)
        let item = menu.addItem(withTitle: name + shortcuts.hint(action, registered: registeredKeys),
                                action: #selector(chooseTool(_:)), keyEquivalent: "")
        item.toolTip = name + shortcuts.hint(action, all: true, registered: registeredKeys)
        item.image = NSImage(systemSymbolName: action.symbol, accessibilityDescription: name)
        item.representedObject = action.rawValue
        item.target = self
    }
    func captureToolMenu() -> NSMenu {
        let menu = NSMenu()
        for action in LeftyCommand.captureTools where shortcuts.enabled(action) { addTool(action, to: menu) }
        return menu
    }
    @objc private func showOverflow() {
        if cancelIconMove() { return }
        if let popover = toolPopover, popover.isShown { popover.close(); return }
        let hidden = favoriteButtons.enumerated().compactMap { index, button in button.isHidden ? toolbar[index] : nil }
        showList(hidden, anchor: overflow)
    }
    func toolMenu() -> NSMenu {
        let menu = NSMenu()
        for action in menuRows { addTool(action, to: menu, inMore: true) }
        return menu
    }
    var menuRows: [LeftyCommand] {
        let hidden = homeTools.compactMap { command, button in
            button.isHidden && (headerButtons[command] != nil || overflow.isHidden) ? command : nil
        }
        return shortcuts.moreTools + hidden
    }
    @objc private func showMenu() {
        if cancelIconMove() { return }
        if let popover = toolPopover, popover.isShown { popover.close(); return }
        if NSApp.currentEvent?.modifierFlags.contains(.option) == true {
            toolMenu().popUp(positioning: nil, at: .zero, in: more)
            return
        }
        showList(menuRows, anchor: more)
    }

    private func showList(_ commands: [LeftyCommand], anchor: NSButton) {
        let width = min(288, max(160, workArea.width - 40))
        let list = WorkspaceMenuList(desk: self, order: commands, width: width - 16, overflow: anchor === overflow)
        let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: width, height: min(list.frame.height, workArea.height * 0.65)))
        scroll.drawsBackground = false
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.documentView = list
        let controller = NSViewController()
        controller.view = scroll
        let popover = NSPopover()
        popover.behavior = .transient
        popover.animates = false
        popover.appearance = panel.appearance
        popover.contentViewController = controller
        popover.contentSize = scroll.frame.size
        list.close = { [weak popover] in popover?.close() }
        toolPopover = popover
        popover.show(relativeTo: NSRect(x: 0, y: anchor.frame.minY, width: paper.bounds.width, height: 30),
                     of: paper, preferredEdge: .maxX)
    }

    @objc func customize() {
        simulatedTyping.cancel()
        show()
        if studio?.window?.isVisible == true { studio?.showWindow(nil); return }
        studio = AppearanceStudio(style: style, shortcuts: shortcuts) { [weak self] value in
            guard let self = self else { return }
            self.applyAppearance(value)
            self.style.save()
        }
        studio?.window?.placeBeside(panel)
        studio?.showWindow(nil)
    }

    @objc func restore() {
        restoreLayout()
        style.save()
        show()
    }

    func restoreLayout() {
        simulatedTyping.cancel()
        studio?.close()
        cancelIconMove()
        manualContentSize = nil
        panel.level = .floating
        var next = shortcuts
        next.restoreHome()
        shortcuts = next
        var restored = Appearance.standard
        restored.english = style.english
        located = false
        applyAppearance(restored)
        layoutRestored?(next)
    }
    @objc private func simulate() {
        voice.cancel()
        present(.draft)
        simulatedTyping.start(text: editor.string, style: style, owner: panel, confirmationKey: shortcuts.typingConfirmation) { [weak self] text in
            self?.inform(text)
        }
    }
    private func updatePinIcon() {
        let pinned = panel.level == .floating
        let name = pinned ? style.l("取消置顶", "Unpin Window") : LeftyCommand.pin.name(style)
        icon(pinWindow, pinned ? "pin.fill" : "pin", name, #selector(pin), command: .pin)
    }
    @objc private func pin() {
        panel.level = panel.level == .floating ? .normal : .floating
        updatePinIcon()
    }
    @objc private func edit() { present(mode == .correction ? .draft : .correction) }
    @objc fileprivate func dictate() {
        simulatedTyping.cancel()
        if mode != .draft { present(.draft) }
        voice.toggle()
    }
    private func label(_ action: LeftyCommand) -> String {
        let value = shortcuts.hint(action, registered: registeredKeys)
        return value.isEmpty ? shortcuts.displayName(action, style) : value
    }
    @objc private func guide() {
        if let guidePanel, guidePanel.isVisible { guidePanel.makeKeyAndOrderFront(nil); return }
        let text = style.l("""
        \(label(.write))  打开快写。\(label(.save)) 保存并复制，⌘V 粘贴。Esc 收起并保留未存内容。
        \(label(.recent))  查看最近记录。星形管理常用，⌘ 图标设置快捷键。⌘ 或 Ctrl 单击跳选，Shift 连选。拖到「…」收起，拖回首页加星。
        \(label(.workspace))  唤起或收起工作台。单击菜单栏图标可回到工作台。拖动空白处移动窗口。
        \(label(.scan))  框选后拖动选区或边角调整范围，按回车确认。可取词、置顶原图或复制截图与全文。滚轮缩放贴图，双击缩略或恢复，⇧⌘C 复制后关闭，Esc 关闭。
        改个字\(shortcuts.hint(.revise))。点麦克风开始或结束离线听写，Esc 取消。
        皮肤\(shortcuts.hint(.appearance))。Esc  关闭工具或收起窗口。

        最近记录最多保留 50 条。草稿与记录只保存在内存，退出时清除。粘贴后请核对目标和文字。

        \(label(.simulate))  准备模拟输入。需辅助功能权限，只支持单行文字。先选择其他应用的普通文本框，再点「确认输入」\(shortcuts.typingConfirmation.map { "或按 " + $0.label } ?? "")。修改草稿、收起窗口或切换目标会中止，请核对已输入文字。
        """, """
        \(label(.write))   Open Quick Note. Save and copy with \(label(.save)). Paste with ⌘V. Esc hides unfinished text.
        \(label(.recent))   Show recent notes. Use the star for favorites and the ⌘ icon for hotkeys. Cmd or Ctrl clicks toggle tools, Shift selects a range. Drag to … to unstar, or back to star again.
        \(label(.workspace))   Show or hide the workspace. Click the menu bar icon to return to it. Drag empty space to move it.
        \(label(.scan))   Drag to move or resize the area, then press Return. Capture text, pin an image or copy the image or full text. Scroll to zoom, double-click to shrink or restore. ⇧⌘C copies and closes a pin. Esc closes it.
        Fix a Typo\(shortcuts.hint(.revise)). Click the mic to start or stop dictation. Esc cancels.
        Make It Mine\(shortcuts.hint(.appearance)). Esc   Close tools or hide the window.

        Recent Notes holds up to 50 entries. Notes and drafts stay in memory until you quit. Check the destination and result after pasting.

        \(label(.simulate))   Allow Accessibility access, select a plain text field in another app and click Confirm\(shortcuts.typingConfirmation.map { " or press " + $0.label } ?? "") to type one line. Editing, hiding or changing targets stops typing. Check any text already entered.
        """)
        let rect = NSRect(x: 0, y: 0, width: min(490, workArea.width - 32), height: min(388, workArea.height - 72))
        let help = NSPanel(contentRect: rect, styleMask: [.titled, .closable], backing: .buffered, defer: false)
        help.title = shortcuts.displayName(.guide, style)
        help.appearance = panel.appearance
        help.backgroundColor = style.paper
        help.isReleasedWhenClosed = false
        help.hidesOnDeactivate = false
        let scroll = NSScrollView(frame: rect.insetBy(dx: 18, dy: 16))
        scroll.drawsBackground = false
        scroll.hasVerticalScroller = true
        let body = NSTextView(frame: NSRect(origin: .zero, size: scroll.contentSize))
        body.isEditable = false
        body.drawsBackground = false
        body.isVerticallyResizable = true
        body.textContainer?.widthTracksTextView = true
        body.font = .systemFont(ofSize: 15)
        body.textColor = style.ink
        body.string = text
        scroll.documentView = body
        help.contentView?.addSubview(scroll)
        guidePanel = help
        help.placeBeside(panel)
        help.makeKeyAndOrderFront(nil)
    }

    private func resetTools(for next: Mode) {
        if mode == .correction || mode == .words { tools.reset(); tools.removeFromSuperview() }
        mode = next
        releaseUnusedTools()
        notice?.cancel()
        notice = nil
        message.stringValue = ""
        message.toolTip = nil
    }

    func present(_ next: Mode, lines: [String] = []) {
        resetTools(for: next)
        if next == .correction || next == .words { paper.addSubview(tools) }
        layoutDesk()
        switch next {
        case .draft: panel.makeFirstResponder(editor)
        case .correction, .words: tools.begin(lines: lines)
        }
    }

    func inform(_ text: String) {
        notice?.cancel()
        notice = nil
        message.stringValue = text
        message.toolTip = text.isEmpty ? nil : text
        layoutDesk()
        guard !text.isEmpty else { return }
        let clear = DispatchWorkItem { [weak self] in
            self?.message.stringValue = ""
            self?.message.toolTip = nil
            self?.layoutDesk()
        }
        notice = clear
        DispatchQueue.main.asyncAfter(deadline: .now() + 5, execute: clear)
    }

    func textDidChange(_ notification: Notification) {
        cancelLaunch()
        simulatedTyping.cancel()
        revision += 1
        refresh()
        // A background transcription can finish while a different tool owns
        // the panel. Leave its controls and first responder untouched.
        if voice.applying && (mode != .draft || !panel.isVisible) { return }
        if mode == .correction || mode == .words { present(.draft); return }
        if manualContentSize == nil && !editor.hasMarkedText() { layoutDesk(typing: true) }
    }

    func refresh() {
        let hidden = !editor.string.isEmpty || editor.hasMarkedText()
        if hint.isHidden != hidden { hint.isHidden = hidden }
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
}
