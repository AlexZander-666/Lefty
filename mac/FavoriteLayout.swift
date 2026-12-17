import AppKit

// Insert control points on long straight edges without dropping original
// corners. A local falloff keeps the opposite side fixed while pulling a handle.
struct OutlineHandles {
    let points: [CGPoint]
    let indices: [Int]
    let reach: CGFloat

    init?(shape: DraftShape, rect: CGRect) {
        guard case let .custom(vertices, _) = shape, !vertices.isEmpty else { return nil }
        var samples: [CGPoint] = []
        var stops: [Int] = []
        var length: CGFloat = 30
        for i in vertices.indices {
            let a = vertices[i], b = vertices[(i + 1) % vertices.count]
            let dx = (b.x - a.x) * rect.width, dy = (b.y - a.y) * rect.height
            let span = hypot(dx, dy)
            let steps = min(32, max(1, Int(ceil(span / 10))))
            for step in 0..<steps {
                let t = CGFloat(step) / CGFloat(steps)
                if length >= 29 { stops.append(samples.count); length = 0 }
                samples.append(CGPoint(x: rect.minX + a.x * rect.width + t * dx,
                                       y: rect.minY + a.y * rect.height + t * dy))
                length += span / CGFloat(steps)
            }
        }
        guard samples.count <= 8192 else { return nil }
        points = samples
        indices = stops
        reach = min(96, max(42, min(rect.width, rect.height) * 0.37))
    }

    func handle(at point: CGPoint) -> Int? {
        indices.first { hypot(points[$0].x - point.x, points[$0].y - point.y) <= 12 }
    }

    func pulling(_ index: Int, by delta: CGPoint, within bounds: CGRect) -> [CGPoint] {
        guard points.indices.contains(index) else { return points }
        let origin = points[index]
        return points.map { p in
            let x = p.x - origin.x, y = p.y - origin.y
            let gain = max(0, 1 - (x * x + y * y) / (reach * reach))
            return CGPoint(x: min(bounds.maxX, max(bounds.minX, p.x + gain * gain * delta.x)),
                           y: min(bounds.maxY, max(bounds.minY, p.y + gain * gain * delta.y)))
        }
    }
}

// All geometry uses the workspace's bottom-left coordinates. A small bitmap is
// used only to choose accessible icon centers. Painting and hit testing use
// the exact vector outline, safe areas and the same clipped Voronoi polygons.
@MainActor
struct FavoriteLayout {
    @MainActor struct Region {
        let cell: NSBezierPath
        let center: CGPoint
        let radius: CGFloat
        let layout: FavoriteLayout

        func contains(_ point: CGPoint) -> Bool {
            cell.contains(point) && layout.outline.contains(point) &&
                !layout.protected.contains { $0.contains(point) }
        }

        func clip() {
            layout.outline.addClip()
            cell.addClip()
            for reserved in layout.protected {
                let outside = NSBezierPath(rect: layout.canvas)
                outside.append(NSBezierPath(rect: reserved))
                outside.windingRule = .evenOdd
                outside.addClip()
            }
        }
    }
    private struct Site {
        let point: CGPoint
        let radius: CGFloat
    }
    let canvas: CGRect
    let outline: NSBezierPath
    let protected: [CGRect]
    private let sites: [Site]

    init?(shape: DraftShape, canvas: CGRect, protected: [CGRect]) {
        guard case let .custom(points, _) = shape, canvas.width >= 34, canvas.height >= 34 else { return nil }
        self.canvas = canvas
        self.protected = protected
        outline = shape.path(in: canvas)
        let step = max(3.5, max(canvas.width, canvas.height) / 256)
        let width = Int(ceil(canvas.width / step)), height = Int(ceil(canvas.height / step))
        guard width >= 3, height >= 3,
              let mask = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width,
                                   space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue),
              let bytes = mask.data?.assumingMemoryBound(to: UInt8.self) else { return nil }
        mask.setFillColor(gray: 1, alpha: 1)
        mask.fill(CGRect(x: 0, y: 0, width: 1, height: 1))
        let bottomFirst = bytes[0] == 255
        mask.setFillColor(gray: 0, alpha: 1)
        mask.fill(CGRect(x: 0, y: 0, width: width, height: height))
        mask.scaleBy(x: 1 / step, y: 1 / step)
        mask.translateBy(x: -canvas.minX, y: -canvas.minY)
        mask.addLines(between: points.map {
            CGPoint(x: canvas.minX + $0.x * canvas.width, y: canvas.minY + $0.y * canvas.height)
        })
        mask.closePath()
        mask.setLineJoin(.round)
        mask.setLineWidth(2)
        mask.setStrokeColor(gray: 0, alpha: 1)
        mask.setFillColor(gray: 1, alpha: 1)
        mask.drawPath(using: .eoFillStroke)
        mask.setFillColor(gray: 0, alpha: 1)
        for rect in protected { mask.fill(rect) }

