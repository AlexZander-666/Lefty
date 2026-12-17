import AppKit

struct ToolSelection {
    private(set) var items = Set<LeftyCommand>()
    private var anchor: LeftyCommand?
    mutating func clear() { items.removeAll(); anchor = nil }

    // Same behavior for the workspace, More, and the filtered settings list.
    @discardableResult
    mutating func select(_ tool: LeftyCommand, in order: [LeftyCommand], flags: NSEvent.ModifierFlags) -> Bool {
        guard let end = order.firstIndex(of: tool) else { return false }
        let additive = !flags.intersection([.command, .control]).isEmpty
        if flags.contains(.shift) {
            let start = anchor.flatMap { order.firstIndex(of: $0) } ?? end
            anchor = order[start]
            if !additive { items.removeAll() }
            items.formUnion(order[min(start, end)...max(start, end)])
        } else if additive {
            if items.remove(tool) == nil { items.insert(tool); anchor = tool }
            else if anchor == tool { anchor = order.last(where: items.contains) }
        } else {
            guard !items.isEmpty else { return false }
            clear()
        }
        return true
    }
    mutating func sweep(from first: LeftyCommand, through last: LeftyCommand, in order: [LeftyCommand]) {
        if !items.contains(first) { items.insert(first); anchor = first }
        guard let a = order.firstIndex(of: first), let b = order.firstIndex(of: last) else { return }
        items.formUnion(order[min(a,b)...max(a,b)])
    }
    func group(_ tool: LeftyCommand, in order: [LeftyCommand]) -> [LeftyCommand] {
        items.contains(tool) ? order.filter(items.contains) : [tool]
    }
}

// AppKit keeps delivering mouse-up to the pressed view, even across windows.
// Suppress the command completely once the pointer crosses the drag threshold.
final class CommandDragRow: NSButton {
    var clickTool: ((NSEvent.ModifierFlags) -> Void)?
    var dragTool: ((NSEvent, Bool, Bool) -> Void)?
    private var start: NSEvent?
    private var dragging = false
    private var sweep = false
    var selectedTool = false { didSet { needsDisplay = true } }
    var selectionColor = NSColor.labelColor
    var showInsertion = false { didSet { needsDisplay = true } }
    override func draw(_ rect: NSRect) {
        super.draw(rect)
        if selectedTool {
            selectionColor.setStroke()
            let path = NSBezierPath(roundedRect: bounds.insetBy(dx: 1, dy: 1), xRadius: 7, yRadius: 7)
            path.lineWidth = 1.6
            path.stroke()
        }
        if showInsertion {
            selectionColor.setFill()
            NSRect(x: 3, y: isFlipped ? 0 : bounds.height - 2, width: bounds.width - 6, height: 2).fill()
        }
    }
    override func mouseDown(with event: NSEvent) {
        guard isEnabled else { return }
        start = event
        dragging = false
        sweep = false
    }
    override func rightMouseDown(with event: NSEvent) {
        if event.modifierFlags.contains(.control) { clickTool?(event.modifierFlags) }
        else if let menu { NSMenu.popUpContextMenu(menu, with: event, for: self) }
        else { super.rightMouseDown(with: event) }
    }
    override func mouseDragged(with event: NSEvent) {
        guard let start else { return }
        if !dragging {
            let a = start.locationInWindow, b = event.locationInWindow
            guard hypot(b.x - a.x, b.y - a.y) >= 4 else { return }
            dragging = true
            sweep = !selectedTool && event.timestamp - start.timestamp >= 0.40
        }
        dragTool?(event, false, sweep)
    }
    override func mouseUp(with event: NSEvent) {
        guard let start else { return }
        self.start = nil
        if dragging { dragTool?(event, true, sweep) }
        else if bounds.contains(convert(event.locationInWindow, from: nil)) { clickTool?(start.modifierFlags) }
    }
}
