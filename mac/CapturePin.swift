import AppKit

// Each panel retains just the original in-memory image. Zoom changes its
// presentation, never the bitmap used by Copy Image in the results panel.
final class CapturePin: NSPanel {
    private final class Surface: NSImageView {
        private var press: NSEvent?
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
        override func mouseDown(with event: NSEvent) {
            window?.makeKey()
            press = nil
            if event.clickCount == 2 && event.modifierFlags.intersection([.command, .shift, .control, .option]).isEmpty {
                (window as? CapturePin)?.toggleThumbnail()
            } else { press = event }
        }
        override func mouseDragged(with event: NSEvent) {
            guard let press else { return }
            let start = press.locationInWindow, pointer = event.locationInWindow
            guard hypot(pointer.x - start.x, pointer.y - start.y) >= 3 else { return }
            self.press = nil
            window?.performDrag(with: press)
        }
        override func mouseUp(with event: NSEvent) { press = nil }
        override func resetCursorRects() { addCursorRect(bounds, cursor: .openHand) }
    }

    override var canBecomeKey: Bool { true }
    private let surface = Surface()
    private let smaller = NSButton()
    private let larger = NSButton()
    private let scaleButton = NSButton()
    private let dismiss = NSButton()
    private var factor: CGFloat = 1
    private var expandedFactor: CGFloat?
    private let barHeight: CGFloat = 32
    var onClose: ((CapturePin) -> Void)?

