import AppKit
import ImageIO
import UniformTypeIdentifiers
import ScreenCaptureKit
import AVFoundation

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
            button.title = style.l("● \(remaining) 秒 · 取消", "● \(remaining)s · Cancel")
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

// ScreenCaptureKit supplies a bounded stream of display-local frames. Keep
// all appends on one queue, never wait for the encoder in a screen callback.
// Native API design reference: github.com/nonstrict-hq/ScreenCaptureKit-Recording-example (MIT).
private final class MovieFrames: NSObject, SCStreamOutput, SCStreamDelegate {
    let queue = DispatchQueue(label: "Luobi.capture.frames", qos: .userInitiated)
    private let writer: AVAssetWriter
    private let input: AVAssetWriterInput
    private var last: CMTime?
    private var received: TimeInterval = 0
    private var failed = false
    private var closed = false
    private var endedAt: TimeInterval?

    init(url: URL, width: Int, height: Int) throws {
        writer = try AVAssetWriter(outputURL: url, fileType: .mp4)
        input = AVAssetWriterInput(mediaType: .video, outputSettings: [
            AVVideoCodecKey: AVVideoCodecType.h264, AVVideoWidthKey: width, AVVideoHeightKey: height
        ])
        super.init()
        input.expectsMediaDataInRealTime = true
        guard writer.canAdd(input) else { throw CocoaError(.fileWriteUnknown) }
        writer.add(input)
        guard writer.startWriting() else { throw CocoaError(.fileWriteUnknown) }
    }

    func stream(_ stream: SCStream, didStopWithError error: Error) {
        queue.async { [weak self] in self?.failed = true }
    }

    func stream(_ stream: SCStream, didOutputSampleBuffer sample: CMSampleBuffer, of type: SCStreamOutputType) {
        guard type == .screen, !closed, !failed, sample.isValid, sample.imageBuffer != nil,
              let metadata = CMSampleBufferGetSampleAttachmentsArray(sample, createIfNecessary: false)
                    as? [[SCStreamFrameInfo: Any]],
              let raw = metadata.first?[.status] as? Int, SCFrameStatus(rawValue: raw) == .complete,
              input.isReadyForMoreMediaData else { return }
        let timestamp = sample.presentationTimeStamp
        guard timestamp.isNumeric else { return }
        if let last {
            if timestamp <= last { return }
        } else {
            writer.startSession(atSourceTime: timestamp)
        }
        guard input.append(sample) else { failed = true; return }
        last = timestamp
        received = ProcessInfo.processInfo.systemUptime
    }

    func healthy(elapsed: TimeInterval) -> Bool {
        queue.sync { !failed && writer.status == .writing && (last != nil || elapsed < 8) }
    }

    // Stop accepting frames at the user's click, even if AppKit is currently
    // running a nested modal loop and the async teardown has not resumed.
    func seal() {
        let now = ProcessInfo.processInfo.systemUptime
        queue.async { [weak self] in
            guard let self, !self.closed else { return }
            self.closed = true
            self.endedAt = now
        }
    }

    func cancel() {
        queue.sync {
            closed = true
            if writer.status == .writing { writer.cancelWriting() }
        }
    }

    func finish() async throws {
        try queue.sync {
            closed = true
            guard let last, writer.status == .writing else { throw CocoaError(.fileWriteUnknown) }
            // Static screens do not generate repeated frames. Retain the time
            // for which the final frame was on screen without buffering copies.
            let tail = max(1.0 / 24, (endedAt ?? ProcessInfo.processInfo.systemUptime) - received)
            writer.endSession(atSourceTime: last + CMTime(seconds: tail, preferredTimescale: 600))
            input.markAsFinished()
        }
        await writer.finishWriting()
        guard writer.status == .completed else { throw CocoaError(.fileWriteUnknown) }
    }
}

