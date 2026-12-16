import Foundation

extension PetArchive {
    static var bundled: PetArchive? {
        guard let url = Bundle.main.url(forResource: "Lefty-pet", withExtension: "bin"),
              let data = try? Data(contentsOf: url, options: .mappedIfSafe) else { return nil }
        return PetArchive(data: data)
    }
}

struct PetChoice {
    private(set) var skin = -1
    private(set) var action = 0

    mutating func shuffle() {
        skin = skin < 0 ? Int.random(in: 0..<50) : (skin + Int.random(in: 1..<50)) % 50
        action = action == 0 ? Int.random(in: 1...63) : (action + Int.random(in: 1..<63) - 1) % 63 + 1
    }
}

extension PetClip {
    // Use elapsed time so a delayed display update cannot lengthen the action.
    func position(at elapsedMS: Double) -> (index: Int, source: Int, nextMS: Double) {
        let interval = Double(durationMS) / Double(count)
        let index = min(count - 1, Int(elapsedMS / interval))
        var end = index + 1
        let source = idleSources.isEmpty ? index : idleSources[index]
        while end < idleSources.count, idleSources[end] == source { end += 1 }
        return (index, source, Double(end) * interval)
    }
}

struct PetPath {
    private let origin: CGPoint
    private let step: CGFloat

    init(clip: PetClip, area: CGRect, preferred: CGPoint, scale: CGFloat) {
        let (x, y) = clip.travel
        let width = max(0, area.width - 40 * scale)
        let height = max(0, area.height - 36 * scale)
        let unit = min(scale, width / CGFloat(max(1, x.upperBound - x.lowerBound)),
                       height / CGFloat(max(1, y.upperBound - y.lowerBound)))
        step = unit
        origin = CGPoint(x: max(area.minX - CGFloat(x.lowerBound) * unit,
                                min(preferred.x, area.minX + width - CGFloat(x.upperBound) * unit)),
                         y: max(area.minY + CGFloat(y.upperBound) * unit,
                                min(preferred.y, area.minY + height + CGFloat(y.lowerBound) * unit)))
    }

    func point(for frame: PetFrame) -> CGPoint {
        CGPoint(x: (origin.x + CGFloat(frame.dx) * step).rounded(),
                y: (origin.y - CGFloat(frame.dy) * step).rounded())
    }
}
