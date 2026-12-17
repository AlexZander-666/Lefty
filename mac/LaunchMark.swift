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
        CGRect(x: display.midX - 225, y: display.midY - 107, width: 450, height: 214)
    }

    static func make(on display: CGRect, reduceMotion: Bool) -> LaunchMark? {
        guard !reduceMotion, let pixels = LuobiMark.pixels else { return nil }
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
        logo.build(pixels)
        return logo
    }

    private func build(_ pixels: CGImage) {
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
        let name = CALayer()
        name.frame = CGRect(x: 194, y: 43, width: 224, height: 96)
        name.contents = LuobiMark.wordmark(.white)
        name.magnificationFilter = .nearest
        face.addSublayer(name)

        // Clip the reflection to exactly the same pixels as the face.
        let silhouette = CALayer()
        silhouette.frame = face.bounds
        for layer in [face, silhouette] {
            layer.contents = pixels
            layer.contentsScale = backingScaleFactor
            layer.contentsGravity = .resizeAspect
            layer.magnificationFilter = .nearest
            layer.minificationFilter = .nearest
        }
        let track = CALayer()
        track.mask = silhouette
        track.frame = face.bounds
        beam.frame = CGRect(x: -36, y: -36, width: 72, height: 72)
        beam.type = .radial
        beam.startPoint = CGPoint(x: 0.5, y: 0.5)
        beam.endPoint = CGPoint(x: 1, y: 1)
        let silver = NSColor(white: 0.92, alpha: 0.30)
        let glint = NSColor.white.withAlphaComponent(0.55).cgColor
        beam.colors = [glint, glint, silver.cgColor, silver.withAlphaComponent(0).cgColor]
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
        // Skim the left edge of the bolt without washing out its eyes.
        let path = CGMutablePath()
        path.move(to: CGPoint(x: 145, y: 171))
        path.addLine(to: CGPoint(x: 79, y: 158))
        path.addLine(to: CGPoint(x: 8, y: 56))
        path.addLine(to: CGPoint(x: 51, y: 24))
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

        // Animate the whole workspace, including its shadow. Sampling only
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
               sweep.beginTime == 0.4 && sweep.duration == 0.7 && face.sublayers?.count == 2 &&
               face.sublayers?.first?.contents != nil &&
               face.contents != nil && face.magnificationFilter == .nearest &&
               beam.superlayer?.mask?.contents != nil && sweep.path != nil && face.opacity == 0
    }
}
