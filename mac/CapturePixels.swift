import AppKit
import Darwin
import ImageIO
import UniformTypeIdentifiers

enum CapturePixels {
    static func fits(_ width: Int, _ height: Int) -> Bool {
        width > 0 && height > 0 && width <= 32_768 && height <= 32_768 && width * height <= 24_000_000
    }

    static func context(_ width: Int, _ height: Int) -> CGContext? {
        guard fits(width, height) else { return nil }
        return CGContext(data: nil, width: width, height: height, bitsPerComponent: 8,
                         bytesPerRow: width * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                         bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue)
    }

    static func whiteboard(width: Int, height: Int) -> CGImage? {
        guard let target = context(width, height) else { return nil }
        target.setFillColor(gray: 1, alpha: 1)
        target.fill(CGRect(x: 0, y: 0, width: width, height: height))
        return target.makeImage()
    }

    // Decode the first raster representation only, after checking its uncompressed dimensions.
    @MainActor static func pasteImage() -> CGImage? {
        let board = NSPasteboard.general
        guard let type = board.availableType(from: [.png, .tiff]),
              let data = board.data(forType: type), data.count <= 100_000_000,
              let source = CGImageSourceCreateWithData(data as CFData, nil),
              let info = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
              let w = info[kCGImagePropertyPixelWidth] as? Int, let h = info[kCGImagePropertyPixelHeight] as? Int,
              fits(w, h) else { return nil }
        return CGImageSourceCreateImageAtIndex(source, 0, nil)
    }

    @MainActor static func textCard(_ text: String, style: Appearance) -> NSImage? {
        guard !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty, text.utf16.count <= 4_096 else { return nil }
        let label = text as NSString
        let attributes: [NSAttributedString.Key: Any] = [
            .font: NSFont.systemFont(ofSize: 18), .foregroundColor: style.ink
        ]
        let options: NSString.DrawingOptions = [.usesLineFragmentOrigin, .usesFontLeading]
        let box = label.boundingRect(with: CGSize(width: 480, height: 6_001), options: options, attributes: attributes, context: nil)
        guard box.height <= 6_000 else { return nil }
        let size = NSSize(width: max(180, ceil(box.width) + 32), height: ceil(box.height) + 32)
        return NSImage(size: size, flipped: false) { rect in
            style.paper.setFill()
            rect.fill()
            label.draw(with: rect.insetBy(dx: 16, dy: 16), options: options, attributes: attributes, context: nil)
            return true
        }
    }

    static func stitch(_ first: CGImage, _ next: CGImage, horizontal: Bool = false, overlap: Int = 0) -> CGImage? {
        guard fits(first.width, first.height), fits(next.width, next.height),
              overlap >= 0, overlap < min(first.height, next.height),
              overlap == 0 || (!horizontal && first.width == next.width) else { return nil }
        let width = horizontal ? first.width + next.width : max(first.width, next.width)
        let height = horizontal ? max(first.height, next.height) : first.height + next.height - overlap
        guard let target = context(width, height) else { return nil }
        target.setFillColor(gray: 1, alpha: 1)
        target.fill(CGRect(x: 0, y: 0, width: width, height: height))
        let source = CGRect(x: 0, y: overlap, width: next.width, height: next.height - overlap)
        guard let tail = next.cropping(to: source) else { return nil }
        target.draw(first, in: CGRect(x: 0, y: height - first.height, width: first.width, height: first.height))
        target.draw(tail, in: CGRect(x: horizontal ? first.width : 0, y: horizontal ? height - next.height : 0,
                                     width: tail.width, height: tail.height))
        return target.makeImage()
    }

