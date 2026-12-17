import AppKit
import ImageIO
import UniformTypeIdentifiers
import Vision

enum OutlineError: LocalizedError {
    case invalid, cramped, unsupported, oversized, unreadable

    var errorDescription: String? { message(.standard) }

    func message(_ style: Appearance) -> String {
        switch self {
        case .invalid:
            return style.l("请画出较大的闭合轮廓，或导入背景干净、外形清晰的素描。",
                           "Draw a larger closed shape or import a clear sketch on a plain background.")
        case .cramped:
            return style.l("轮廓内没有足够的书写空间，请加宽外形或减少凹陷。",
                           "Leave more space for writing. Widen the outline or reduce the indentations.")
        case .unsupported:
            return style.l("请选择一张 PNG、JPEG 或 BMP 素描。", "Choose a PNG, JPEG or BMP image.")
        case .oversized:
            return style.l("请使用 16 MB 以内、最长边不超过 8192 像素且不超过 2400 万像素的图片。",
                           "Use an image up to 16 MB and 24 megapixels, with no side longer than 8,192 pixels.")
        case .unreadable:
            return style.l("无法读取图片，请检查文件后重试。", "Couldn’t read this image. Check the file and try again.")
        }
    }
}

// Store only the outer polygon in bottom-left coordinates. The content bounds
// are always recomputed, never trusted from a preferences file.
enum DraftShape: Codable, Equatable {
    case round, oval, bubble
    case custom([CGPoint], CGFloat)

    var isPreset: Bool {
        if case .custom = self { return false }
        return true
    }

    var aspect: CGFloat {
        switch self {
        case .round: return 492 / 228
        case .oval: return 1.95
        case .bubble: return 460 / 242
        case let .custom(_, ratio): return ratio
        }
    }

    static func drawn(_ input: [CGPoint]) throws -> DraftShape {
        guard input.count >= 3, input.count <= 8192 else { throw OutlineError.invalid }
        let box = input.reduce(CGRect.null) { $0.union(CGRect(origin: $1, size: .zero)) }
        guard box.width >= 10, box.height >= 10 else { throw OutlineError.invalid }
        let n = min(input.count, 1024)
        let points = (0..<n).map { index -> CGPoint in
            let point = input[index * input.count / n]
            return CGPoint(x: (point.x - box.minX) / box.width, y: (point.y - box.minY) / box.height)
        }
        let shape = DraftShape.custom(points, box.width / box.height)
        guard shape.interior() != nil else { throw OutlineError.cramped }
        return shape
    }

    func path(in rect: CGRect) -> NSBezierPath {
        func point(_ x: CGFloat, _ y: CGFloat) -> CGPoint {
            CGPoint(x: rect.minX + x * rect.width, y: rect.minY + y * rect.height)
        }
        switch self {
        case .round:
            let radius = min(25, rect.height * 0.13)
            return NSBezierPath(roundedRect: rect, xRadius: radius, yRadius: radius)
        case .oval:
            return NSBezierPath(ovalIn: rect)
        case .bubble:
            let p = NSBezierPath()
            p.move(to: point(0.06, 0.16))
            p.line(to: point(0.16, 0.16))
            p.curve(to: point(0.18, 0.12), controlPoint1: point(0.175, 0.16), controlPoint2: point(0.18, 0.15))
            p.line(to: point(0.18, 0.04))
            p.curve(to: point(0.21, 0.03), controlPoint1: point(0.18, 0.005), controlPoint2: point(0.19, 0))
            p.line(to: point(0.28, 0.14))
            p.curve(to: point(0.31, 0.16), controlPoint1: point(0.29, 0.155), controlPoint2: point(0.295, 0.16))
            p.line(to: point(0.94, 0.16))
            p.curve(to: point(1, 0.27), controlPoint1: point(0.98, 0.16), controlPoint2: point(1, 0.19))
            p.line(to: point(1, 0.89))
            p.curve(to: point(0.94, 1), controlPoint1: point(1, 0.97), controlPoint2: point(0.98, 1))
            p.line(to: point(0.06, 1))
            p.curve(to: point(0, 0.89), controlPoint1: point(0.02, 1), controlPoint2: point(0, 0.97))
            p.line(to: point(0, 0.27))
            p.curve(to: point(0.06, 0.16), controlPoint1: point(0, 0.19), controlPoint2: point(0.02, 0.16))
            p.close()
            return p
        case let .custom(points, _):
            let path = NSBezierPath()
            path.windingRule = .evenOdd
            for (i, p) in points.enumerated() {
                let pos = point(p.x, p.y)
                if i == 0 { path.move(to: pos) } else { path.line(to: pos) }
            }
            path.close()
            return path
        }
    }

    func interior() -> CGRect? {
        switch self {
        case .round: return CGRect(x: 0, y: 0, width: 1, height: 1)
        case .oval: return CGRect(x: 0.148, y: 0.178, width: 0.704, height: 0.644)
        case .bubble: return CGRect(x: 0.044, y: 0.19, width: 0.912, height: 0.78)
        case let .custom(points, ratio):
            guard (3...1024).contains(points.count), (0.05...20).contains(ratio),
                  points.allSatisfy({ (0...1).contains($0.x) && (0...1).contains($0.y) }) else { return nil }
            return Self.largestInterior(points, aspect: 2.15 / ratio)
        }
    }

