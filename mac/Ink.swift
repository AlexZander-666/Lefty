import AppKit
import Vision

// Keep the state independent of language, including in-flight recognition.
enum InkStatus {
    case ready, drawing, reading, retry, candidates, unavailable

    func text(in style: Appearance) -> String {
        switch self {
        case .ready: return style.l("写一个字或一行短词", "Write a character or short phrase.")
        case .drawing: return style.l("停笔后自动识别", "Pause to recognize your writing.")
        case .reading: return style.l("正在本机识别…", "Reading handwriting on this Mac…")
        case .retry: return style.l("未识别，请写大些或重写", "Try writing larger or more clearly.")
        case .candidates: return style.l("点选候选词插入草稿", "Choose a word to insert it.")
        case .unavailable: return style.l("识别不可用，请改用拼音", "Recognition unavailable. Try typing instead.")
        }
    }
}

// Normalized, bottom-left coordinates keep mouse strokes and Vision's input
// aligned across resizing and Retina displays. No screen capture is needed.
@MainActor
final class InkCanvas: NSView {
    private var strokes = [[CGPoint]]()
    private var generation = 0
    private let queue = DispatchQueue(label: "Luobi.Ink", qos: .userInitiated)
    var results: (([String], InkStatus) -> Void)?
    var empty: Bool { strokes.isEmpty }
    private var paper = NSColor.textBackgroundColor
    private var ink = NSColor.labelColor
    private var english = false

    override init(frame: NSRect) {
        super.init(frame: frame)
        wantsLayer = true
        layer?.cornerRadius = 10
        layer?.masksToBounds = true
    }

    required init?(coder: NSCoder) { fatalError() }

    func configure(style: Appearance) {
        english = style.english
        paper = style.paper
        ink = style.ink
        layer?.borderColor = style.edge.cgColor
        layer?.borderWidth = 1
        setAccessibilityLabel(style.l("手写区", "Handwriting area"))
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let context = NSGraphicsContext.current?.cgContext else { return }
        context.setFillColor(paper.cgColor)
        context.fill(bounds)
        context.setStrokeColor(ink.cgColor)
        InkRecognition.draw(strokes, in: context, size: bounds.size)
    }

    private func position(_ event: NSEvent) -> CGPoint {
        let p = convert(event.locationInWindow, from: nil)
        return CGPoint(x: min(1, max(0, p.x / max(1, bounds.width))),
                       y: min(1, max(0, p.y / max(1, bounds.height))))
    }

    override func mouseDown(with event: NSEvent) {
        window?.makeFirstResponder(superview)
        generation += 1
        strokes.append([position(event)])
        needsDisplay = true
        results?([], .drawing)
    }

    override func mouseDragged(with event: NSEvent) {
        guard !empty else { return }
        strokes[strokes.count - 1].append(position(event))
        needsDisplay = true
    }

    override func mouseUp(with event: NSEvent) {
        mouseDragged(with: event)
        schedule()
    }

    func undoStroke() {
        guard !empty else { return }
        strokes.removeLast()
        needsDisplay = true
        results?([], empty ? .ready : .drawing)
        schedule()
    }

    func clear() {
        generation += 1
        strokes.removeAll()
        needsDisplay = true
        results?([], .ready)
    }

    private func schedule() {
        generation += 1
        let token = generation
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.55) { [weak self] in
            guard let self = self, token == self.generation else { return }
            self.recognize()
        }
    }

    func recognize() {
        guard !empty, let image = InkRecognition.image(strokes, size: bounds.size) else { return }
        generation += 1
        let token = generation
        results?([], .reading)
        let preferEnglish = english
        queue.async { [weak self] in
            let words = try? InkRecognition.read(image, english: preferEnglish)
            DispatchQueue.main.async { [weak self] in
                guard let self = self, token == self.generation else { return }
                if let words = words {
                    self.results?(words, words.isEmpty ? .retry : .candidates)
                } else {
                    self.results?([], .unavailable)
                }
            }
        }
    }
}

enum InkRecognition {
    static func draw(_ strokes: [[CGPoint]], in context: CGContext, size: CGSize) {
        context.setLineCap(.round)
        context.setLineJoin(.round)
        context.setLineWidth(3.4)
        for stroke in strokes {
            guard let first = stroke.first else { continue }
            let p = CGPoint(x: first.x * size.width, y: first.y * size.height)
            context.move(to: p)
            context.addLine(to: CGPoint(x: p.x + 0.1, y: p.y))
            for point in stroke.dropFirst() {
                context.addLine(to: CGPoint(x: point.x * size.width, y: point.y * size.height))
            }
            context.strokePath()
        }
    }

    static func image(_ strokes: [[CGPoint]], size: CGSize) -> CGImage? {
        guard !strokes.isEmpty, size.width > 0, size.height > 0 else { return nil }
        let w = Int(size.width + 32) * 3, h = Int(size.height + 32) * 3
        guard let context = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0,
                                      space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue)
        else { return nil }
        context.setFillColor(gray: 1, alpha: 1)
        context.fill(CGRect(x: 0, y: 0, width: CGFloat(w), height: CGFloat(h)))
        context.scaleBy(x: 3, y: 3)
        context.translateBy(x: 16, y: 16)
        context.setStrokeColor(gray: 0, alpha: 1)
        draw(strokes, in: context, size: size)
        return context.makeImage()
    }

    static func read(_ image: CGImage, english: Bool = false) throws -> [String] {
        let request = VNRecognizeTextRequest()
        request.recognitionLevel = .accurate
        request.recognitionLanguages = english ? ["en-US", "zh-Hans"] : ["zh-Hans", "en-US"]
        request.usesLanguageCorrection = false
        try VNImageRequestHandler(cgImage: image, options: [:]).perform([request])
        let results = (request.results ?? []).sorted { $0.boundingBox.minX < $1.boundingBox.minX }
        return combine(results.map { $0.topCandidates(3).map { $0.string.trimmingCharacters(in: .whitespacesAndNewlines) } })
    }

    // Vary one observation at a time to avoid dropping the rest of a short phrase.
    static func combine(_ groups: [[String]]) -> [String] {
        guard !groups.isEmpty, groups.allSatisfy({ !($0.first ?? "").isEmpty }) else { return [] }
        var best = groups.map { $0[0] }
        var choices = [best.joined()]
        for rank in 1...2 {
            for (index, group) in groups.enumerated() where group.indices.contains(rank) {
                guard !group[rank].isEmpty else { continue }
                best[index] = group[rank]
                let text = best.joined()
                best[index] = group[0]
                if !choices.contains(text) { choices.append(text) }
                if choices.count == 3 { return choices }
            }
        }
        return choices
    }
}
