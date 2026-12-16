import AppKit

extension NSScreen {
    @MainActor static var underPointer: NSScreen? {
        NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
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
    private let mark = NSImageView()
    private let message = NSTextField(wrappingLabelWithString: "")
    let tip = StudioButton(frame: .zero)
    let more = NSButton()
    let languageTheme = FavoriteButton()
    let pinWindow = FavoriteButton()
    let settings = FavoriteButton()
    private var headerButtons: [LeftyCommand: FavoriteButton] {
        [.appearance: languageTheme, .pin: pinWindow, .settings: settings]
    }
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
    private var notice: DispatchWorkItem?
    var appearanceChanged: ((Appearance) -> Void)?
    var runGlobal: ((LeftyCommand) -> Void)?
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
        if self.panel.isVisible && self.message.frame.height != self.messageHeight(width: self.message.frame.width) {
            self.layoutDesk()
        }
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
        tip.isBordered = false
        tip.target = self
        tip.action = #selector(showTip)
        for item in [mark, scroll, hint, message] as [NSView] { paper.addSubview(item) }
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
        mark.image = LuobiMark.image(18, label: panel.title)
        hint.stringValue = style.l("写下此刻的想法…", "Write down a thought…")
        for label in [hint, message] { label.textColor = style.secondary }
        paper.paper = style.paper
        paper.edge = style.edge
        paper.needsDisplay = true
        editor.setAccessibilityLabel(style.l("草稿", "Draft"))
        editor.textColor = style.ink
        editor.insertionPointColor = style.ink
        tip.style = style
        tip.title = style.l("赏你了", "Tip")
        tip.toolTip = tip.title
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
    @objc private func lostFocus(_ notification: Notification) { cancelIconMove() }
    @discardableResult
    func cancelIconMove() -> Bool {
        let buttons = favoriteButtons + Array(headerButtons.values)
        let pending = buttons.contains { $0.trackingIcon }
        buttons.forEach { $0.cancelPress() }
        if previewAnchors != nil { previewAnchors = nil; placeFavorites() }
        return pending
    }

    func reorder(_ source: LeftyCommand, at point: CGPoint, final: Bool) {
        let group = LeftyCommand.header.contains(source) ? headerButtons :
            Dictionary(uniqueKeysWithValues: zip(toolbar, favoriteButtons))
        var destination: LeftyCommand?
        for (action, button) in group {
            let hit = action != source && !button.isHidden && button.region == nil && button.frame.contains(point)
            button.dropTarget = hit && !final
            if hit { destination = action }
        }
        guard final, let destination else { return }
        shortcuts.moveIcon(source, to: destination)
        reordered?(source, destination)
    }

    @objc private func openSettings() { runShortcut(.settings) }
    @objc private func showTip() {
        guard panel.attachedSheet == nil else { return }
        cancelIconMove()
        simulatedTyping.cancel()
        let previous = panel.firstResponder as? NSView
        let sheet = TipSheet(style: style, available: workArea.size)
        panel.beginSheet(sheet) { [weak self, weak previous] _ in
            guard let self, self.panel.isVisible, self.panel.attachedSheet == nil else { return }
            if let previous, previous.window === self.panel, !previous.isHiddenOrHasHiddenAncestor,
               self.panel.makeFirstResponder(previous) { return }
            self.panel.makeFirstResponder(self.editor)
        }
    }
    private func configureTools() {
        cancelIconMove()
        for (action, button) in headerButtons {
            button.isHidden = !shortcuts.enabled(action)
            button.configureMove(action, in: self)
        }
        more.isHidden = !LeftyCommand.allCases.contains { $0.inMore && shortcuts.enabled($0) }
        icon(fold, "minus", LeftyCommand.hide.name(style), #selector(hide), command: .hide)
        icon(settings, LeftyCommand.settings.symbol, LeftyCommand.settings.name(style), #selector(openSettings), command: .settings)
        icon(languageTheme, "paintpalette", LeftyCommand.appearance.name(style), #selector(customize), command: .appearance)
        updatePinIcon()
        customLayout = nil
        previewAnchors = nil
        if !shortcuts.enabled(.voice) { voice.cancel() }
        voice.configure(style, shortcuts, owner: self, action: #selector(dictate))
        favoriteButtons.forEach { $0.region = nil; $0.removeFromSuperview() }
        favoriteButtons = toolbar.enumerated().map { index, action in
            let button = action == .voice ? voice.button : FavoriteButton()
            button.configureMove(action, in: self)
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
            if action != .voice {
                let symbol = NSImage(systemSymbolName: action.symbol, accessibilityDescription: nil) == nil ? "star" : action.symbol
                let label = action == .scan && !shortcuts.enabled(.scan)
                    ? style.l("拍点啥", "Screen Grabs") : action.name(style)
                icon(button, symbol, label, #selector(favorite(_:)), command: action)
            }
            button.tag = index
            paper.addSubview(button)
            return button
        }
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
        guard favoriteButtons.indices.contains(sender.tag), favoriteButtons[sender.tag] === sender else { return }
        let command = toolbar[sender.tag]
        if command == .scan && !shortcuts.enabled(.scan) {
            captureToolMenu().popUp(positioning: nil, at: .zero, in: sender)
        } else { runShortcut(command) }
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
        default: if action.scope == .global { runGlobal?(action) }
        }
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
        mark.frame = NSRect(x: left + 4, y: top + 6, width: 18, height: 18)
        var next = mark.frame.maxX + 8
        for action in shortcuts.header {
            guard let button = headerButtons[action], !button.isHidden else { continue }
            button.frame = NSRect(x: next, y: top, width: 32, height: 30)
            next += 34
        }
        tip.frame = NSRect(x: right - 64, y: top, width: 64, height: 30)
        fold.frame = NSRect(x: tip.frame.minX - 38, y: top, width: 32, height: 30)
        more.frame = NSRect(x: fold.frame.minX - 34, y: top, width: 32, height: 30)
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
        if let sheet = panel.attachedSheet as? TipSheet { panel.endSheet(sheet) }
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
        let name = inMore ? action.menuName(style) : action.name(style)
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
        let menu = NSMenu()
        for (i, button) in favoriteButtons.enumerated() where button.isHidden { addTool(toolbar[i], to: menu) }
        menu.popUp(positioning: nil, at: .zero, in: overflow)
    }
    func toolMenu() -> NSMenu {
        let menu = NSMenu()
        let available = LeftyCommand.allCases.filter { $0.inMore }
        let pinned = shortcuts.favorites.filter { available.contains($0) }
        for action in pinned { addTool(action, to: menu, inMore: true) }
        if !shortcuts.favoritesOnly && pinned.count < available.count {
            if !pinned.isEmpty { menu.addItem(.separator()) }
            let other = NSMenu(title: style.l("还有呢", "More Goodies"))
            for action in available where !pinned.contains(action) {
                addTool(action, to: action.scope == .global && !action.menuOnly ? other : menu, inMore: true)
            }
            if !other.items.isEmpty { menu.addItem(withTitle: other.title, action: nil, keyEquivalent: "").submenu = other }
        }
        return menu
    }
    @objc private func showMenu() { toolMenu().popUp(positioning: nil, at: .zero, in: more) }

    @objc func customize() {
        simulatedTyping.cancel()
        show()
        if studio?.window?.isVisible == true { studio?.showWindow(nil); return }
        studio = AppearanceStudio(style: style, shortcuts: shortcuts) { [weak self] value in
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
        voice.cancel()
        present(.draft)
        simulatedTyping.start(text: editor.string, style: style, owner: panel) { [weak self] text in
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
        return value.isEmpty ? action.name(style) : value
    }
    @objc private func guide() {
        let help = NSAlert()
        help.messageText = panel.title
        help.informativeText = style.l("""
        \(label(.write))  打开快写。\(label(.save)) 保存并复制，⌘V 粘贴。Esc 收起并保留未存内容。
        \(label(.recent))  查看最近记录。点标志旁的齿轮设置快捷键，长按并拖动同组图标排序。
        \(label(.workspace))  唤起或收起工作台。单击菜单栏图标可回到工作台。拖动空白处移动窗口。
        \(label(.scan))  框选后拖动选区或边角调整范围，按回车确认。可取词、置顶原图或复制截图与全文。滚轮缩放贴图，双击缩略或恢复，⇧⌘C 复制后关闭，Esc 关闭。
        改个字\(shortcuts.hint(.revise))。点麦克风开始或结束离线听写，Esc 取消。
        皮肤\(shortcuts.hint(.appearance))。Esc  关闭工具或收起窗口。

        最近记录最多保留 50 条。草稿与记录只保存在内存，退出时清除。粘贴后请核对目标和文字。

        在「还有呢」点「\(LeftyCommand.simulate.menuName(style))」打开「不让粘贴？」。需辅助功能权限，只支持单行文字。先选择其他应用的普通文本框，再点「确认输入」。修改草稿、收起窗口或切换目标会中止，已输入的文字请自行核对。
        """, """
        \(label(.write))   Open Quick Note. Save and copy with \(label(.save)). Paste with ⌘V. Esc hides unfinished text.
        \(label(.recent))   Show recent notes. Use the gear beside the logo to set shortcuts. Hold and drag icons to reorder within a group.
        \(label(.workspace))   Show or hide the workspace. Click the menu bar icon to return to it. Drag empty space to move it.
        \(label(.scan))   Drag to move or resize the area, then press Return. Capture text, pin an image or copy the image or full text. Scroll to zoom, double-click to shrink or restore. ⇧⌘C copies and closes a pin. Esc closes it.
        Fix a Typo\(shortcuts.hint(.revise)). Click the mic to start or stop dictation. Esc cancels.
        Make It Mine\(shortcuts.hint(.appearance)). Esc   Close tools or hide the window.

        Recent Notes holds up to 50 entries. Notes and drafts stay in memory until you quit. Check the destination and result after pasting.

        Choose \(LeftyCommand.simulate.menuName(style)) in More Goodies to open Type for Me. Allow Accessibility access, select a plain text field in another app and confirm to type one line. Editing, hiding or changing targets stops typing. Check any text already entered.
        """)
        help.addButton(withTitle: style.l("知道了", "Got It"))
        help.beginSheetModal(for: panel, completionHandler: nil)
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