    // Compare the bottom of the previous capture to the top of the next one. Only
    // accept a unique overlap with visible variation. Plain or repeated rows can't
    // prove that scrolling happened, so leave the previous image intact.
    static func overlap(_ first: CGImage, _ next: CGImage) -> Int? {
        let count = next.height, columns = min(96, next.width)
        guard fits(first.width, first.height), first.width == next.width,
              first.height >= count, count >= 40, count <= 8_192,
              columns >= 16, let previous = first.cropping(to: CGRect(x: 0, y: first.height - count,
                                                                    width: first.width, height: count)) else { return nil }
        func signatures(_ image: CGImage) -> [UInt64]? {
            guard let target = context(columns, count), let data = target.data else { return nil }
            defer { withExtendedLifetime(target) {} }
            target.interpolationQuality = .low
            target.draw(image, in: CGRect(x: 0, y: 0, width: columns, height: count))
            let samples = data.assumingMemoryBound(to: UInt8.self)
            return (0..<count).map { row in
                var value: UInt64 = 14695981039346656037
                for i in (row * columns * 4)..<((row + 1) * columns * 4) {
                    value = (value ^ UInt64(samples[i] >> 2)) &* 1099511628211
                }
                return value
            }
        }
        guard let left = signatures(previous), let right = signatures(next), left != right else { return nil }
        // Prefix function gives all matching suffix/prefix lengths in linear time.
        let rows = right + left
        var lengths = Array(repeating: 0, count: rows.count)
        for i in 1..<rows.count {
            var n = lengths[i - 1]
            while n > 0 && (n >= count || rows[n] != rows[i]) { n = lengths[n - 1] }
            if rows[n] == rows[i] { n += 1 }
            lengths[i] = n
        }
        let minimum = max(20, count / 8)
        let n = lengths.last ?? 0
        func informative(_ length: Int) -> Bool {
            length >= minimum && Set(right.prefix(length)).count >= 5
        }
        guard n < count, informative(n) else { return nil }
        // A blank margin adds no evidence. Two-tone stripes, however, can be
        // a real competing seam even when the shorter match lacks five colors.
        let competing = lengths[n - 1]
        if competing >= minimum && Set(right.prefix(competing)).count > 1 { return nil }

        // The reduced signatures locate a candidate only. Compare every pixel
        // in the same sRGB format used for stitching, at most 1 MiB per tile.
        let width = next.width
        let blockRows = 1_048_576 / (width * 4)
        var marginRow: Data?
        for offset in stride(from: 0, to: n, by: blockRows) {
            let height = min(blockRows, n - offset)
            let rect = CGRect(x: 0, y: 0, width: width, height: height)
            guard let a = first.cropping(to: CGRect(x: 0, y: first.height - n + offset, width: width, height: height)),
                  let b = next.cropping(to: CGRect(x: 0, y: offset, width: width, height: height)),
                  let lhs = context(width, height), let rhs = context(width, height),
                  let leftBytes = lhs.data, let rightBytes = rhs.data else { return nil }
            defer { withExtendedLifetime((lhs, rhs)) {} }
            lhs.setBlendMode(.copy)
            rhs.setBlendMode(.copy)
            lhs.draw(a, in: rect)
            rhs.draw(b, in: rect)
            guard memcmp(leftBytes, rightBytes, width * height * 4) == 0 else { return nil }
            if competing >= minimum && offset < competing {
                // Downsampling can hide faint stripes. Exempt only a genuinely
                // uniform run of rows, also across tile boundaries.
                let rowSize = width * 4
                let row = Data(bytes: rightBytes, count: rowSize)
                if let marginRow, marginRow != row { return nil }
                marginRow = row
                let rowsToCheck = min(height, competing - offset)
                if rowsToCheck > 1 && memcmp(rightBytes, rightBytes.advanced(by: rowSize),
                                             rowSize * (rowsToCheck - 1)) != 0 { return nil }
            }
        }
        return n
    }

    static func color(_ image: CGImage, point: CGPoint) -> (NSColor, String)? {
        let x = Int(floor(point.x)), y = Int(floor(point.y))
        guard let target = context(1, 1), let data = target.data,
              x >= 0, y >= 0, x < image.width, y < image.height else { return nil }
        defer { withExtendedLifetime(target) {} }
        target.setFillColor(gray: 1, alpha: 1)
        target.fill(CGRect(x: 0, y: 0, width: 1, height: 1))
        target.draw(image, in: CGRect(x: -x, y: -y, width: image.width, height: image.height))
        let p = data.assumingMemoryBound(to: UInt8.self)
        return (NSColor(srgbRed: CGFloat(p[0]) / 255, green: CGFloat(p[1]) / 255, blue: CGFloat(p[2]) / 255, alpha: 1),
                String(format: "#%02X%02X%02X", Int(p[0]), Int(p[1]), Int(p[2])))
    }
}
