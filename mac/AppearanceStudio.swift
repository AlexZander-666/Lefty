import AppKit

private extension NSColor {
    var studioHex: String {
        [redComponent, greenComponent, blueComponent]
            .map { String(format: "%02X", Int((min(1, max(0, $0)) * 255).rounded())) }.joined()
    }
}

// A macOS 26 offscreen capture can omit the sheet backing and the text in
// glass controls. Draw the same opaque surfaces for live and cached views.
private final class StudioPaper: NSView {
    override func draw(_ dirtyRect: NSRect) {
        (window?.backgroundColor ?? .windowBackgroundColor).setFill()
        dirtyRect.fill()
    }
}

@MainActor
private func drawStudioLabel(_ text: String, in rect: CGRect, ink: NSColor) {
    let attrs: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 13), .foregroundColor: ink]
    let label = text as NSString
    let size = label.size(withAttributes: attrs)
    label.draw(at: CGPoint(x: rect.midX - size.width / 2, y: rect.midY - size.height / 2), withAttributes: attrs)
}

private final class StudioButton: NSButton {
    var style = Appearance.standard { didSet { needsDisplay = true } }
    var primary = false

    override func draw(_ dirtyRect: NSRect) {
        let color = primary && isEnabled ? style.ink : style.layer
        (cell?.isHighlighted == true ? style.edge : color).setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 8, yRadius: 8).fill()
        let ink = primary && isEnabled && cell?.isHighlighted != true ? style.paper : style.ink
        drawStudioLabel(title, in: bounds, ink: isEnabled ? ink : style.secondary)
    }
}

private final class StudioSegments: NSSegmentedControl {
    var style = Appearance.standard { didSet { needsDisplay = true } }

    override func draw(_ dirtyRect: NSRect) {
        guard segmentCount > 0 else { return }
        style.layer.setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 9, yRadius: 9).fill()
        let w = bounds.width / CGFloat(segmentCount)
        for i in 0..<segmentCount {
            let box = CGRect(x: CGFloat(i) * w, y: 0, width: w, height: bounds.height)
            if selectedSegment == i {
                style.paper.setFill()
                NSBezierPath(roundedRect: box.insetBy(dx: 2, dy: 2), xRadius: 7, yRadius: 7).fill()
            }
            drawStudioLabel(label(forSegment: i) ?? "", in: box, ink: isEnabled ? style.ink : style.secondary)
        }
    }
}

@MainActor
final class AppearanceStudio: NSWindowController {
    var recentCount: () -> Int = { 0 }
    var confirmRemoval: ((Int) -> Bool)?
    private var style: Appearance
    private let apply: (Appearance) -> Void
    private var history: [DraftLook] = []
    private let canvas = ShapeBoard(frame: NSRect(x: 22, y: 206, width: 510, height: 218))
    private let language = StudioSegments(frame: .zero)
    private let plan = StudioSegments(frame: .zero)
    private let presets = StudioSegments(frame: .zero)
    private let theme = StudioSegments(frame: .zero)
    private let color = NSColorWell()
    private let code = NSTextField(string: "")
    private let guide = NSTextField(labelWithString: "")
    private let message = NSTextField(labelWithString: "")
    private let heading = NSTextField(labelWithString: "")
    private let accentLabel = NSTextField(labelWithString: "")
    private let undoButton = StudioButton(frame: .zero)
    private let sketch = StudioButton(frame: .zero)
    private let submit = StudioButton(frame: .zero)
    private let defaults = StudioButton(frame: .zero)
    private let cancel = StudioButton(frame: .zero)
    private var importing = false

