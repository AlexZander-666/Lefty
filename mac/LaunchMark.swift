import AppKit
import QuartzCore

// A single, click-through surface. The editor keeps keyboard focus throughout.
@MainActor
final class LaunchMark: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
    private let face = CALayer()
    private let beam = CAGradientLayer()
    private let fade = CAKeyframeAnimation(keyPath: "opacity")
    private let sweep = CAKeyframeAnimation(keyPath: "position")
    private var completion: (() -> Void)?
    private var reveal: Task<Void, Never>?

    static func placement(on display: CGRect) -> CGRect {
        CGRect(x: display.midX - 107, y: display.midY - 107, width: 214, height: 214)
    }

    static func make(on display: CGRect, reduceMotion: Bool) -> LaunchMark? {
        guard !reduceMotion, LuobiMark.installed,
              let mask = LuobiMark.template(182, label: "Zephyr")?.cgImage(forProposedRect: nil, context: nil, hints: nil)
        else { return nil }
        let frame = placement(on: display)
        let logo = LaunchMark(contentRect: frame, styleMask: [.borderless, .nonactivatingPanel],
                              backing: .buffered, defer: false)
        logo.isOpaque = false
        logo.backgroundColor = .clear
        logo.hasShadow = false
        logo.isRestorable = false
        logo.isReleasedWhenClosed = false
        logo.ignoresMouseEvents = true
        logo.animationBehavior = .none
        logo.level = .floating
        logo.collectionBehavior = [.transient, .ignoresCycle, .fullScreenAuxiliary]
        logo.setFrame(frame, display: false)
        logo.build(mask)
        return logo
    }

    private func build(_ mask: CGImage) {
        let stage = NSView(frame: CGRect(origin: .zero, size: frame.size))
        let root = CALayer()
        root.frame = stage.bounds
        root.contentsScale = backingScaleFactor
        stage.layer = root
        stage.wantsLayer = true
        contentView = stage
        face.frame = CGRect(x: 16, y: 16, width: 182, height: 182)
        face.opacity = 0
        face.shadowColor = NSColor.black.cgColor
        face.shadowOpacity = 0.55
        face.shadowRadius = 3
        face.shadowOffset = CGSize(width: 0, height: -1)
        root.addSublayer(face)

        // The five folds in assets/Mark.svg, in unflipped AppKit coordinates.
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint {
            CGPoint(x: x * 182 / 1280, y: (1280 - y) * 182 / 1280)
        }
        func color(_ hex: Int) -> CGColor {
            NSColor(srgbRed: CGFloat(hex >> 16) / 255, green: CGFloat((hex >> 8) & 255) / 255,
                    blue: CGFloat(hex & 255) / 255, alpha: 1).cgColor
        }
        func fold(_ path: CGMutablePath, _ colors: [Int], _ start: CGPoint, _ end: CGPoint) {
            path.closeSubpath()
            let surface = CAGradientLayer()
            surface.frame = face.bounds
            surface.colors = colors.map(color)
            surface.startPoint = start
            surface.endPoint = end
            let clip = CAShapeLayer()
            clip.frame = surface.bounds
            clip.contentsScale = backingScaleFactor
            clip.path = path
            surface.mask = clip
            face.addSublayer(surface)
        }
        let back = CGMutablePath()
        back.move(to: p(72, 597))
        back.addQuadCurve(to: p(485, 496), control: p(228, 469))
        back.addQuadCurve(to: p(580, 537), control: p(610, 505))
        back.addLine(to: p(1195, 94))
        back.addLine(to: p(390, 348))
        fold(back, [0x85878D, 0xE2E3E8], CGPoint(x: 0.4, y: 0.8), CGPoint(x: 0.52, y: 0.55))
        let tail = CGMutablePath()
        tail.move(to: p(70, 1200))
        tail.addQuadCurve(to: p(621, 829), control: p(320, 996))
        tail.addLine(to: p(385, 788))
        fold(tail, [0xF9F9FA, 0xA0A1A6, 0x66676C], CGPoint(x: 0.18, y: 0.38), CGPoint(x: 0.45, y: 0.12))
        let slash = CGMutablePath()
        slash.move(to: p(1195, 94))
        slash.addLine(to: p(554, 730))
        slash.addQuadCurve(to: p(290, 935), control: p(513, 774))
        slash.addLine(to: p(70, 1200))
        slash.addCurve(to: p(580, 533), control1: p(228, 980), control2: p(311, 790))
        slash.addQuadCurve(to: p(1195, 94), control: p(850, 280))
        fold(slash, [0xA1A4AB, 0xFAFBFF, 0x8E9099], CGPoint(x: 0.38, y: 0.6), CGPoint(x: 0.55, y: 0.43))
        let upper = CGMutablePath()
        upper.move(to: p(72, 597))
        upper.addCurve(to: p(1195, 94), control1: p(212, 182), control2: p(550, 348))
        upper.addCurve(to: p(72, 597), control1: p(716, 516), control2: p(302, 395))
        let wing = [0xB9BCC4, 0xFDFEFF, 0xD5D7DE]
        fold(upper, wing, CGPoint(x: 0.08, y: 0.88), CGPoint(x: 0.84, y: 0.56))
        let lower = CGMutablePath()
        lower.move(to: p(70, 1200))
        lower.addCurve(to: p(594, 728), control1: p(263, 892), control2: p(442, 727))
        lower.addCurve(to: p(1140, 618), control1: p(837, 730), control2: p(1015, 706))
        lower.addCurve(to: p(70, 1200), control1: p(732, 1100), control2: p(421, 596))
        fold(lower, wing, CGPoint(x: 0.13, y: 0.49), CGPoint(x: 0.83, y: 0.15))

        let silhouette = CALayer()
        silhouette.frame = face.bounds
        silhouette.contents = mask
        let track = CALayer()
        track.mask = silhouette
        track.frame = face.bounds
        beam.frame = CGRect(x: -36, y: -36, width: 72, height: 72)
        beam.type = .radial
        beam.startPoint = CGPoint(x: 0.5, y: 0.5)
        beam.endPoint = CGPoint(x: 1, y: 1)
        let silver = NSColor(srgbRed: 0.60, green: 0.69, blue: 0.81, alpha: 0.62)
        beam.colors = [color(0xFFFFFF), color(0xFFFFFF), silver.cgColor, silver.withAlphaComponent(0).cgColor]
        beam.locations = [0, 0.19, 0.54, 1]
        beam.opacity = 0
        track.addSublayer(beam)
        face.addSublayer(track)
        fade.duration = 1.6
        fade.keyTimes = [0, 0.25, 0.6875, 1]
        fade.values = [0, 1, 1, 0]
        fade.timingFunctions = Array(repeating: CAMediaTimingFunction(name: .easeInEaseOut), count: 3)
        sweep.beginTime = 0.4
        sweep.duration = 0.7
        // Trace the three strokes in writing order, clipped by the existing mark.
        let path = CGMutablePath()
        path.move(to: p(90, 565))
        path.addCurve(to: p(1170, 110), control1: p(280, 263), control2: p(635, 453))
        path.addCurve(to: p(105, 1155), control1: p(845, 356), control2: p(366, 828))
        path.addCurve(to: p(1100, 650), control1: p(490, 616), control2: p(843, 887))
        sweep.path = path
        sweep.calculationMode = .paced
    }

    static func editorOpacity(at elapsed: CFTimeInterval) -> CGFloat {
        let t = min(1, max(0, (elapsed - 1.1) / 0.5))
        return CGFloat(t * t * (3 - 2 * t))
    }

    func play(revealing editor: NSWindow, completion: @escaping () -> Void) {
        self.completion = completion
        let flash = CAKeyframeAnimation(keyPath: "opacity")
        flash.duration = sweep.duration
        flash.beginTime = sweep.beginTime
        flash.values = [0, 1, 1, 0]
        flash.keyTimes = [0, 0.08, 0.92, 1]
        let group = CAAnimationGroup()
        group.animations = [sweep, flash]
        group.duration = fade.duration
        orderFront(nil)
        CATransaction.begin()
        CATransaction.setCompletionBlock { [weak self] in
            DispatchQueue.main.async { [weak self] in self?.completion?() }
        }
        face.add(fade, forKey: "fade")
        beam.add(group, forKey: "silver")
        CATransaction.commit()

        // Animate the whole glass window, including its shadow. Sampling only
        // during the final half-second lets a key cancel without a queued fade.
        let start = CACurrentMediaTime()
        reveal = Task { [weak editor] in
            try? await Task.sleep(nanoseconds: 1_100_000_000)
            while !Task.isCancelled, let editor {
                let opacity = LaunchMark.editorOpacity(at: CACurrentMediaTime() - start)
                editor.alphaValue = opacity
                if opacity >= 0.1 { editor.ignoresMouseEvents = false }
                if opacity >= 1 { return }
                try? await Task.sleep(nanoseconds: 16_666_667)
            }
        }
    }

    func stop() {
        completion = nil
        reveal?.cancel()
        reveal = nil
        face.removeAllAnimations()
        beam.removeAllAnimations()
        orderOut(nil)
    }

    func checkTimeline() -> Bool {
        let phases: [NSNumber] = [0, 0.25, 0.6875, 1]
        return fade.duration == 1.6 && fade.keyTimes == phases &&
               sweep.beginTime == 0.4 && sweep.duration == 0.7 && face.sublayers?.count == 6 &&
               beam.superlayer?.mask != nil && sweep.path != nil && face.opacity == 0
    }
}
