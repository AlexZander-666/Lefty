import AppKit
import ImageIO
import UniformTypeIdentifiers

@MainActor
func appearanceChecks() throws {
    func check(_ passed: Bool, _ name: String) throws {
        if !passed { throw NSError(domain: "Appearance", code: 1, userInfo: [NSLocalizedDescriptionKey: name]) }
        print("PASS \(name)")
    }

    let standard = CGSize(width: 492, height: 228)
    let screen = CGSize(width: 1280, height: 720)
    var style = Appearance.standard
    try check(style.size(for: standard, maxSize: screen) == standard, "default draft dimensions")
    style.current.dark = true
    style.current.hex = "5D7289"
    style.current.shape = try DraftShape.drawn([
        CGPoint(x: 0, y: 0), CGPoint(x: 400, y: 0), CGPoint(x: 400, y: 200),
        CGPoint(x: 280, y: 200), CGPoint(x: 280, y: 128), CGPoint(x: 120, y: 128),
        CGPoint(x: 120, y: 200), CGPoint(x: 0, y: 200)
    ])
    let size = style.size(for: standard, maxSize: screen)
    let box = CGRect(origin: .zero, size: size)
    let inside = style.content(in: box)
    let path = style.path(in: box)
    try check(inside.width >= 352 && inside.height >= 204 && inside.maxY < size.height * 0.65 &&
              !path.contains(CGPoint(x: box.midX, y: box.maxY - 8)), "concave shape leaves safe writing area")
    try check(path.contains(CGPoint(x: inside.midX, y: inside.maxY - 1)), "content remains in shape")
    let custom = style.current
    struct Legacy: Encodable {
        let current: DraftLook
        let proPreview: Bool
        var savedPro: DraftLook?
        var useEnglish: Bool?
    }
    let saved = try JSONEncoder().encode(Legacy(current: custom, proPreview: true))
    let restored = Appearance.restore(saved)
    try check(restored.current == custom, "old preview profile retains custom settings")
    try check(!restored.english && !restored.ivory && restored.l("外观", "Appearance") == "外观",
              "older preferences default to Chinese without changing theme")
    let darkPaper = style.paper
    style.english = true
    style.ivory = true
    try check(!style.dark && style.ivory && style.paper != darkPaper && style.paper != Appearance.standard.paper &&
              style.layer != Appearance.standard.layer && style.ink != Appearance.standard.ink,
              "Ivory palette covers text, paper and controls")
    style.current.hex = "202020"
    style.current.shape = .oval
    var old = Legacy(current: style.current, proPreview: false, useEnglish: true)
    let plain = Appearance.restore(try JSONEncoder().encode(old))
    try check(plain.english && plain.current == style.current, "legacy profile without hidden settings keeps selected shape")
    old.savedPro = custom
    var migrated = Appearance.restore(try JSONEncoder().encode(old))
    try check(migrated.ivory && migrated.english && migrated.current.hex == custom.hex && migrated.current.shape == custom.shape,
              "legacy profile restores hidden accent and silhouette while keeping current theme and language")
    let localized = try JSONEncoder().encode(migrated)
    let json = String(decoding: localized, as: UTF8.self)
    try check(!json.contains("proPreview") && !json.contains("savedPro") &&
              Appearance.restore(localized).current == migrated.current && Appearance.restore(localized).english &&
              OutlineError.cramped.message(migrated).contains("space"), "new settings round-trip without plan fields")
    migrated.dark = true
    try check(!migrated.ivory && migrated.dark && migrated.paper == darkPaper, "Dark replaces Ivory")
    migrated.dark = false
    try check(migrated.paper == Appearance.standard.paper && !migrated.ivory, "Light restores default paper")
    try check(Appearance.restore(Data([0, 0])).current == Appearance.standard.current, "corrupt preferences recover")
    for shape in [DraftShape.oval, DraftShape.bubble] {
        style.current.shape = shape
        let frame = CGRect(origin: .zero, size: style.size(for: standard, maxSize: screen))
        let area = style.content(in: frame)
        try check(frame.width > standard.width && area.width >= 352 && area.height >= 204,
                  "built-in shape fits")
    }
    let drawing = CGRect(x: 20, y: 20, width: 280, height: 140)
    let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".png")
    defer { try? FileManager.default.removeItem(at: url) }
    guard let ctx = CGContext(data: nil, width: 320, height: 180, bitsPerComponent: 8, bytesPerRow: 1280,
                              space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue),
          let out = CGImageDestinationCreateWithURL(url as CFURL, UTType.png.identifier as CFString, 1, nil) else {
        throw OutlineError.unreadable
    }
    ctx.setFillColor(NSColor.white.cgColor)
    ctx.fill(CGRect(x: 0, y: 0, width: 320, height: 180))
    ctx.setStrokeColor(NSColor.black.cgColor)
    ctx.setLineWidth(5)
    ctx.strokeEllipse(in: drawing)
    guard let image = ctx.makeImage() else { throw OutlineError.unreadable }
    CGImageDestinationAddImage(out, image, nil)
    guard CGImageDestinationFinalize(out) else { throw OutlineError.unreadable }
    let imported = try SketchImport.read(url)
    try check(!imported.isPreset && (1.8...2.1).contains(imported.aspect), "Vision imports a synthetic pencil outline")
    try Data([0, 1, 2]).write(to: url)
    try check((try? SketchImport.read(url)) == nil, "damaged picture rejected")

    func readable(_ control: NSView) -> Bool {
        guard let rep = control.bitmapImageRepForCachingDisplay(in: control.bounds) else { return false }
        control.cacheDisplay(in: control.bounds, to: rep)
        var light: CGFloat = 0, dark: CGFloat = 1
        for y in (rep.pixelsHigh / 5)..<(rep.pixelsHigh * 4 / 5) {
            for x in (rep.pixelsWide / 10)..<(rep.pixelsWide * 9 / 10) {
                guard let pixel = rep.colorAt(x: x, y: y)?.usingColorSpace(.sRGB), pixel.alphaComponent > 0.95 else { continue }
                dark = min(dark, pixel.greenComponent)
                light = max(light, pixel.greenComponent)
            }
        }
        return light - dark > 0.45
    }
    let editor = AppearanceStudio(style: restored) { _ in }
    guard let controls = editor.window?.contentView?.subviews,
          let apply = controls.compactMap({ $0 as? NSButton }).first(where: { $0.title == "应用" }),
          let lang = controls.compactMap({ $0 as? NSSegmentedControl }).first(where: { $0.label(forSegment: 0) == "中文" }) else {
        throw OutlineError.invalid
    }
    try check(readable(apply) && readable(lang), "dark studio button and segment labels contrast with their backgrounds")
    lang.selectedSegment = 1
    lang.sendAction(lang.action, to: lang.target)
    try check(editor.window?.title == "Zephyr" && apply.title == "Apply" &&
              lang.label(forSegment: 0) == "Chinese" && !restored.english, "instant local language preview")
    editor.close()
    let englishStudio = AppearanceStudio(style: style) { _ in }
    try check(englishStudio.window?.title == "Zephyr" && englishStudio.window?.backgroundColor == style.paper,
              "English Ivory editor renders without applying or saving preferences")
    let fields = englishStudio.window?.contentView?.subviews.compactMap { $0 as? NSTextField } ?? []
    try check(fields.contains(where: { $0.stringValue == "#302D26" }), "Ivory accent field matches the visible swatch")
    englishStudio.close()
}