@MainActor
final class RegionMovie: NSObject {
    private(set) var stopping = false
    private weak var frames: MovieFrames?
    @objc func stop() {
        stopping = true
        frames?.seal()
    }

    static func pixelSize(_ area: RegionSelection.Area) -> (Int, Int) {
        let w = area.rect.width * area.scale, h = area.rect.height * area.scale
        let ratio = min(1, 1920 / max(w,h), 1080 / min(w,h))
        return (max(2, Int(w * ratio) / 2 * 2), max(2, Int(h * ratio) / 2 * 2))
    }

    func record(_ area: RegionSelection.Area, style: Appearance, current: () -> Bool) async throws -> URL? {
        let status = MenuBarItem.capture.make()
        defer { NSStatusBar.system.removeStatusItem(status) }
        guard let button = status.button else { throw CocoaError(.fileWriteUnknown) }
        button.target = self
        button.action = #selector(stop)
        button.title = style.l("■ 准备录屏", "■ Preparing")
        button.toolTip = style.l("点按停止录屏", "Click to stop recording")
        try await Task.sleep(nanoseconds: area.delayed ? 3_000_000_000 : 120_000_000)
        guard current(), !stopping else { return nil }
        let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        guard current(), !stopping else { return nil }
        guard let display = content.displays.first(where: { $0.displayID == area.display }),
              CGRect(x: 0, y: 0, width: display.width, height: display.height).contains(area.rect),
              !area.rect.isEmpty else { throw CocoaError(.fileReadUnknown) }
        let excluded = content.applications.filter { $0.processID == ProcessInfo.processInfo.processIdentifier }
        let filter = SCContentFilter(display: display, excludingApplications: excluded, exceptingWindows: [])
        let config = SCStreamConfiguration()
        let (width,height) = Self.pixelSize(area)
        config.sourceRect = area.rect
        config.width = width
        config.height = height
        config.minimumFrameInterval = CMTime(value: 1, timescale: 24)
        config.pixelFormat = kCVPixelFormatType_32BGRA
        config.queueDepth = 4
        config.capturesAudio = false
        config.showsCursor = true
        let manager = FileManager.default
        let movies = try manager.url(for: .moviesDirectory, in: .userDomainMask, appropriateFor: nil, create: true)
        let folder = movies.appendingPathComponent("Lefty", isDirectory: true)
        try manager.createDirectory(at: folder, withIntermediateDirectories: true)
        let id = UUID().uuidString
        let staged = folder.appendingPathComponent(".Lefty-\(id).mp4")
        let sink = try MovieFrames(url: staged, width: width, height: height)
        frames = sink
        defer { sink.cancel(); try? manager.removeItem(at: staged) }
        let stream = SCStream(filter: filter, configuration: config, delegate: sink)
        try stream.addStreamOutput(sink, type: .screen, sampleHandlerQueue: sink.queue)
        try await stream.startCapture()
        let start = ProcessInfo.processInfo.systemUptime
        while current() && !stopping {
            let elapsed = ProcessInfo.processInfo.systemUptime - start
            guard sink.healthy(elapsed: elapsed), CGDisplayIsActive(area.display) != 0 else { break }
            button.title = String(format: style.l("■ 停止 %02d:%02d", "■ Stop %02d:%02d"),
                                  Int(elapsed) / 60, Int(elapsed) % 60)
            try? await Task.sleep(nanoseconds: 180_000_000)
        }
        sink.seal()
        try? await stream.stopCapture()
        guard current() else { return nil }
        button.title = style.l("正在保存…", "Saving…")
        try await sink.finish()
        guard current() else { return nil }
        let date = DateFormatter()
        date.locale = Locale(identifier: "en_US_POSIX")
        date.dateFormat = "yyyyMMdd-HHmmss"
        let output = folder.appendingPathComponent("Lefty-\(date.string(from: Date()))-\(id.prefix(6)).mp4")
        try manager.moveItem(at: staged, to: output)
        return output
    }
}
