import AppKit

// Payment cards stay inside the signed app. Only decode them while this sheet is open.
@MainActor
final class TipSheet: NSPanel {
    var closed: (() -> Void)?
    let method = StudioSegments(frame: .zero)
    let picture = NSImageView()
    private let unavailable = NSTextField(labelWithString: "")
    private let cards: [NSImage?] = [("Alipay", "jpg"), ("WeChat", "png")].map { name, ext in
        Bundle.main.url(forResource: name, withExtension: ext).flatMap { NSImage(contentsOf: $0) }
    }
    override var canBecomeKey: Bool { true }

    init(style: Appearance, available: CGSize) {
        let width = min(414, available.width - 24)
        let height = min(636, available.height - 64)
        let bounds = NSRect(x: 0, y: 0, width: width, height: height)
        super.init(contentRect: bounds, styleMask: [.titled], backing: .buffered, defer: false)
        title = style.l("赏你了", "Tip")
        isReleasedWhenClosed = false
        isRestorable = false
        hidesOnDeactivate = false
        appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        backgroundColor = style.paper
        titlebarAppearsTransparent = true
        titleVisibility = .hidden
        let root = StudioPaper(frame: bounds)
        contentView = root
        let heart = NSImageView(frame: NSRect(x: 16, y: height - 40, width: 26, height: 28))
        heart.setStudioHeading("heart.fill", label: title, tint: Appearance.tipRed)
        root.addSubview(heart)
        method.style = style
        method.frame = NSRect(x: 48, y: height - 40, width: width - 126, height: 28)
        method.segmentCount = 2
        method.trackingMode = .selectOne
        method.segmentDistribution = .fillEqually
        method.setLabel(style.l("支付宝", "Alipay"), forSegment: 0)
        method.setLabel(style.l("微信支付", "WeChat Pay"), forSegment: 1)
        for index in 0..<2 { method.setToolTip(method.label(forSegment: index), forSegment: index) }
        method.setAccessibilityLabel(style.l("打赏方式", "Tip method"))
        method.target = self
        method.action = #selector(changeMethod)
        root.addSubview(method)
        initialFirstResponder = method
        let done = StudioButton(frame: NSRect(x: width - 66, y: height - 40, width: 50, height: 28))
        done.style = style
        done.setSymbol("xmark", label: style.l("关闭", "Close"))
        done.toolTip = done.title + "  Esc"
        done.isBordered = false
        done.keyEquivalent = "\u{1b}"
        done.target = self
        done.action = #selector(dismissSheet)
        root.addSubview(done)
        picture.frame = NSRect(x: 16, y: 16, width: width - 32, height: height - 68)
        picture.imageScaling = .scaleProportionallyUpOrDown
        root.addSubview(picture)
        unavailable.stringValue = style.l("无法加载收款码。", "The QR code could not be loaded.")
        unavailable.textColor = style.ink
        unavailable.alignment = .center
        unavailable.frame = NSRect(x: 16, y: picture.frame.midY - 12, width: width - 32, height: 24)
        root.addSubview(unavailable)
        select(0)
    }

    required init?(coder: NSCoder) { return nil }

    private func select(_ index: Int) {
        guard cards.indices.contains(index) else { return }
        method.selectedSegment = index
        picture.image = cards[index]
        picture.setAccessibilityLabel(method.label(forSegment: index) ?? title)
        unavailable.isHidden = picture.image != nil
    }

    @objc private func changeMethod() { select(method.selectedSegment) }
    @objc private func dismissSheet() { close() }
    override func close() {
        super.close()
        let notify = closed
        closed = nil
        notify?()
    }
    override func cancelOperation(_ sender: Any?) { dismissSheet() }

    override func sendEvent(_ event: NSEvent) {
        if event.type == .keyDown {
            let flags = event.modifierFlags.intersection([.command, .control, .shift, .option])
            if flags == .command && event.charactersIgnoringModifiers == "w" { dismissSheet(); return }
            if flags.isEmpty {
                switch event.keyCode {
                case 53: dismissSheet(); return
                case 123, 124:
                    if !event.isARepeat { select(event.keyCode == 123 ? 0 : 1) }
                    return
                default: break
                }
            }
        }
        super.sendEvent(event)
    }
}
