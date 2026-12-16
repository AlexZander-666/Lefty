import AppKit
import ImageIO
import UniformTypeIdentifiers

// Short, silent screen loops. Keep a bounded sequence in RAM and write only
// after a successful encode and an explicit save-panel confirmation.
enum CaptureAnimation {
    static let maxEdge = 960
    enum Format { case gif, apng }
    struct Frame {
        let image: CGImage
        let time: TimeInterval
    }

    // On macOS 13 this also downsamples the full-size capture. Always detach
    // the stored sRGB frame from the system's capture buffer before waiting.
    static func resize(_ source: CGImage) throws -> CGImage {
        let (width, height) = ScreenWords.outputSize(source.width, source.height, maxEdge: maxEdge)
        guard let target = CapturePixels.context(width, height) else { throw CocoaError(.fileReadTooLarge) }
        target.interpolationQuality = .high
        target.draw(source, in: CGRect(x: 0, y: 0, width: width, height: height))
        guard let copy = target.makeImage() else { throw CocoaError(.fileReadUnknown) }
        return copy
    }

    static func encode(_ frames: [Frame], format: Format, duration: TimeInterval) throws -> Data {
        guard frames.count >= 2, frames.count <= 20 else { throw CocoaError(.fileWriteUnknown) }
        let data = NSMutableData()
        let type: UTType = format == .gif ? .gif : .png
        guard let destination = CGImageDestinationCreateWithData(data as CFMutableData, type.identifier as CFString, frames.count, nil)
            else { throw CocoaError(.fileWriteUnknown) }
        let group = format == .gif ? kCGImagePropertyGIFDictionary : kCGImagePropertyPNGDictionary
        let loop = format == .gif ? kCGImagePropertyGIFLoopCount : kCGImagePropertyAPNGLoopCount
        let delay = format == .gif ? kCGImagePropertyGIFDelayTime : kCGImagePropertyAPNGDelayTime
        CGImageDestinationSetProperties(destination, [group: [loop: 0]] as CFDictionary)
        for (i, frame) in frames.enumerated() {
            let end = i + 1 < frames.count ? frames[i + 1].time : duration
            let interval = max(0.05, end - frame.time)
            autoreleasepool {
                CGImageDestinationAddImage(destination, frame.image, [group: [delay: interval]] as CFDictionary)
            }
        }
        guard CGImageDestinationFinalize(destination),
              let check = CGImageSourceCreateWithData(data as CFData, nil), CGImageSourceGetCount(check) == frames.count else {
            throw CocoaError(.fileWriteUnknown)
        }
        return data as Data
    }

    @MainActor private final class Indicator: NSObject {
        var cancelled = false
        @objc func cancel() { cancelled = true }
    }

    @MainActor private static func collect(_ area: RegionSelection.Area, style: Appearance,
                                           current: () -> Bool) async throws -> [Frame] {
        let status = MenuBarItem.capture.make()
        defer { NSStatusBar.system.removeStatusItem(status) }
        let indicator = Indicator()
        guard let button = status.button else { throw CocoaError(.fileReadUnknown) }
        button.target = indicator
        button.action = #selector(Indicator.cancel)
        let start = ProcessInfo.processInfo.systemUptime
        var frames: [Frame] = []
        while frames.count < 20 {
            guard current(), !indicator.cancelled else { return [] }
            let elapsed = ProcessInfo.processInfo.systemUptime - start
            guard elapsed < 5 else { break }
            let remaining = Int(ceil(5 - elapsed))
            button.title = style.l("🔴 \(remaining) 秒 · 取消", "🔴 \(remaining)s · Cancel")
            do {
                let image = try await ScreenWords.capture(area.display, region: area.rect, scale: area.scale,
                                                          cursor: true, maxEdge: maxEdge)
                guard current(), !indicator.cancelled else { return [] }
                let resized = try await Task.detached { try resize(image) }.value
                frames.append(Frame(image: resized, time: elapsed))
            }
            let delay = elapsed + 0.25 - (ProcessInfo.processInfo.systemUptime - start)
            if delay > 0 { try await Task.sleep(nanoseconds: UInt64(delay * 1_000_000_000)) }
        }
        return indicator.cancelled || !current() ? [] : frames
    }

    @MainActor static func record(_ area: RegionSelection.Area, format: Format, style: Appearance,
                                  current: () -> Bool, readyToSave: () -> Bool) async throws {
        // Release the raw frames before the user spends time in the save panel.
        let data: Data
        do {
            let frames = try await collect(area, style: style, current: current)
            guard current(), !frames.isEmpty else { return }
            data = try await Task.detached { try encode(frames, format: format, duration: 5) }.value
        }
        // Do not put a save dialog on top of an unrelated region selector.
        while current() && !readyToSave() { try await Task.sleep(nanoseconds: 150_000_000) }
        guard current() else { return }
        let save = NSSavePanel()
        save.allowedContentTypes = [format == .gif ? .gif : .png]
        save.nameFieldStringValue = format == .gif ? "Lefty.gif" : "Lefty.png"
        guard save.runModal() == .OK, let url = save.url, current() else { return }
        try await Task.detached { try data.write(to: url, options: .atomic) }.value
    }
}
