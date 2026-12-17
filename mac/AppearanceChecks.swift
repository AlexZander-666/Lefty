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
    let compact = WorkspaceSizing(count: 3, expanded: false)
    let crowded = WorkspaceSizing(count: 28, expanded: false)
    try check(WorkspaceSizing(count: 0, expanded: false).toolbar(in: standard).height == 0 &&
              WorkspaceSizing(count: 11, expanded: false).toolbar(in: standard).count == 11,
              "empty toolbars collapse and only the resize handle reserves space")
    let normal = compact.requestedSize(screen: screen, manual: nil, textHeight: 0)
    let packed = crowded.requestedSize(screen: screen, manual: nil, textHeight: 0)
    let long = compact.requestedSize(screen: screen, manual: nil, textHeight: 2000)
    let narrow = crowded.requestedSize(screen: CGSize(width: 390, height: 550), manual: nil, textHeight: 2000)
    try check(normal == standard && packed.width > standard.width && packed.height > standard.height &&
              long.height > standard.height && long.height < screen.height &&
              narrow.width <= 390 && narrow.height <= 550, "automatic sizing accounts for wrapping icons and long drafts")
    let compactManual = CGSize(width: 425, height: 234)
    try check(crowded.requestedSize(screen: screen, manual: compactManual, textHeight: 2000) == compactManual &&
              crowded.toolbar(in: compactManual).overflow &&
              crowded.toolbar(in: packed).count == 28, "a manual size keeps overflow reachable without growing")
    let regularGrip = ResizeOrigin(window: standard, content: CGRect(origin: .zero, size: standard))
    try check(regularGrip.resized(dx: 30, dy: -20) == CGSize(width: 522, height: 248),
              "a lower-right drag grows both dimensions from a fixed origin")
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
    guard let handles = OutlineHandles(shape: style.current.shape, rect: box),
          let index = handles.indices.first,
          let layout = FavoriteLayout(shape: style.current.shape, canvas: box, protected: [inside]) else {
        throw OutlineError.invalid
    }
    let moved = handles.pulling(index, by: CGPoint(x: 10, y: 12), within: box)
    try check(moved[index] != handles.points[index] && moved.contains(handles.points[moved.count / 2]),
              "pulling a control point leaves the other side alone")
    let cells = layout.regions(count: 3, anchors: [0: CGPoint(x: 0.12, y: 0.85)])
    try check(cells.count == 3 && cells.allSatisfy { cell in
        cell.radius >= 16 && path.contains(cell.center) && !inside.contains(cell.center) &&
        !cell.contains(CGPoint(x: inside.midX, y: inside.midY)) &&
        cells.filter { $0.contains(cell.center) }.count == 1
    }, "irregular favorite targets stay inside the outline and outside the editor")
    let sculpted = Desk(style: style)
    try check(sculpted.favoriteButtons.allSatisfy { $0.title.isEmpty && $0.image != nil && $0.region != nil },
              "custom outlines turn favorites into shaped icon controls")
    let mounted = sculpted.panel.contentView?.subviews.compactMap { $0 as? FavoriteButton }.filter { $0.region != nil } ?? []
    try check(sculpted.outerCount == sculpted.favoriteButtons.count && sculpted.innerToolbarHeight == 0 &&
              mounted.count == sculpted.outerCount && Set(mounted.map(\.tag)).count == mounted.count,
              "outer icons use a single mounted view and release the entire inner toolbar")
    sculpted.shortcuts.favoritesOnly = true
    let existingButtons = sculpted.favoriteButtons
    let centers = existingButtons.compactMap { $0.region?.center }
    var dispatched: [LeftyCommand] = []
    sculpted.runGlobal = { dispatched.append($0) }
    guard let scanIndex = sculpted.shortcuts.toolbar.firstIndex(of: .scan) else { throw OutlineError.invalid }
    existingButtons[scanIndex].performClick(nil)
    sculpted.settings.performClick(nil)
    try check(dispatched == [.scan, .settings], "shaped capture and settings dispatch once in order: \(dispatched)")
    try check(existingButtons.allSatisfy { $0.state == .off }, "shaped buttons remain momentary")
    try check(dispatched == [.scan, .settings] && !existingButtons.isEmpty &&
              centers.count == existingButtons.count && existingButtons.count == sculpted.favoriteButtons.count &&
              existingButtons.enumerated().allSatisfy { i, button in
                  button === sculpted.favoriteButtons[i] && !button.isHidden &&
                      button.region?.center == centers[i] && button.state == .off
              }, "Favorites Only keeps header management and capture without clearing or latching shaped buttons")
    sculpted.shortcuts.favoritesOnly = false
    let shapedGrip = ResizeOrigin(window: size, content: inside)
    let larger = shapedGrip.resized(dx: 30, dy: -20)
    try check(larger.width > inside.width && abs(larger.width / larger.height - inside.width / inside.height) < 0.001,
              "custom shape resizing preserves its aspect ratio")
    sculpted.setWorkspaceSize(larger)
    let grip = sculpted.resizeHandle.frame
    let outline = sculpted.style.path(in: sculpted.panel.contentView?.bounds ?? .zero)
    try check(outline.contains(CGPoint(x: grip.midX, y: grip.midY)) &&
              !sculpted.favoriteButtons.contains { $0.region?.contains(CGPoint(x: grip.midX, y: grip.midY)) == true },
              "resize handle remains inside a concave shape and outside favorite targets")
    sculpted.resetWorkspaceSize()
    sculpted.shortcuts.followShape = false
    try check(sculpted.favoriteButtons.allSatisfy { $0.region == nil } &&
              sculpted.outerCount == 0 && sculpted.innerToolbarHeight > 0, "regular layout can be restored")
    sculpted.shortcuts.followShape = true
    sculpted.shortcuts.favorites = LeftyCommand.allCases.filter { $0.parent == nil }
    let inner = sculpted.favoriteButtons.dropFirst(sculpted.outerCount)
    let remaining = WorkspaceSizing(count: inner.count, expanded: false)
    let available = sculpted.style.content(in: sculpted.panel.contentView?.bounds ?? .zero)
    try check(sculpted.favoriteButtons.prefix(sculpted.outerCount).allSatisfy { $0.region != nil && !$0.isHidden } &&
              inner.allSatisfy { $0.region == nil } && sculpted.innerToolbarHeight == remaining.toolbar(in: available.size).height,
              "only unplaced buttons contribute to inner rows and overflow")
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
    func neutral(_ look: Appearance) -> Bool {
        [look.paper, look.layer, look.ink, look.secondary, look.edge, look.accent, look.onAccent].allSatisfy {
            guard let color = $0.usingColorSpace(.sRGB) else { return false }
            return abs(color.redComponent - color.greenComponent) < 0.001 &&
                abs(color.greenComponent - color.blueComponent) < 0.001
        }
    }
    try check(neutral(.standard) && neutral(style) && style.current.hex == "5D7289" &&
              Appearance.tipRed.redComponent > Appearance.tipRed.greenComponent,
              "Light and Dark preserve their neutral controls and the red tip heart")
    style.english = true
    style.ivory = true
    func colorCode(_ color: NSColor) -> Int {
        guard let rgb = color.usingColorSpace(.sRGB) else { return -1 }
        return [rgb.redComponent, rgb.greenComponent, rgb.blueComponent].reduce(0) {
            ($0 << 8) | Int(($1 * 255).rounded())
        }
    }
    let palette = [style.paper, style.layer, style.ink, style.secondary, style.edge, style.accent]
    try check(!style.dark && style.ivory &&
              palette.map(colorCode) == [0xF7F3E8, 0xECE6D7, 0x302D26, 0x665F52, 0xD5CDBB, 0x302D26] &&
              colorCode(Appearance.tipRed) == 0xF2384F, "Ivory restores the original Mac colors and keeps the red heart")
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
    guard let controls = editor.window?.contentView?.subviews.filter({ !($0 is PaperGlass) }),
          let apply = controls.compactMap({ $0 as? NSButton }).first(where: { $0.title == "应用" }),
          let lang = controls.compactMap({ $0 as? NSSegmentedControl }).first(where: { $0.label(forSegment: 0) == "中文" }) else {
        throw OutlineError.invalid
    }
    func checkStudioLayout(_ english: Bool) throws {
        let buttons = controls.compactMap { $0 as? StudioButton }
        let groups = controls.compactMap { $0 as? NSSegmentedControl }
        guard let bounds = editor.window?.contentView?.bounds,
              let preview = controls.first(where: { $0.frame.height > 200 }),
              let defaults = buttons.first(where: { $0.title == (english ? "Restore Defaults" : "恢复默认") }),
              let cancel = buttons.first(where: { $0.title == (english ? "Cancel" : "取消") }),
              let theme = groups.first(where: { $0.label(forSegment: 0) == (english ? "Light" : "明亮") })
        else { throw OutlineError.invalid }
        try check(preview.toolTip == nil && defaults.frame.minY > preview.frame.maxY && defaults.frame.maxX == preview.frame.maxX &&
                  theme.frame.maxY < preview.frame.minY && theme.frame.minX == preview.frame.minX &&
                  theme.frame.size == lang.frame.size && theme.frame.maxX < lang.frame.minX &&
                  lang.frame.maxX < cancel.frame.minX && cancel.frame.maxX < apply.frame.minX &&
                  apply.frame.maxX == preview.frame.maxX &&
                  [lang.frame, cancel.frame, apply.frame].allSatisfy { $0.midY == theme.frame.midY },
                  "restore sits above preview and both equal groups align with Cancel and Apply")
        let heading = controls.compactMap { $0 as? NSImageView }.first
        try check(editor.window?.titleVisibility == .hidden && heading?.image != nil &&
                  heading?.toolTip == (english ? "Make It Mine" : "皮肤") &&
                  buttons.allSatisfy { $0.symbolName != nil && $0.toolTip == $0.title && !$0.title.isEmpty } &&
                  theme.label(forSegment: 2) == (english ? "Ivory" : "米白") &&
                  groups.allSatisfy { group in
                      (0..<group.segmentCount).allSatisfy { group.toolTip(forSegment: $0) == group.label(forSegment: $0) }
                  }, "localized icons preserve action names, Ivory theme and segment hints")
        func fits(_ title: String, _ width: CGFloat) -> Bool {
            let font = NSFont.systemFont(ofSize: 13)
            return (title as NSString).size(withAttributes: [.font: font]).width + 8 <= width
        }
        try check(controls.allSatisfy { a in
            bounds.contains(a.frame) && controls.allSatisfy { b in a === b || !a.frame.intersects(b.frame) }
        } && buttons.allSatisfy { fits($0.title, $0.frame.width) } && groups.allSatisfy { group in
            (0..<group.segmentCount).allSatisfy {
                fits(group.label(forSegment: $0) ?? "", group.frame.width / CGFloat(group.segmentCount))
            }
        }, "compact appearance controls and localized labels fit, English = \(english)")
    }
    try checkStudioLayout(false)
    try check(readable(apply) && readable(lang), "dark studio button and segment labels contrast with their backgrounds")
    lang.selectedSegment = 1
    lang.sendAction(lang.action, to: lang.target)
    try check(editor.window?.title == "Lefty" && apply.title == "Apply" &&
              lang.label(forSegment: 0) == "Chinese" && !restored.english, "instant local language preview")
    try checkStudioLayout(true)
    guard let themes = controls.compactMap({ $0 as? StudioSegments }).first(where: {
        $0.segmentCount == 3 && $0.label(forSegment: 2) == "Ivory"
    })
    else { throw OutlineError.invalid }
    themes.selectedSegment = 2
    themes.sendAction(themes.action, to: themes.target)
    try check(editor.window?.backgroundColor == style.paper && themes.style.layer == style.layer &&
              themes.style.ink == style.ink && restored.dark, "Ivory previews immediately without changing the saved theme")
    editor.close()
    let englishStudio = AppearanceStudio(style: style) { _ in }
    try check(englishStudio.window?.title == "Lefty" && englishStudio.window?.backgroundColor == style.paper,
              "English Ivory editor renders without applying or saving preferences")
    let fields = englishStudio.window?.contentView?.subviews.compactMap { $0 as? NSTextField } ?? []
    try check(fields.allSatisfy { !$0.isEditable }, "Ivory studio has no editable text fields")
    englishStudio.close()

    var keys = Shortcuts()
    keys[.annotate] = [KeyChord("F17")]
    let active = Set(keys.global.map(\.id))
    let guide = Tutorial(style: style, shortcuts: keys, active: active) {}
    defer { guide.close() }
    let actions = guide.contentView?.subviews.compactMap { $0 as? StudioButton } ?? []
    try check(guide.titleVisibility == .hidden && !actions.isEmpty &&
              actions.allSatisfy { $0.symbolName != nil && $0.toolTip == $0.title },
              "tutorial actions keep localized names while drawing symbols")
    for _ in 0..<6 { guide.advance() }
    try check(guide.detail.contains("F17") && guide.detail.contains("color"),
              "the annotation lesson includes the active binding and color choice")
    keys[.annotate] = []
    guide.configure(shortcuts: keys, active: active)
    try check(guide.stepIndex == 6 && !guide.detail.contains("F17") &&
              guide.detail.contains("Use E"), "clearing an annotation key keeps the focused result shortcut")
    keys.typingConfirmation = KeyChord("F18")
    guide.configure(shortcuts: keys, active: active)
    guide.advance()
    try check(guide.detail.contains("F18"), "typing lesson follows the confirmation key")
    keys.typingConfirmation = nil
    guide.configure(shortcuts: keys, active: active)
    try check(!guide.detail.contains("F18") && guide.detail.contains("Confirm typing"),
              "clearing confirmation retains the explicit button")
}
