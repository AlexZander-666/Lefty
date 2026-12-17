import AppKit

struct DraftLook: Codable, Equatable {
    // Keep the original dark flag readable in profiles written before Ivory.
    var dark = false {
        didSet { if dark { ivoryEnabled = nil } }
    }
    private var ivoryEnabled: Bool?
    var ivory: Bool {
        get { ivoryEnabled == true }
        set {
            if newValue { dark = false }
            ivoryEnabled = newValue ? true : nil
        }
    }
    var hex = "202020"
    var shape = DraftShape.round

    var valid: Bool {
        !(dark && ivory) && hex.count == 6 && hex.allSatisfy { $0.isHexDigit } && shape.interior() != nil
    }
}

struct Appearance: Codable {
    private static let key = "Luobi.appearance.v1"
    private enum CodingKeys: String, CodingKey { case current, useEnglish }
    private enum LegacyKeys: String, CodingKey { case proPreview, savedPro }
    var current = DraftLook()
    private var useEnglish: Bool?
    private var fallback = false
    private var measuredShape = DraftShape.round
    private var safe = CGRect(x: 0, y: 0, width: 1, height: 1)

    static var standard: Appearance { Appearance() }
    var english: Bool {
        get { useEnglish == true }
        set { useEnglish = newValue }
    }
    func l(_ chinese: String, _ englishText: String) -> String { english ? englishText : chinese }
    var dark: Bool {
        get { current.dark }
        set { current.dark = newValue }
    }
    var ivory: Bool {
        get { current.ivory }
        set { current.ivory = newValue }
    }

    private func rgb(_ color: UInt32) -> NSColor {
        NSColor(srgbRed: CGFloat(color >> 16) / 255, green: CGFloat((color >> 8) & 255) / 255,
                blue: CGFloat(color & 255) / 255, alpha: 1)
    }

    // Preserve the previous theme flag and stored tint for profile compatibility.
    static var tipRed: NSColor { NSColor(srgbRed: 242.0/255, green: 56.0/255, blue: 79.0/255, alpha: 1) }
    var paper: NSColor { rgb(dark ? 0x232323 : ivory ? 0xF7F3E8 : 0xFFFFFF) }
    var layer: NSColor { rgb(dark ? 0x363636 : ivory ? 0xECE6D7 : 0xF1F1F1) }
    var ink: NSColor { rgb(dark ? 0xF4F4F4 : ivory ? 0x302D26 : 0x202020) }
    var secondary: NSColor { rgb(dark ? 0xBDBDBD : ivory ? 0x665F52 : 0x636363) }
    var edge: NSColor { rgb(dark ? 0x464646 : ivory ? 0xD5CDBB : 0xE0E0E0) }
    var accent: NSColor { dark ? rgb(0xF1F1F1) : ink }
    var onAccent: NSColor {
        func linear(_ c: CGFloat) -> CGFloat { c < 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4) }
        let color = accent
        let luma = 0.2126 * linear(color.redComponent) + 0.7152 * linear(color.greenComponent) + 0.0722 * linear(color.blueComponent)
        return luma > 0.179 ? .black : .white
    }

    private init() {}

    init(from decoder: Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        current = try values.decode(DraftLook.self, forKey: .current)
        useEnglish = try values.decodeIfPresent(Bool.self, forKey: .useEnglish)
        // v1.1 hid custom designs when the user left the preview. Their
        // current theme and language may have changed in the meantime.
        let old = try decoder.container(keyedBy: LegacyKeys.self)
        if try old.decodeIfPresent(Bool.self, forKey: .proPreview) == false,
           let saved = try old.decodeIfPresent(DraftLook.self, forKey: .savedPro), saved.valid {
            current.hex = saved.hex
            current.shape = saved.shape
        }
    }

    static func load() -> Appearance { restore(UserDefaults.standard.data(forKey: key)) }

    static func restore(_ data: Data?) -> Appearance {
        guard let data, data.count <= 131072,
              let style = try? JSONDecoder().decode(Appearance.self, from: data), style.current.valid else {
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
    mutating func size(for contentSize: CGSize, maxSize: CGSize, minimumHeight: CGFloat? = nil) -> CGSize {
        let shape = current.shape
        let normal = CGSize(width: min(contentSize.width, maxSize.width), height: min(contentSize.height, maxSize.height))
        fallback = true
        guard shape != .round else { return normal }
        if measuredShape != shape {
            guard let measured = shape.interior() else { return normal }
            safe = measured
            measuredShape = shape
        }
        let area = safe
        let required = max(contentSize.width / area.width, contentSize.height * shape.aspect / area.height)
        let width = min(ceil(required), maxSize.width, maxSize.height * shape.aspect)
        let height = width / shape.aspect
        guard width * area.width >= 352, height * area.height >= (minimumHeight ?? contentSize.height - 24) else {
            return normal
        }
        fallback = false
        return CGSize(width: width, height: height)
    }

    var visibleShape: DraftShape { fallback ? .round : current.shape }

    func path(in rect: CGRect) -> NSBezierPath {
        visibleShape.path(in: rect)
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