        // Chebyshev distance underestimates the available radius at diagonal
        // edges. Never place an icon on a thin tail or on top of the editor.
        var depth = [Int](repeating: 0, count: width * height)
        for y in 1..<(height - 1) {
            for x in 1..<(width - 1) {
                let i = y * width + x
                if bytes[i] == 255 {
                    depth[i] = 1 + min(depth[i - 1], depth[i - width], depth[i - width - 1], depth[i - width + 1])
                }
            }
        }
        withExtendedLifetime(mask) {}
        var available: [Site] = []
        for y in (1..<(height - 1)).reversed() {
            for x in (1..<(width - 1)).reversed() {
                let i = y * width + x
                depth[i] = min(depth[i], 1 + min(depth[i + 1], depth[i + width], depth[i + width - 1], depth[i + width + 1]))
                let clearance = (CGFloat(depth[i]) - 0.5) * step
                guard clearance >= 16 else { continue }
                let point = CGPoint(x: canvas.minX + (CGFloat(x) + 0.5) * step,
                                    y: canvas.minY + (CGFloat(bottomFirst ? y : height - 1 - y) + 0.5) * step)
                available.append(Site(point: point, radius: clearance))
            }
        }
        guard !available.isEmpty else { return nil }
        sites = available
    }

    // Pinned centers take priority. The remaining commands use the broadest
    // available pockets, spread apart to keep individual targets reachable.
    func regions(count: Int, anchors: [Int: CGPoint]) -> [Region] {
        guard count > 0 else { return [] }
        var chosen: [Int: Site] = [:]
        var nearest = [CGFloat](repeating: 100_000, count: sites.count)
        let indices = Array(0..<count)
        for index in indices.filter({ anchors[$0] != nil }) + indices.filter({ anchors[$0] == nil }) {
            let target = anchors[index].map {
                CGPoint(x: canvas.minX + $0.x * canvas.width, y: canvas.minY + $0.y * canvas.height)
            }
            var best: Site?
            var high = -CGFloat.infinity
            for (i, site) in sites.enumerated() where nearest[i] >= 37 {
                let score: CGFloat
                if let target { score = -hypot(site.point.x - target.x, site.point.y - target.y) }
                else { score = min(site.radius, nearest[i] / 2) + min(480, nearest[i]) / 6 }
                if score > high { best = site; high = score }
            }
            guard let best else { break }
            chosen[index] = best
            for (i, site) in sites.enumerated() {
                nearest[i] = min(nearest[i], hypot(site.point.x - best.point.x, site.point.y - best.point.y))
            }
        }
        // If space runs out, preserve the first toolbar items and put the rest in More.
        if chosen.keys.contains(where: { $0 >= chosen.count }) {
            return regions(count: chosen.count, anchors: anchors)
        }
        var results: [Region] = []
        for i in 0..<chosen.count {
            guard let seed = chosen[i] else { return [] }
            let center = seed.point
            var radius = seed.radius
            var vertices = [CGPoint(x: canvas.minX, y: canvas.minY), CGPoint(x: canvas.maxX, y: canvas.minY),
                            CGPoint(x: canvas.maxX, y: canvas.maxY), CGPoint(x: canvas.minX, y: canvas.maxY)]
            for j in 0..<chosen.count where j != i {
                guard let other = chosen[j]?.point, var previous = vertices.last else { return [] }
                let dx = other.x - center.x, dy = other.y - center.y
                let distance = hypot(dx, dy)
                let limit = distance / 2 - 1.5
                radius = min(radius, limit)
                func offset(_ p: CGPoint) -> CGFloat {
                    ((p.x - center.x) * dx + (p.y - center.y) * dy) / distance - limit
                }
                var clipped: [CGPoint] = []
                for p in vertices {
                    let a = offset(previous), b = offset(p)
                    if (a <= 0) != (b <= 0) {
                        let t = a / (a - b)
                        clipped.append(CGPoint(x: previous.x + (p.x - previous.x) * t,
                                               y: previous.y + (p.y - previous.y) * t))
                    }
                    if b <= 0 { clipped.append(p) }
                    previous = p
                }
                vertices = clipped
            }
            guard let first = vertices.first else { return [] }
            let path = NSBezierPath()
            path.move(to: first)
            for vertex in vertices.dropFirst() { path.line(to: vertex) }
            path.close()
            let region = Region(cell: path, center: center, radius: radius, layout: self)
            guard region.contains(center) else { return [] }
            results.append(region)
        }
        return results
    }

}

