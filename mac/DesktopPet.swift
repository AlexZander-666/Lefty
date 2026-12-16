import AppKit
import QuartzCore

// Reuse LaunchMark's click-through panel and nearest-neighbor pixel rendering.
@MainActor
final class DesktopPet: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
    private let sprite = CALayer()
    private var archive: PetArchive?
    private var choice = PetChoice()
    private var playback: Task<Void, Never>?
    private var loading = false
    private static let scale: CGFloat = 4

    static func make() -> DesktopPet {
        let bounds = NSRect(x: 0, y: 0, width: 40 * scale, height: 36 * scale)
        let panel = DesktopPet(contentRect: bounds, styleMask: [.borderless, .nonactivatingPanel],
                               backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.isRestorable = false
        panel.isReleasedWhenClosed = false
        panel.ignoresMouseEvents = true
        panel.hidesOnDeactivate = false
        panel.animationBehavior = .none
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .ignoresCycle, .fullScreenAuxiliary]
        let view = NSView(frame: bounds)
        view.wantsLayer = true
        panel.sprite.frame = bounds
        panel.sprite.magnificationFilter = .nearest
        view.layer?.addSublayer(panel.sprite)
        panel.contentView = view
        return panel
    }

    static func image(_ frame: PetFrame?) -> CGImage? {
        guard let frame, let provider = CGDataProvider(data: frame.rgba as CFData) else { return nil }
        return CGImage(width: 40, height: 36, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: 160,
                       space: CGColorSpaceCreateDeviceRGB(),
                       bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.last.rawValue),
                       provider: provider, decode: nil, shouldInterpolate: false, intent: .defaultIntent)
    }

    func shuffle() {
        choice.shuffle()
        guard !loading else { return }
        playback?.cancel()
        let monitor = NSScreen.underPointer
        loading = archive == nil
        playback = Task { [weak self] in
            guard let self, !Task.isCancelled else { return }
            if archive == nil {
                let loaded = await Task.detached { PetArchive.bundled }.value
                guard !Task.isCancelled else { return }
                archive = loaded
                loading = false
            }
            guard !Task.isCancelled else { return }
            guard let clip = archive?.clip(skin: choice.skin, action: choice.action),
                  let idle = archive?.clip(skin: choice.skin, action: 0) else {
                stopPlayback()
                NSSound.beep()
                return
            }
            await play(clip, on: monitor)
            await play(idle, on: monitor, looping: true)
        }
    }

    func stopPlayback() {
        playback?.cancel()
        playback = nil
        loading = false
        archive = nil
        orderOut(nil)
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        sprite.contents = nil
        CATransaction.commit()
    }

    private typealias Sample = (frame: PetFrame, image: CGImage)

    private func play(_ clip: PetClip, on screen: NSScreen?, looping: Bool = false) async {
        // Lifetime is one skin's idle loop. A shuffle or hide cancels the task.
        var images: [Int: Sample] = [:]
        repeat {
            guard !Task.isCancelled else { return }
            await playOnce(clip, on: screen, images: &images)
        } while looping && !Task.isCancelled
    }

    private func playOnce(_ clip: PetClip, on screen: NSScreen?, images: inout [Int: Sample]) async {
        guard let area = (NSScreen.screens.first { $0 == screen } ?? NSScreen.main)?.visibleFrame else {
            stopPlayback()
            return
        }
        let preferred = isVisible ? frame.origin : NSPoint(x: area.maxX - frame.width - 96, y: area.minY + 48)
        let path = PetPath(clip: clip, area: area, preferred: preferred, scale: Self.scale)
        let start = CACurrentMediaTime()
        while !Task.isCancelled {
            let elapsed = (CACurrentMediaTime() - start) * 1000
            guard elapsed < Double(clip.durationMS) else { return }
            let position = clip.position(at: elapsed)
            let sample: Sample
            if let cached = images[position.source] {
                sample = cached
            } else if let frame = clip.frame(position.source), let image = Self.image(frame) {
                sample = (frame, image)
                if !clip.idleSources.isEmpty { images[position.source] = sample }
            } else {
                stopPlayback()
                return
            }
            let point = path.point(for: sample.frame)
            CATransaction.begin()
            CATransaction.setDisableActions(true)
            sprite.contents = sample.image
            CATransaction.commit()
            if self.frame.origin != point { setFrameOrigin(point) }
            if !isVisible { orderFrontRegardless() }
            let delay = position.nextMS - (CACurrentMediaTime() - start) * 1000
            try? await Task.sleep(nanoseconds: UInt64(max(1, delay) * 1_000_000))
        }
    }
}
