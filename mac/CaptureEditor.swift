import AppKit
import CoreImage
import UniformTypeIdentifiers

// These are document colors, independent of the window's appearance and
// the current system accent. Resolve them to sRGB before recording a mark.
enum MarkupInk: Int, CaseIterable {
    case red, orange, yellow, green, seaGreen, skyBlue, blue, purple, pink
    case black, dimGray, gray, lightGray, silver, smoke, white

    var color: NSColor {
        let palette: [UInt32] = [0xEE4240, 0xFF8C00, 0xFFD700, 0x00FF7F, 0x2E8B57, 0x00BFFF, 0x1E90FF,
                                 0x9370DB, 0xFF69B4, 0x000000, 0x696969, 0x808080, 0xA9A9A9, 0xC0C0C0,
                                 0xDCDCDC, 0xFFFFFF]
        let rgb = palette[rawValue]
        return NSColor(srgbRed: CGFloat(rgb >> 16) / 255, green: CGFloat((rgb >> 8) & 255) / 255,
                       blue: CGFloat(rgb & 255) / 255, alpha: 1)
    }

    func title(_ style: Appearance) -> String {
        let zh = ["红色", "橙色", "黄色", "绿色", "海绿", "天蓝", "蓝色", "紫色", "粉色",
                  "黑色", "深灰", "灰色", "浅灰", "银灰", "雾白", "白色"]
        let en = ["Red", "Orange", "Yellow", "Green", "Sea green", "Sky blue", "Blue", "Purple", "Pink",
                  "Black", "Dim gray", "Gray", "Light gray", "Silver", "Smoke", "White"]
        return style.l(zh[rawValue], en[rawValue])
    }

    static func swatch(_ ink: NSColor) -> NSImage {
        NSImage(size: NSSize(width: 16, height: 16), flipped: false) { rect in
            let dot = NSBezierPath(ovalIn: rect.insetBy(dx: 1, dy: 1))
            ink.setFill()
            dot.fill()
            NSColor.gray.setStroke()
            dot.stroke()
            return true
        }
    }
}

// Store only vector commands until the user requests a flattened image.
private final class MarkupCanvas: NSView {
    enum Tool: Int, CaseIterable {
        case arrow, box, ellipse, pen, text, number, highlight, cover, mosaic, blur, sample, crop
        func name(_ style: Appearance) -> String {
            let zh = ["箭头", "矩形", "椭圆", "画笔", "文字", "序号", "高亮", "实心遮挡", "马赛克", "模糊", "取色", "裁剪"]
            let en = ["Arrow", "Rectangle", "Ellipse", "Pen", "Text", "Number", "Highlight", "Redact", "Mosaic", "Blur", "Pick color", "Crop"]
            return style.l(zh[rawValue], en[rawValue])
        }
    }
    struct Mark {
        let tool: Tool
        let color: NSColor
        let thickness: CGFloat
        var points: [CGPoint]
        var label = ""
        var area: CGRect {
            let a = points[0], b = points.last ?? a
            return CGRect(x: min(a.x, b.x), y: min(a.y, b.y), width: abs(a.x - b.x), height: abs(a.y - b.y)).integral
        }
        mutating func extend(to point: CGPoint) {
            if tool == .pen {
                if points.count < 16_384 { points.append(point) }
            } else if points.count == 1 {
                points.append(point)
            } else {
                points[1] = point
            }
        }
    }
    let original: CGImage
    let style: Appearance
    var tool: Tool = .arrow
    var color = MarkupInk.red.color
    var thickness: CGFloat = 4
    var onChange: (String?) -> Void = { _ in }
    var onPick: (NSColor, String) -> Void = { _, _ in }
    private var marks: [Mark] = []
    private var future: [Mark] = []
    private var preview: Mark?
    private var effects: CIContext?
    var canUndo: Bool { !marks.isEmpty }
    var canRedo: Bool { !future.isEmpty }
    private var crop: CGRect? { marks.last(where: { $0.tool == .crop })?.area }

