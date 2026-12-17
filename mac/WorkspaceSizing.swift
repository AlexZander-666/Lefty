import AppKit

// Dimensions here describe usable content. The saved outline may require a
// larger exterior frame to fit the same text, buttons and resize handle.
struct WorkspaceSizing {
    struct Toolbar {
        let columns: Int
        let count: Int
        let overflow: Bool
        let height: CGFloat
    }

    let count: Int
    let expanded: Bool

    var hasToolbar: Bool { count > 0 }
    private var reservedWidth: CGFloat { 28 }
    var minimumHeight: CGFloat { (expanded ? 426 : 167) + (hasToolbar ? 43 : 0) }
    var editorInset: CGFloat { hasToolbar ? 0 : 12 }

    static func headerCapacity(start: CGFloat, end: CGFloat) -> Int {
        max(1, Int(max(0, end - start) / 34))
    }

    private func columns(width: CGFloat) -> Int {
        max(1, Int((width - 34 - reservedWidth) / 37))
    }
    private func rowCount(columns: Int) -> Int {
        hasToolbar ? max(1, min(3, (count + columns - 1) / columns)) : 0
    }
    private func toolbarHeight(rows: Int) -> CGFloat {
        rows == 0 ? 0 : 43 + CGFloat(rows - 1) * 37
    }
    func toolbar(in content: CGSize) -> Toolbar {
        let columns = columns(width: content.width)
        let extra = max(0, Int((content.height - minimumHeight) / 37))
        let rows = min(1 + extra, rowCount(columns: columns))
        let capacity = rows * columns
        let overflow = count > capacity
        return Toolbar(columns: columns, count: overflow ? max(0, capacity - 1) : count,
                       overflow: overflow, height: toolbarHeight(rows: rows))
    }

    func requestedSize(screen: CGSize, manual: CGSize?, textHeight: CGFloat) -> CGSize {
        if let manual {
            return CGSize(width: min(screen.width, max(352, manual.width)),
                          height: min(screen.height, max(minimumHeight, manual.height)))
        }
        let widthLimit = min(screen.width, max(492, min(760, floor(screen.width * 0.78))))
        let width = min(widthLimit, max(492, 34 + reservedWidth + CGFloat(count) * 37))
        let rows = rowCount(columns: columns(width: width))
        let base: CGFloat = (expanded ? 457 : 185) + toolbarHeight(rows: rows)
        let heightLimit = min(screen.height, max(base, min(820, floor(screen.height * 0.78))))
        let spare = max(0, textHeight - (expanded ? 132 : 119))
        return CGSize(width: width, height: min(heightLimit, base + ceil(spare / 24) * 24))
    }
}

struct ResizeOrigin {
    let window: CGSize
    let content: CGRect

    func resized(dx: CGFloat, dy: CGFloat) -> CGSize {
        if content.size == window {
            return CGSize(width: content.width + dx, height: content.height - dy)
        }
        // For a shaped window project the drag onto the diagonal from its
        // top-left corner to the grip. Both axes contribute to a single scale.
        let x = content.maxX, y = window.height - content.minY
        let scale = max(0, 1 + (x * dx - y * dy) / max(1, x * x + y * y))
        return CGSize(width: content.width * scale, height: content.height * scale)
    }
}

final class WorkspaceResizeHandle: NSButton {
    weak var desk: Desk?
    private var start: (point: CGPoint, corner: CGPoint, origin: ResizeOrigin)?
    private var moved = false

    override var acceptsFirstResponder: Bool { false }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .openHand) }

    func configure(_ style: Appearance, owner: Desk) {
        desk = owner
        title = ""
        isBordered = false
        let name = style.l("调整大小", "Resize")
        image = NSImage(systemSymbolName: "arrow.up.left.and.arrow.down.right", accessibilityDescription: name)
            ?? NSImage(systemSymbolName: "arrow.down.right", accessibilityDescription: name)
        imagePosition = .imageOnly
        contentTintColor = style.secondary
        toolTip = name
        setAccessibilityLabel(name)
        setAccessibilityHelp(style.l("拖动调整窗口大小，双击恢复自动调整", "Drag to resize. Double-click for automatic sizing."))
        target = owner
        action = #selector(Desk.resetWorkspaceSize)
    }

    override func mouseDown(with event: NSEvent) {
        start = nil
        moved = false
        guard let desk, let window, let bounds = window.contentView?.bounds else { return }
        if event.clickCount >= 2 {
            desk.resetWorkspaceSize()
            return
        }
        let frame = window.frame
        let origin = ResizeOrigin(window: bounds.size, content: desk.style.content(in: bounds))
        start = (window.convertPoint(toScreen: event.locationInWindow),
                 CGPoint(x: frame.minX, y: frame.maxY), origin)
    }

    override func mouseDragged(with event: NSEvent) {
        guard let start, let window else { return }
        let current = window.convertPoint(toScreen: event.locationInWindow)
        let dx = current.x - start.point.x, dy = current.y - start.point.y
        guard moved || hypot(dx, dy) >= 2 else { return }
        moved = true
        desk?.setWorkspaceSize(start.origin.resized(dx: dx, dy: dy), corner: start.corner)
    }

    override func mouseUp(with event: NSEvent) {
        if moved { mouseDragged(with: event) }
        start = nil
        moved = false
    }
}
