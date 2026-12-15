import AppKit

@MainActor
final class AppearanceStudio: NSWindowController {
    private var style: Appearance
    private let apply: (Appearance) -> Void
    private var history: [DraftLook] = []
    private let canvas = ShapeBoard(frame: NSRect(x: 22, y: 206, width: 510, height: 218))
    private let plan = NSSegmentedControl(labels: ["免费版", "Pro 预览"], trackingMode: .selectOne, target: nil, action: nil)
    private let presets = NSSegmentedControl(labels: ["圆角", "椭圆", "对话框"], trackingMode: .selectOne, target: nil, action: nil)
    private let theme = NSSegmentedControl(labels: ["浅色", "深色"], trackingMode: .selectOne, target: nil, action: nil)
    private let color = NSColorWell()
    private let code = NSTextField(string: "")
    private let guide = NSTextField(labelWithString: "")
    private let message = NSTextField(labelWithString: "")
    private let undoButton = NSButton(title: "撤销", target: nil, action: nil)
    private let sketch = NSButton(title: "导入素描…", target: nil, action: nil)
    private let submit = NSButton(title: "应用", target: nil, action: nil)
    private var importing = false

    init(style: Appearance, apply: @escaping (Appearance) -> Void) {
        self.style = style
        self.apply = apply
        let panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 554, height: 490),
                            styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.title = "落笔"
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.center()
        guard let root = panel.contentView else { return }
        func place(_ control: NSControl, _ x: CGFloat, _ y: CGFloat, _ width: CGFloat, _ selector: Selector? = nil) {
            control.frame = NSRect(x: x, y: y, width: width, height: 30)
            if let selector { control.target = self; control.action = selector }
            root.addSubview(control)
        }
        let title = NSTextField(labelWithString: "外观")
        title.font = .systemFont(ofSize: 21, weight: .semibold)
        place(title, 22, 438, 130)
        place(plan, 358, 438, 176, #selector(changePlan))
        plan.toolTip = "本机预览，无需付费"
        root.addSubview(canvas)
        canvas.registerForDraggedTypes([.fileURL])
        canvas.onStroke = { [weak self] points in self?.accept(points) }
        canvas.onImport = { [weak self] url in self?.read(url) }
        place(presets, 20, 163, 202, #selector(changePreset))
        place(undoButton, 230, 163, 76, #selector(revert))
        place(sketch, 414, 163, 122, #selector(chooseFile))
        for field in [guide, message] {
            field.font = .systemFont(ofSize: 12)
            field.textColor = .secondaryLabelColor
            field.lineBreakMode = .byWordWrapping
            field.maximumNumberOfLines = 2
        }
        place(guide, 24, 125, 508)
        place(theme, 20, 84, 134, #selector(changeTheme))
        place(NSTextField(labelWithString: "强调色"), 264, 78, 58)
        place(color, 322, 84, 46, #selector(pickColor))
        place(code, 376, 84, 100, #selector(editColor))
        code.toolTip = "六位十六进制颜色，例如 #45807A"
        code.setAccessibilityLabel("强调色 HEX")
        color.setAccessibilityLabel("选择强调色")
        place(message, 24, 49, 506)
        place(NSButton(title: "恢复默认", target: nil, action: nil), 16, 14, 104, #selector(resetLook))
        let cancel = NSButton(title: "取消", target: nil, action: nil)
        place(cancel, 344, 14, 90, #selector(dismiss))
        cancel.keyEquivalent = "\u{1b}"
        place(submit, 438, 14, 98, #selector(commit))
        refresh()
    }

    required init?(coder: NSCoder) { return nil }

    private func refresh() {
        let pro = style.proPreview
        window?.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        canvas.style = style
        canvas.enabled = pro && !importing
        theme.selectedSegment = style.dark ? 1 : 0
        plan.selectedSegment = pro ? 1 : 0
        presets.selectedSegment = [DraftShape.round, .oval, .bubble].firstIndex(of: style.current.shape) ?? -1
        color.color = style.accent
        code.stringValue = "#" + style.current.hex
        code.isEnabled = pro && !importing
        color.isEnabled = code.isEnabled
        sketch.isEnabled = code.isEnabled
        undoButton.isEnabled = !history.isEmpty && !importing
        guide.stringValue = pro
            ? "在上方一笔画出外形，松开时自动闭合。也可以拖入素描图片。"
            : "免费版可选三种外形和深浅色。切换到 Pro 预览可手绘、导入素描和自定义颜色。"
        plan.isEnabled = !importing
        presets.isEnabled = !importing
        theme.isEnabled = !importing
        submit.isEnabled = !importing
        message.stringValue = importing ? "正在本机提取外形…" : ""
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

    @objc private func changeTheme() { change { $0.dark = theme.selectedSegment == 1 } }
    @objc private func changePreset() {
        let shapes = [DraftShape.round, .oval, .bubble]
        if shapes.indices.contains(presets.selectedSegment) { change { $0.shape = shapes[presets.selectedSegment] } }
    }

    @objc private func pickColor() {
        guard style.proPreview, let rgb = color.color.usingColorSpace(.sRGB) else { return }
        let hex = [rgb.redComponent, rgb.greenComponent, rgb.blueComponent]
            .map { String(format: "%02X", Int((min(1, max(0, $0)) * 255).rounded())) }.joined()
        change { $0.hex = hex }
    }

    @objc private func editColor() {
        guard style.proPreview else { return }
        let input = code.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        let hex = (input.hasPrefix("#") ? String(input.dropFirst()) : input).uppercased()
        guard hex.count == 6, hex.allSatisfy({ $0.isHexDigit }) else {
            message.stringValue = "请输入六位颜色值，例如 #45807A。"
            return
        }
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
        } catch { message.stringValue = error.localizedDescription }
    }

    @objc private func chooseFile() {
        guard style.proPreview, !importing, let window else { return }
        let panel = NSOpenPanel()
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
                self.message.stringValue = (error as? OutlineError ?? .unreadable).localizedDescription
            }
        }
    }

    @objc private func dismiss() { color.deactivate(); close() }

    @objc private func commit() {
        guard !importing else { return }
        window?.makeFirstResponder(nil)
        editColor()
        guard message.stringValue.isEmpty else { return }
        let size = window?.screen?.visibleFrame.size ?? CGSize(width: 1280, height: 720)
        guard style.canFit(on: size) else {
            message.stringValue = OutlineError.cramped.localizedDescription
            return
        }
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
        NSColor(white: style.dark ? 0.07 : 0.93, alpha: 1).setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 14, yRadius: 14).fill()
        if let start = stroke.first {
            let line = NSBezierPath()
            line.move(to: start)
            for p in stroke.dropFirst() { line.line(to: p) }
            NSColor.labelColor.setStroke()
            line.lineWidth = 2.5
            line.stroke()
            return
        }
        let shape = style.current.shape
        let w = min(bounds.width - 32, (bounds.height - 32) * shape.aspect)
        let h = w / shape.aspect
        let outline = CGRect(x: bounds.midX - w / 2, y: bounds.midY - h / 2, width: w, height: h)
        let path = shape.path(in: outline)
        NSColor(white: style.dark ? 0.15 : 1, alpha: 1).setFill()
        path.fill()
        NSColor.separatorColor.setStroke()
        path.stroke()
        guard let rect = shape.interior()?.scaled(to: outline) else { return }
        let scale = min(rect.width / 492, rect.height / 228)
        func label(_ text: String, _ x: CGFloat, _ y: CGFloat, _ size: CGFloat, _ ink: NSColor) {
            let origin = CGPoint(x: rect.minX + x * scale, y: rect.minY + y * scale)
            (text as NSString).draw(at: origin, withAttributes: [
                .font: NSFont.systemFont(ofSize: size * scale), .foregroundColor: ink
            ])
        }
        label("落笔", 21, 187, 16, .labelColor)
        label("•••     —", 414, 187, 16, .secondaryLabelColor)
        label("写下此刻的想法…", 21, 138, 18, .secondaryLabelColor)
        let button = CGRect(x: rect.minX + 400 * scale, y: rect.minY + 14 * scale, width: 72 * scale, height: 32 * scale)
        style.accent.setFill()
        NSBezierPath(roundedRect: button, xRadius: 16 * scale, yRadius: 16 * scale).fill()
        label("复制", 422, 20, 14, style.onAccent)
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
