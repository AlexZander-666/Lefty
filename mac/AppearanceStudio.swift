import AppKit

// Keep the backdrop below the labels and controls so AppKit does not apply
// vibrancy to text or sampled images. The opaque parent is the print fallback.
final class PaperGlass: NSVisualEffectView {
    private let tint = NSView()
    private var color: NSColor?
    private var enabled = true
    static var allowed: Bool {
        !NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency &&
            !NSWorkspace.shared.accessibilityDisplayShouldIncreaseContrast
    }

    override init(frame: NSRect) {
        super.init(frame: frame)
        material = .popover
        blendingMode = .behindWindow
        state = .active
        wantsLayer = true
        layer?.masksToBounds = true
        tint.frame = bounds
        tint.autoresizingMask = [.width, .height]
        tint.wantsLayer = true
        addSubview(tint)
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(refresh(_:)),
            name: NSWorkspace.accessibilityDisplayOptionsDidChangeNotification, object: nil)
        refresh()
    }

    required init?(coder: NSCoder) { fatalError() }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }

    func configure(_ paper: NSColor, enabled: Bool = true) {
        guard color != paper || self.enabled != enabled else { return }
        color = paper
        self.enabled = enabled
        refresh()
    }

    @objc private func refresh(_ notification: Notification? = nil) {
        isHidden = !enabled || !Self.allowed
        tint.layer?.backgroundColor = color?.withAlphaComponent(0.82).cgColor
    }
}

extension NSView {
    func roundSurface(_ radius: CGFloat, clip: Bool = false) {
        wantsLayer = true
        layer?.cornerCurve = .continuous
        layer?.cornerRadius = radius
        if clip { layer?.masksToBounds = true }
    }
}

class StudioPaper: NSView {
    private let glass = PaperGlass(frame: .zero)
    override init(frame: NSRect) {
        super.init(frame: frame)
        glass.frame = bounds
        glass.autoresizingMask = [.width, .height]
        addSubview(glass)
    }
    required init?(coder: NSCoder) { fatalError() }
    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        window?.isOpaque = false
        glass.configure(window?.backgroundColor ?? .windowBackgroundColor)
    }
    override func draw(_ dirtyRect: NSRect) {
        let paper = window?.backgroundColor ?? .windowBackgroundColor
        glass.configure(paper)
        paper.setFill()
        dirtyRect.fill()
    }
}

@MainActor
private func drawStudioLabel(_ text: String, in rect: CGRect, ink: NSColor, scale: CGFloat = 1) {
    let attrs: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 13 * scale), .foregroundColor: ink]
    let label = text as NSString
    let size = label.size(withAttributes: attrs)
    label.draw(at: CGPoint(x: rect.midX - size.width / 2, y: rect.midY - size.height / 2), withAttributes: attrs)
}

@MainActor
@discardableResult
private func drawStudioSymbol(_ name: String, in rect: CGRect, ink: NSColor, size: CGFloat = 16) -> Bool {
    let config = NSImage.SymbolConfiguration(pointSize: size, weight: .medium)
        .applying(NSImage.SymbolConfiguration(paletteColors: [ink]))
    guard let image = NSImage(systemSymbolName: name, accessibilityDescription: nil)?.withSymbolConfiguration(config) else { return false }
    image.draw(in: CGRect(x: rect.midX - image.size.width / 2, y: rect.midY - image.size.height / 2,
                          width: image.size.width, height: image.size.height))
    return true
}

extension NSImageView {
    func setStudioHeading(_ name: String, label: String, tint: NSColor) {
        image = NSImage(systemSymbolName: name, accessibilityDescription: label)
        symbolConfiguration = NSImage.SymbolConfiguration(pointSize: 19, weight: .medium)
        contentTintColor = tint
        toolTip = label
        setAccessibilityLabel(label)
    }
}

final class StudioButton: NSButton {
    var style = Appearance.standard { didSet { needsDisplay = true } }
    var labelScale: CGFloat = 1 { didSet { needsDisplay = true } }
    var primary = false { didSet { needsDisplay = true } }
    var symbolName: String? { didSet { needsDisplay = true } }

