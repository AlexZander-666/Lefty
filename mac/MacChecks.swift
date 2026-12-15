import AppKit

@MainActor
func macChecks(arguments: [String]) throws {
    func check(_ value: Bool, _ name: String) throws {
        guard value else { throw NSError(domain: "Mac", code: 1, userInfo: [NSLocalizedDescriptionKey: name]) }
        print("PASS \(name)")
    }

    // Exercise offscreen sample views only. No status item, hotkeys, user
    // settings, screen access, accessibility calls, or system clipboard.
    let desk = Desk(style: .standard)
    func snapshot(_ name: String, view: NSView? = nil) throws {
        guard let i = arguments.firstIndex(of: "--snapshots"), i + 1 < arguments.count,
              let surface = view ?? desk.panel.contentView else { return }
        let directory = URL(fileURLWithPath: arguments[i + 1], isDirectory: true)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        surface.layoutSubtreeIfNeeded()
        guard let bitmap = surface.bitmapImageRepForCachingDisplay(in: surface.bounds) else {
            throw CocoaError(.fileWriteUnknown)
        }
        surface.cacheDisplay(in: surface.bounds, to: bitmap)
        guard let png = bitmap.representation(using: .png, properties: [:]) else {
            throw CocoaError(.fileWriteUnknown)
        }
        try png.write(to: directory.appendingPathComponent(name + ".png"))
    }

    try check(desk.mode == .draft && desk.editor.string.isEmpty && !desk.panel.isVisible, "minimal initial draft")
    try check(desk.editor.frame.width >= 300 && desk.editor.frame.width <= desk.panel.frame.width,
              "editor tracks panel width")
    try snapshot("start")
    desk.insert("明天下午三点见。")
    // There is no AppKit event loop between these independent editing actions.
    desk.editor.undoManager?.removeAllActions()
    desk.editor.setSelectedRange(NSRange(location: 4, length: 2))
    desk.present(.correction)
    desk.tools.replacement.stringValue = "四点"
    desk.tools.update()
    try check(desk.editor.string == "明天下午三点见。" && desk.tools.suggestions.count == 1, "preview keeps draft")
    try snapshot("edit")
    desk.tools.apply(at: 0)
    try check(desk.editor.string == "明天下午四点见。", "confirmed replacement")
    desk.undoDraft()
    try check(desk.editor.string == "明天下午三点见。", "one-step undo")
    desk.present(.words, lines: ["北京大学", "上海", "DaVinci Resolve Studio"])
    desk.tools.query.stringValue = "bj"
    desk.tools.update()
    try check(desk.tools.suggestions.map(\.text) == ["北京大学"], "pinyin initials filter recognized words")
    try snapshot("words")
    desk.editor.setSelectedRange(NSRange(location: 0, length: 0))
    desk.tools.apply(at: 0)
    try check(desk.editor.string.hasPrefix("北京大学"), "insert selected OCR result")
    let saved = desk.editor.string
    desk.present(.input)
    for (index, name) in ["pinyin", "english", "handwriting", "symbols"].enumerated() {
        desk.input.showMode(index)
        if index == 0 { desk.input.key("n") }
        try check(desk.input.frame.width >= 300 && desk.input.frame.height == 250, "input layout \(name)")
        try snapshot(name)
    }
    desk.present(.draft)
    let selected = NSRange(location: 0, length: 4)
    desk.editor.setSelectedRange(selected)
    var english = Appearance.standard
    english.english = true
    english.ivory = true
    desk.applyAppearance(english)
    try check(desk.panel.title == "Luobi" && desk.editor.string == saved && desk.editor.selectedRange() == selected &&
              desk.style.paper != Appearance.standard.paper && !desk.style.dark, "English and ivory preserve the selected draft")
    try snapshot("ivory")
    desk.present(.correction)
    try check(desk.tools.query.placeholderString == "Find" && desk.tools.query.stringValue == "北京大学",
              "translated prompts preserve selection contents")
    try snapshot("edit-en")
    desk.present(.words, lines: ["北京大学", "Shanghai"])
    try check(desk.tools.suggestions.first?.label == "Insert all text", "localized OCR action")
    desk.present(.input)
    desk.input.showMode(0)
    desk.input.key("n")
    try snapshot("pinyin-en")
    desk.present(.draft)
    var dark = Appearance.standard
    dark.dark = true
    dark.current.shape = .bubble
    desk.applyAppearance(dark)
    try check(desk.panel.title == "落笔" && desk.style.dark && !desk.style.ivory &&
              desk.style.paper != english.paper && desk.editor.string == saved, "switch back to Chinese and dark")
    try snapshot("bubble")
    for pro in [false, true] {
        desk.style.switchPlan(pro: pro)
        desk.layoutDesk()
        try check(desk.editor.string == saved, "plan change retains draft")
    }
    let studio = AppearanceStudio(style: desk.style) { _ in }
    try snapshot("studio", view: studio.window?.contentView)
    studio.close()
    let bilingual = AppearanceStudio(style: english) { _ in }
    try snapshot("studio-en", view: bilingual.window?.contentView)
    bilingual.close()
    desk.editor.undoManager?.removeAllActions()
    desk.clearDraft()
    try check(desk.editor.string.isEmpty, "clear draft")
    desk.undoDraft()
    try check(desk.editor.string == saved, "undo clear")
    desk.hide()
    try check(!desk.panel.isVisible && desk.editor.string == saved, "hide preserves draft")
    try check(RegionSelection.sourceRect(CGRect(x: 20, y: 70, width: 220, height: 120), height: 720)
              == CGRect(x: 20, y: 530, width: 220, height: 120), "display-local capture coordinates")

    let sample = NSImage(size: NSSize(width: 660, height: 128), flipped: false) { rect in
        NSColor.white.setFill()
        rect.fill()
        ("Resolve Studio" as NSString).draw(at: NSPoint(x: 30, y: 24),
                       withAttributes: [.font: NSFont.systemFont(ofSize: 60), .foregroundColor: NSColor.black])
        return true
    }
    guard let image = sample.cgImage(forProposedRect: nil, context: nil, hints: nil) else {
        throw CocoaError(.fileReadUnknown)
    }
    let lines = try ScreenWords.recognize(image)
    try check(lines.joined().localizedCaseInsensitiveContains("Resolve"), "local Vision OCR on synthetic text")
    try appearanceChecks()
    try inputChecks()
    try simulationChecks()
    print("Luobi macOS self-test passed.")
}
