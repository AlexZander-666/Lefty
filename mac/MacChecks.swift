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
        {"name":"Lefty-v1.10-win-x64.zip","id":7,"size":3},
        {"name":"Lefty-v1.10-macos-universal.zip","id":8,"size":3,
         "digest":"sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"}]}
    """
    func update(_ json: String, _ current: String = "1.9.9") throws -> MacUpdate? {
        try MacUpdate.available(in: Data(json.utf8), current: current)
    }
    guard let package = try update(updateJSON) else { throw OutlineError.invalid }
    try check(package.id == 8 && package.name == "Lefty-v1.10-macos-universal.zip", "numeric update and exact Mac package")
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
    let adaptive = Desk(style: .standard)
    let originalFrame = adaptive.panel.frame
    let manyLines = String(repeating: "一段文字。 A wrapped line.\n", count: 48)
    adaptive.insert(manyLines)
    let monitor = adaptive.panel.screen?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)
    try check(adaptive.panel.frame.height > originalFrame.height && adaptive.panel.frame.height <= monitor.height &&
              adaptive.editor.string == manyLines, "long text grows within the current monitor")
    adaptive.editor.setSelectedRange(NSRange(location: 2, length: 3))
    let selectionBeforeResize = adaptive.editor.selectedRange()
    adaptive.setWorkspaceSize(CGSize(width: 426, height: 240))
    let manual = adaptive.panel.frame.size
    try check(manual == CGSize(width: 426, height: 240) && adaptive.editor.selectedRange() == selectionBeforeResize &&
              adaptive.editor.string == manyLines && !adaptive.resizeHandle.acceptsFirstResponder,
              "manual resizing preserves text, selection and editor focus")
    adaptive.hide()
    adaptive.layoutDesk()
    try check(adaptive.panel.frame.size == manual, "manual dimensions survive hiding")
    let grip = adaptive.resizeHandle
    func gripEvent(_ type: NSEvent.EventType, _ dx: CGFloat = 0, clicks: Int = 1) throws -> NSEvent {
        let point = NSPoint(x: grip.frame.midX + dx, y: grip.frame.midY)
        guard let event = NSEvent.mouseEvent(with: type, location: point, modifierFlags: [], timestamp: 0,
                                              windowNumber: adaptive.panel.windowNumber, context: nil,
                                              eventNumber: 0, clickCount: clicks, pressure: 1) else {
            throw OutlineError.invalid
        }
        return event
    }
    grip.mouseDown(with: try gripEvent(.leftMouseDown))
    grip.mouseDragged(with: try gripEvent(.leftMouseDragged, 24))
    grip.mouseUp(with: try gripEvent(.leftMouseUp))
    try check(adaptive.panel.frame.width == manual.width + 24 && adaptive.editor.string == manyLines &&
              adaptive.editor.selectedRange() == selectionBeforeResize, "synthetic grip drag resizes without changing the draft")
    grip.mouseDown(with: try gripEvent(.leftMouseDown, clicks: 2))
    try check(adaptive.panel.frame.height > manual.height, "double-click restores automatic height")
    adaptive.clearDraft()
    try check(adaptive.panel.frame.size == originalFrame.size, "short drafts return to compact size")
    var everything = Shortcuts()
    everything.favorites = LeftyCommand.allCases.filter { $0.parent == nil }
    adaptive.shortcuts = everything
    let menuCommands: [LeftyCommand] = [.voicePacks, .tutorial, .updates, .restore]
    let excluded: [LeftyCommand] = [.workspace, .save, .settings, .pin, .appearance]
    let allMenu = adaptive.toolMenu().items.compactMap { $0.representedObject as? String }
    try check(adaptive.favoriteButtons.count == everything.favorites.count - menuCommands.count - LeftyCommand.captureTools.count - excluded.count &&
              excluded.allSatisfy { !everything.toolbar.contains($0) && !allMenu.contains($0.rawValue) } &&
              !adaptive.languageTheme.isHidden && !adaptive.pinWindow.isHidden && !adaptive.settings.isHidden &&
              adaptive.languageTheme.frame.maxX < adaptive.pinWindow.frame.minX &&
              adaptive.pinWindow.frame.maxX < adaptive.settings.frame.minX &&
              everything.toolbar.filter(\.isCaptureEntry) == [.scan] &&
              !allMenu.contains { LeftyCommand(rawValue: $0)?.isCaptureEntry == true } &&
              menuCommands.allSatisfy { action in
                  !everything.toolbar.contains(action) && allMenu.filter { $0 == action.rawValue }.count == 1
              }, "menu-only favorites stay reachable without taking toolbar slots")
    try check(adaptive.panel.frame.width > originalFrame.width &&
              adaptive.favoriteButtons.allSatisfy { $0.isHidden || !$0.frame.intersects(adaptive.resizeHandle.frame) },
              "a large toolbar expands without covering resize controls")
    try snapshot("adaptive-favorites", view: adaptive.panel.contentView)
    do {
        let home = Desk(style: .standard)
        home.editor.string = "Note"
        var dispatched: [LeftyCommand] = []
        home.runGlobal = { dispatched.append($0) }
        var saves = 0
        home.reordered = { _, _ in saves += 1 }
        func event(_ type: NSEvent.EventType, _ button: FavoriteButton, _ time: Double) throws -> NSEvent {
            let point = NSPoint(x: button.frame.midX, y: button.frame.midY)
            guard let value = NSEvent.mouseEvent(with: type, location: point, modifierFlags: [], timestamp: time,
                windowNumber: home.panel.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1)
                else { throw OutlineError.invalid }
            return value
        }
        func move(_ from: FavoriteButton, _ to: FavoriteButton) throws {
            from.mouseDown(with: try event(.leftMouseDown, from, 1))
            from.mouseDragged(with: try event(.leftMouseDragged, to, 1.7))
            from.mouseUp(with: try event(.leftMouseUp, to, 1.8))
        }
        let capture = home.favoriteButtons[1]
        capture.mouseDown(with: try event(.leftMouseDown, capture, 1))
        capture.mouseUp(with: try event(.leftMouseUp, capture, 1.1))
        capture.mouseDown(with: try event(.leftMouseDown, capture, 1))
        capture.mouseUp(with: try event(.leftMouseUp, capture, 1.7))
        try move(capture, home.settings)
        try check(saves == 0 && dispatched == [.scan], "short click activates, long hold and cross-row drop cancel")
        try move(capture, home.favoriteButtons[2])
        try move(home.settings, home.languageTheme)
        let restored = Shortcuts.decode(try JSONEncoder().encode(home.shortcuts))
        try check(restored == home.shortcuts && restored.toolbar == [.voice, .revise, .scan] &&
                  restored.header == [.settings, .appearance, .pin] && home.settings.frame.maxX < home.languageTheme.frame.minX &&
                  saves == 2 && dispatched == [.scan] && home.editor.string == "Note",
                  "drag saves toolbar and header order without invoking tools or modifying the draft")
        var limited = Shortcuts()
        limited.favoritesOnly = true
        limited.favorites = [.voice, .recordGIF, .revise, .wrap]
        limited.moveIcon(.scan, to: .revise)
        try check(limited.toolbar == [.voice, .revise, .scan] && !limited.enabled(.scan) &&
                  limited.favorites == [.voice, .recordGIF, .revise, .wrap],
                  "moving grouped capture never enables removed commands or rearranges child actions")
    }
    let defaults = Shortcuts()
    try check(DraftDrag.payload("\r\n \t\r\n  第一行\n\n尾行 \r\n") == "  第一行\n\n尾行 \r\n" &&
              DraftDrag.payload("\tText\n") == "\tText\n" && DraftDrag.payload("\n\n").isEmpty,
              "drag removes leading blank lines only and retains indentation and trailing breaks")
    try check(defaults.global.map(\.label) == ["⌃1", "⌃2", "⌃3", "⌃4"] &&
              defaults.problem(.standard) == nil && [LeftyCommand.save, .voice, .appearance, .revise, .showWorkspace, .copy, .simulate].map({
                defaults[$0].first?.label
              }) == ["⌃S", "⌃W", "⌃R", "⌃E", "⌃Q", "⌃D", "⌃F"],
              "one-hand Control shortcuts for global, save and panel actions")
    var expanded = defaults
    expanded[.write] = []
    expanded[.whiteboard] = KeyChord.names.map { KeyChord($0, UInt32(optionKey | shiftKey)) }
    expanded[.recordGIF] = [KeyChord("F8"), KeyChord("F9")]
    expanded[.revise] = [KeyChord("U"), KeyChord("J")]
    expanded.favorites = [.recordGIF, .revise, .whiteboard]
    let manyKeys = try JSONEncoder().encode(expanded)
    try check(Shortcuts.decode(manyKeys) == expanded && expanded.global.count == KeyChord.names.count + 5 &&
              expanded.globalCommand(KeyChord("F9").id) == .recordGIF && expanded.globalCommand(KeyChord("1").id) == nil &&
              expanded.globalCommand(KeyChord("J").id) == nil, "multi-key routes, unbinding and ordered favorites persist")
    var invalidKeys = expanded
    invalidKeys[.copy] = [KeyChord("F9")]
    try check(invalidKeys.problem(.standard) != nil, "reject alias collisions across scopes")
    invalidKeys = expanded
    invalidKeys.favorites = [.voice, .voice]
    try check(invalidKeys.problem(.standard) != nil, "reject duplicate favorites")
    let catalog = VoiceFile.catalog
    try check(Set(catalog.map(\.id)).isSuperset(of: ["arm", "intel", "qwen", "nano8"]) &&
              VoiceSelection.models == ["qwen", "nano8", "dual"] &&
              catalog.allSatisfy { $0.sha256.count == 64 && $0.url.scheme == "https" && $0.size > 0 },
              "pinned offline speech downloads")
    do {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: false)
        defer { try? FileManager.default.removeItem(at: folder) }
        let current = folder.appendingPathComponent("Lefty Voice", isDirectory: true)
        let legacy = folder.appendingPathComponent("Zephyr Voice", isDirectory: true)
        try check(VoiceSelection.customFolder(in: folder) == current &&
                  VoiceSelection.customFolder(in: current) == current &&
                  VoiceSelection.customFolder(in: legacy) == legacy,
                  "new voice folders use Lefty and existing custom folders stay in place")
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
              VoiceSelection(model: "nano5", language: "zh").model == "nano8" &&
              VoiceSelection(model: "full", language: "en").model == "nano8" &&
              VoiceSelection(model: "unknown", language: "auto").model == "qwen",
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
    try check(migrated[.write] == [KeyChord("A", UInt32(controlKey | shiftKey))] &&
              migrated[.voice] == defaults[.voice] && migrated.problem(.standard) == nil,
              "existing global assignment survives the change of local dictation default")
    let priorKeys = Shortcuts.decode(Data(#"{"write":{"name":"Q","mask":4096},"recent":{"name":"2","mask":4096},"workspace":{"name":"3","mask":4096},"scan":{"name":"4","mask":4096},"save":{"name":"W","mask":4096}}"#.utf8))
    let priorData = try JSONEncoder().encode(priorKeys)
    try check(Shortcuts.decode(priorData) == priorKeys && priorKeys[.voice].isEmpty &&
              priorKeys[.showWorkspace].isEmpty && priorKeys.problem(.standard) == nil,
              "legacy custom chords win over new local defaults but new collisions are rejected")
    let previousDF = Shortcuts.decode(Data(#"{"write":{"name":"D","mask":4096},"recent":{"name":"F","mask":4096},"workspace":{"name":"3","mask":4096},"scan":{"name":"4","mask":4096},"save":{"name":"S","mask":4096}}"#.utf8))
    try check(previousDF[.write] == [KeyChord("D")] && previousDF[.recent] == [KeyChord("F")] &&
              previousDF[.copy].isEmpty && previousDF[.simulate].isEmpty, "new D/F bindings never override a prior global shortcut")
    func sendControl(_ key: KeyChord, to panel: NSPanel) throws {
        guard let event = NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [.control],
                                           timestamp: 0, windowNumber: panel.windowNumber, context: nil,
                                           characters: key.name.lowercased(), charactersIgnoringModifiers: key.name.lowercased(),
                                           isARepeat: false, keyCode: UInt16(key.code)) else { throw OutlineError.invalid }
        panel.sendEvent(event)
    }
    let workspaceKeys = Desk(style: .standard)
    try check(workspaceKeys.voice.button.toolTip == "离线听写  ⌃W" && workspaceKeys.mode == .draft &&
              workspaceKeys.shortcuts.matches(.voice, UInt16(KeyChord("W").code), [.control]),
              "workspace names dictation with its active binding")
    do {
        var hints = defaults
        hints[.revise] = [KeyChord("G"), KeyChord("H")]
        hints[.voice] = [KeyChord("B"), KeyChord("V")]
        hints[.save] = [KeyChord("Y"), KeyChord("N")]
        hints[.scan] = [KeyChord("4"), KeyChord("5")]
        let note = Quick(style: .standard, shortcuts: hints)
        let home = Desk(style: .standard, shortcuts: hints)
        let menuItem = home.toolMenu().items.first { $0.representedObject as? String == "revise" }
        try check(menuItem?.title == "回改  ⌃G" && menuItem?.toolTip == "回改  ⌃G / ⌃H" &&
                  menuItem?.keyEquivalent == "" && home.favoriteButtons.last?.toolTip == menuItem?.toolTip &&
                  home.voice.button.toolTip == "离线听写  ⌃B / ⌃V" &&
                  note.voice.button.toolTip == home.voice.button.toolTip &&
                  note.panel.contentView?.subviews.contains { $0.toolTip == "保存并复制  ⌃Y / ⌃N" } == true,
                  "configured primary key appears in menus, all bindings in tooltips, no duplicate event handlers")
        let active: Set<UInt32> = [KeyChord("5").id]
        try check(hints.hint(.scan, registered: []) == "  ⌃4  ⚠︎" &&
                  hints.hint(.scan, registered: active) == "  ⌃5  ⚠︎" &&
                  hints.hint(.scan, all: true, registered: active) == "  ⌃4 ⚠︎ / ⌃5",
                  "global conflicts show the first working key and mark the failed one")
        hints[.revise] = []
        hints[.voice] = []
        hints[.save] = []
        home.shortcuts = hints
        note.shortcuts = hints
        try check(home.toolMenu().items.contains { $0.title == "回改" } &&
                  home.favoriteButtons.last?.toolTip == "回改" && note.voice.button.toolTip == "离线听写" &&
                  note.panel.contentView?.subviews.contains { $0.toolTip == "保存并复制" } == true,
                  "clearing keys refreshes existing controls without stale hints")
        home.shortcuts = defaults
        try check(home.favoriteButtons.last?.toolTip == "回改  ⌃E", "reset restores the default shortcut hint")
    }
    try sendControl(KeyChord("E"), to: workspaceKeys.panel)
    try check(workspaceKeys.mode == .correction, "AppKit Control E opens revision")
    try sendControl(KeyChord("E"), to: workspaceKeys.panel)
    try check(workspaceKeys.mode == .draft && !workspaceKeys.panel.isVisible, "AppKit Control E closes revision offscreen")
    workspaceKeys.shortcuts = expanded
    try sendControl(KeyChord("J"), to: workspaceKeys.panel)
    try check(workspaceKeys.mode == .correction && workspaceKeys.favoriteButtons.count == 2,
              "second local key runs and custom toolbar replaces defaults")
    try sendControl(KeyChord("U"), to: workspaceKeys.panel)
    var minimal = expanded
    minimal.favorites = []
    workspaceKeys.shortcuts = minimal
    let minimalData = try JSONEncoder().encode(minimal)
    try check(minimal.toolbar == [.scan] && workspaceKeys.voice.button.superview == nil &&
              Shortcuts.decode(minimalData) == minimal, "empty favorites preserve a single enabled capture entry")
    let regularHeight = workspaceKeys.panel.frame.height
    minimal.favoritesOnly = true
    workspaceKeys.shortcuts = minimal
    let stripped = try JSONEncoder().encode(minimal)
    let strippedMenu = workspaceKeys.toolMenu()
    try check(Shortcuts.decode(stripped) == minimal && minimal.global.isEmpty &&
              minimal.localVoice == nil && minimal.hint(.save).isEmpty &&
              !minimal.matches(.revise, UInt16(KeyChord("J").code), [.control]) &&
              workspaceKeys.panel.frame.height < regularHeight && strippedMenu.items.isEmpty &&
              workspaceKeys.more.isHidden && !workspaceKeys.settings.isHidden,
              "only the recovery route remains, no empty toolbar or stale bindings")
    var recovered = false
    workspaceKeys.runGlobal = { recovered = $0 == .settings }
    workspaceKeys.settings.performClick(nil)
    workspaceKeys.runGlobal = nil
    try check(recovered, "header settings still dispatches recovery when all optional commands are removed")
    minimal.favorites = [.voicePacks]
    workspaceKeys.shortcuts = minimal
    try check(workspaceKeys.favoriteButtons.isEmpty && workspaceKeys.languageTheme.isHidden && workspaceKeys.pinWindow.isHidden &&
              !workspaceKeys.more.isHidden &&
              workspaceKeys.toolMenu().items.compactMap { $0.representedObject as? String } == ["voicePacks"],
              "a menu-only favorite remains reachable after removing unused commands")
    minimal.favorites = []
    minimal.toggleFavorite(.showWorkspace)
    try check(minimal.enabled(.write) && minimal.enabled(.showWorkspace) && !minimal.enabled(.recent),
              "restoring a child also restores its parent")
    minimal.toggleFavorite(.write)
    try check(minimal.favorites.isEmpty, "removing a parent also clears its children")
    workspaceKeys.shortcuts = defaults
    let toolsMenu = workspaceKeys.toolMenu()
    let defaultMenu = (toolsMenu.items + toolsMenu.items.flatMap { $0.submenu?.items ?? [] }).compactMap { $0.representedObject as? String }
    try check(!defaultMenu.contains { LeftyCommand(rawValue: $0)?.isCaptureEntry == true }, "More excludes all capture commands")
    try check(excluded.allSatisfy { !defaultMenu.contains($0.rawValue) } &&
              !toolsMenu.items.contains { $0.title == "常用功能" }, "More excludes header and shortcut-only actions")
    try check(menuCommands.allSatisfy { defaultMenu.contains($0.rawValue) }, "default More menu lists secondary tools directly")
    try check(workspaceKeys.loadedTools == nil &&
              workspaceKeys.favoriteButtons.allSatisfy { $0.image != nil && $0.title.isEmpty },
              "removed tools release inactive panels and the workspace uses icon buttons")
    var panelKeys = defaults
    panelKeys.favorites = []
    panelKeys.toggleFavorite(.wrap)
    panelKeys[.wrap] = [KeyChord("J")]
    panelKeys.favoritesOnly = true
    let panelFixture = Desk(style: .standard, shortcuts: panelKeys)
    panelFixture.insert("abc")
    panelFixture.editor.setSelectedRange(NSRange(location: 0, length: 3))
    panelFixture.present(.correction)
    try sendControl(KeyChord("J"), to: panelFixture.panel)
    try check(panelFixture.tools.suggestions.first?.text == "（abc）" && panelFixture.editor.string == "abc" &&
              panelFixture.tools.captureActions == [false, true, false, false],
              "context shortcut only previews the enabled correction")
    var custom = defaults
    custom[.write] = [KeyChord("D", UInt32(controlKey | shiftKey))]
    custom[.recent] = [KeyChord("5", UInt32(cmdKey | optionKey))]
    custom[.save] = [KeyChord("F", UInt32(optionKey))]
    let encoded = try JSONEncoder().encode(custom)
    try check(Shortcuts.decode(encoded) == custom && Shortcuts.decode(Data([0])) == defaults,
              "custom bindings round-trip and damaged preferences recover")
    var duplicate = custom
    duplicate[.scan] = custom[.save]
    try check(duplicate.problem(.standard) != nil && !KeyChord("A", 0).valid &&
              !KeyChord("B", UInt32(shiftKey)).valid && !KeyChord("AA").valid, "reject duplicate or unmodified shortcuts")
    var registry = RegisteredKeys<UInt32>()
    var released: [UInt32] = []
    _ = registry.change(defaults, register: { $0.id }, release: { released.append($0) })
    let original = registry.active
    let conflict = registry.change(custom, register: { $0 == custom[.recent][0] ? nil : $0.id },
                                   release: { released.append($0) })
    try check(conflict == custom[.recent][0] && original == registry.active && released == [custom[.write][0].id],
              "conflict rolls back staged keys and retains original handles")
    var swapped = defaults
    swapped[.write] = defaults[.recent]
    swapped[.recent] = defaults[.write]
    let result = registry.change(swapped, register: { _ in nil }, release: { released.append($0) })
    try check(result == nil && registry.active == original, "swap two hotkeys without re-registering")
    let updated = registry.change(custom, register: { $0.id }, release: { released.append($0) })
    try check(updated == nil && registry.active.count == 4 && registry.active[custom[.save][0].id] == nil,
              "save stays local to the two editors")
    var filtered = expanded
    filtered.favoritesOnly = true
    workspaceKeys.shortcuts = filtered
    let retainedTools = workspaceKeys.captureToolMenu()
    try check(filtered.toolbar == [.scan, .revise] && !filtered.enabled(.scan) &&
              retainedTools.items.compactMap { $0.representedObject as? String } == ["recordGIF", "whiteboard"],
              "one capture launcher keeps only enabled tools when screen capture is removed")
    var retainedAction: LeftyCommand?
    workspaceKeys.runGlobal = { retainedAction = $0 }
    retainedTools.performActionForItem(at: 0)
    try check(retainedAction == .recordGIF, "capture launcher dispatches the retained recording command")
    workspaceKeys.runGlobal = nil
    workspaceKeys.shortcuts = defaults
    let restoredBindings = filtered[.recent]
    _ = registry.change(filtered, register: { $0.id }, release: { released.append($0) })
    try check(Set(registry.active.keys) == Set(filtered.global.map(\.id)) &&
              filtered.globalCommand(defaults[.recent][0].id) == nil &&
              filtered.globalCommand(KeyChord("F9").id) == .recordGIF,
              "removal releases all excluded registrations and preserves favorites")
    filtered.favoritesOnly = false
    _ = registry.change(filtered, register: { $0.id }, release: { released.append($0) })
    try check(filtered == expanded && filtered[.recent] == restoredBindings && registry.active[restoredBindings[0].id] != nil,
              "restore all reactivates prior shortcuts without changing favorites")
    _ = registry.change(custom, register: { $0.id }, release: { released.append($0) })
    for english in [false, true] {
        for theme in 0...2 {
            var style = Appearance.standard
            style.english = english
            style.dark = theme == 1
            style.ivory = theme == 2
            adaptive.applyAppearance(style)
            adaptive.setWorkspaceSize(CGSize(width: 390, height: 240))
            let handle = adaptive.resizeHandle
            let visibleFavorites = adaptive.favoriteButtons.filter { !$0.isHidden }
            let note = Quick(style: style, shortcuts: custom)
            let noteButtons = note.panel.contentView?.subviews.compactMap { $0 as? NSButton } ?? []
            try check(noteButtons.contains { $0.toolTip == LeftyCommand.save.name(style) + "  ⌥F" } &&
                      adaptive.languageTheme.toolTip == LeftyCommand.appearance.name(style) + "  ⌃R" &&
                      adaptive.voice.button.toolTip == style.l("离线听写", "Offline dictation") + "  ⌃W" &&
                      adaptive.settings.toolTip == LeftyCommand.settings.name(style) &&
                      !adaptive.toolMenu().items.contains { $0.title == LeftyCommand.save.name(style) },
                      "Quick Note and workspace reflect each profile's active bindings")
            try check(handle.toolTip?.contains(style.l("双击", "Double-click")) == true &&
                      !visibleFavorites.isEmpty && visibleFavorites.count < everything.favorites.count &&
                      visibleFavorites.allSatisfy { !$0.frame.intersects(handle.frame) } &&
                      adaptive.panel.contentView?.bounds.contains(handle.frame) == true,
                      "themed compact workspace leaves resize and overflow controls accessible")
            try snapshot("workspace-compact-\(theme)-\(english ? "en" : "zh")", view: adaptive.panel.contentView)
            adaptive.resetWorkspaceSize()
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
            let links = voiceView.subviews.compactMap { $0 as? VoiceDownloadLink }
            let menu = voiceView.subviews.compactMap { $0 as? NSPopUpButton }.first
            let recommendations = [style.l("中文推荐", "Recommended for Chinese"),
                                   style.l("英文推荐", "Recommended for English")]
            try check(links.count == 2 && menu?.numberOfItems == 3 &&
                      links.enumerated().allSatisfy { index, link in
                          let model = catalog.first { $0.id == VoiceSelection.models[index] }
                          return link.url.absoluteString == model.map { $0.url.absoluteString + "?download=true" } &&
                              link.attributedTitle.string.contains(recommendations[index]) &&
                              menu?.itemTitles[index].contains(recommendations[index]) == true &&
                              link.isEnabled && voiceView.bounds.contains(link.frame)
                      }, "speech model recommendations and direct browser downloads")
            try check(packs.window?.backgroundColor == style.paper && packs.window?.isVisible == false &&
                      packActions.count == 8 && packActions.filter(\.isEnabled).count == 5 &&
                      packActions.allSatisfy { voiceView.bounds.contains($0.frame) },
                      "speech settings follow theme without making requests")
            try snapshot("dictation-\(theme)-\(english ? "en" : "zh")", view: voiceView)
            let captureControls = CaptureControls(style: style, shortcuts: defaults, recording: false, maxWidth: 390)
            let capturePanel = NSPanel(contentRect: captureControls.bounds, styleMask: [.borderless], backing: .buffered, defer: false)
            capturePanel.contentView = captureControls
            try check(captureControls.bounds.width <= 390 && captureControls.buttons.count == 7 && captureControls.buttons.allSatisfy {
                captureControls.bounds.contains($0.frame) &&
                    ($0.identifier?.rawValue == "tools" || $0.title.hasSuffix($0.identifier?.rawValue ?? "?"))
            }, "capture controls fit and show actual local keys")
            try check(CaptureSelectionKeys().status(style, animation: nil).isEmpty &&
                      CaptureSelectionKeys(delayed: true).status(style, animation: .gif) ==
                        "GIF · 5s    " + style.l("延时 3 秒", "Delay 3s"),
                      "capture overlay only shows active timing and recording status")
            captureControls.update(CaptureSelectionKeys(target: .window, delayed: true))
            try check(captureControls.buttons.filter(\.primary).compactMap { $0.identifier?.rawValue } == ["W", "D"],
                      "target and delay stay highlighted independently")
            var chosen = ""
            captureControls.choose = { chosen = $0 }
            captureControls.buttons[5].performClick(nil)
            try check(chosen == "R", "recording button uses the capture keyboard route")
            try snapshot("capture-controls-\(theme)-\(english ? "en" : "zh")", view: capturePanel.contentView)
            var dismissed = 0
            let tour = Tutorial(style: style, shortcuts: custom, active: Set(registry.active.keys)) { dismissed += 1 }
            guard let surface = tour.contentView else { throw OutlineError.invalid }
            try check(!tour.isVisible && tour.stepIndex == 0 && tour.backgroundColor == style.paper &&
                      tour.command.stringValue.contains(custom[.write][0].label) && tour.detail.stringValue.contains(custom[.save][0].label),
                      "tour opens with configured write and save keys, English = \(english), theme = \(theme)")
            tour.goBack()
            tour.advance()
            try check(tour.stepIndex == 1 && tour.command.stringValue.contains(custom[.recent][0].label),
                      "tour clamps first step and shows current history shortcut")
            tour.switchLanguage()
            try check(tour.stepIndex == 1 && tour.title == (english ? "左助 · 新手教程" : "Lefty · Getting Started"),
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
            let lessons = [
                custom[.write][0].label, custom[.recent][0].label,
                LeftyCommand.settings.name(style), custom[.revise][0].label,
                style.l("下载并校验", "Download & Verify"), "GIF", style.l("取词", "OCR"),
                LeftyCommand.simulate.name(style), LeftyCommand.appearance.name(style)
            ]
            for (step, expected) in lessons.enumerated() {
                let copy = tour.command.stringValue + " " + tour.detail.stringValue
                try check(copy.contains(expected) && tour.command.fittingSize.width <= tour.command.bounds.width,
                          "tour lesson \(step + 1) has the expected route and fits the header")
                if step == 4 {
                    try check(copy.contains(custom[.voice][0].label) && copy.contains(LeftyCommand.voicePacks.name(style)),
                              "speech setup shows the settings path and editor shortcut")
                }
                if step == 5 {
                    try check(copy.contains(custom[.scan][0].label) && copy.contains("macOS"),
                              "recording starts from Capture and hands off to macOS")
                }
                guard tour.stepIndex == step, !english || !containsHan(surface),
                      surface.subviews.allSatisfy({ surface.bounds.contains($0.frame) }),
                      tour.detail.cell?.cellSize(forBounds: tour.detail.bounds).height ?? .infinity <= tour.detail.bounds.height,
                      try tour.hasDistinctDemoFrames() else { throw OutlineError.invalid }
                if theme == 0 || [2, 4, 5, lessons.count - 1].contains(step) {
                    try snapshot("tour-\(theme)-\(step + 1)-\(english ? "en" : "zh")", view: surface)
                }
                tour.advance()
            }
            try check(dismissed == 1, "all animated examples fit and finish once, English = \(english), theme = \(theme)")
        }
    }
    var skipped = 0
    let replay = Tutorial(style: .standard, shortcuts: custom, active: []) { skipped += 1 }
    try check(replay.stepIndex == 0 && replay.command.stringValue.contains("菜单栏") &&
              !replay.command.stringValue.contains(custom[.write][0].label), "replay starts at first step and avoids unavailable shortcuts")
    replay.cancelOperation(nil)
    try check(skipped == 1, "Escape dismisses without stepping through the tutorial")
    var limited = defaults
    limited.favoritesOnly = true
    limited.favorites = [.tutorial, .scan]
    let limitedTour = Tutorial(style: .standard, shortcuts: limited, active: Set(limited.global.map(\.id))) {}
    for _ in 0..<2 { limitedTour.advance() }
    try check(limitedTour.command.stringValue.contains("单击菜单栏图标") &&
              !limitedTour.detail.stringValue.contains("置顶"), "workspace stays accessible with the header tools removed")
    try check(try limitedTour.hasDistinctDemoFrames(), "compact workspace still shows resizing")
    for _ in 0..<2 { limitedTour.advance() }
    try check(limitedTour.command.stringValue.contains(LeftyCommand.settings.name(.standard)) &&
              !limitedTour.detail.stringValue.contains(defaults[.voice][0].label),
              "removed dictation points to settings and hides the shortcut")
    limitedTour.advance()
    try check(limitedTour.command.stringValue.contains(LeftyCommand.recordScreen.name(.standard)) &&
              limitedTour.command.stringValue.contains(LeftyCommand.settings.name(.standard)) &&
              limitedTour.detail.stringValue.contains("重新添加") && !limitedTour.detail.stringValue.contains("按 R"),
              "removed recording points to the restore route")
    try check(try limitedTour.hasDistinctDemoFrames(), "show recovery instead of the unavailable Record shortcut")
    limitedTour.close()
    limited.favorites.append(.recordScreen)
    let compactTour = Tutorial(style: .standard, shortcuts: limited, active: Set(limited.global.map(\.id))) {}
    for _ in 0..<5 { compactTour.advance() }
    try check(compactTour.detail.stringValue.contains("按 R") && !compactTour.detail.stringValue.contains("GIF"),
              "recording remains available without disabled animation tools")
    try check(try compactTour.hasDistinctDemoFrames(), "animate a reduced capture toolbar")
    compactTour.close()
    var applied: Shortcuts?
    let editor = ShortcutEditor(style: .standard, current: custom) { applied = $0; return nil }
    try check(editor.read() == custom, "hotkey editor displays all modifiers and keys")
    editor.addKey()
    try check(editor.read()[.write].count == 2 && editor.read().problem(.standard) != nil,
              "new rows require an explicit modifier")
    let deleteRow = NSButton()
    deleteRow.tag = 1
    editor.removeKey(deleteRow)
    try check(editor.read() == custom, "remove one alias without losing other commands")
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
        let groups = view.subviews.compactMap { $0 as? NSScrollView }
            .flatMap { $0.documentView?.subviews ?? [] }.compactMap { $0 as? NSSegmentedControl }
        guard let group = groups.first, let swatch = group.bitmapImageRepForCachingDisplay(in: group.bounds) else {
            throw OutlineError.invalid
        }
        group.cacheDisplay(in: group.bounds, to: swatch)
        let selected = swatch.colorAt(x: swatch.pixelsWide / 24, y: swatch.pixelsHigh / 2)?.usingColorSpace(.sRGB)
        let inactive = swatch.colorAt(x: swatch.pixelsWide * 7 / 24, y: swatch.pixelsHigh / 2)?.usingColorSpace(.sRGB)
        try check((image.colorAt(x: 5, y: 5)?.alphaComponent ?? 0) > 0.98 &&
                  abs((selected?.brightnessComponent ?? 0) - (inactive?.brightnessComponent ?? 0)) > 0.5 &&
                  view.subviews.allSatisfy { view.bounds.contains($0.frame) },
                  "opaque shortcut panel with contrasting modifier states and no clipped controls")
    }
    try verifyShortcutSurface(editor)
    try snapshot("shortcuts", view: editor.window?.contentView)
    editor.commit()
    try check(applied == defaults, "shortcut editor commits only after Apply")
    var restoredOne: Shortcuts?
    let recovery = ShortcutEditor(style: .standard, current: minimal) { restoredOne = $0; return nil }
    recovery.restoreSelected()
    try check(restoredOne?.favorites == [.write] && restoredOne?.favoritesOnly == true &&
              restoredOne?[.recordGIF] == expanded[.recordGIF], "single-action restore keeps other tools inactive")
    let notes = RecentNotes()
    var savedText: [String] = []
    notes.copy = { savedText.append($0); return true }
    let quick = Quick(style: .standard, notes: notes)
    let saveDesk = Desk(style: .standard, notes: notes)
    let exact = "  记录 👋\nLine 2\t "
    saveDesk.editor.string = exact
    quick.editor.string = "untouched"
    try sendControl(KeyChord("S"), to: saveDesk.panel)
    try check(savedText == [exact] && quick.history == [exact] && saveDesk.editor.string == exact &&
              quick.editor.string == "untouched" && !quick.panel.isVisible,
              "workspace save updates shared history and synthetic clipboard without clearing either editor")
    quick.submit()
    try check(savedText == [exact, "untouched"] && quick.history == ["untouched", exact] &&
              quick.editor.string.isEmpty && saveDesk.editor.string == exact,
              "Quick Note save replaces the clipboard with the most recently saved text")
    notes.copy = { _ in false }
    quick.editor.string = "retry"
    quick.submit()
    try check(quick.editor.string == "retry" && quick.history == ["untouched", exact] && savedText.count == 2,
              "clipboard failure keeps the draft and history unchanged")
    try sendControl(KeyChord("S"), to: saveDesk.panel)
    try check(saveDesk.editor.string == exact && quick.history == ["untouched", exact],
              "workspace clipboard failure does not clear either editor")
    notes.copy = { savedText.append($0); return true }
    quick.editor.string = " \n "
    quick.submit()
    try check(savedText.count == 2, "blank saves never replace the clipboard")
    try sendControl(KeyChord("D"), to: saveDesk.panel)
    try check(savedText.last == exact && savedText.count == 3 && quick.history == ["untouched", exact],
              "Control D copies without creating a second history record")
    saveDesk.shortcuts = minimal
    try sendControl(KeyChord("S"), to: saveDesk.panel)
    try check(savedText.count == 3 && quick.history.count == 2,
              "a removed save action cannot touch the clipboard")
    quick.editor.string = ""
    quick.clear()
    quick.prepare(.write)
    try check(quick.panel.title == "左助快写", "Chinese Quick Note title")
    try check(LuobiMark.installed && LuobiMark.template(21, label: "Lefty")?.isTemplate == true,
              "bundled Lefty template for the input and status bar")
    try check(!quick.hasDraft && !quick.panel.isVisible && quick.panel.contentView is NSVisualEffectView && quick.mode == .write,
              "Quick Note stays hidden until requested")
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
              LaunchMark.editorOpacity(at: 1.6) == 1, "the workspace fades in as the logo fades away")
    workspaceKeys.prepareLaunch(logo)
    try check(workspaceKeys.launching && workspaceKeys.panel.alphaValue == 0 &&
              workspaceKeys.panel.ignoresMouseEvents && !quick.panel.isVisible,
              "the workspace alone is prepared for the launch animation")
    try sendControl(KeyChord("E"), to: workspaceKeys.panel)
    try check(!workspaceKeys.launching && workspaceKeys.mode == .correction &&
              workspaceKeys.panel.alphaValue == 1 && !workspaceKeys.panel.ignoresMouseEvents,
              "a workspace shortcut skips the logo and still runs")
    workspaceKeys.present(.draft)
    workspaceKeys.prepareLaunch(logo)
    workspaceKeys.insert("workspace")
    try check(!workspaceKeys.launching && workspaceKeys.editor.string == "workspace",
              "inserting text skips the logo and keeps the first input")
    workspaceKeys.prepareLaunch(logo)
    workspaceKeys.hide()
    quick.prepare(.write)
    try check(!workspaceKeys.launching && !workspaceKeys.panel.isVisible && workspaceKeys.panel.alphaValue == 1 &&
              workspaceKeys.editor.string == "workspace" && quick.mode == .write && quick.editor.string.isEmpty,
              "switching to Quick Note stops the launch and keeps both drafts independent")
    try snapshot("quick", view: quick.panel.contentView)
    var studioCalls = 0
    var workspaceCalls = 0
    quick.openWorkspace = { workspaceCalls += 1 }
    quick.editor.string = "keep"
    try sendControl(KeyChord("Q"), to: quick.panel)
    try check(workspaceCalls == 1 && quick.editor.string == "keep" && quick.history.isEmpty,
              "Control Q opens the workspace without saving or clearing Quick Note")
    do {
        var keys = Shortcuts()
        keys[.wrap] = [KeyChord("J")]
        keys[.clear] = [KeyChord("K")]
        keys[.undo] = [KeyChord("U")]
        let workspace = Desk(style: .standard, shortcuts: keys)
        workspace.editor.string = "independent"
        let local = RecentNotes()
        var copies: [String] = []
        local.copy = { copies.append($0); return true }
        let note = Quick(style: .standard, shortcuts: keys, notes: local, workspace: workspace)
        note.panel.makeFirstResponder(note.editor)
        note.editor.string = "one"
        note.editor.setSelectedRange(NSRange(location: 0, length: 3))
        try sendControl(KeyChord("D"), to: note.panel)
        try check(note.key(UInt16(kVK_ANSI_D), modifiers: [.control], repeated: true) &&
                  copies == ["one"] && local.history.isEmpty && note.editor.string == "one" &&
                  !note.key(UInt16(kVK_ANSI_C), modifiers: [.command]) &&
                  !note.key(UInt16(kVK_ANSI_J), modifiers: [.control]) &&
                  !note.key(UInt16(kVK_ANSI_4), modifiers: [.control]), "Quick copy skips repeats, global and editing keys")
        try sendControl(KeyChord("E"), to: note.panel)
        try sendControl(KeyChord("J"), to: note.panel)
        note.revisionTools?.apply(at: 0)
        try check(note.editor.string == "（one）" && note.revisionTools == nil &&
                  workspace.editor.string == "independent" && workspace.mode == .draft,
                  "Quick revision uses the selected note and never changes the workspace")
        note.editor.undoManager?.removeAllActions()
        try sendControl(KeyChord("K"), to: note.panel)
        try check(note.editor.string.isEmpty, "Quick clear applies locally")
        try sendControl(KeyChord("U"), to: note.panel)
        try check(note.editor.string == "（one）", "Quick clear can be undone")
        note.editor.string = "two\nlines"
        try check(note.key(UInt16(kVK_ANSI_F), modifiers: [.control]) && note.editor.string == "two\nlines",
                  "Quick simulated typing handles the shortcut and rejects multiline input before checking permissions")
        note.prepare(.recent)
        try check(!note.key(UInt16(kVK_ANSI_D), modifiers: [.control]), "Recent Notes keeps separate bindings")
    }
    quick.editor.string = ""
    quick.openStudio = { studioCalls += 1 }
    try sendControl(KeyChord("R"), to: quick.panel)
    try check(studioCalls == 1 && !quick.key(43, modifiers: [.command]) &&
              !quick.key(36, modifiers: [.control]) && !quick.key(76, modifiers: [.command]),
              "AppKit Control R opens appearance without the old aliases")
    quick.shortcuts = priorKeys
    quick.editor.string = "old"
    try sendControl(KeyChord("W"), to: quick.panel)
    try check(studioCalls == 1 && quick.history == ["old"], "legacy custom save overrides Control W")
    quick.clear()
    quick.prepare(.write)
    quick.shortcuts = minimal
    quick.editor.string = "retained"
    try check(!quick.key(UInt16(kVK_ANSI_S), modifiers: [.control]) && quick.editor.string == "retained" &&
              quick.voice.button.superview == nil, "removed commands no longer handle keys or mount their controls")
    var multiple = defaults
    multiple[.save].append(KeyChord("K"))
    quick.shortcuts = multiple
    try check(quick.key(UInt16(kVK_ANSI_K), modifiers: [.control]) && quick.history == ["retained"],
              "additional local key works after restoration")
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
    try sendControl(defaults[.save][0], to: quick.panel)
    try check(quick.history == ["不应丢失"] &&
              quick.editor.string.isEmpty && quick.hasDraft, "Control S saves in memory and clears editor")
    quick.editor.string = "  "
    try sendControl(defaults[.save][0], to: quick.panel)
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
        _ = quick.key(UInt16(defaults[.save][0].code), modifiers: [.control])
    }
    try check(quick.history.count == 50 && quick.history.last == "记录 3", "everyone gets 50 recents, newest first")
    quick.prepare(.recent)
    quick.wheel(-4, precise: false)
    try check(quick.selected == 1, "one wheel event advances one entry")
    _ = quick.key(126, modifiers: [])
    for _ in 0..<55 { _ = quick.key(125, modifiers: []) }
    try check(quick.selected == 49, "keyboard history navigation stops at last item")
    var copied = ""
    notes.copy = { copied = $0; return false }
    _ = quick.key(36, modifiers: [])
    try check(copied == "记录 3" && quick.history.count == 50, "copy failure retains recents")
    notes.copy = { copied = $0; return true }
    _ = quick.key(126, modifiers: [])
    _ = quick.key(36, modifiers: [])
    try check(copied == "记录 4" && quick.history.count == 50, "Return copies selected text only")
    var previousLook = quick.style
    previousLook.current.hex = "45807A"
    let look = AppearanceStudio(style: previousLook) { quick.apply($0) }
    guard let controls = look.window?.contentView?.subviews else { throw OutlineError.invalid }
    try check(controls.compactMap { $0 as? NSSegmentedControl }.count == 3 &&
              !controls.contains { $0 is NSColorWell || ($0 as? NSTextField)?.isEditable == true } &&
              controls.compactMap { $0 as? NSButton }.contains { $0.title == "导入素描…" && $0.isEnabled },
              "studio offers language, theme, shape and import")
    look.commit()
    try check(quick.style.current.hex == "45807A" && quick.history.count == 50 && quick.history.last == "记录 3",
              "applying appearance retains legacy settings and recent notes")
    var ivory = Appearance.standard
    ivory.ivory = true
    ivory.english = true
    let keysEnglish = ShortcutEditor(style: ivory, current: custom) { _ in nil }
    try snapshot("shortcuts-en", view: keysEnglish.window?.contentView)
    keysEnglish.close()
    quick.apply(ivory)
    try check(quick.panel.title == "Lefty Quick Note", "English Quick Note title")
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
    try check(desk.panel.title == "Lefty" && desk.editor.string == saved && desk.editor.selectedRange() == selected &&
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
    try check(desk.panel.title == "左助" && desk.style.dark && !desk.style.ivory &&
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
    try check(RegionSelection.checkAdjustment(), "area stays editable across mouse releases until cancellation")
    do {
        let screen = CGRect(x: 0, y: 0, width: 400, height: 300)
        let box = CGRect(x: 60, y: 40, width: 100, height: 80)
        func drag(_ x: CGFloat, _ y: CGFloat, _ dx: CGFloat, _ dy: CGFloat) -> CGRect {
            let gesture = CaptureBoxDrag(box, at: CGPoint(x: x, y: y))
            return gesture.rect(to: CGPoint(x: x + dx, y: y + dy), within: screen)
        }
        try check(drag(110, 80, 500, -500) == CGRect(x: 300, y: 0, width: 100, height: 80) &&
                  drag(10, 10, -7, 18) == CGRect(x: 3, y: 10, width: 7, height: 18),
                  "move keeps the full region on one display, outside drag redraws")
        for x in [box.minX, box.midX, box.maxX] {
            for y in [box.minY, box.midY, box.maxY] where x != box.midX || y != box.midY {
                let after = drag(x, y, 12, -7)
                try check(after.minX == box.minX + (x == box.minX ? 12 : 0) &&
                          after.maxX == box.maxX + (x == box.maxX ? 12 : 0) &&
                          after.minY == box.minY - (y == box.minY ? 7 : 0) &&
                          after.maxY == box.maxY - (y == box.maxY ? 7 : 0), "resize keeps opposite edges fixed")
            }
        }
        try check(drag(60, 40, 200, 200) == CGRect(x: 154, y: 114, width: 6, height: 6) &&
                  drag(160, 120, 500, 500) == CGRect(x: 60, y: 40, width: 340, height: 260),
                  "resize clamps to minimum and display bounds")
    }
    var options = CaptureSelectionKeys()
    try check(options.choose("W", shortcuts: defaults) && options.target == .window &&
              options.choose("F", shortcuts: defaults) && options.target == .display &&
              options.choose("A", shortcuts: defaults) && options.target == .area &&
              options.choose("D", shortcuts: defaults) && options.delayed &&
              options.choose("S", shortcuts: defaults) && options.target == .scroll,
              "capture switches between area, window, display, delay and scrolling")
    var scanOnly = defaults
    scanOnly.favorites = [.scan]
    scanOnly.favoritesOnly = true
    let restrictedControls = CaptureControls(style: .standard, shortcuts: scanOnly, recording: false)
    let animationControls = CaptureControls(style: .standard, shortcuts: defaults, recording: true)
    try check([restrictedControls, animationControls].allSatisfy { controls in
        controls.buttons.compactMap { $0.identifier?.rawValue } == ["A", "W", "F", "D"]
    }, "disabled capture tools and nested recordings stay out of the capture controls")
    options = CaptureSelectionKeys()
    try check(!options.choose("S", shortcuts: scanOnly) && options.target == .area &&
              !options.choose("R", shortcuts: scanOnly) && options.choose("R", shortcuts: defaults),
              "disabled capture commands cannot start scrolling or recording")
    try check(CaptureSelectionKeys.result("C", flags: []) == .copyImage &&
              CaptureSelectionKeys.result("P", flags: []) == .pinCapture &&
              CaptureSelectionKeys.result("E", flags: []) == .annotate &&
              CaptureSelectionKeys.result("S", flags: []) == .saveCapture &&
              CaptureSelectionKeys.result("Q", flags: []) == .readQR &&
              CaptureSelectionKeys.result("T", flags: []) == .readTable &&
              CaptureSelectionKeys.result("O", flags: []) == .scan &&
              CaptureSelectionKeys.result("S", flags: [.option]) == nil,
              "capture-only key map respects modifiers")
    try check(CaptureSelectionKeys.resultHints(.copyImage) == ["C", "↩", "⌘C", "⌃C"] &&
              CaptureSelectionKeys.resultHints(.pinCapture) == ["P", "⌘T", "⌃T"] &&
              CaptureSelectionKeys.resultHints(.copyText).isEmpty, "capture hints match the focused dispatcher")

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
    do {
        // Top-to-bottom sRGB rows. A one-bit color difference is invisible to
        // the coarse overlap search but must survive the final comparison.
        func scrollFrame(_ shades: [UInt8], width: Int = 96, changeRow: Int? = nil) throws -> CGImage {
            guard let frame = CapturePixels.context(width, shades.count), let data = frame.data else {
                throw CocoaError(.fileReadUnknown)
            }
            let bytes = data.assumingMemoryBound(to: UInt8.self)
            for (row, shade) in shades.enumerated() {
                for x in 0..<width {
                    let i = (row * width + x) * 4
                    bytes[i] = row == changeRow && x == width - 1 ? shade ^ 1 : shade
                    bytes[i + 1] = shade
                    bytes[i + 2] = shade
                    bytes[i + 3] = 255
                }
            }
            guard let image = frame.makeImage() else { throw CocoaError(.fileReadUnknown) }
            return image
        }
        let lead = [UInt8](repeating: 0, count: 80)
        let tail = [UInt8](repeating: 220, count: 80)
        let gap = [UInt8](repeating: 255, count: 24)
        let body = (1...40).map { UInt8($0 * 4) }
        let paragraph = gap + body + gap
        let stripe = (0..<24).map { UInt8($0 % 2 == 0 ? 0 : 255) }
        let repeated = stripe + body + stripe
        try check(CapturePixels.overlap(scrollFrame(lead + repeated), scrollFrame(repeated + tail)) == nil,
                  "repeating stripes are a competing seam, not an empty margin")
        let faint = (0..<24).map { UInt8($0 % 2 == 0 ? 252 : 255) }
        let subtle = faint + body + faint
        try check(CapturePixels.overlap(scrollFrame(lead + subtle), scrollFrame(subtle + tail)) == nil,
                  "subtle stripes survive reduced signature checks")
        try check(CapturePixels.overlap(scrollFrame(lead + paragraph), scrollFrame(paragraph + tail)) == paragraph.count,
                  "matching white margins do not hide a unique paragraph")
        try check(CapturePixels.overlap(scrollFrame(lead + gap), scrollFrame(gap + tail)) == nil &&
                  CapturePixels.overlap(scrollFrame(lead + body + body), scrollFrame(body + body + tail)) == nil,
                  "blank and repeated matches still fail")
        for width in [96, 8192] { // The wider case spans a full tile and an eight-row remainder.
            let start = try scrollFrame(lead + body, width: width)
            let next = try scrollFrame(body + tail, width: width)
            let changed = try scrollFrame(body + tail, width: width, changeRow: body.count - 1)
            try check(CapturePixels.overlap(start, next) == body.count &&
                      CapturePixels.overlap(start, changed) == nil,
                      "verify the last overlapping pixel before discarding rows")
        }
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
    let payload = "Lefty QR 425"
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
    let captureDesk = Desk(style: .standard)
    let sampleArea = RegionSelection.Area(display: 0, rect: CGRect(x: 0, y: 0, width: 360, height: 360), scale: 1)
    captureDesk.present(.words)
    captureDesk.tools.attachCapture(qrImage, scale: 1, recognizing: true, region: sampleArea)
    guard let qrRequest = captureDesk.tools.beginTable() else { throw OutlineError.invalid }
    captureDesk.tools.finishTable(qrRequest, lines: qrResults, qr: true)
    captureDesk.tools.finishCapture(["stale OCR"])
    try check(captureDesk.tools.captureText == payload && captureDesk.tools.available(.restoreText) &&
              !captureDesk.tools.available(.readQR), "QR results stay local and take priority over slower OCR")
    captureDesk.present(.draft)
    captureDesk.shortcuts = scanOnly
    captureDesk.present(.words)
    captureDesk.tools.attachCapture(image, scale: 1, region: sampleArea)
    guard let focusEvent = NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [],
                                           timestamp: 0, windowNumber: captureDesk.panel.windowNumber, context: nil,
                                           characters: "o", charactersIgnoringModifiers: "o",
                                           isARepeat: false, keyCode: UInt16(kVK_ANSI_O)) else { throw OutlineError.invalid }
    try check(!captureDesk.tools.available(.readQR) && !captureDesk.tools.available(.saveCapture) &&
              captureDesk.tools.captureKey(focusEvent) && !captureDesk.tools.captureKey(focusEvent),
              "removed capture tools stay disabled and O yields all letter keys to the search field")
    captureDesk.present(.draft)
    try check(!captureDesk.tools.captureKey(focusEvent), "letter keys do not trigger capture commands after dismissal")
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
    print("Lefty macOS self-test passed.")
}