    convenience init(image: NSImage, style: Appearance, screen: NSScreen?) {
        self.init(contentRect: NSRect(x: 0, y: 0, width: 180, height: 100),
                  styleMask: [.borderless], backing: .buffered, defer: false)
        title = style.l("置顶原图", "Pinned Image")
        appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        backgroundColor = style.paper
        isReleasedWhenClosed = false
        isRestorable = false
        isMovableByWindowBackground = true
        hasShadow = true
        hidesOnDeactivate = false
        level = .floating
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        surface.image = image
        surface.imageScaling = .scaleProportionallyUpOrDown
        surface.toolTip = style.l("拖动移动，滚动缩放，双击缩略或恢复。⌘C 复制，⇧⌘C 复制并关闭，Esc 关闭。",
            "Drag to move, scroll to zoom, double-click to shrink or restore. ⌘C copies, ⇧⌘C copies and closes. Esc closes.")
        contentView?.addSubview(surface)
        func configure(_ button: NSButton, _ symbol: String, _ label: String, _ action: Selector) {
            button.title = ""
            if !symbol.isEmpty { button.image = NSImage(systemSymbolName: symbol, accessibilityDescription: label) }
            button.toolTip = label
            button.setAccessibilityLabel(label)
            button.isBordered = false
            button.contentTintColor = style.ink
            button.target = self
            button.action = action
            contentView?.addSubview(button)
        }
        configure(smaller, "minus", style.l("缩小", "Zoom out"), #selector(shrinkImage))
        configure(larger, "plus", style.l("放大", "Zoom in"), #selector(enlargeImage))
        configure(scaleButton, "", style.l("恢复原始比例", "Reset zoom"), #selector(resetImage))
        configure(dismiss, "xmark", style.l("关闭贴图  Esc", "Close image  Esc"), #selector(closeImage))
        let area = (screen ?? NSScreen.main)?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)
        resizeImage(1, within: area, around: NSPoint(x: area.midX, y: area.midY))
    }

    private func resizeImage(_ requested: CGFloat, within area: NSRect, around center: NSPoint) {
        guard let size = surface.image?.size, size.width > 0, size.height > 0 else { return }
        let maximum = min(8, area.width / size.width, (area.height - barHeight) / size.height)
        let minimum = min(maximum, 0.5, 32 / max(size.width, size.height))
        factor = min(maximum, max(minimum, requested))
        let width = max(180, ceil(size.width * factor))
        let height = ceil(size.height * factor)
        let x = max(area.minX, min(center.x - width / 2, area.maxX - width))
        let y = max(area.minY, min(center.y - (height + barHeight) / 2, area.maxY - height - barHeight))
        setFrame(NSRect(x: x, y: y, width: width, height: height + barHeight), display: false)
        surface.frame = NSRect(x: 0, y: 0, width: width, height: height)
        smaller.frame = NSRect(x: 4, y: height, width: 30, height: barHeight)
        scaleButton.frame = NSRect(x: 34, y: height, width: 62, height: barHeight)
        larger.frame = NSRect(x: 96, y: height, width: 30, height: barHeight)
        dismiss.frame = NSRect(x: width - 34, y: height, width: 30, height: barHeight)
        smaller.isEnabled = factor > minimum
        larger.isEnabled = factor < maximum
        scaleButton.title = "\(Int((factor * 100).rounded()))%"
        displayIfNeeded()
    }

    private func resizeImage(_ requested: CGFloat, thumbnail: Bool = false) {
        if !thumbnail { expandedFactor = nil }
        let area = (screen ?? NSScreen.main)?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)
        resizeImage(requested, within: area, around: NSPoint(x: frame.midX, y: frame.midY))
    }

    private func toggleThumbnail() {
        guard let size = surface.image?.size else { return }
        if let expandedFactor { resizeImage(expandedFactor) }
        else {
            expandedFactor = factor
            resizeImage(min(factor * 0.5, 160 / max(size.width, size.height)), thumbnail: true)
        }
    }

    private func copyAndClose(_ write: (NSImage) -> Bool) {
        if let image = surface.image, write(image) { close() }
    }

    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        let flags = event.modifierFlags.intersection([.command, .shift, .control, .option])
        if isKeyWindow, event.type == .keyDown,
           flags == .command || flags == [.command, .shift],
           event.charactersIgnoringModifiers?.lowercased() == "c" {
            if !event.isARepeat, let image = surface.image {
                func write(_ image: NSImage) -> Bool {
                    let board = NSPasteboard.general
                    board.clearContents()
                    let success = board.writeObjects([image])
                    if !success { NSSound.beep() }
                    return success
                }
                if flags.contains(.shift) { copyAndClose(write) }
                else { _ = write(image) }
            }
            return true
        }
        return super.performKeyEquivalent(with: event)
    }

    @objc private func shrinkImage() { resizeImage(factor / 1.2) }
    @objc private func enlargeImage() { resizeImage(factor * 1.2) }
    @objc private func resetImage() { resizeImage(1) }
    @objc private func closeImage() { close() }
    override func cancelOperation(_ sender: Any?) { close() }
    override func sendEvent(_ event: NSEvent) {
        if event.type == .keyDown, event.keyCode == 53 { close(); return }
        if event.type == .scrollWheel, event.scrollingDeltaY != 0 {
            let delta = event.scrollingDeltaY * (event.hasPreciseScrollingDeltas ? 0.005 : 0.10)
            resizeImage(factor * (1 + max(-0.25, min(0.25, delta))))
            return
        }
        super.sendEvent(event)
    }

    override func close() {
        surface.image = nil
        super.close()
        onClose?(self)
        onClose = nil
    }

    // Exercise an offscreen panel with a synthetic image and no system pasteboard.
    static func checkActions(_ image: NSImage) -> Bool {
        let pin = CapturePin(image: image, style: .standard, screen: nil)
        let original = pin.factor
        pin.toggleThumbnail()
        let shrank = pin.factor < original
        pin.toggleThumbnail()
        var closed = 0
        pin.onClose = { _ in closed += 1 }
        pin.copyAndClose { _ in false }
        let preserved = closed == 0 && pin.factor == original && pin.surface.image != nil
        pin.copyAndClose { $0.size == image.size }
        return shrank && preserved && closed == 1 && pin.surface.image == nil
    }
}