// A short damped response, local to the active control. No persistent animator.
@MainActor
final class SpringFeedback {
    private var task: Task<Void, Never>?
    func play(_ draw: @escaping (CGFloat) -> Void) {
        task?.cancel()
        if NSWorkspace.shared.accessibilityDisplayShouldReduceMotion { draw(0); return }
        task = Task {
            for step in 0...24 {
                if Task.isCancelled { return }
                let t = CGFloat(step) / 24
                draw(step == 24 ? 0 : exp(-5 * t) * cos(12 * t))
                try? await Task.sleep(nanoseconds: 16_000_000)
            }
        }
    }
}

final class FavoriteButton: NSButton {
    var region: FavoriteLayout.Region? { didSet { needsDisplay = true } }
    private var style = Appearance.standard
    var moveTool: ((CGPoint?, Bool) -> Void)?
    private weak var desk: Desk?
    private var command: LeftyCommand?
    private var hold: DispatchWorkItem?
    private var began: TimeInterval?
    private var origin = CGPoint.zero
    private var modifiers: NSEvent.ModifierFlags = []
    private var sweeping = false
    var selectedTool = false { didSet { needsDisplay = true } }
    private static let delay = 0.45
    var trackingIcon: Bool { began != nil }
    var dropTarget = false { didSet { if dropTarget != oldValue { needsDisplay = true } } }
    private var draggingTool = false
    private var pressed = false
    private var pulse: CGFloat = 0
    private let spring = SpringFeedback()

    func configureMove(_ action: LeftyCommand, in desk: Desk) {
        self.desk = desk
        command = action
        style = desk.style
    }

    override var isFlipped: Bool { region == nil ? super.isFlipped : false }
    // Workspace icons are momentary commands. Programmatic clicks should
    // dispatch just like a short mouse press, without toggling NSButton state.
    override func performClick(_ sender: Any?) {
        guard desk != nil else { super.performClick(sender); return }
        guard isEnabled, !isHidden else { return }
        state = .off
        sendAction(action, to: target)
    }

    override func hitTest(_ point: NSPoint) -> NSView? {
        if let region, !region.contains(point) { return nil }
        return super.hitTest(point)
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let region, let context = NSGraphicsContext.current?.cgContext else {
            if pressed || draggingTool || dropTarget || selectedTool {
                style.ink.withAlphaComponent(dropTarget ? 0.25 : selectedTool || draggingTool ? 0.18 : 0.08).setFill()
                NSBezierPath(roundedRect: bounds.insetBy(dx: 1, dy: 1), xRadius: 10, yRadius: 10).fill()
            }
            super.draw(dirtyRect)
            if selectedTool {
                style.ink.setStroke()
                let border = NSBezierPath(roundedRect: bounds.insetBy(dx: 1, dy: 1), xRadius: 9, yRadius: 9)
                border.lineWidth = 1.6
                border.stroke()
            }
            return
        }
        NSGraphicsContext.saveGraphicsState()
        defer { NSGraphicsContext.restoreGraphicsState() }
        context.translateBy(x: -frame.minX, y: -frame.minY)
        region.clip()
        let tint = pressed || draggingTool || selectedTool ? 0.25 : 0.04 + CGFloat(tag % 4) * 0.025
        let fill = style.layer.blended(withFraction: tint, of: style.accent) ?? style.layer
        fill.setFill()
        region.cell.fill()
        let side = min(38, region.radius * 1.04) * (pressed ? 0.86 : 1 + 0.17 * pulse)
        let icon = NSRect(x: region.center.x - side / 2, y: region.center.y - side / 2, width: side, height: side)
        let symbol = NSImage.SymbolConfiguration(pointSize: side, weight: .medium)
            .applying(NSImage.SymbolConfiguration(paletteColors: [contentTintColor ?? style.ink]))
        (image?.withSymbolConfiguration(symbol) ?? image)?.draw(in: icon)
    }

