import AppKit

struct DraftLook: Codable, Equatable {
    var dark = false
    var hex = "202020"
    var shape = DraftShape.round

    var valid: Bool {
        hex.count == 6 && hex.allSatisfy { $0.isHexDigit } && shape.interior() != nil
    }

    var free: DraftLook {
        DraftLook(dark: dark, shape: shape.isPreset ? shape : .round)
    }
}

struct Appearance: Codable {
    private static let key = "Luobi.appearance.v1"
    private enum CodingKeys: String, CodingKey { case current, proPreview, savedPro }
    var current = DraftLook()
    private(set) var proPreview = true
    private var savedPro: DraftLook?
    private var fallback = false
    private var safe = CGRect(x: 0, y: 0, width: 1, height: 1)

    static var standard: Appearance { Appearance() }
    var dark: Bool {
        get { current.dark }
        set { current.dark = newValue }
    }
    var accent: NSColor {
        let color = UInt32(dark && current.hex == "202020" ? "F1F1F1" : current.hex, radix: 16) ?? 0x202020
        return NSColor(srgbRed: CGFloat(color >> 16) / 255, green: CGFloat((color >> 8) & 255) / 255,
                       blue: CGFloat(color & 255) / 255, alpha: 1)
    }
    var onAccent: NSColor {
        func linear(_ c: CGFloat) -> CGFloat { c < 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4) }
        let color = accent
        let luma = 0.2126 * linear(color.redComponent) + 0.7152 * linear(color.greenComponent) + 0.0722 * linear(color.blueComponent)
        return luma > 0.179 ? .black : .white
    }

    mutating func switchPlan(pro: Bool) {
        guard pro != proPreview else { return }
        if pro {
            current = savedPro ?? current
            savedPro = nil
        } else {
            savedPro = current
            current = current.free
        }
        proPreview = pro
    }

    static func load() -> Appearance { restore(UserDefaults.standard.data(forKey: key)) }

    static func restore(_ data: Data?) -> Appearance {
        guard let data, data.count <= 131072,
              let style = try? JSONDecoder().decode(Appearance.self, from: data), style.current.valid,
              style.savedPro?.valid != false, style.proPreview || style.current == style.current.free else {
            return .standard
        }
        return style
    }

    func save() {
        if let data = try? JSONEncoder().encode(self) {
            UserDefaults.standard.set(data, forKey: Self.key)
        }
    }

    // The expanded tools can require more room than the current display offers.
    // Use the standard shell temporarily without changing the user's saved shape.
    mutating func size(for contentSize: CGSize, maxSize: CGSize) -> CGSize {
        let shape = current.shape
        let normal = CGSize(width: min(contentSize.width, maxSize.width), height: min(contentSize.height, maxSize.height))
        fallback = true
        guard shape != .round, let area = shape.interior() else { return normal }
        let required = max(contentSize.width / area.width, contentSize.height * shape.aspect / area.height)
        let width = min(ceil(required), maxSize.width, maxSize.height * shape.aspect)
        let height = width / shape.aspect
        guard width * area.width >= 352, height * area.height >= contentSize.height - 24 else { return normal }
        safe = area
        fallback = false
        return CGSize(width: width, height: height)
    }

    func path(in rect: CGRect) -> NSBezierPath {
        (fallback ? DraftShape.round : current.shape).path(in: rect)
    }

    func content(in rect: CGRect) -> CGRect {
        fallback ? rect : safe.scaled(to: rect)
    }

    mutating func canFit(on screen: CGSize) -> Bool {
        _ = size(for: CGSize(width: 492, height: 228), maxSize: screen)
        return current.shape == .round || !fallback
    }
}

extension CGRect {
    func scaled(to box: CGRect) -> CGRect {
        CGRect(x: box.minX + minX * box.width, y: box.minY + minY * box.height,
               width: width * box.width, height: height * box.height)
    }
}