    init(_ image: CGImage, _ style: Appearance) {
        original = image
        self.style = style
        super.init(frame: CGRect(x: 0, y: 0, width: image.width, height: image.height))
    }
    required init?(coder: NSCoder) { fatalError() }
    override var acceptsFirstResponder: Bool { true }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .crosshair) }

    private func position(_ event: NSEvent) -> CGPoint {
        let p = convert(event.locationInWindow, from: nil)
        return CGPoint(x: min(bounds.maxX, max(0, p.x)), y: min(bounds.maxY, max(0, p.y)))
    }

    override func mouseDown(with event: NSEvent) {
        window?.makeFirstResponder(self)
        let p = position(event)
        if tool == .sample {
            if let (ink, hex) = sample(at: p) { onPick(ink, hex) }
            return
        }
        var mark = Mark(tool: tool, color: color, thickness: thickness, points: [p])
        if tool == .text {
            let dialog = NSAlert()
            dialog.messageText = style.l("输入标注文字", "Add text")
            let input = NSTextField(frame: NSRect(x: 0, y: 0, width: 280, height: 26))
            input.usesSingleLineMode = true
            dialog.accessoryView = input
            dialog.window.initialFirstResponder = input
            dialog.addButton(withTitle: style.l("添加", "Add"))
            dialog.addButton(withTitle: style.l("取消", "Cancel"))
            guard dialog.runModal() == .alertFirstButtonReturn, !input.stringValue.isEmpty else { return }
            mark.label = String(input.stringValue.prefix(512))
            append(mark)
        } else if tool == .number {
            mark.label = String(marks.filter { $0.tool == .number }.count + 1)
            append(mark)
        } else {
            preview = mark
        }
    }
    override func mouseDragged(with event: NSEvent) {
        guard preview != nil else { return }
        let p = position(event)
        // Mutate in place so appending a pen sample doesn't copy all prior points.
        preview?.extend(to: p)
        needsDisplay = true
    }
    override func mouseUp(with event: NSEvent) {
        mouseDragged(with: event)
        guard let mark = preview else { return }
        preview = nil
        needsDisplay = true
        guard !mark.area.isEmpty || mark.tool == .arrow || mark.tool == .pen else { return }
        append(mark)
    }

    func append(_ mark: Mark) {
        guard marks.count < 500 else {
            onChange(style.l("请先应用这 500 个标注。", "Apply these 500 edits first."))
            return
        }
        marks.append(mark)
        future.removeAll()
        needsDisplay = true
        onChange(nil)
    }
    func step(back: Bool) {
        if back, let item = marks.popLast() { future.append(item) }
        if !back, let item = future.popLast() { marks.append(item) }
        needsDisplay = true
        onChange(nil)
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let cg = NSGraphicsContext.current?.cgContext else { return }
        paint(cg)
        if let preview { drawMark(preview, cg, editing: true) }
        if let area = crop {
            let shade = NSBezierPath(rect: bounds)
            shade.appendRect(area)
            shade.windingRule = .evenOdd
            NSColor.black.withAlphaComponent(0.5).setFill()
            shade.fill()
            NSColor.white.setStroke()
            NSBezierPath(rect: area).stroke()
        }
    }

    private func paint(_ cg: CGContext) {
        cg.draw(original, in: bounds)
        for mark in marks where mark.tool != .crop && mark.tool != .cover { drawMark(mark, cg, editing: false) }
        // Effects sample the original. Never let a later blur or mosaic bring
        // covered content back into the flattened image.
        for mark in marks where mark.tool == .cover { drawMark(mark, cg, editing: false) }
    }

    // Sample the visible composite, including redactions, in original image
    // coordinates. A pending crop must not shift the sample origin.
    func sample(at p: CGPoint) -> (NSColor, String)? {
        guard bounds.contains(p) else { return nil }
        if marks.isEmpty { return CapturePixels.color(original, point: p) }
        guard let target = CapturePixels.context(1, 1) else { return nil }
        target.translateBy(x: -floor(p.x), y: -floor(p.y))
        NSGraphicsContext.saveGraphicsState()
        defer { NSGraphicsContext.restoreGraphicsState() }
        NSGraphicsContext.current = NSGraphicsContext(cgContext: target, flipped: false)
        paint(target)
        guard let image = target.makeImage() else { return nil }
        return CapturePixels.color(image, point: .zero)
    }

    private func drawMark(_ mark: Mark, _ cg: CGContext, editing: Bool) {
        let a = mark.points[0], b = mark.points.last ?? a
        let rect = mark.area, width = mark.thickness
        NSGraphicsContext.saveGraphicsState()
        defer { NSGraphicsContext.restoreGraphicsState() }
        let guide = editing && [.crop, .blur, .mosaic].contains(mark.tool)
        (guide ? NSColor.white : mark.color).set()
        var path = NSBezierPath()
        switch mark.tool {
        case .pen:
            path.move(to: a)
            for p in mark.points.dropFirst() { path.line(to: p) }
        case .arrow:
            let angle = atan2(b.y - a.y, b.x - a.x)
            let size = min(width * 5, hypot(a.x - b.x, a.y - b.y) / 2)
            path.move(to: a)
            path.line(to: b)
            for edge in [angle - 0.55, angle + 0.55] {
                path.move(to: b)
                path.line(to: CGPoint(x: b.x - size * cos(edge), y: b.y - size * sin(edge)))
            }
        case .box, .crop: path = NSBezierPath(rect: rect)
        case .ellipse: path = NSBezierPath(ovalIn: rect)
        case .highlight:
            mark.color.withAlphaComponent(0.35).setFill()
            rect.fill()
            return
        case .cover:
            cg.setShouldAntialias(false)
            cg.setFillColor(gray: 0, alpha: 1)
            cg.fill(rect)
            return
        case .mosaic, .blur:
            if editing { path = NSBezierPath(rect: rect); break }
            guard cg.boundingBoxOfClipPath.intersects(rect) else { return }
            if effects == nil { effects = CIContext(options: [.cacheIntermediates: false]) }
            let image = CIImage(cgImage: original).clampedToExtent()
            let result = mark.tool == .blur
                ? image.applyingFilter("CIGaussianBlur", parameters: [kCIInputRadiusKey: width * 3])
                : image.applyingFilter("CIPixellate", parameters: [kCIInputScaleKey: width * 4])
            if let patch = effects?.createCGImage(result, from: rect) { cg.draw(patch, in: rect) }
            else { cg.setFillColor(gray: 0, alpha: 1); cg.fill(rect) }
            return
        case .text, .number:
            let number = mark.tool == .number
            let rgb = mark.color.usingColorSpace(.sRGB) ?? .black
            let luminance = rgb.redComponent * 0.2126 + rgb.greenComponent * 0.7152 + rgb.blueComponent * 0.0722
            let digit: NSColor = luminance > 0.58 ? .black : .white
            let attributes: [NSAttributedString.Key: Any] = [
                .font: NSFont.systemFont(ofSize: max(14, width * 5), weight: .semibold),
                .foregroundColor: number ? digit : mark.color
            ]
            let label = mark.label as NSString
            let size = label.size(withAttributes: attributes)
            var origin = CGPoint(x: a.x, y: a.y - size.height)
            if number {
                let radius = max(size.width, size.height) * 0.7
                NSBezierPath(ovalIn: CGRect(x: a.x - radius, y: a.y - radius,
                                             width: radius * 2, height: radius * 2)).fill()
                origin = CGPoint(x: a.x - size.width / 2, y: a.y - size.height / 2)
            }
            label.draw(at: origin, withAttributes: attributes)
            return
        case .sample: return
        }
        path.lineCapStyle = .round
        path.lineJoinStyle = .round
        if guide {
            NSColor.black.setStroke()
            path.lineWidth = 3
            path.stroke()
            NSColor.white.setStroke()
        }
        path.lineWidth = guide ? 1 : width
        path.stroke()
    }

    func flattened() -> CGImage? {
        if marks.isEmpty { return original }
        let region = (crop ?? bounds).intersection(bounds)
        guard !region.isEmpty, let target = CapturePixels.context(Int(region.width), Int(region.height)) else { return nil }
        target.translateBy(x: -region.minX, y: -region.minY)
        NSGraphicsContext.saveGraphicsState()
        defer { NSGraphicsContext.restoreGraphicsState() }
        NSGraphicsContext.current = NSGraphicsContext(cgContext: target, flipped: false)
        paint(target)
        return target.makeImage()
    }
}