    init(style: Appearance, apply: @escaping (Appearance) -> Void) {
        self.style = style
        self.apply = apply
        let panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 554, height: 490),
                            styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.center()
        let root = StudioPaper(frame: NSRect(x: 0, y: 0, width: 554, height: 490))
        panel.contentView = root
        func place(_ control: NSControl, _ x: CGFloat, _ y: CGFloat, _ width: CGFloat, _ selector: Selector? = nil) {
            control.frame = NSRect(x: x, y: y, width: width, height: 30)
            if let selector { control.target = self; control.action = selector }
            root.addSubview(control)
        }
        heading.font = .systemFont(ofSize: 21, weight: .semibold)
        for group in [language, plan, theme, presets] {
            group.segmentCount = group === language || group === plan ? 2 : 3
            group.trackingMode = .selectOne
            group.segmentDistribution = .fillEqually
        }
        submit.primary = true
        for button in [defaults, cancel, undoButton, sketch, submit] { button.isBordered = false }
        place(heading, 22, 438, 152)
        place(language, 180, 438, 150, #selector(changeLanguage))
        place(plan, 346, 438, 188, #selector(changePlan))
        root.addSubview(canvas)
        canvas.registerForDraggedTypes([.fileURL])
        canvas.onStroke = { [weak self] points in self?.accept(points) }
        canvas.onImport = { [weak self] url in self?.read(url) }
        place(presets, 20, 163, 228, #selector(changePreset))
        place(undoButton, 258, 163, 78, #selector(revert))
        place(sketch, 378, 163, 158, #selector(chooseFile))
        for field in [guide, message] {
            field.font = .systemFont(ofSize: 12)
            field.lineBreakMode = .byWordWrapping
            field.maximumNumberOfLines = 2
        }
        place(guide, 24, 125, 508)
        place(theme, 20, 84, 228, #selector(changeTheme))
        place(accentLabel, 282, 78, 64)
        place(color, 350, 84, 46, #selector(pickColor))
        place(code, 404, 84, 126, #selector(editColor))
        place(message, 24, 49, 506)
        place(defaults, 16, 14, 158, #selector(resetLook))
        place(cancel, 344, 14, 90, #selector(dismiss))
        cancel.keyEquivalent = "\u{1b}"
        place(submit, 438, 14, 98, #selector(commit))
        refresh()
    }

    required init?(coder: NSCoder) { return nil }

    private func localize() {
        let l = style.l
        window?.title = l("纸波纹", "Zephyr")
        heading.stringValue = l("外观", "Appearance")
        func labels(_ control: NSSegmentedControl, _ text: [String], _ name: String) {
            for (i, value) in text.enumerated() { control.setLabel(value, forSegment: i) }
            control.setAccessibilityLabel(name)
        }
        labels(language, [l("中文", "Chinese"), "English"], l("界面语言", "Interface language"))
        labels(plan, [l("免费版", "Free"), l("Pro 预览", "Pro Preview")], l("版本", "Plan"))
        labels(presets, [l("圆角", "Rounded"), l("椭圆", "Oval"), l("对话框", "Bubble")], l("外形", "Shape"))
        labels(theme, [l("明亮", "Light"), l("暗黑", "Dark"), l("米白", "Ivory")], l("主题", "Theme"))
        plan.toolTip = l("本机预览，无需付费", "Local preview. No payment required.")
        undoButton.title = l("撤销", "Undo")
        sketch.title = l("导入素描…", "Import Sketch…")
        guide.stringValue = style.proPreview
            ? l("在上方一笔画出外形，松开时自动闭合。也可以拖入素描图片。",
                "Draw one continuous outline above or drop in a sketch. Release to close the shape.")
            : l("免费版可选三种外形和主题。应用后只保留最新 5 条记录，第 6 条起的旧记录将永久删除。",
                "Free includes three shapes and themes. Applying Free keeps the newest five notes and permanently deletes older ones.")
        accentLabel.stringValue = l("强调色", "Accent")
        code.toolTip = l("输入六位颜色值，留空跟随主题。", "Enter six hex digits. Leave blank to follow the theme.")
        code.setAccessibilityLabel(l("强调色 HEX", "Accent hex code"))
        color.setAccessibilityLabel(l("选择强调色", "Choose an accent color"))
        defaults.title = l("恢复默认", "Restore Defaults")
        cancel.title = l("取消", "Cancel")
        submit.title = l("应用", "Apply")
        message.stringValue = importing ? l("正在本机提取外形…", "Tracing the outline locally…") : ""
    }

    private func refresh() {
        let pro = style.proPreview
        localize()
        window?.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        window?.backgroundColor = style.paper
        window?.contentView?.needsDisplay = true
        for group in [language, plan, theme, presets] { group.style = style }
        for button in [defaults, cancel, undoButton, sketch, submit] { button.style = style }
        for label in [heading, accentLabel, code] { label.textColor = style.ink }
        for label in [message, guide] { label.textColor = style.secondary }
        code.backgroundColor = style.layer
        canvas.style = style
        canvas.enabled = pro && !importing
        language.selectedSegment = style.english ? 1 : 0
        theme.selectedSegment = style.dark ? 1 : style.ivory ? 2 : 0
        plan.selectedSegment = pro ? 1 : 0
        presets.selectedSegment = [DraftShape.round, .oval, .bubble].firstIndex(of: style.current.shape) ?? -1
        color.color = style.accent
        code.stringValue = "#" + style.accent.studioHex
        code.isEnabled = pro && !importing
        color.isEnabled = code.isEnabled
        sketch.isEnabled = code.isEnabled
        undoButton.isEnabled = !history.isEmpty && !importing
        plan.isEnabled = !importing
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
        if !style.proPreview { style.current = style.current.free }
        if style.current != old {
            if history.count == 32 { history.removeFirst() }
            history.append(old)
        }
        refresh()
    }

    @objc private func changePlan() {
        guard !importing, style.proPreview != (plan.selectedSegment == 1) else { return }
        color.deactivate()
        style.switchPlan(pro: plan.selectedSegment == 1)
        history.removeAll()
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

    @objc private func pickColor() {
        guard style.proPreview, let rgb = color.color.usingColorSpace(.sRGB) else { return }
        change { $0.hex = rgb.studioHex }
    }

    @objc private func editColor() {
        guard style.proPreview else { return }
        let input = code.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        if input.isEmpty { change { $0.hex = "202020" }; return }
        let hex = (input.hasPrefix("#") ? String(input.dropFirst()) : input).uppercased()
        guard hex.count == 6, hex.allSatisfy({ $0.isHexDigit }) else {
            message.stringValue = style.l("请输入六位颜色值，例如 #45807A。", "Enter six hex digits, e.g. #45807A.")
            return
        }
        // Applying an unchanged adaptive color must not freeze it as a custom one.
        if hex == style.accent.studioHex { refresh(); return }
        change { $0.hex = hex }
    }

    @objc private func resetLook() { change { $0 = DraftLook() } }
    @objc private func revert() {
        guard !importing, let look = history.popLast() else { return }
        style.current = look
        refresh()
    }

    private func accept(_ points: [CGPoint]) {
        guard style.proPreview, !importing else { return }
        do {
            let shape = try DraftShape.drawn(points)
            change { $0.shape = shape }
        } catch { message.stringValue = (error as? OutlineError ?? .invalid).message(style) }
    }

    @objc private func chooseFile() {
        guard style.proPreview, !importing, let window else { return }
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
        guard style.proPreview, !importing else { return }
        color.deactivate()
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

    @objc private func dismiss() { color.deactivate(); close() }

    private func confirmDowngrade() -> Bool {
        guard !style.proPreview else { return true }
        let count = recentCount() - 5
        guard count > 0 else { return true }
        if let confirmRemoval = confirmRemoval { return confirmRemoval(count) }
        let alert = NSAlert()
        alert.window.appearance = window?.appearance
        alert.alertStyle = .warning
        let unit = count == 1 ? "note" : "notes"
        alert.messageText = style.l("切换到免费版并删除 \(count) 条旧记录？",
                                    "Switch to Free and delete \(count) older \(unit)?")
        alert.informativeText = style.l("只保留最新 5 条。第 6 条起的记录将永久删除，切回 Pro 预览也无法恢复。取消可保留所有记录。",
                                       "Only the newest five notes will remain. Returning to Pro Preview won’t restore deleted notes. Cancel to keep them all.")
        alert.addButton(withTitle: style.l("取消", "Cancel"))
        alert.addButton(withTitle: style.l("删除并切换", "Delete and Switch"))
        return alert.runModal() == .alertSecondButtonReturn
    }

    @objc func commit() {
        guard !importing else { return }
        window?.makeFirstResponder(nil)
        editColor()
        guard message.stringValue.isEmpty else { return }
        let size = window?.screen?.visibleFrame.size ?? CGSize(width: 1280, height: 720)
        guard style.canFit(on: size) else {
            message.stringValue = OutlineError.cramped.message(style)
            return
        }
        guard confirmDowngrade() else { return }
        apply(style)
        dismiss()
    }
}

private final class ShapeBoard: NSView {
    var style = Appearance.standard { didSet { needsDisplay = true } }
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
            style.ink.setStroke()
            line.lineWidth = 2.5
            line.stroke()
            return
        }
        let shape = style.current.shape
        let w = min(bounds.width - 32, (bounds.height - 32) * shape.aspect)
        let h = w / shape.aspect
        let outline = CGRect(x: bounds.midX - w / 2, y: bounds.midY - h / 2, width: w, height: h)
        let path = shape.path(in: outline)
        style.paper.setFill()
        path.fill()
        style.edge.setStroke()
        path.stroke()
        guard let rect = shape.interior()?.scaled(to: outline) else { return }
        let scale = min(rect.width / 492, rect.height / 228)
        func label(_ text: String, _ x: CGFloat, _ y: CGFloat, _ size: CGFloat, _ ink: NSColor) {
            let origin = CGPoint(x: rect.minX + x * scale, y: rect.minY + y * scale)
            (text as NSString).draw(at: origin, withAttributes: [
                .font: NSFont.systemFont(ofSize: size * scale), .foregroundColor: ink
            ])
        }
        label(style.l("纸波纹", "Zephyr"), 21, 187, 16, style.ink)
        label("•••     —", 414, 187, 16, style.secondary)
        label(style.l("写下此刻的想法…", "Write down a thought…"), 21, 138, 18, style.secondary)
        let button = CGRect(x: rect.minX + 400 * scale, y: rect.minY + 14 * scale, width: 72 * scale, height: 32 * scale)
        style.accent.setFill()
        NSBezierPath(roundedRect: button, xRadius: 16 * scale, yRadius: 16 * scale).fill()
        label(style.l("复制", "Copy"), style.english ? 419 : 422, 20, 14, style.onAccent)
    }

    override func mouseDown(with event: NSEvent) {
        guard enabled else { return }
        stroke = [convert(event.locationInWindow, from: nil)]
        needsDisplay = true
    }

    override func mouseDragged(with event: NSEvent) {
        guard enabled, let last = stroke.last, stroke.count < 8192 else { return }
        var p = convert(event.locationInWindow, from: nil)
        p.x = min(bounds.maxX, max(bounds.minX, p.x))
        p.y = min(bounds.maxY, max(bounds.minY, p.y))
        if hypot(p.x - last.x, p.y - last.y) >= 1.5 { stroke.append(p); needsDisplay = true }
    }

    override func mouseUp(with event: NSEvent) {
        guard enabled, !stroke.isEmpty else { return }
        mouseDragged(with: event)
        let points = stroke
        stroke.removeAll()
        needsDisplay = true
        onStroke?(points)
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
