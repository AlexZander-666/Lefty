import AVFoundation
import Darwin
import Foundation

// The input tap never touches the UI or disk. Bound both duration and sample rate.
final class VoicePCM {
    static let limit = 300
    private let lock = NSLock()
    private var samples: [Float] = []
    private var peak: Float = 0
    private var rate: Double = 0
    private let engine = AVAudioEngine()

    func start(seconds: Int = 60) throws {
        guard VoiceSelection.durations.contains(seconds) else { throw VoiceError.unavailable }
        guard AVCaptureDevice.default(for: .audio) != nil else { throw VoiceError.unavailable }
        let node = engine.inputNode
        let format = node.outputFormat(forBus: 0)
        guard format.channelCount > 0, (8000...192000).contains(format.sampleRate),
              format.commonFormat == .pcmFormatFloat32, !format.isInterleaved else { throw VoiceError.unavailable }
        rate = format.sampleRate
        let maxSamples = Int(rate) * seconds
        samples.reserveCapacity(maxSamples)
        node.installTap(onBus: 0, bufferSize: 2048, format: nil) { [weak self] buffer, _ in
            guard let self, let channel = buffer.floatChannelData?[0], buffer.format.sampleRate == self.rate else { return }
            self.lock.lock()
            defer { self.lock.unlock() }
            let count = min(Int(buffer.frameLength), maxSamples - self.samples.count)
            guard count > 0 else { return }
            let slice = UnsafeBufferPointer(start: channel, count: count)
            self.samples.append(contentsOf: slice)
            self.peak = max(self.peak, slice.reduce(Float(0)) { max($0, abs($1)) })
        }
        do { try engine.start() }
        catch { node.removeTap(onBus: 0); throw VoiceError.unavailable }
    }

    func level() -> Int {
        lock.lock()
        defer { peak = 0; lock.unlock() }
        return peak.isFinite ? Int(min(1, peak.squareRoot() * 2) * 8) : 0
    }

    // Owned by a single transcription task. Release the original float buffer
    // before checking model files or launching the helper, even if conversion fails.
    final class Recording {
        private var samples: [Float]
        private let rate: Double

        init(_ samples: [Float], rate: Double) {
            self.samples = samples
            self.rate = rate
        }

        func consume() throws -> Data {
            defer { samples.removeAll() }
            return try VoicePCM.wav(samples, rate: rate)
        }
    }

    func stop() -> Recording {
        engine.inputNode.removeTap(onBus: 0)
        engine.stop()
        lock.lock()
        defer { lock.unlock() }
        let recording = Recording(samples, rate: rate)
        samples.removeAll()
        return recording
    }

    static func wav(_ samples: [Float], rate: Double) throws -> Data {
        guard (8000...192000).contains(rate), samples.count <= Int(rate) * limit,
              samples.count >= Int(rate / 5), samples.contains(where: { abs($0) > 0.001 }) else { throw VoiceError.silent }
        guard let input = AVAudioFormat(standardFormatWithSampleRate: rate, channels: 1),
              let output = AVAudioFormat(commonFormat: .pcmFormatInt16, sampleRate: 16000, channels: 1, interleaved: true),
              let dest = AVAudioPCMBuffer(pcmFormat: output, frameCapacity: AVAudioFrameCount(Double(samples.count) * 16000 / rate) + 1024),
              let converter = AVAudioConverter(from: input, to: output) else { throw VoiceError.failed }
        var offset = 0
        var error: NSError?
        let result = converter.convert(to: dest, error: &error) { requested, status in
            let count = min(Int(requested), samples.count - offset)
            guard count > 0, let source = AVAudioPCMBuffer(pcmFormat: input, frameCapacity: AVAudioFrameCount(count)),
                  let channel = source.floatChannelData?[0] else { status.pointee = .endOfStream; return nil }
            source.frameLength = source.frameCapacity
            samples.withUnsafeBufferPointer { src in
                channel.update(from: src.baseAddress!.advanced(by: offset), count: count)
            }
            offset += count
            status.pointee = .haveData
            return source
        }
        guard result != .error, offset == samples.count, dest.frameLength > 0, let pcm = dest.int16ChannelData?[0] else {
            throw VoiceError.failed
        }
        let length = dest.frameLength * 2
        var data = Data(capacity: 44 + Int(length))
        data.append(contentsOf: "RIFF".utf8)
        func append<T: FixedWidthInteger>(_ value: T) {
            withUnsafeBytes(of: value.littleEndian) { data.append(contentsOf: $0) }
        }
        append(length + 36)
        data.append(contentsOf: "WAVEfmt ".utf8)
        append(UInt32(16))
        append(UInt16(1))
        append(UInt16(1))
        append(UInt32(16000))
        append(UInt32(32000))
        append(UInt16(2))
        append(UInt16(16))
        data.append(contentsOf: "data".utf8)
        append(length)
        withExtendedLifetime(dest) {
            data.append(contentsOf: UnsafeRawBufferPointer(start: pcm, count: Int(length)))
        }
        return data
    }
}

