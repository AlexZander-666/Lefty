import AppKit

// NSMenu dismisses after the first click. The transient popover keeps a group
// selected, with a scrollable document and cross-window drag coordinates.
final class WorkspaceMenuList: NSView {
    override var isFlipped: Bool { true }
    private weak var desk: Desk?
    private let order: [LeftyCommand]
    private let overflow: Bool
    private var selection = ToolSelection()
    private var buttons: [CommandDragRow] = []
    private var lastSwept: LeftyCommand?
    var close: (() -> Void)?

    init(desk: Desk, order: [LeftyCommand], width: CGFloat, overflow: Bool = false) {
        self.desk = desk
        self.order = order
        self.overflow = overflow
        super.init(frame: NSRect(x: 0, y: 0, width: width, height: CGFloat(max(1, order.count)) * 34))
        if order.isEmpty {
            let empty = NSTextField(labelWithString: desk.style.l("可将图标拖到「…」", "Drag icons onto …"))
            empty.frame = bounds.insetBy(dx: 8, dy: 6)
            empty.textColor = desk.style.secondary
            addSubview(empty)
        }
        for (index, command) in order.enumerated() {
            let row = CommandDragRow(frame: NSRect(x: 2, y: CGFloat(index) * 34 + 1, width: width - 4, height: 32))
            let label = desk.shortcuts.displayName(command, desk.style, inMore: !overflow)
            row.menu = desk.commandMenu(command)
            let hint = desk.shortcuts.hint(command, all: true, registered: desk.registeredKeys)
            row.tag = index
            row.title = label + hint
            row.toolTip = row.title
            row.image = NSImage(systemSymbolName: command.symbol, accessibilityDescription: label)
            row.contentTintColor = desk.style.ink
            row.isBordered = false
            row.imagePosition = .imageLeading
            row.alignment = .left
            row.cell?.lineBreakMode = .byTruncatingTail
            row.setAccessibilityLabel(label)
            row.setAccessibilityHelp(command.description(desk.style) + hint)
            row.selectionColor = desk.style.ink
            row.target = self
            row.action = #selector(invoke(_:))
            row.clickTool = { [weak self] flags in self?.choose(command, flags: flags) }
            row.dragTool = { [weak self] event, final, sweep in self?.drag(command, event, final, sweep) }
            buttons.append(row)
            addSubview(row)
        }
    }
    required init?(coder: NSCoder) { fatalError() }
    @objc private func invoke(_ button: NSButton) { choose(order[button.tag], flags: []) }
    private func highlight(insertion: Int? = nil) {
        for button in buttons {
            button.selectedTool = selection.items.contains(order[button.tag])
            button.showInsertion = button.tag == insertion
        }
    }
    private func choose(_ command: LeftyCommand, flags: NSEvent.ModifierFlags) {
        if selection.select(command, in: order, flags: flags) { highlight(); return }
        guard let desk, (overflow ? desk.shortcuts.toolbar : desk.menuRows).contains(command) else { return }
        close?()
        desk.runShortcut(command)
    }
    private func drag(_ command: LeftyCommand, _ event: NSEvent, _ final: Bool, _ sweep: Bool) {
        guard !overflow, let desk, let window, !order.isEmpty else { return }
        let point = convert(event.locationInWindow, from: nil)
        let screen = window.convertPoint(toScreen: event.locationInWindow)
        let group = selection.group(command, in: order)
        defer { if final { lastSwept = nil; highlight() } }
        if !bounds.contains(point) || !visibleRect.contains(point) {
            if point.x >= 0 && point.x < bounds.width && !final { _ = autoscroll(with: event) }
            if !sweep && desk.panel.frame.contains(screen) {
                if final { close?() }
                desk.dragFromMenu(group, screen: screen, final: final)
            } else { desk.clearDropTargets() }
            return
        }
        desk.clearDropTargets()
        if sweep {
            let tool = order[min(order.count - 1, max(0, Int(point.y / 34)))]
            selection.sweep(from: lastSwept ?? command, through: tool, in: order)
            lastSwept = tool
            highlight()
            return
        }
        let slot = min(order.count, max(0, Int((point.y / 34).rounded())))
        if !final { highlight(insertion: slot); return }
        let target = order.dropFirst(slot).first { !group.contains($0) }
        close?()
        desk.sortMenu(group, before: target)
    }
    override func viewWillMove(toWindow newWindow: NSWindow?) {
        if newWindow == nil { desk?.clearDropTargets() }
        super.viewWillMove(toWindow: newWindow)
    }
}
