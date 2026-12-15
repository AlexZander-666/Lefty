import AppKit
import Carbon.HIToolbox
import CoreImage

@MainActor
func macChecks(arguments: [String]) throws {
    func check(_ value: Bool, _ name: String) throws {
        guard value else { throw NSError(domain: "Mac", code: 1, userInfo: [NSLocalizedDescriptionKey: name]) }
        print("PASS \(name)")
    }

    // Exercise offscreen sample views only. No microphone, downloads, status item, hotkeys, user
    // settings, screen access, accessibility calls, or system clipboard.
    let updateJSON = """
    {"tag_name":"v1.10","draft":false,"prerelease":false,"assets":[
        {"name":"ZBW-v1.10-win-x64.zip","id":7,"size":3},
        {"name":"ZBW-v1.10-macos-universal.zip","id":8,"size":3,
         "digest":"sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"}]}
    """
    func update(_ json: String, _ current: String = "1.9.9") throws -> MacUpdate? {
        try MacUpdate.available(in: Data(json.utf8), current: current)
    }
    guard let package = try update(updateJSON) else { throw OutlineError.invalid }
    try check(package.id == 8 && package.name == "ZBW-v1.10-macos-universal.zip", "numeric update and exact Mac package")
    try check(try update(updateJSON, "1.10.0") == nil && update(updateJSON, "2.0") == nil,
              "equal and older releases never prompt for download")
    try check(try update(updateJSON.replacingOccurrences(of: "v1.10", with: "v1.10.1")
        .replacingOccurrences(of: "\"v1.10.1\"", with: "\"1.10.1\""), "1.10") != nil, "patch update without v prefix")
    for (from, to) in [("v1.10", "v1.10-rc.1"), ("v1.10", "v1.010"), ("false", "true"),
                       ("macos", "../macos"), ("sha256:", "md5:"), ("\"size\":3", "\"size\":1073741825")] {
        try check((try? update(updateJSON.replacingOccurrences(of: from, with: to))) == nil,
                  "ignore unsafe or unsupported update metadata \(to)")
    }
    do {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: false)
        defer { try? FileManager.default.removeItem(at: folder) }
        func save(_ payload: String) throws -> URL {
            try package.save(in: folder) { write in try write(Data(payload.utf8)) }
        }
        for invalid in ["ab", "bad", "abcd"] {
            let rejected = (try? save(invalid)) == nil
            let files = try FileManager.default.contentsOfDirectory(atPath: folder.path)
            try check(rejected && files.isEmpty, "discard interrupted or corrupt updates")
        }
        let zip = try save("abc")
        try check(zip.lastPathComponent == package.name && (try? Data(contentsOf: zip)) == Data("abc".utf8),
                  "save verified update ZIP")
        try Data("keep".utf8).write(to: zip)
        try check((try? save("abc")) == nil && (try? Data(contentsOf: zip)) == Data("keep".utf8),
                  "do not overwrite downloads")
    }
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
    // OCR output and dictated content must remain verbatim.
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
    try check(defaults.all.map(\.label) == ["⌃1", "⌃2", "⌃3", "⌃4", "⌃S", "⌃⇧A"] &&
              defaults.problem(.standard) == nil && LocalShortcut.allCases.compactMap({ defaults.local($0)?.label }) == ["⌃W", "⌃R", "⌃Q"],
              "one-hand Control shortcuts for global, save and panel actions")
    let catalog = VoiceFile.catalog
    try check(Set(catalog.map(\.id)).isSuperset(of: ["arm", "intel", "qwen", "nano5", "nano8", "full"]) &&
              catalog.allSatisfy { $0.sha256.count == 64 && $0.url.scheme == "https" && $0.size > 0 },
              "pinned offline speech downloads")
    do {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: false)
        defer { try? FileManager.default.removeItem(at: folder) }
        let fixture = VoiceFile(id: "sample", name: "sample.bin", url: folder, size: 3,
                                sha256: "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")
        let source = folder.appendingPathComponent("import")
        try Data("abc".utf8).write(to: source)
        try fixture.install(source, in: folder)
        try Data("bad".utf8).write(to: source)
        var rejected = false
        do { try fixture.install(source, in: folder) } catch VoiceError.invalidFile { rejected = true }
        let kept = try Data(contentsOf: fixture.path(in: folder))
        try check(rejected && fixture.present(in: folder) && kept == Data("abc".utf8),
                  "speech file integrity check preserves previous model after corrupt import")
    }
    try check(VoiceSelection(model: "dual", language: "en").resolved == "nano8" &&
              VoiceSelection(model: "dual", language: "auto").resolved == "qwen" &&
              VoiceSelection(model: "nano5", language: "zh").resolved == "nano5",
              "voice language selects one local model")
    let recording = VoicePCM.Recording([Float](repeating: 0.25, count: 24000), rate: 48000)
    let wav = try recording.consume()
    try check((try? recording.consume()) == nil, "raw samples are discarded after WAV conversion")
    let pcmLength = wav[40..<44].reversed().reduce(0) { $0 * 256 + Int($1) }
    try check(wav.starts(with: Data("RIFF".utf8)) && wav[24] == 0x80 && wav[25] == 0x3e &&
              wav[34] == 16 && abs(wav.count - 16044) < 256 && pcmLength == wav.count - 44,
              "speech captured at 48 kHz becomes 16 kHz mono PCM in memory")
    try check((try? VoicePCM.wav([Float](repeating: 0, count: 8000), rate: 16000)) == nil &&
              (try? VoicePCM.wav([Float](repeating: 0.2, count: 8000 * VoicePCM.limit + 1), rate: 8000)) == nil,
              "silence and overlong recordings never reach the speech helper")
    let voiceDraft = Quick(style: .standard)
    voiceDraft.panel.makeFirstResponder(voiceDraft.editor)
    voiceDraft.editor.string = "A👋B"
    voiceDraft.editor.setSelectedRange(NSRange(location: 1, length: 2))
    let target = VoiceTarget(voiceDraft.editor)
    try check(target.matches(voiceDraft.editor), "voice target includes UTF-16 selection")
    voiceDraft.editor.setSelectedRange(NSRange(location: 0, length: 0))
    try check(!target.matches(voiceDraft.editor), "moved caret requires speech preview")
    voiceDraft.editor.setSelectedRange(target.range)
    try check(VoiceTarget.insert("你好", into: voiceDraft.editor) && voiceDraft.editor.string == "A你好B",
              "speech replaces the original selection")
    voiceDraft.editor.undoManager?.undo()
    try check(voiceDraft.editor.string == "A👋B" && !VoiceTarget.insert(String(repeating: "x", count: 32768), into: voiceDraft.editor),
              "speech edit undoes in one step and respects note size")
    let oldKeys = Data(#"{"write":{"name":"A","mask":4608},"recent":{"name":"2","mask":4096},"workspace":{"name":"3","mask":4096},"scan":{"name":"4","mask":4096},"save":{"name":"S","mask":4096}}"#.utf8)
    let migrated = Shortcuts.decode(oldKeys)
    try check(migrated.write == defaults.voice && migrated.localVoice == nil && migrated.problem(.standard, keeping: migrated) == nil,
              "old global voice chord keeps priority over the new local default")
    var priorKeys = defaults
    priorKeys.save = KeyChord("W")
    priorKeys.write = KeyChord("Q")
    let priorData = try JSONEncoder().encode(priorKeys)
    try check(Shortcuts.decode(priorData) == priorKeys && priorKeys.local(.appearance) == nil &&
              priorKeys.local(.workspace) == nil && priorKeys.problem(.standard) != nil &&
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
    try check(workspaceKeys.voice.button.toolTip?.contains("⌃⇧A") == true && workspaceKeys.mode == .draft,
              "workspace exposes local voice shortcut without recording at startup")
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
            let updates = UpdatePanel(style: style, current: "1.9.9")
            updates.offer(package)
            guard let updateView = updates.window?.contentView else { throw OutlineError.invalid }
            let updateActions = updateView.subviews.compactMap { $0 as? StudioButton }
            try check(updates.window?.backgroundColor == style.paper && updates.window?.isVisible == false &&
                      updateActions.count == 3 && updateActions.allSatisfy { $0.isEnabled && updateView.bounds.contains($0.frame) },
                      "localized update offer without network access")
            try snapshot("updates-\(theme)-\(english ? "en" : "zh")", view: updateView)
            let packs = VoicePacks(style: style, selection: VoiceSelection(model: "qwen", language: "auto"), fixture: true)
            guard let voiceView = packs.window?.contentView else { throw OutlineError.invalid }
            let packActions = voiceView.subviews.compactMap { $0 as? StudioButton }
            try check(packs.window?.backgroundColor == style.paper && packs.window?.isVisible == false &&
                      packActions.count == 8 && packActions.filter(\.isEnabled).count == 5 &&
                      packActions.allSatisfy { voiceView.bounds.contains($0.frame) },
                      "speech settings follow theme without making requests")
            try snapshot("dictation-\(theme)-\(english ? "en" : "zh")", view: voiceView)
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
            image.colorAt(x: x * image.pixelsWide / 540, y: y * image.pixelsHigh / 448)?.usingColorSpace(.sRGB)
        }
        let differences = [80, 368].map { y in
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
    let leftScreen = CGRect(x: -1600, y: 140, width: 1600, height: 900)
    let placement = LaunchMark.placement(on: leftScreen)
    try check(LaunchMark.make(on: leftScreen, reduceMotion: true) == nil,
              "reduced motion skips the launch window")
    guard let logo = LaunchMark.make(on: leftScreen, reduceMotion: false) else { throw OutlineError.invalid }
    try check(!logo.isVisible && !logo.canBecomeKey && !logo.canBecomeMain && logo.ignoresMouseEvents &&
              !logo.isOpaque && !logo.hasShadow && logo.title.isEmpty &&
              placement.midX == leftScreen.midX && placement.midY == leftScreen.midY,
              "transparent launch logo centers on the selected display without taking focus")
    try check(logo.checkTimeline(), "launch fades in, sweeps, and fades out in 1.6 seconds")
    try check(LaunchMark.editorOpacity(at: 1.1) == 0 && LaunchMark.editorOpacity(at: 1.35) == 0.5 &&
              LaunchMark.editorOpacity(at: 1.6) == 1, "the quick window fades in as the logo fades away")
    quick.prepareLaunch(logo)
    try check(quick.launching && quick.panel.alphaValue == 0 && quick.panel.ignoresMouseEvents,
              "the editor stays transparent while the logo is active")
    try check(!quick.key(0, modifiers: []) && !quick.launching &&
              quick.panel.alphaValue == 1 && !quick.panel.ignoresMouseEvents,
              "typing cancels the logo without consuming the first key")
    quick.prepareLaunch(logo)
    quick.hide()
    quick.prepare(.write)
    try check(!quick.launching && quick.panel.alphaValue == 1, "hidden launch never replays")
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
    desk.tools.query.stringValue = "beijing"
    desk.tools.update()
    try check(desk.tools.suggestions.map(\.text) == ["北京大学"], "full Pinyin works after filtering by initials")
    desk.tools.query.stringValue = "bj"
    desk.tools.update()
    try snapshot("words")
    desk.editor.setSelectedRange(NSRange(location: 0, length: 0))
    desk.tools.apply(at: 0)
    try check(desk.editor.string.hasPrefix("北京大学"), "insert selected OCR result")
    let saved = desk.editor.string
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
    englishDesk.present(.words, lines: ["Workshop notes", "Workshop notes", "Workshop"])
    englishDesk.tools.query.stringValue = "WORK"
    englishDesk.tools.update()
    try check(englishDesk.tools.suggestions.map(\.text) == ["Workshop notes", "Workshop"],
              "deduplicate lines and tokens while preserving original order")
    englishDesk.present(.words, lines: (0..<60).map { "line\($0)" })
    try check(englishDesk.tools.suggestions.count == 40, "cap displayed OCR suggestions")
    englishDesk.tools.query.stringValue = "line59"
    englishDesk.tools.update()
    try check(englishDesk.tools.suggestions.map(\.text) == ["line59"], "filter beyond the first page of new OCR results")
    englishDesk.hide()
    try check(englishDesk.tools.captureText.isEmpty && englishDesk.tools.suggestions.isEmpty,
              "hiding the panel releases OCR text and filtered results")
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
    try check(CapturePin.checkActions(sample), "thumbnail restores zoom and copy closes only on success")
    try check(CaptureEditor.checkEdits(image), "opaque redaction, crop and reversible markup")
    try check(CaptureEditor.checkStroke(), "long strokes keep every point up to the limit and shapes retain only endpoints")
    for (label, style) in [("light", Appearance.standard), ("dark", dark), ("ivory-en", english)] {
        let markup = CaptureEditor(image, style: style)
        try snapshot("capture-" + label, view: markup.window?.contentView)
        markup.close()
    }
    try check(!CapturePixels.fits(0, 4) && !CapturePixels.fits(32_769, 1) &&
              !CapturePixels.fits(5_000, 5_000) && CapturePixels.fits(6_000, 4_000), "image memory bounds")
    guard let raster = CapturePixels.context(96, 180) else { throw CocoaError(.fileReadUnknown) }
    for y in 0..<180 {
        raster.setFillColor(red: CGFloat(y) / 255, green: CGFloat(y % 13) / 13, blue: 0, alpha: 1)
        raster.fill(CGRect(x: 0, y: y, width: 96, height: 1))
    }
    guard let rows = raster.makeImage(),
          let first = rows.cropping(to: CGRect(x: 0, y: 0, width: 96, height: 110)),
          let second = rows.cropping(to: CGRect(x: 0, y: 70, width: 96, height: 110)),
          let overlap = CapturePixels.overlap(first, second),
          let stitched = CapturePixels.stitch(first, second, overlap: overlap) else { throw CocoaError(.fileReadUnknown) }
    try check(overlap == 40 && stitched.height == 180 && CapturePixels.overlap(first, first) == nil &&
              CapturePixels.stitch(first, second, horizontal: true)?.width == 192 &&
              CapturePixels.stitch(first, second, overlap: 110) == nil, "deduplicate rows and reject stationary scrolling")
    for y in [0, 65, 70, 109, 110, 179] {
        let point = CGPoint(x: 15, y: y)
        try check(CapturePixels.color(stitched, point: point)?.1 == CapturePixels.color(rows, point: point)?.1,
                  "stitched pixel alignment")
    }
    try check(ScreenWords.outputSize(3840, 2160) == (3840, 2160) &&
              ScreenWords.outputSize(3840, 2160, maxEdge: CaptureAnimation.maxEdge) == (960, 540) &&
              ScreenWords.outputSize(2160, 3840, maxEdge: CaptureAnimation.maxEdge) == (540, 960) &&
              ScreenWords.outputSize(1, 4096, maxEdge: CaptureAnimation.maxEdge) == (1, 960) &&
              ScreenWords.outputSize(200, 150, maxEdge: CaptureAnimation.maxEdge) == (200, 150),
              "full-resolution stills and aspect-preserving animation capture without upscaling")
    guard let largeFrame = CapturePixels.whiteboard(width: 1920, height: 1080) else { throw CocoaError(.fileReadUnknown) }
    let resized = try CaptureAnimation.resize(largeFrame)
    try check(resized.width == 960 && resized.height == 540, "macOS 13 animation resize fallback")
    let frames = [CaptureAnimation.Frame(image: first, time: 0), CaptureAnimation.Frame(image: second, time: 0.25)]
    for format in [CaptureAnimation.Format.gif, .apng] {
        let sequence = try CaptureAnimation.encode(frames, format: format, duration: 0.5)
        try check(!sequence.isEmpty, "two-frame animation round trip")
    }
    let payload = "Zephyr QR 425"
    let generator = CIFilter(name: "CIQRCodeGenerator", parameters: ["inputMessage": Data(payload.utf8)])
    guard let matrix = generator?.outputImage,
          let pixels = CIContext().createCGImage(matrix, from: matrix.extent),
          let qrCanvas = CapturePixels.context(360, 360) else { throw CocoaError(.fileReadUnknown) }
    qrCanvas.setFillColor(gray: 1, alpha: 1)
    qrCanvas.fill(CGRect(x: 0, y: 0, width: 360, height: 360))
    qrCanvas.interpolationQuality = .none
    qrCanvas.draw(pixels, in: CGRect(x: 40, y: 40, width: 280, height: 280))
    guard let qrImage = qrCanvas.makeImage() else { throw CocoaError(.fileReadUnknown) }
    let qrResults = try ScreenWords.qrCodes(qrImage)
    try check(qrResults == [payload], "local QR payload stays plain text")
    let lines = try ScreenWords.recognize(image, english: true)
    try check(lines.joined().localizedCaseInsensitiveContains("Resolve"), "local Vision OCR on synthetic text")
    let singleLine = try ScreenWords.table(image, english: true)
    try check(singleLine == nil, "one line is not a table")
    func cell(_ text: String, _ x: Int, _ y: Int, _ width: Int = 40) -> CaptureTable.Cell {
        .init(text: text, box: CGRect(x: x, y: y, width: width, height: 16))
    }
    let tableBoxes = [cell("8", 145, 10, 15), cell("A|B", 10, 41), cell("C\\D", 11, 12), cell("Amount", 100, 40, 60)]
    guard let tableRows = CaptureTable.markdown(tableBoxes) else { throw CocoaError(.fileReadUnknown) }
    try check(tableRows == ["| A\\|B | Amount |", "| --- | --- |", "| C\\\\D | 8 |"],
              "Vision bottom-up order, aligned numeric column and escaped Markdown cells")
    let incomplete = Array(tableBoxes.dropFirst())
    let invalidTables = [
        incomplete,
        incomplete + [cell("multi\nline", 145, 10, 15)],
        incomplete + [cell("shifted", 220, 11)],
        incomplete + [cell("between rows", 100, 24)],
        tableBoxes + [cell("extra", 210, 41)],
        [cell("left", 0, 10), cell("touches", 41, 10), cell("row", 0, 40), cell("two", 41, 40)],
        [cell("a", 0, 0), cell("b", 0, 30), cell("c", 0, 60), cell("d", 0, 90)]
    ]
    for boxes in invalidTables {
        try check(CaptureTable.markdown(boxes) == nil, "reject incomplete, multiline or ambiguous geometry")
    }
    desk.present(.words, lines: [])
    desk.tools.attachCapture(image, scale: 2, recognizing: true)
    try check(desk.tools.hasCapture && desk.tools.suggestions.isEmpty && desk.tools.captureActions == [true, true, false, true],
              "pin or copy an image without OCR")
    desk.present(.draft)
    desk.tools.finishCapture(["stale"])
    try check(!desk.tools.hasCapture && desk.tools.captureText.isEmpty, "draft releases unpinned capture and rejects late OCR")
    desk.present(.words)
    desk.tools.attachCapture(image, scale: 1, recognizing: true)
    desk.tools.query.stringValue = "absent"
    desk.tools.finishCapture(["one", "two"])
    try check(desk.tools.query.stringValue == "absent" && desk.tools.captureText == "one\ntwo" &&
              desk.tools.captureActions == [true, true, true, true],
              "copy all ignores OCR filter")
    guard let rejected = desk.tools.beginTable() else { throw CocoaError(.fileReadUnknown) }
    try check(desk.tools.beginTable() == nil, "one pending table job per capture")
    desk.tools.finishTable(rejected, lines: nil)
    try check(desk.tools.query.stringValue == "absent" && desk.tools.captureText == "one\ntwo",
              "an ambiguous table leaves the text and filter intact")
    guard let oldFilter = desk.tools.beginTable() else { throw CocoaError(.fileReadUnknown) }
    desk.tools.query.stringValue = "one"
    desk.tools.finishTable(oldFilter, lines: tableRows)
    try check(desk.tools.query.stringValue == "one" && desk.tools.captureText == "one\ntwo",
              "a newer filter takes priority over a pending table")
    guard let staleTable = desk.tools.beginTable() else { throw CocoaError(.fileReadUnknown) }
    desk.present(.words)
    desk.tools.attachCapture(image, scale: 1, recognizing: true)
    guard let currentTable = desk.tools.beginTable() else { throw CocoaError(.fileReadUnknown) }
    desk.tools.finishTable(staleTable, lines: tableRows)
    try check(desk.tools.captureText.isEmpty, "old table completion cannot replace another capture")
    let unchanged = desk.editor.string
    let previewRows = tableRows + [tableRows[2]]
    desk.tools.finishTable(currentTable, lines: previewRows)
    desk.tools.finishCapture(["late ordinary OCR"])
    try check(desk.tools.captureText == previewRows.joined(separator: "\n") &&
              desk.tools.suggestions.dropFirst().map(\.text) == previewRows &&
              desk.tools.suggestions.first?.text == desk.tools.captureText && desk.editor.string == unchanged,
              "table preview survives slow OCR and waits for user insertion")
    desk.hide()
    try appearanceChecks()
    try simulationChecks()
    print("Zephyr macOS self-test passed.")
}