    func setSymbol(_ name: String, label: String) {
        title = label
        toolTip = label
        setAccessibilityLabel(label)
        symbolName = name
    }

    override func draw(_ dirtyRect: NSRect) {
        let color = primary && isEnabled ? style.ink : style.layer
        (cell?.isHighlighted == true ? style.edge : color).setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 11, yRadius: 11).fill()
        var ink = primary && isEnabled && cell?.isHighlighted != true ? style.paper : style.ink
        if !isEnabled { ink = style.secondary }
        if let symbolName, drawStudioSymbol(symbolName, in: bounds,
            ink: symbolName == "heart.fill" && isEnabled ? Appearance.tipRed : ink, size: 16 * labelScale) { return }
        drawStudioLabel(title, in: bounds, ink: ink, scale: labelScale)
    }
}

final class StudioSegments: NSSegmentedControl {
    var style = Appearance.standard { didSet { needsDisplay = true } }
    var labelScale: CGFloat = 1 { didSet { needsDisplay = true } }
    var symbols: [String] = []

    override func draw(_ dirtyRect: NSRect) {
        guard segmentCount > 0 else { return }
        style.layer.setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 12, yRadius: 12).fill()
        let w = bounds.width / CGFloat(segmentCount)
        for i in 0..<segmentCount {
            let box = CGRect(x: CGFloat(i) * w, y: 0, width: w, height: bounds.height)
            if selectedSegment == i {
                style.paper.setFill()
                NSBezierPath(roundedRect: box.insetBy(dx: 2, dy: 2), xRadius: 10, yRadius: 10).fill()
            }
            let ink = isEnabled ? style.ink : style.secondary
            if symbols.indices.contains(i) && drawStudioSymbol(symbols[i], in: box, ink: ink, size: 16 * labelScale) { continue }
            drawStudioLabel(label(forSegment: i) ?? "", in: box, ink: ink, scale: labelScale)
        }
    }
}

@MainActor
final class AppearanceStudio: NSWindowController {
    private var style: Appearance
    private let apply: (Appearance) -> Void
    private var history: [DraftLook] = []
    private let canvas = ShapeBoard(frame: NSRect(x: 22, y: 130, width: 510, height: 256))
    private let language = StudioSegments(frame: .zero)
    private let presets = StudioSegments(frame: .zero)
    private let theme = StudioSegments(frame: .zero)
    private let message = NSTextField(labelWithString: "")
    private let heading = NSImageView(frame: .zero)
    private let undoButton = StudioButton(frame: .zero)
    private let sketch = StudioButton(frame: .zero)
    private let submit = StudioButton(frame: .zero)
    private let defaults = StudioButton(frame: .zero)
    private let cancel = StudioButton(frame: .zero)
    private var importing = false