    private func drag(_ event: NSEvent, final: Bool) {
        guard let parent = superview, let command else { return }
        let point = parent.convert(event.locationInWindow, from: nil)
        guard let region, !selectedTool else {
            desk?.reorder(command, at: point, final: final)
            return
        }
        let box = region.layout.canvas
        let normalized = CGPoint(x: min(1, max(0, (point.x - box.minX) / box.width)),
                                 y: min(1, max(0, (point.y - box.minY) / box.height)))
        moveTool?(normalized, final)
    }
    func cancelPress() {
        hold?.cancel()
        hold = nil
        began = nil
        sweeping = false
        draggingTool = false
        pressed = false
        dropTarget = false
        needsDisplay = true
    }
    private func beginMove() {
        guard trackingIcon, !isHidden, isEnabled else { return }
        hold?.cancel()
        hold = nil
        pressed = false
        draggingTool = true
        needsDisplay = true
    }
    override func mouseDown(with event: NSEvent) {
        guard let desk else { super.mouseDown(with: event); return }
        guard isEnabled else { return }
        desk.cancelIconMove(clearSelection: false)
        origin = event.locationInWindow
        modifiers = event.modifierFlags.intersection([.command, .control, .shift])
        if region != nil && event.modifierFlags.contains(.option) {
            if event.clickCount > 1 { moveTool?(nil, true); return }
            began = event.timestamp
            beginMove()
            return
        }
        began = event.timestamp
        pressed = true
        let work = DispatchWorkItem { [weak self] in
            guard let self, self.trackingIcon, !self.draggingTool, !self.selectedTool,
                  let command = self.command, command.inMore, let parent = self.superview else { return }
            if self.region != nil { self.beginMove(); return }
            self.sweeping = true
            self.desk?.sweepTools(from: command, at: parent.convert(self.origin, from: nil))
        }
        hold = work
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.delay, execute: work)
        needsDisplay = true
    }
    override func rightMouseDown(with event: NSEvent) {
        if event.modifierFlags.contains(.control), let command, let desk, isEnabled {
            _ = desk.selectTool(command, flags: event.modifierFlags)
        } else if let menu, isEnabled {
            cancelPress()
            NSMenu.popUpContextMenu(menu, with: event, for: self)
        } else { super.rightMouseDown(with: event) }
    }
    override func mouseDragged(with event: NSEvent) {
        guard trackingIcon, let command, let parent = superview else { return }
        if sweeping {
            desk?.sweepTools(from: command, at: parent.convert(event.locationInWindow, from: nil))
            return
        }
        let point = event.locationInWindow
        if !draggingTool && hypot(point.x - origin.x, point.y - origin.y) >= 4 { beginMove() }
        if draggingTool { drag(event, final: false) }
    }
    override func mouseUp(with event: NSEvent) {
        guard let began else { return }
        let moving = draggingTool
        let didSweep = sweeping
        cancelPress()
        guard let parent = superview, !isHidden, isEnabled, let command else { desk?.cancelIconMove(); return }
        if didSweep { return }
        if moving {
            if region == nil || selectedTool || desk?.hasIconPreview == true { drag(event, final: true) }
            desk?.cancelIconMove()
        } else if hitTest(parent.convert(event.locationInWindow, from: nil)) != nil {
            if desk?.selectTool(command, flags: modifiers) == true || event.timestamp - began >= Self.delay { return }
            performClick(self)
        }
        guard region != nil else { return }
        spring.play { [weak self] value in
            self?.pulse = value
            self?.needsDisplay = true
        }
    }
}