@MainActor
final class CaptureEditor: NSWindowController, NSWindowDelegate {
    private static var openEditors: [ObjectIdentifier: CaptureEditor] = [:]
    private var completion: ((CGImage?) -> Void)?
    private final class Viewport: NSClipView {
        override func constrainBoundsRect(_ proposedBounds: NSRect) -> NSRect {
            var rect = super.constrainBoundsRect(proposedBounds)
            guard let size = documentView?.frame.size else { return rect }
            if rect.width > size.width { rect.origin.x = (size.width - rect.width) / 2 }
            if rect.height > size.height { rect.origin.y = (size.height - rect.height) / 2 }
            return rect
        }
    }
    private let canvas: MarkupCanvas
    private let style: Appearance
    private let scroll = NSScrollView()
    private let tools = NSPopUpButton(frame: .zero, pullsDown: false)
    private let width = NSPopUpButton(frame: .zero, pullsDown: false)
    private let color = NSPopUpButton(frame: .zero, pullsDown: false)
    private let actions = NSPopUpButton(frame: .zero, pullsDown: true)
    private let note = NSTextField(labelWithString: "")
    private let undoButton = StudioButton(frame: .zero)
    private let redoButton = StudioButton(frame: .zero)
    private var output: CGImage?
    private let inks = MarkupInk.allCases