    init(style: Appearance, shortcuts: Shortcuts = Shortcuts(), apply: @escaping (Appearance) -> Void) {
        self.style = style
        self.apply = apply
        let frame = NSRect(x: 0, y: 0, width: 554, height: 446)
        let panel = NSPanel(contentRect: frame,
                            styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        canvas.shortcuts = shortcuts
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.titleVisibility = .hidden
        panel.titlebarAppearsTransparent = true
        panel.center()
        let root = StudioPaper(frame: frame)
        panel.contentView = root
        func place(_ control: NSControl, _ x: CGFloat, _ y: CGFloat, _ width: CGFloat, _ selector: Selector? = nil) {
            control.frame = NSRect(x: x, y: y, width: width, height: 30)
            if let selector { control.target = self; control.action = selector }
            root.addSubview(control)
        }
        presets.symbols = ["rectangle", "oval", "bubble.left"]
        theme.symbols = ["sun.max", "moon", "circle.lefthalf.filled"]
        for group in [language, theme, presets] {
            group.segmentCount = group === language ? 2 : 3
            group.trackingMode = .selectOne
            group.segmentDistribution = .fillEqually
        }
        submit.primary = true
        for button in [defaults, cancel, undoButton, sketch, submit] { button.isBordered = false }
        place(heading, 22, 398, 30)
        place(defaults, 386, 398, 146, #selector(resetLook))
        root.addSubview(canvas)
        canvas.registerForDraggedTypes([.fileURL])
        canvas.onStroke = { [weak self] points in self?.accept(points) }
        canvas.onImport = { [weak self] url in self?.read(url) }
        place(presets, 22, 88, 260, #selector(changePreset))
        place(undoButton, 292, 88, 84, #selector(revert))
        place(sketch, 386, 88, 146, #selector(chooseFile))
        let row: CGFloat = 46, groupWidth: CGFloat = 168
        place(theme, 22, row, groupWidth, #selector(changeTheme))
        place(language, theme.frame.maxX + 10, row, groupWidth, #selector(changeLanguage))
        place(cancel, 382, row, 70, #selector(dismiss))
        cancel.keyEquivalent = "\u{1b}"
        place(submit, 460, row, 72, #selector(commit))
        message.font = .systemFont(ofSize: 12)
        message.lineBreakMode = .byWordWrapping
        message.maximumNumberOfLines = 2
        message.alignment = .center
        place(message, 22, 8, 510)
        refresh()
    }

    required init?(coder: NSCoder) { return nil }

    private func localize() {
        let l = style.l
        window?.title = l("左助", "Lefty")
        heading.setStudioHeading(LeftyCommand.appearance.symbol, label: LeftyCommand.appearance.name(style), tint: style.ink)
        func labels(_ control: NSSegmentedControl, _ text: [String], _ name: String) {
            for (i, value) in text.enumerated() {
                control.setLabel(value, forSegment: i)
                control.setToolTip(value, forSegment: i)
            }
            control.setAccessibilityLabel(name)
        }
        labels(language, [l("中文", "Chinese"), "English"], l("界面语言", "Interface language"))
        labels(presets, [l("圆角", "Rounded"), l("椭圆", "Oval"), l("对话框", "Bubble")], l("外形", "Shape"))
        labels(theme, [l("明亮", "Light"), l("暗黑", "Dark"), l("米白", "Ivory")], l("主题", "Theme"))
        undoButton.setSymbol("arrow.uturn.backward", label: l("撤销", "Undo"))
        sketch.setSymbol("square.and.arrow.down", label: l("导入素描…", "Import Sketch…"))
        canvas.setAccessibilityLabel(l("外形预览", "Shape preview"))
        canvas.setAccessibilityHelp(l("画出轮廓，拖动圆点捏形。", "Draw a shape and drag the dots to reshape it."))
        defaults.setSymbol("arrow.counterclockwise", label: l("恢复默认", "Restore Defaults"))
        cancel.setSymbol("xmark", label: l("取消", "Cancel"))
        submit.setSymbol("checkmark", label: l("应用", "Apply"))
        message.stringValue = importing ? l("正在本机提取外形…", "Tracing the outline locally…") : ""
    }

    private func refresh() {
        localize()
        window?.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        window?.backgroundColor = style.paper
        window?.contentView?.needsDisplay = true
        for group in [language, theme, presets] { group.style = style }
        for button in [defaults, cancel, undoButton, sketch, submit] { button.style = style }
        message.textColor = style.secondary
        canvas.style = style
        canvas.enabled = !importing
        language.selectedSegment = style.english ? 1 : 0
        theme.selectedSegment = style.dark ? 1 : style.ivory ? 2 : 0
        presets.selectedSegment = [DraftShape.round, .oval, .bubble].firstIndex(of: style.current.shape) ?? -1
        sketch.isEnabled = !importing
        undoButton.isEnabled = !history.isEmpty && !importing
        language.isEnabled = !importing
        defaults.isEnabled = !importing
        presets.isEnabled = !importing
        theme.isEnabled = !importing
        submit.isEnabled = !importing
    }

    private func change(_ edit: (inout DraftLook) -> Void) {
        guard !importing else { return }
        let old = style.current
        edit(&style.current)
        if style.current != old {
            if history.count == 32 { history.removeFirst() }
            history.append(old)
        }
        refresh()
    }

    @objc private func changeLanguage() {
        style.english = language.selectedSegment == 1
        refresh()
    }

    @objc private func changeTheme() {
        change {
            $0.dark = theme.selectedSegment == 1
            $0.ivory = theme.selectedSegment == 2
        }
    }
    @objc private func changePreset() {
        let shapes = [DraftShape.round, .oval, .bubble]
        if shapes.indices.contains(presets.selectedSegment) { change { $0.shape = shapes[presets.selectedSegment] } }
    }

    @objc private func resetLook() { change { $0 = DraftLook() } }
    @objc private func revert() {
        guard !importing, let look = history.popLast() else { return }
        style.current = look
        refresh()
    }

    private func accept(_ points: [CGPoint]) {
        guard !importing else { return }
        do {
            let shape = try DraftShape.drawn(points)
            change { $0.shape = shape }
        } catch { message.stringValue = (error as? OutlineError ?? .invalid).message(style) }
    }

    @objc private func chooseFile() {
        guard !importing, let window else { return }
        let panel = NSOpenPanel()
        panel.title = style.l("选择素描", "Choose a Sketch")
        panel.prompt = style.l("导入", "Import")
        panel.allowedContentTypes = SketchImport.formats
        panel.allowsMultipleSelection = false
        panel.beginSheetModal(for: window) { [weak self] reply in
            if reply == .OK, let url = panel.url { self?.read(url) }
        }
    }

    private func read(_ url: URL) {
        guard !importing else { return }
        importing = true
        refresh()
        Task { [weak self] in
            let result = await Task.detached(priority: .userInitiated) { Result { try SketchImport.read(url) } }.value
            guard let self, self.window?.isVisible == true else { return }
            self.importing = false
            self.refresh()
            switch result {
            case let .success(shape): self.change { $0.shape = shape }
            case let .failure(error):
                self.message.stringValue = (error as? OutlineError ?? .unreadable).message(self.style)
            }
        }
    }

    @objc private func dismiss() { close() }

    @objc func commit() {
        guard !importing else { return }
        window?.makeFirstResponder(nil)
        let size = window?.screen?.visibleFrame.size ?? CGSize(width: 1280, height: 720)
        guard style.canFit(on: size) else {
            message.stringValue = OutlineError.cramped.message(style)
            return
        }
        apply(style)
        dismiss()
    }
}

private final class ShapeBoard: NSView {
    var style = Appearance.standard { didSet { needsDisplay = true } }
    var shortcuts = Shortcuts()
    private var handles: OutlineHandles?
    private var pulling: (Int, CGPoint)?
    private let spring = SpringFeedback()
    private var bounce: CGFloat = 0
    var enabled = true {
        didSet {
            if !enabled { stroke.removeAll() }
            window?.invalidateCursorRects(for: self)
            needsDisplay = true
        }
    }
    var onStroke: (([CGPoint]) -> Void)?
    var onImport: ((URL) -> Void)?
    private var stroke = [CGPoint]()

    override func resetCursorRects() {
        if enabled { addCursorRect(bounds, cursor: .crosshair) }
    }

    override func draw(_ dirtyRect: NSRect) {
        style.layer.setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 14, yRadius: 14).fill()
        if let start = stroke.first {
            let line = NSBezierPath()
            line.move(to: start)
            for p in stroke.dropFirst() { line.line(to: p) }
            if pulling != nil {
                line.close()
                style.paper.setFill()
                line.fill()
            }
            style.ink.setStroke()
            line.lineWidth = 2.5
            line.stroke()
            return
        }
        let shape = style.current.shape
        let w = min(bounds.width - 32, (bounds.height - 32) * shape.aspect) * (1 + 0.055 * bounce)
        let h = w / shape.aspect
        let outline = CGRect(x: bounds.midX - w / 2, y: bounds.midY - h / 2, width: w, height: h)
        let path = shape.path(in: outline)
        style.paper.setFill()
        path.fill()
        style.edge.setStroke()
        path.stroke()
        handles = OutlineHandles(shape: shape, rect: outline)
        if let handles {
            style.accent.setFill()
            for i in handles.indices {
                let p = handles.points[i]
                NSBezierPath(ovalIn: CGRect(x: p.x - 3.5, y: p.y - 3.5, width: 7, height: 7)).fill()
            }
        }
        guard let rect = shape.interior()?.scaled(to: outline) else { return }
        let scale = min(rect.width / 492, rect.height / 228)
        func label(_ text: String, _ x: CGFloat, _ y: CGFloat, _ size: CGFloat, _ ink: NSColor) {
            let origin = CGPoint(x: rect.minX + x * scale, y: rect.minY + y * scale)
            (text as NSString).draw(at: origin, withAttributes: [
                .font: NSFont.systemFont(ofSize: size * scale), .foregroundColor: ink
            ])
        }
        label("•••     —", 338, 187, 16, style.secondary)
        let tip = CGRect(x: rect.minX + 411 * scale, y: rect.minY + 185 * scale,
                         width: 64 * scale, height: 30 * scale)
        style.layer.setFill()
        NSBezierPath(roundedRect: tip, xRadius: 8 * scale, yRadius: 8 * scale).fill()
        drawStudioSymbol("heart.fill", in: tip, ink: Appearance.tipRed, size: 16 * scale)
        LuobiMark.brand(18, ink: style.ink, label: "Lefty")?.draw(in:
            CGRect(x: rect.minX + 21 * scale, y: rect.minY + 187 * scale, width: 65 * scale, height: 18 * scale))
        for (i, action) in shortcuts.header.filter(shortcuts.enabled).prefix(7).enumerated() {
            drawStudioSymbol(action.symbol, in: CGRect(x: rect.minX + CGFloat(101 + 34 * i) * scale,
                                  y: rect.minY + 187 * scale, width: 17 * scale, height: 17 * scale),
                             ink: style.ink, size: 15 * scale)
        }
        label(style.l("写下此刻的想法…", "Write down a thought…"), 21, 138, 18, style.secondary)
        let tools = shortcuts.toolbar
        for (i, action) in tools.prefix(10).enumerated() {
            drawStudioSymbol(action.symbol, in: CGRect(x: rect.minX + CGFloat(21 + 37 * i) * scale,
                                  y: rect.minY + 20 * scale, width: 17 * scale, height: 17 * scale),
                             ink: style.ink, size: 15 * scale)
        }
    }

    override func mouseDown(with event: NSEvent) {
        guard enabled else { return }
        let p = convert(event.locationInWindow, from: nil)
        if let handles, let index = handles.handle(at: p) {
            pulling = (index, p)
            stroke = handles.points
        } else {
            pulling = nil
            stroke = [p]
        }
        needsDisplay = true
    }

    override func mouseDragged(with event: NSEvent) {
        guard enabled, let last = stroke.last else { return }
        var p = convert(event.locationInWindow, from: nil)
        if let (index, start) = pulling, let handles {
            stroke = handles.pulling(index, by: CGPoint(x: p.x - start.x, y: p.y - start.y), within: bounds)
            needsDisplay = true
            return
        }
        guard stroke.count < 8192 else { return }
        p.x = min(bounds.maxX, max(bounds.minX, p.x))
        p.y = min(bounds.maxY, max(bounds.minY, p.y))
        if hypot(p.x - last.x, p.y - last.y) >= 1.5 { stroke.append(p); needsDisplay = true }
    }

    override func mouseUp(with event: NSEvent) {
        guard enabled, !stroke.isEmpty else { return }
        mouseDragged(with: event)
        let points = stroke
        stroke.removeAll()
        pulling = nil
        needsDisplay = true
        onStroke?(points)
        spring.play { [weak self] value in
            self?.bounce = value
            self?.needsDisplay = true
        }
    }

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        enabled && sender.draggingPasteboard.availableType(from: [.fileURL]) != nil ? .copy : []
    }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        guard enabled, let text = sender.draggingPasteboard.string(forType: .fileURL),
              let url = URL(string: text), url.isFileURL else { return false }
        onImport?(url)
        return true
    }
}
