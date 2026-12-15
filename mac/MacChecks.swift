import AppKit
import Carbon.HIToolbox

@MainActor
func macChecks(arguments: [String]) throws {
    func check(_ value: Bool, _ name: String) throws {
        guard value else { throw NSError(domain: "Mac", code: 1, userInfo: [NSLocalizedDescriptionKey: name]) }
        print("PASS \(name)")
    }

    // Exercise offscreen sample views only. No status item, hotkeys, user
    // settings, screen access, accessibility calls, or system clipboard.
    let desk = Desk(style: .standard)
    func fullSuggestionRows(_ tools: DraftTools, count: Int) -> Bool {
        tools.layoutSubtreeIfNeeded()
        guard let list = tools.subviews.compactMap({ $0 as? NSScrollView }).first,
              let document = list.documentView else { return false }
        let visible = list.contentView.bounds
        let rows = document.subviews.filter { visible.intersects($0.frame) }
        return visible.height == CGFloat(count * 35) && visible.maxY == document.bounds.maxY &&
               rows.count == min(count, document.subviews.count) &&
               rows.allSatisfy { $0.frame.minY >= visible.minY && $0.frame.maxY <= visible.maxY }
    }
    // This guard applies only to synthetic English fixtures. User drafts, real
    // OCR output and explicitly chosen Pinyin candidates must remain verbatim.
    func containsHan(_ view: NSView) -> Bool {
        guard !view.isHidden else { return false }
        var labels = [view.toolTip ?? ""]
        if let field = view as? NSTextField { labels += [field.stringValue, field.placeholderString ?? ""] }
        if let text = view as? NSTextView { labels.append(text.string) }
        if let button = view as? NSButton { labels.append(button.title) }
        if let segments = view as? NSSegmentedControl {
            for index in 0..<segments.segmentCount { labels.append(segments.label(forSegment: index) ?? "") }
        }
        return labels.joined().unicodeScalars.contains(where: { (0x3400...0x9FFF).contains($0.value) })
            || view.subviews.contains(where: containsHan)
    }
    func snapshot(_ name: String, view: NSView? = nil) throws {
        guard let surface = view ?? desk.panel.contentView else { throw CocoaError(.fileReadUnknown) }
        if name.hasSuffix("-en") || name.hasSuffix("ivory") || name == "english" {
            try check(!containsHan(surface), "English-only interface fixture \(name)")
        }
        guard let i = arguments.firstIndex(of: "--snapshots"), i + 1 < arguments.count else { return }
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
    let defaults = Shortcuts()
    try check(defaults.all.map(\.label) == ["⌃1", "⌃2", "⌃3", "⌃4", "⌃S"] &&
              defaults.problem(.standard) == nil && LocalShortcut.allCases.compactMap({ defaults.local($0)?.label }) == ["⌃W", "⌃R", "⌃Q"],
              "one-hand Control shortcuts for global, save and panel actions")
    var priorKeys = defaults
    priorKeys.save = KeyChord("W")
    priorKeys.write = KeyChord("Q")
    let priorData = try JSONEncoder().encode(priorKeys)
    try check(Shortcuts.decode(priorData) == priorKeys && priorKeys.local(.appearance) == nil &&
              priorKeys.local(.input) == nil && priorKeys.problem(.standard) != nil &&
              priorKeys.problem(.standard, keeping: priorKeys) == nil,
              "legacy custom chords win over new local defaults but new collisions are rejected")
    func sendControl(_ key: KeyChord, to panel: NSPanel) throws {
        guard let event = NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [.control],
                                           timestamp: 0, windowNumber: panel.windowNumber, context: nil,
                                           characters: key.name.lowercased(), charactersIgnoringModifiers: key.name.lowercased(),
                                           isARepeat: false, keyCode: UInt16(key.code)) else { throw OutlineError.invalid }
        panel.sendEvent(event)
    }
    let workspaceKeys = Desk(style: .standard)
    try sendControl(KeyChord("Q"), to: workspaceKeys.panel)
    try check(workspaceKeys.mode == .input, "AppKit Control Q opens input tools")
    for index in [1, 2, 3, 0] {
        try sendControl(KeyChord("Q"), to: workspaceKeys.panel)
        try check(workspaceKeys.mode == .input && workspaceKeys.input.selectedMode == index,
                  "Control Q cycles input modes in tab order \(index)")
    }
    workspaceKeys.input.key("n")
    try sendControl(KeyChord("Q"), to: workspaceKeys.panel)
    try check(workspaceKeys.input.hasPendingInput && workspaceKeys.input.selectedMode == 0,
              "Control Q preserves pending Pinyin")
    workspaceKeys.panel.cancelOperation(nil)
    try check(workspaceKeys.mode == .draft, "Escape returns to the draft")
    try sendControl(KeyChord("R"), to: workspaceKeys.panel)
    try check(workspaceKeys.mode == .correction, "AppKit Control R opens revision")
    try sendControl(KeyChord("R"), to: workspaceKeys.panel)
    try check(workspaceKeys.mode == .draft && !workspaceKeys.panel.isVisible, "AppKit Control R closes revision offscreen")
    var custom = defaults
    custom.write = KeyChord("D", UInt32(controlKey | shiftKey))
    custom.recent = KeyChord("5", UInt32(cmdKey | optionKey))
    custom.save = KeyChord("F", UInt32(optionKey))
    let encoded = try JSONEncoder().encode(custom)
    try check(Shortcuts.decode(encoded) == custom && Shortcuts.decode(Data([0])) == defaults,
              "custom bindings round-trip and damaged preferences recover")
    var duplicate = custom
    duplicate.scan = custom.save
    try check(duplicate.problem(.standard) != nil && !KeyChord("A", 0).valid &&
              !KeyChord("B", UInt32(shiftKey)).valid && !KeyChord("AA").valid, "reject duplicate or unmodified shortcuts")
    var registry = RegisteredKeys<UInt32>()
    var released: [UInt32] = []
    _ = registry.change(defaults, register: { $0.id }, release: { released.append($0) })
    let original = registry.active
    let conflict = registry.change(custom, register: { $0 == custom.recent ? nil : $0.id },
                                   release: { released.append($0) })
    try check(conflict == custom.recent && original == registry.active && released == [custom.write.id],
              "conflict rolls back staged keys and retains original handles")
    var swapped = defaults
    swapped.write = defaults.recent
    swapped.recent = defaults.write
    let result = registry.change(swapped, register: { _ in nil }, release: { released.append($0) })
    try check(result == nil && registry.active == original, "swap two hotkeys without re-registering")
    let updated = registry.change(custom, register: { $0.id }, release: { released.append($0) })
    try check(updated == nil && registry.active.count == 4 && registry.active[custom.save.id] == nil,
              "save stays local to the quick editor")
    for english in [false, true] {
        for theme in 0...2 {
            var style = Appearance.standard
            style.english = english
            style.dark = theme == 1
            style.ivory = theme == 2
            var dismissed = 0
            let tour = Tutorial(style: style, shortcuts: custom, active: Set(registry.active.keys)) { dismissed += 1 }
            guard let surface = tour.contentView else { throw OutlineError.invalid }
            try check(!tour.isVisible && tour.stepIndex == 0 && tour.backgroundColor == style.paper &&
                      tour.command.stringValue.contains(custom.write.label) && tour.detail.stringValue.contains(custom.save.label),
                      "tour opens with configured write and save keys, English = \(english), theme = \(theme)")
            tour.goBack()
            tour.advance()
            try check(tour.stepIndex == 1 && tour.command.stringValue.contains(custom.recent.label),
                      "tour clamps first step and shows current history shortcut")
            tour.switchLanguage()
            try check(tour.stepIndex == 1 && tour.title == (english ? "纸波纹 · 新手教程" : "Zephyr · Getting Started"),
                      "switch tour language without advancing")
            tour.switchLanguage()
            let actions = surface.subviews.compactMap { $0 as? StudioButton }.filter { !$0.isHidden }
            try check(actions.count >= 4 && actions.allSatisfy { button in
                guard let image = button.bitmapImageRepForCachingDisplay(in: button.bounds) else { return false }
                button.cacheDisplay(in: button.bounds, to: image)
                var low: CGFloat = 1, high: CGFloat = 0
                for x in image.pixelsWide / 5 ..< image.pixelsWide * 4 / 5 {
                    for y in image.pixelsHigh / 4 ..< image.pixelsHigh * 3 / 4 {
                        guard let color = image.colorAt(x: x, y: y)?.usingColorSpace(.sRGB),
                              color.alphaComponent > 0.95 else { continue }
                        low = min(low, color.greenComponent)
                        high = max(high, color.greenComponent)
                    }
                }
                return high - low > 0.4
            }, "tutorial actions have legible labels on opaque backgrounds")
            tour.goBack()
            for step in 0..<6 {
                guard tour.stepIndex == step, !english || !containsHan(surface),
                      surface.subviews.allSatisfy({ surface.bounds.contains($0.frame) }),
                      tour.detail.cell?.cellSize(forBounds: tour.detail.bounds).height ?? .infinity <= tour.detail.bounds.height,
                      try tour.hasDistinctDemoFrames() else { throw OutlineError.invalid }
                if theme == 0 || step == 5 {
                    try snapshot("tour-\(theme)-\(step + 1)-\(english ? "en" : "zh")", view: surface)
                }
                tour.advance()
            }
            try check(dismissed == 1, "six animated examples fit and finish once, English = \(english), theme = \(theme)")
        }
    }
    var skipped = 0
    let replay = Tutorial(style: .standard, shortcuts: custom, active: []) { skipped += 1 }
    try check(replay.stepIndex == 0 && replay.command.stringValue.contains("菜单栏") &&
              !replay.command.stringValue.contains(custom.write.label), "replay starts at first step and avoids unavailable shortcuts")
    replay.cancelOperation(nil)
    try check(skipped == 1, "Escape dismisses without stepping through the tutorial")
    var applied: Shortcuts?
    let editor = ShortcutEditor(style: .standard, current: custom) { applied = $0; return nil }
    try check(editor.read() == custom, "hotkey editor displays all modifiers and keys")
    editor.display(duplicate)
    editor.commit()
    try check(applied == nil, "shortcut editor blocks duplicate assignments")
    editor.resetKeys()
    try check(editor.read() == defaults, "restore left-hand defaults")
    func verifyShortcutSurface(_ controller: ShortcutEditor) throws {
        guard let view = controller.window?.contentView,
              let image = view.bitmapImageRepForCachingDisplay(in: view.bounds) else {
            throw CocoaError(.fileReadUnknown)
        }
        view.layoutSubtreeIfNeeded()
        view.cacheDisplay(in: view.bounds, to: image)
        func pixel(_ x: Int, _ y: Int) -> NSColor? {
            image.colorAt(x: x * image.pixelsWide / 540, y: y * image.pixelsHigh / 404)?.usingColorSpace(.sRGB)
        }
        let differences = [80, 324].map { y in
            abs((pixel(161, y)?.brightnessComponent ?? 0) - (pixel(230, y)?.brightnessComponent ?? 0))
        }
        try check((pixel(5, 5)?.alphaComponent ?? 0) > 0.98 &&
                  (differences.max() ?? 0) > 0.5, "opaque shortcut panel with contrasting modifier states")
    }
    try verifyShortcutSurface(editor)
    try snapshot("shortcuts", view: editor.window?.contentView)
    editor.commit()
    try check(applied == defaults, "shortcut editor commits only after Apply")
    let quick = Quick(style: .standard)
    try check(LuobiMark.installed && LuobiMark.template(21, label: "Zephyr")?.isTemplate == true,
              "bundled Zephyr template for the input and status bar")
    try check(!quick.hasDraft && quick.panel.contentView is NSVisualEffectView && quick.mode == .write,
              "quick launch uses a native glass editor")
    try snapshot("quick", view: quick.panel.contentView)
    var studioCalls = 0
    var workspaceCalls = 0
    quick.openWorkspace = { workspaceCalls += 1 }
    quick.editor.string = "keep"
    try sendControl(KeyChord("Q"), to: quick.panel)
    try check(workspaceCalls == 1 && quick.editor.string == "keep" && quick.history.isEmpty,
              "Control Q opens the workspace without saving or clearing Quick Note")
    quick.editor.string = ""
    quick.openStudio = { studioCalls += 1 }
    try sendControl(KeyChord("W"), to: quick.panel)
    try check(studioCalls == 1 && !quick.key(43, modifiers: [.command]) &&
              !quick.key(36, modifiers: [.control]) && !quick.key(76, modifiers: [.command]),
              "AppKit Control W opens appearance without the old aliases")
    quick.shortcuts = priorKeys
    quick.editor.string = "old"
    try sendControl(KeyChord("W"), to: quick.panel)
    try check(studioCalls == 1 && quick.history == ["old"], "legacy custom save overrides Control W")
    quick.clear()
    quick.prepare(.write)
    quick.shortcuts = defaults
    quick.editor.string = "草稿"
    try check(quick.key(UInt16(kVK_ANSI_S), modifiers: [.control]) && quick.history == ["草稿"],
              "Control S saves a quick note")
    quick.shortcuts = custom
    quick.editor.string = "保存"
    try check(!quick.key(UInt16(kVK_ANSI_S), modifiers: [.control]) &&
              quick.key(UInt16(kVK_ANSI_F), modifiers: [.option]) && quick.history.first == "保存",
              "custom save replaces Control S")
    quick.clear()
    quick.shortcuts = defaults
    quick.prepare(.write)
    quick.editor.string = "不应丢失"
    quick.hide()
    quick.prepare(.write)
    try check(quick.hasDraft && quick.editor.string == "不应丢失" && quick.history.isEmpty, "Escape preserves unsaved quick text")
    try sendControl(defaults.save, to: quick.panel)
    try check(quick.history == ["不应丢失"] &&
              quick.editor.string.isEmpty && quick.hasDraft, "Control S saves in memory and clears editor")
    quick.editor.string = "  "
    try sendControl(defaults.save, to: quick.panel)
    try check(quick.history.count == 1 && quick.editor.string == "  ", "empty records are not saved")
    let long = String(repeating: "👋", count: 16384)
    quick.editor.string = long
    quick.submit()
    try check(quick.history.count == 1 && quick.editor.string == long, "UTF-16 limit rejects without truncating")
    quick.editor.string = String(long.dropLast()) + "a"
    quick.submit()
    try check(quick.history.first?.utf16.count == 32767, "maximum quick record accepted")
    for i in 1...52 {
        quick.editor.string = "记录 \(i)"
        _ = quick.key(UInt16(defaults.save.code), modifiers: [.control])
    }
    try check(quick.history.count == 50 && quick.history.last == "记录 3", "everyone gets 50 recents, newest first")
    quick.prepare(.recent)
    quick.wheel(-4, precise: false)
    try check(quick.selected == 1, "one wheel event advances one entry")
    _ = quick.key(126, modifiers: [])
    for _ in 0..<55 { _ = quick.key(125, modifiers: []) }
    try check(quick.selected == 49, "keyboard history navigation stops at last item")
    var copied = ""
    quick.copy = { copied = $0; return false }
    _ = quick.key(36, modifiers: [])
    try check(copied == "记录 3" && quick.history.count == 50, "copy failure retains recents")
    quick.copy = { copied = $0; return true }
    _ = quick.key(126, modifiers: [])
    _ = quick.key(36, modifiers: [])
    try check(copied == "记录 4" && quick.history.count == 50, "Return copies selected text only")
    let look = AppearanceStudio(style: quick.style) { quick.apply($0) }
    guard let controls = look.window?.contentView?.subviews,
          let hex = controls.compactMap({ $0 as? NSTextField }).first(where: { $0.isEditable }) else {
        throw OutlineError.invalid
    }
    try check(controls.compactMap { $0 as? NSSegmentedControl }.count == 3 && hex.isEnabled &&
              controls.compactMap { $0 as? NSButton }.contains { $0.title == "导入素描…" && $0.isEnabled },
              "studio offers language, theme, shape, color and import without plans")
    hex.stringValue = "#45807A"
    look.commit()
    try check(quick.style.current.hex == "45807A" && quick.history.count == 50 && quick.history.last == "记录 3",
              "customizing the accent retains all recent notes")
    var ivory = Appearance.standard
    ivory.ivory = true
    ivory.english = true
    let keysEnglish = ShortcutEditor(style: ivory, current: custom) { _ in nil }
    try snapshot("shortcuts-en", view: keysEnglish.window?.contentView)
    keysEnglish.close()
    quick.apply(ivory)
    try check(quick.history.count == 50 && quick.history.last == "记录 3", "changing theme retains all notes")
    quick.clear()
    quick.prepare(.write)
    try snapshot("quick-ivory", view: quick.panel.contentView)
    for line in ["Check print layout", "Team meeting on Friday at four", "Pick up the studio keys", "Confirm next week’s itinerary", "Call Alex"] {
        quick.editor.string = line
        quick.submit()
    }
    quick.prepare(.recent)
    quick.wheel(-42, precise: true)
    try check(quick.selected == 1 && quick.history.count == 5, "trackpad advances one item")
    try snapshot("recent-ivory", view: quick.panel.contentView)
    var night = Appearance.standard
    night.dark = true
    let nightKeys = ShortcutEditor(style: night, current: defaults) { _ in nil }
    try verifyShortcutSurface(nightKeys)
    try snapshot("shortcuts-dark", view: nightKeys.window?.contentView)
    nightKeys.close()
    quick.apply(night)
    try snapshot("recent-dark", view: quick.panel.contentView)
    quick.clear()
    try check(!quick.hasDraft && quick.history.isEmpty && quick.selected == 0, "clear all recents")
    try snapshot("recent-empty", view: quick.panel.contentView)
    quick.prepare(.write)
    try snapshot("quick-dark", view: quick.panel.contentView)
    desk.insert("明天下午三点见。")
    // There is no AppKit event loop between these independent editing actions.
    desk.editor.undoManager?.removeAllActions()
    desk.editor.setSelectedRange(NSRange(location: 4, length: 2))
    desk.present(.correction)
    desk.tools.replacement.stringValue = "四点"
    desk.tools.update()
    try check(desk.editor.string == "明天下午三点见。" && desk.tools.suggestions.count == 1, "preview keeps draft")
    try check(desk.tools.suggestions.first?.label.contains("…") == false && fullSuggestionRows(desk.tools, count: 3),
              "short preview has no ellipsis and the editor fits three rows")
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
    for (index, name) in ["pinyin", "latin-zh", "handwriting", "symbols"].enumerated() {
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
    try check(desk.panel.title == "Zephyr" && desk.editor.string == saved && desk.editor.selectedRange() == selected &&
              desk.style.paper != Appearance.standard.paper && !desk.style.dark, "English and ivory preserve the selected draft")
    desk.present(.correction)
    try check(desk.tools.query.placeholderString == "Find" && desk.tools.query.stringValue == "北京大学",
              "translated prompts preserve selection contents")
    desk.present(.draft)
    let englishDesk = Desk(style: english)
    let sampleText = "Check the draft before lunch."
    englishDesk.insert(sampleText)
    try snapshot("ivory", view: englishDesk.panel.contentView)
    englishDesk.editor.setSelectedRange((sampleText as NSString).range(of: "draft"))
    englishDesk.present(.correction)
    englishDesk.tools.replacement.stringValue = "outline"
    englishDesk.tools.update()
    let preview = englishDesk.tools.suggestions.first
    try check(preview?.label.contains("draft before…") == true && preview?.label.contains("outline before…") == true &&
              preview?.label.contains("lunc") == false && preview?.text == "outline" && englishDesk.editor.string == sampleText,
              "truncated preview uses a word boundary and leaves the draft intact")
    let glyphs = String(repeating: "👩‍💻", count: 13)
    try check(DraftTools.previewContext(glyphs, before: true) == "…" + String(glyphs.suffix(12)) &&
              DraftTools.previewContext(glyphs, before: false) == String(glyphs.prefix(12)) + "…",
              "both preview edges preserve composed characters")
    try snapshot("edit-en", view: englishDesk.panel.contentView)
    let at = NSRange(location: 3, length: 0)
    let word = NSRange(location: 3, length: 4)
    try check(DraftTools.punctuation(in: "onetwo", range: at, wrap: false, english: true) == ", " &&
              DraftTools.punctuation(in: "one two", range: at, wrap: false, english: true) == "," &&
              DraftTools.punctuation(in: "onenotetwo", range: word, wrap: true, english: true) == " (note) " &&
              DraftTools.punctuation(in: "onenotetwo", range: word, wrap: true, english: false) == "（note）",
              "language-aware correction punctuation and spacing")
    englishDesk.present(.words, lines: ["Workshop notes", "Presentation slides"])
    try check(englishDesk.tools.suggestions.first?.label == "Insert all text", "localized OCR action")
    try check(englishDesk.tools.suggestions.count > 4 && fullSuggestionRows(englishDesk.tools, count: 4),
              "OCR starts on four complete rows with further results available")
    try snapshot("words-en", view: englishDesk.panel.contentView)
    englishDesk.present(.input)
    try snapshot("english", view: englishDesk.panel.contentView)
    for (mode, name) in [(0, "pinyin-en"), (2, "ink-en"), (3, "symbols-en")] {
        englishDesk.input.showMode(mode)
        try snapshot(name, view: englishDesk.panel.contentView)
    }
    englishDesk.hide()
    var dark = Appearance.standard
    dark.dark = true
    dark.current.shape = .bubble
    desk.applyAppearance(dark)
    try check(desk.panel.title == "纸波纹" && desk.style.dark && !desk.style.ivory &&
              desk.style.paper != english.paper && desk.editor.string == saved, "switch back to Chinese and dark")
    try snapshot("bubble")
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
    let lines = try ScreenWords.recognize(image, english: true)
    try check(lines.joined().localizedCaseInsensitiveContains("Resolve"), "local Vision OCR on synthetic text")
    try appearanceChecks()
    try inputChecks()
    try check(Pinyin.find("zhibowen").first?.text == "纸波纹", "Zephyr appears in the local pinyin dictionary")
    try simulationChecks()
    print("Zephyr macOS self-test passed.")
}