    init(_ image: CGImage, style: Appearance, board: Bool = false) {
        canvas = MarkupCanvas(image, style)
        self.style = style
        let screen = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1000, height: 680)
        let area = board ? screen : screen.insetBy(dx: max(20, (screen.width - 1080) / 2),
                                                   dy: max(28, (screen.height - 720) / 2))
        let mask: NSWindow.StyleMask = board ? [.borderless] : [.titled, .closable, .resizable]
        let panel = EditorPanel(contentRect: area, styleMask: mask, backing: .buffered, defer: false)
        super.init(window: panel)
        panel.delegate = self
        panel.title = (board ? LeftyCommand.whiteboard : .annotate).name(style)
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
        panel.level = .floating
        panel.minSize = NSSize(width: 690, height: 330)
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.backgroundColor = style.paper
        let root = StudioPaper(frame: CGRect(origin: .zero, size: area.size))
        panel.contentView = root
        let top = NSStackView(), foot = NSStackView()
        for stack in [top, foot] {
            stack.orientation = .horizontal
            stack.spacing = 6
        }
        for view in [top, foot, scroll] as [NSView] {
            view.translatesAutoresizingMaskIntoConstraints = false
            root.addSubview(view)
        }
        NSLayoutConstraint.activate([
            top.leadingAnchor.constraint(equalTo: root.leadingAnchor, constant: 12),
            top.topAnchor.constraint(equalTo: root.topAnchor, constant: 9),
            top.heightAnchor.constraint(equalToConstant: 30),
            foot.leadingAnchor.constraint(equalTo: root.leadingAnchor, constant: 12),
            foot.trailingAnchor.constraint(equalTo: root.trailingAnchor, constant: -12),
            foot.bottomAnchor.constraint(equalTo: root.bottomAnchor, constant: -9),
            foot.heightAnchor.constraint(equalToConstant: 30),
            scroll.topAnchor.constraint(equalTo: top.bottomAnchor, constant: 9),
            scroll.bottomAnchor.constraint(equalTo: foot.topAnchor, constant: -9),
            scroll.leadingAnchor.constraint(equalTo: root.leadingAnchor),
            scroll.trailingAnchor.constraint(equalTo: root.trailingAnchor)
        ])
        scroll.contentView = Viewport(frame: .zero)
        scroll.backgroundColor = style.layer
        scroll.hasHorizontalScroller = true
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.documentView = canvas
        scroll.allowsMagnification = true
        scroll.minMagnification = 0.01
        scroll.maxMagnification = 8
        let l = style.l
        func button(_ title: String, _ symbol: String, _ action: Selector, _ supplied: StudioButton? = nil) -> StudioButton {
            let control = supplied ?? StudioButton(frame: .zero)
            control.setSymbol(symbol, label: title)
            control.style = style
            control.isBordered = false
            control.widthAnchor.constraint(equalToConstant: 36).isActive = true
            control.heightAnchor.constraint(equalToConstant: 28).isActive = true
            control.target = self
            control.action = action
            return control
        }
        tools.addItems(withTitles: MarkupCanvas.Tool.allCases.map { $0.name(style) })
        tools.selectItem(at: board ? MarkupCanvas.Tool.pen.rawValue : 0)
        for ink in inks {
            color.addItem(withTitle: ink.title(style))
            color.item(at: ink.rawValue)?.image = MarkupInk.swatch(ink.color)
        }
        color.selectItem(at: MarkupInk.red.rawValue)
        width.addItems(withTitles: ["2 px", "4 px", "8 px", "12 px"])
        width.selectItem(at: 1)
        tools.setAccessibilityLabel(l("工具", "Tool"))
        color.setAccessibilityLabel(l("颜色", "Color"))
        width.setAccessibilityLabel(l("线宽", "Stroke width"))
        for menu in [tools, color, width] {
            menu.target = self
            menu.action = #selector(configureTool)
            top.addArrangedSubview(menu)
        }
        top.addArrangedSubview(button(l("撤销", "Undo"), "arrow.uturn.backward", #selector(undoEdit), undoButton))
        top.addArrangedSubview(button(l("重做", "Redo"), "arrow.uturn.forward", #selector(redoEdit), redoButton))
        undoButton.toolTip = undoButton.title + "  ⌘Z"
        redoButton.toolTip = redoButton.title + "  ⇧⌘Z"
        top.addArrangedSubview(button(l("缩小", "Zoom out"), "minus.magnifyingglass", #selector(zoomOut)))
        top.addArrangedSubview(button(l("适应", "Fit"), "arrow.down.right.and.arrow.up.left", #selector(fit)))
        top.addArrangedSubview(button(l("放大", "Zoom in"), "plus.magnifyingglass", #selector(zoomIn)))
        note.textColor = style.secondary
        note.lineBreakMode = .byTruncatingTail
        note.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        note.setContentHuggingPriority(.defaultLow, for: .horizontal)
        foot.addArrangedSubview(note)
        actions.addItems(withTitles: [l("拼接", "Stitch"), l("剪贴板图片接在下方", "Paste image below"),
                                      l("剪贴板图片接在右侧", "Paste image to right")])
        for index in 1...2 {
            let item = actions.item(at: index)
            item?.target = self
            item?.tag = index
            item?.action = #selector(join(_:))
        }
        foot.addArrangedSubview(actions)
        foot.addArrangedSubview(button(l("复制", "Copy"), "doc.on.doc", #selector(copyImage)))
        foot.addArrangedSubview(button(l("存储…", "Save…"), "square.and.arrow.down", #selector(saveImage)))
        foot.addArrangedSubview(button(l("取消  Esc", "Cancel  Esc"), "xmark", #selector(cancelEdit)))
        let apply = button(l("应用并识别  ↩", "Apply & OCR  ↩"), "text.viewfinder", #selector(apply))
        apply.primary = true
        apply.keyEquivalent = "\r"
        foot.addArrangedSubview(apply)
        canvas.onChange = { [weak self] message in self?.refresh(message) }
        canvas.onPick = { [weak self] ink, hex in
            guard let self else { return }
            if self.color.numberOfItems > self.inks.count { self.color.removeItem(at: self.inks.count) }
            self.color.addItem(withTitle: hex)
            self.color.item(at: self.inks.count)?.image = MarkupInk.swatch(ink)
            self.color.selectItem(at: self.inks.count)
            self.canvas.color = ink
            self.refresh(hex)
        }
        panel.keys = { [weak self] back in self?.canvas.step(back: back) }
        root.layoutSubtreeIfNeeded()
        configureTool()
        fit()
    }
    required init?(coder: NSCoder) { fatalError() }

    private final class EditorPanel: NSWindow {
        var keys: ((Bool) -> Void)?
        override var canBecomeKey: Bool { true }
        override func cancelOperation(_ sender: Any?) { close() }
        override func performKeyEquivalent(with event: NSEvent) -> Bool {
            if event.keyCode == 53 { close(); return true }
            let modifiers = event.modifierFlags.intersection([.shift, .command, .control, .option])
            if event.charactersIgnoringModifiers?.lowercased() == "z", modifiers == .command || modifiers == [.shift, .command] {
                keys?(modifiers == .command)
                return true
            }
            return super.performKeyEquivalent(with: event)
        }
    }

    func present(beside home: NSWindow, completion: @escaping (CGImage?) -> Void) {
        guard let window else { completion(nil); return }
        self.completion = completion
        Self.openEditors[ObjectIdentifier(self)] = self
        window.placeBeside(home)
        window.makeKeyAndOrderFront(nil)
        window.makeFirstResponder(canvas)
    }
    func windowWillClose(_ notification: Notification) {
        let callback = completion
        completion = nil
        Self.openEditors[ObjectIdentifier(self)] = nil
        callback?(output)
    }
    @objc private func cancelEdit() { window?.close() }
    @objc private func undoEdit() { canvas.step(back: true) }
    @objc private func redoEdit() { canvas.step(back: false) }
    @objc private func zoomIn() { scroll.magnification = min(8, scroll.magnification * 1.35) }
    @objc private func zoomOut() { scroll.magnification = max(0.01, scroll.magnification / 1.35) }
    @objc private func fit() {
        let ratio = min(scroll.contentSize.width / canvas.bounds.width, scroll.contentSize.height / canvas.bounds.height)
        scroll.magnification = max(0.01, min(1, ratio))
        canvas.scroll(NSPoint(x: 0, y: max(0, canvas.bounds.height - canvas.visibleRect.height)))
    }
    @objc private func configureTool() {
        let next = MarkupCanvas.Tool(rawValue: tools.indexOfSelectedItem) ?? .arrow
        if next == .highlight && canvas.tool != .highlight { color.selectItem(at: MarkupInk.yellow.rawValue) }
        canvas.tool = next
        canvas.thickness = [2, 4, 8, 12][width.indexOfSelectedItem]
        if inks.indices.contains(color.indexOfSelectedItem) { canvas.color = inks[color.indexOfSelectedItem].color }
        refresh(nil)
    }
    private func refresh(_ message: String?) {
        undoButton.isEnabled = canvas.canUndo
        redoButton.isEnabled = canvas.canRedo
        let hint: String
        switch canvas.tool {
        case .mosaic, .blur: hint = style.l("敏感信息请用实心遮挡。", "Use Redact for sensitive content.")
        default: hint = ""
        }
        note.stringValue = message ?? hint
        note.toolTip = note.stringValue
    }
    private func render() -> CGImage? {
        guard let image = canvas.flattened() else {
            refresh(style.l("图像太大，请缩小。", "Image too large. Try a smaller area."))
            return nil
        }
        return image
    }
    @objc private func apply() {
        guard let image = render() else { return }
        output = image
        window?.close()
    }
    @objc private func join(_ sender: NSMenuItem) {
        guard let source = render(), let other = CapturePixels.pasteImage(),
              let merged = CapturePixels.stitch(source, other, horizontal: sender.tag == 2) else {
            refresh(style.l("请复制较小的 PNG 或 TIFF 图片。", "Copy a smaller PNG or TIFF image first."))
            return
        }
        output = merged
        window?.close()
    }
    @objc private func copyImage() {
        guard let image = render() else { return }
        let board = NSPasteboard.general
        board.clearContents()
        refresh(board.writeObjects([NSImage(cgImage: image, size: .zero)])
            ? nil : style.l("无法复制。", "Copy failed."))
    }
    @objc private func saveImage() {
        guard let image = render() else { return }
        do { try Self.savePNG(image); refresh(nil) }
        catch { refresh(style.l("存储失败。", "Save failed.")) }
    }

    static func savePNG(_ image: CGImage) throws {
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.png]
        panel.nameFieldStringValue = "Lefty.png"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        let rep = NSBitmapImageRep(cgImage: image)
        guard let data = rep.representation(using: .png, properties: [:]) else { throw CocoaError(.fileWriteUnknown) }
        try data.write(to: url, options: .atomic)
    }

    static func checkStroke() -> Bool {
        var pen = MarkupCanvas.Mark(tool: .pen, color: .red, thickness: 4, points: [.zero])
        var box = MarkupCanvas.Mark(tool: .box, color: .blue, thickness: 4, points: [.zero])
        for i in 1...16_384 {
            let point = CGPoint(x: i, y: i)
            pen.extend(to: point)
            box.extend(to: point)
        }
        return pen.points.count == 16_384 && pen.points.first == .zero &&
            pen.points.last == CGPoint(x: 16_383, y: 16_383) &&
            box.points == [.zero, CGPoint(x: 16_384, y: 16_384)]
    }

    static func checkEdits(_ source: CGImage) -> Bool {
        let canvas = MarkupCanvas(source, .standard)
        canvas.append(.init(tool: .pen, color: canvas.color, thickness: 4,
                            points: [CGPoint(x: 1,y: 10), CGPoint(x: 25,y: 10)]))
        canvas.append(.init(tool: .pen, color: MarkupInk.blue.color, thickness: 4,
                            points: [CGPoint(x: 1,y: 20), CGPoint(x: 25,y: 20)]))
        guard canvas.sample(at: CGPoint(x: 10,y: 10))?.1 == "#EE4240",
              let colored = canvas.flattened(),
              CapturePixels.color(colored, point: CGPoint(x: 10,y: 20))?.1 == "#1E90FF" else { return false }
        canvas.step(back: true)
        guard canvas.sample(at: CGPoint(x: 10,y: 20))?.1 != "#1E90FF" else { return false }
        canvas.step(back: false)
        guard canvas.sample(at: CGPoint(x: 10,y: 20))?.1 == "#1E90FF" else { return false }
        canvas.append(.init(tool: .cover, color: .red, thickness: 4, points: [.zero, CGPoint(x: 30, y: 30)]))
        canvas.append(.init(tool: .mosaic, color: .red, thickness: 4, points: [.zero, CGPoint(x: 28, y: 28)]))
        canvas.append(.init(tool: .crop, color: .red, thickness: 4, points: [.zero, CGPoint(x: 40, y: 40)]))
        guard canvas.sample(at: CGPoint(x: 10, y: 10))?.1 == "#000000",
              let image = canvas.flattened(), image.width == 40, image.height == 40,
              CapturePixels.color(image, point: CGPoint(x: 10, y: 10))?.1 == "#000000" else { return false }
        canvas.step(back: true)
        guard canvas.canRedo, canvas.flattened()?.width == source.width else { return false }
        canvas.step(back: false)
        return canvas.flattened()?.width == 40 && !canvas.canRedo
    }
}