    // Rasterize with even-odd fill, then exclude all boundary pixels. The same
    // histogram search as the Windows panel keeps concavities outside the text.
    private static func largestInterior(_ points: [CGPoint], aspect: CGFloat) -> CGRect? {
        let n = 192
        let scale = CGFloat(n)
        guard let mask = CGContext(data: nil, width: n, height: n, bitsPerComponent: 8, bytesPerRow: n,
                                   space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue),
              let data = mask.data else { return nil }
        let pixels = data.assumingMemoryBound(to: UInt8.self)
        // Detect row direction in this bitmap context before drawing the mask.
        mask.setFillColor(gray: 1, alpha: 1)
        mask.fill(CGRect(x: 0, y: 0, width: 1, height: 1))
        let bottomFirst = pixels[0] == 255
        mask.setFillColor(gray: 0, alpha: 1)
        mask.fill(CGRect(x: 0, y: 0, width: n, height: n))
        mask.addLines(between: points.map { CGPoint(x: $0.x * scale, y: $0.y * scale) })
        mask.closePath()
        mask.setFillColor(gray: 1, alpha: 1)
        mask.setStrokeColor(gray: 0, alpha: 1)
        mask.setLineWidth(2)
        mask.setLineJoin(.round)
        mask.drawPath(using: .eoFillStroke)
        var heights = [Int](repeating: 0, count: n + 1)
        var best = CGRect.zero
        for row in 0..<n {
            var stack: [Int] = []
            for x in 0...n {
                let interior = x < n && pixels[row * n + x] == 255
                heights[x] = interior ? heights[x] + 1 : 0
                while let i = stack.last, heights[i] > heights[x] {
                    stack.removeLast()
                    let left = (stack.last ?? -1) + 1
                    let w = CGFloat(x - left) / scale
                    let h = CGFloat(heights[i]) / scale
                    let width = min(w, h * aspect)
                    let height = min(h, w / aspect)
                    if width * height > best.width * best.height {
                        let base = bottomFirst ? CGFloat(row + 1) / scale - h : 1 - CGFloat(row + 1) / scale
                        best = CGRect(x: CGFloat(left) / scale + (w - width) / 2,
                                      y: base + (h - height) / 2,
                                      width: width, height: height)
                    }
                }
                stack.append(x)
            }
        }
        withExtendedLifetime(mask) {}
        return min(best.width, best.height) >= 0.05 ? best : nil
    }
}

enum SketchImport {
    static let formats: [UTType] = [.png, .jpeg, .bmp]

    static func read(_ url: URL) throws -> DraftShape {
        guard url.isFileURL else { throw OutlineError.unsupported }
        let info = try url.resourceValues(forKeys: [.fileSizeKey, .isRegularFileKey])
        guard info.isRegularFile == true else { throw OutlineError.unreadable }
        guard (info.fileSize ?? Int.max) <= 16 * 1024 * 1024 else { throw OutlineError.oversized }
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let type = CGImageSourceGetType(source),
              formats.contains(where: { $0.identifier == type as String }) else { throw OutlineError.unsupported }
        guard let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
              let w = properties[kCGImagePropertyPixelWidth] as? Int,
              let h = properties[kCGImagePropertyPixelHeight] as? Int,
              (1...8192).contains(w), (1...8192).contains(h), w * h <= 24_000_000 else { throw OutlineError.oversized }
        let options: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceThumbnailMaxPixelSize: 768
        ]
        guard let image = CGImageSourceCreateThumbnailAtIndex(source, 0, options as CFDictionary) else {
            throw OutlineError.unreadable
        }
        return try recognize(image)
    }

    static func recognize(_ image: CGImage) throws -> DraftShape {
        let w = image.width, h = image.height
        let bits = CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue
        guard w >= 10, h >= 10, w <= 768, h <= 768,
              let context = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                                      space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: bits),
              let data = context.data else { throw OutlineError.invalid }
        let frame = CGRect(x: 0, y: 0, width: w, height: h)
        context.clear(frame)
        context.draw(image, in: frame)
        let rgba = data.assumingMemoryBound(to: UInt8.self)
        func gray(_ i: Int) -> Int {
            (Int(rgba[i]) + 2 * Int(rgba[i + 1]) + Int(rgba[i + 2])) / 4
        }
        var border: [Int] = []
        var transparent = 0
        for p in 0..<(w * h) where p < w || p >= w * (h - 1) || p % w == 0 || p % w == w - 1 {
            border.append(gray(p * 4))
            if rgba[p * 4 + 3] < 32 { transparent += 1 }
        }
        let paper = border.sorted()[border.count / 2]
        let useAlpha = transparent * 2 > border.count
        var ink = 0
        for i in stride(from: 0, to: w * h * 4, by: 4) {
            let contrast = useAlpha ? Int(rgba[i + 3]) : abs(gray(i) - paper)
            let shade = UInt8(max(0, 255 - contrast * 3))
            if shade < 180 { ink += 1 }
            rgba[i] = shade
            rgba[i + 1] = shade
            rgba[i + 2] = shade
            rgba[i + 3] = 255
        }
        guard ink > 24, let input = context.makeImage() else { throw OutlineError.invalid }

        let request = VNDetectContoursRequest()
        request.detectsDarkOnLight = true
        request.maximumImageDimension = 768
        try VNImageRequestHandler(cgImage: input, options: [:]).perform([request])
        guard let found = request.results?.first, (1...4096).contains(found.topLevelContourCount) else {
            throw OutlineError.invalid
        }
        var largest: [CGPoint] = []
        var area: CGFloat = 0
        for contour in found.topLevelContours where contour.pointCount >= 3 {
            let candidate = try contour.polygonApproximation(epsilon: 0.002)
            let points = candidate.normalizedPoints.map { CGPoint(x: CGFloat($0.x) * CGFloat(w), y: CGFloat($0.y) * CGFloat(h)) }
            guard var previous = points.last else { continue }
            var sum: CGFloat = 0
            for point in points {
                sum += previous.x * point.y - previous.y * point.x
                previous = point
            }
            if abs(sum) > area { area = abs(sum); largest = points }
        }
        return try DraftShape.drawn(largest)
    }
}