// Each utterance gets one short-lived helper. Cancel also interrupts a blocked pipe.
final class VoiceInference {
    private let lock = NSLock()
    private var process: Process?
    private var cancelled = false

    func cancel() {
        lock.lock()
        defer { lock.unlock() }
        cancelled = true
        if let process, process.isRunning { process.terminate() }
    }

    private func run(_ command: Process) throws {
        lock.lock()
        defer { lock.unlock() }
        guard !cancelled else { throw CancellationError() }
        try Task.checkCancellation()
        command.standardError = FileHandle.nullDevice
        try command.run()
        process = command
    }

    func recognize(_ recording: VoicePCM.Recording, selection: VoiceSelection) throws -> String {
        let audio = try recording.consume()
        guard let engine = VoiceFile.engine, let model = VoiceFile.catalog.first(where: { $0.id == selection.resolved }) else {
            throw VoiceError.invalidFile
        }
        let directory = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        defer { try? FileManager.default.removeItem(at: directory) }
        let archive = directory.appendingPathComponent(engine.name)
        let weights = model.path(in: selection.folder)
        try engine.verify(engine.path(in: selection.folder), copyingTo: archive)
        try model.verify(weights)
        let tar = Process()
        tar.executableURL = URL(fileURLWithPath: "/usr/bin/tar")
        tar.arguments = ["-xzf", archive.path, "-C", directory.path]
        tar.standardInput = FileHandle.nullDevice
        tar.standardOutput = FileHandle.nullDevice
        try run(tar)
        tar.waitUntilExit()
        guard tar.terminationStatus == 0 else { throw VoiceError.invalidFile }

        let helper = Process()
        let folder = archive.deletingPathExtension().deletingPathExtension()
        helper.executableURL = folder.appendingPathComponent("crispasr")
        helper.currentDirectoryURL = folder
        helper.arguments = ["-m", weights.path, "-l", selection.language, "-np", "-nt", "-f", "-"]
        let input = Pipe(), output = Pipe()
        helper.standardInput = input
        helper.standardOutput = output
        let writer = input.fileHandleForWriting
        guard fcntl(writer.fileDescriptor, F_SETNOSIGPIPE, 1) != -1 else { throw VoiceError.failed }
        try run(helper)
        defer { if helper.isRunning { helper.terminate() } }
        do { try writer.write(contentsOf: audio); try writer.close() }
        catch { try? writer.close(); throw VoiceError.failed }
        let data = try output.fileHandleForReading.readToEnd() ?? Data()
        helper.waitUntilExit()
        guard helper.terminationStatus == 0, let text = String(data: data, encoding: .utf8) else { throw VoiceError.failed }
        let result = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !result.isEmpty else { throw VoiceError.silent }
        return result
    }
}
