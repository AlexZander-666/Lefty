import AppKit
import Carbon.HIToolbox

// AppKit restores status items by autosave name. Keep these independent of
// launch order, localization, installation path and bundle version.
enum MenuBarItem: String {
    case workspace = "Lefty.Workspace"
    case capture = "Lefty.Capture"

    static let preferences: [LeftyCommand] = [.settings, .appearance, .voicePacks, .restore]
    static func accepts(_ action: LeftyCommand, editingShortcuts: Bool, modal: Bool) -> Bool {
        action == .scan || (!editingShortcuts && !modal)
    }

    @MainActor func make() -> NSStatusItem {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item.autosaveName = rawValue
        item.isVisible = true
        return item
    }
}

@main
struct Luobi {
    @MainActor static func main() {
        let application = NSApplication.shared
        application.setActivationPolicy(.accessory)
        if CommandLine.arguments.contains("--self-test") {
            do {
                application.finishLaunching()
                try macChecks(arguments: CommandLine.arguments)
            } catch {
                FileHandle.standardError.write(Data("Mac self-test failed: \(error)\n".utf8))
                exit(1)
            }
            return
        }
        let delegate = LuobiDelegate()
        application.delegate = delegate
        withExtendedLifetime(delegate) { application.run() }
    }
}

@MainActor
private final class LuobiDelegate: NSObject, NSApplicationDelegate {
    private let notes = RecentNotes()
    private lazy var desk = Desk(style: .load(), shortcuts: shortcuts, notes: notes)
    private var style: Appearance { desk.style }
    private var quick: Quick?
    private var item: NSStatusItem?
    private var registry = RegisteredKeys<EventHotKeyRef>()
    private var shortcuts = Shortcuts.load()
    private var configuration: ShortcutEditor?
    private var tutorial: Tutorial?
    private var handler: EventHandlerRef?
    private lazy var pet = DesktopPet.make()
    private var petKey: EventHotKeyRef?
    private static let petID = UInt32.max
    private var conflict: String {
        style.l("快捷键冲突，请用菜单栏打开。", "Shortcut unavailable. Use the menu bar.")
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        let bar = MenuBarItem.workspace.make()
        item = bar
        if let button = bar.button {
            button.target = self
            button.action = #selector(statusClicked(_:))
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }
        desk.runGlobal = { [weak self] action in self?.run(action) }
        desk.openAvatar = { [weak self] in self?.shufflePet() }
        desk.layoutRestored = { [weak self] value in
            guard let self else { return }
            self.shortcuts = value
            self.shortcuts.persist()
            self.desk.updateShortcuts(value, registered: Set(self.registry.active.keys))
            self.quick?.shortcuts = value
            self.configuration?.restoreHome(value)
            self.updateLanguage()
        }
        desk.editCommand = { [weak self] command, operation in
            guard let self else { return }
            self.changeKeys()
            self.configuration?.edit(command, operation: operation)
        }
        desk.reordered = { [weak self] _, _ in
            guard let self else { return }
            self.shortcuts = self.desk.shortcuts
            self.shortcuts.persist()
            self.quick?.shortcuts = self.shortcuts
            self.configuration?.syncLayout(self.shortcuts)
            self.tutorial?.configure(shortcuts: self.shortcuts, active: Set(self.registry.active.keys))
        }
        desk.movedFavorite = { [weak self] action, point in
            guard let self else { return }
            self.shortcuts.anchors[action.rawValue] = point
            self.shortcuts.persist()
            self.configuration?.moved(action, to: point)
        }
        desk.appearanceChanged = { [weak self] value in
            self?.quick?.apply(value)
            self?.updateLanguage()
        }
        installShortcuts()
        desk.updateShortcuts(shortcuts, registered: Set(registry.active.keys))
        updateLanguage()
        let screen = desk.panel.screen ?? NSScreen.underPointer
        guard let screen, let logo = LaunchMark.make(on: screen.frame,
                reduceMotion: NSWorkspace.shared.accessibilityDisplayShouldReduceMotion) else {
            workspace()
            return
        }
        desk.prepareLaunch(logo)
        desk.show()
        guard desk.launching else { return }
        logo.play(revealing: desk.panel) { [weak self] in
            guard let self, self.desk.launching else { return }
            guard NSApp.isActive, self.desk.panel.isKeyWindow, self.desk.panel.isVisible else {
                self.desk.hide()
                return
            }
            self.desk.cancelLaunch()
        }
    }

    func applicationWillResignActive(_ notification: Notification) {
        if desk.launching { desk.hide() }
    }

    @objc private func showTutorial() {
        desk.simulatedTyping.cancel()
        desk.selection?.cancel()
        desk.scanGeneration += 1
        if tutorial == nil {
            tutorial = Tutorial(style: style, shortcuts: shortcuts, active: Set(registry.active.keys)) { [weak self] in
                self?.tutorial = nil
            }
        }
        tutorial?.placeBeside(desk.panel)
        tutorial?.present()
    }

    private func updateLanguage() {
        tutorial?.close()
        let name = style.l("左助", "Lefty")
        item?.button?.image = LuobiMark.image(18, label: name)
        item?.button?.setAccessibilityLabel(name)
        item?.button?.toolTip = registry.active.count < shortcuts.global.count || petKey == nil ? conflict : name
        // Keep standard text editing commands available in an accessory app.
        let main = NSMenu()
        let editing = NSMenu(title: style.l("编辑", "Edit"))
        main.addItem(withTitle: editing.title, action: nil, keyEquivalent: "").submenu = editing
        for (title, action, key) in [(style.l("撤销", "Undo"), "undo:", "z"), (style.l("重做", "Redo"), "redo:", "Z"),
                                     (style.l("剪切", "Cut"), "cut:", "x"), (style.l("复制", "Copy"), "copy:", "c"),
                                     (style.l("粘贴", "Paste"), "paste:", "v"), (style.l("全选", "Select All"), "selectAll:", "a")] {
            editing.addItem(withTitle: title, action: Selector(action), keyEquivalent: key)
        }
        NSApp.mainMenu = main
    }

    @objc private func statusClicked(_ sender: NSStatusBarButton) {
        desk.cancelLaunch()
        if NSApp.currentEvent?.type == .rightMouseUp {
            func compact(_ title: String = "") -> NSMenu {
                let menu = NSMenu(title: title)
                menu.font = NSFont.menuFont(ofSize: 13)
                return menu
            }
            let menu = compact()
            if registry.active.count != shortcuts.global.count {
                menu.addItem(withTitle: style.l("快捷键冲突", "Shortcut conflict"),
                             action: #selector(changeKeys), keyEquivalent: "").target = self
                menu.addItem(.separator())
            }
            func add(_ command: LeftyCommand, to parent: NSMenu) {
                guard shortcuts.enabled(command) else { return }
                let active = Set(registry.active.keys)
                let name = shortcuts.displayName(command, style)
                let item = parent.addItem(withTitle: name + shortcuts.hint(command, registered: active),
                                          action: #selector(menuCommand(_:)), keyEquivalent: "")
                item.toolTip = name + shortcuts.hint(command, all: true, registered: active)
                item.representedObject = command.rawValue
                item.image = NSImage(systemSymbolName: command.symbol, accessibilityDescription: name)?
                    .withSymbolConfiguration(.init(pointSize: 13, weight: .regular))
                item.target = self
            }
            if desk.recordingActive {
                let stop = menu.addItem(withTitle: style.l("停止并保存录屏", "Stop and save recording"),
                                        action: #selector(recordScreen), keyEquivalent: "")
                stop.image = NSImage(systemSymbolName: "stop.fill", accessibilityDescription: stop.title)
                stop.target = self
                menu.addItem(.separator())
            }
            add(.write, to: menu)
            add(.recent, to: menu)
            add(.workspace, to: menu)
            add(.scan, to: menu)
            let images = compact(style.l("拍点啥", "Screen Grabs"))
            for action in LeftyCommand.captureTools {
                if action != .recordScreen || !desk.recordingActive { add(action, to: images) }
            }
            if !images.items.isEmpty { menu.addItem(withTitle: images.title, action: nil, keyEquivalent: "").submenu = images }
            menu.addItem(.separator())
            let hint = petKey == nil ? "  ⚠︎" : style.l("  ⌃空格", "  ⌃Space")
            let shuffle = menu.addItem(withTitle: style.l("小左换装", "Shuffle Pet") + hint,
                                       action: #selector(shufflePet), keyEquivalent: "")
            shuffle.target = self
            shuffle.toolTip = petKey == nil ? conflict : style.l("随机换装和动作", "Shuffle skin and action")
            if pet.isVisible {
                menu.addItem(withTitle: style.l("隐藏小左", "Hide Desktop Pet"),
                             action: #selector(hidePet), keyEquivalent: "").target = self
            }
            if !menu.items.isEmpty { menu.addItem(.separator()) }
            let preferences = compact(style.l("设置", "Settings"))
            for action in MenuBarItem.preferences { add(action, to: preferences) }
            if !preferences.items.isEmpty {
                menu.addItem(withTitle: preferences.title, action: nil, keyEquivalent: "").submenu = preferences
            }
            for action in [LeftyCommand.tutorial, .updates] { add(action, to: menu) }
            menu.addItem(.separator())
            menu.addItem(withTitle: style.l("退出并清除内容", "Quit and Clear Notes"), action: #selector(NSApplication.terminate(_:)),
                         keyEquivalent: "q").target = NSApp
            menu.popUp(positioning: nil, at: NSPoint(x: 0, y: sender.bounds.minY), in: sender)
        } else {
            workspace()
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        item?.isVisible = true
        workspace()
        return false
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        if desk.launching { desk.hide() }
        let busy = VoiceControl.busy || desk.captureSession.recording || desk.downloadPanel?.busy == true
        guard busy || quick?.hasDraft == true || !desk.editor.string.isEmpty || !notes.history.isEmpty else {
            return VoicePacks.finishBeforeQuit() ? .terminateNow : .terminateCancel
        }
        let alert = NSAlert()
        alert.window.appearance = desk.panel.appearance
        alert.messageText = style.l("退出并清除全部内容？", "Quit and clear all notes?")
        alert.informativeText = busy ? style.l("退出会中断当前任务，清除草稿和最近记录。",
                                              "Quitting stops active tasks and clears drafts and recent notes.") :
            style.l("草稿和最近记录退出后无法恢复。系统剪贴板不会清空。",
                                        "Drafts and recent notes will be lost. The system clipboard will not be cleared.")
        alert.addButton(withTitle: style.l("继续写", "Keep Writing"))
        alert.addButton(withTitle: style.l("退出并清除", "Quit and Clear"))
        guard alert.runModal() == .alertSecondButtonReturn else { return .terminateCancel }
        return VoicePacks.finishBeforeQuit() ? .terminateNow : .terminateCancel
    }

    private func open(_ mode: Quick.Mode) {
        tutorial?.close()
        desk.selection?.cancel()
        desk.cancelLaunch()
        desk.simulatedTyping.cancel()
        if quick == nil {
            let note = Quick(style: style, shortcuts: shortcuts, notes: notes, workspace: desk)
            note.openStudio = { [weak self] in self?.customize() }
            note.openWorkspace = { [weak self] in self?.workspace() }
            quick = note
        }
        quick?.show(mode)
    }
    @objc private func showQuick() { open(.write) }
    @objc private func showRecent() { open(.recent) }
    @objc private func workspace() {
        tutorial?.close()
        quick?.hide()
        desk.cancelLaunch()
        desk.show()
    }
    @objc private func scan() { desk.scan() }
    @objc private func editClipboard() { clipboardImage(pin: false) }
    @objc private func pinClipboard() { clipboardImage(pin: true) }
    @objc private func pinText() {
        workspace()
        desk.simulatedTyping.cancel()
        guard let text = NSPasteboard.general.string(forType: .string),
              let card = CapturePixels.textCard(text, style: style) else {
            desk.inform(style.l("请先复制一段较短的文字。", "Copy a shorter text selection first."))
            return
        }
        desk.tools.pinImage(card)
    }
    private func clipboardImage(pin: Bool) {
        workspace()
        desk.simulatedTyping.cancel()
        guard let image = CapturePixels.pasteImage() else {
            desk.inform(style.l("请先复制较小的 PNG 或 TIFF 图片。", "Copy a smaller PNG or TIFF image first."))
            return
        }
        if pin { desk.tools.pinImage(NSImage(cgImage: image, size: .zero)) }
        else { desk.editImage(image, scale: 1) }
    }
    @objc private func arrangePins() { desk.tools.arrangePins() }
    @objc private func whiteboard() {
        workspace()
        guard let frame = NSScreen.main?.visibleFrame,
              let image = CapturePixels.whiteboard(width: Int(frame.width), height: max(1, Int(frame.height) - 96)) else {
            desk.inform(style.l("无法打开画板。", "Could not open a whiteboard."))
            return
        }
        desk.editImage(image, scale: 1, board: true)
    }
    @objc private func recordGIF() { desk.chooseCapture(animation: .gif) }
    @objc private func recordAPNG() { desk.chooseCapture(animation: .apng) }
    @objc private func recordScreen() { desk.chooseRecording() }
    @objc private func customize() { tutorial?.close(); quick?.hide(); desk.customize() }
    @objc private func restore() { tutorial?.close(); quick?.hide(); desk.restore() }
    @objc private func checkUpdates() {
        desk.simulatedTyping.cancel()
        UpdatePanel.present(style, beside: desk.panel)
    }
    @objc private func voicePacks() {
        tutorial?.close()
        desk.simulatedTyping.cancel()
        VoicePacks.present(style, beside: desk.panel)
    }

    @objc private func menuCommand(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String, let action = LeftyCommand(rawValue: id),
              shortcuts.enabled(action) else { return }
        if action == .workspace { workspace() }
        else { run(action) }
    }

    private func run(_ action: LeftyCommand) {
        if action == .recordScreen && desk.recordingActive { recordScreen(); return }
        guard shortcuts.enabled(action), MenuBarItem.accepts(action, editingShortcuts: false,
            modal: NSApp.modalWindow != nil || desk.panel.attachedSheet != nil) else { return }
        if ![LeftyCommand.scan, .recordScreen, .recordGIF, .recordAPNG].contains(action) {
            quick?.simulatedTyping.cancel()
        }
        switch action {
        case .write: showQuick()
        case .downloadLink:
            tutorial?.close()
            desk.selection?.cancel()
            quick?.hide()
            desk.cancelLaunch()
            if #available(macOS 14, *) { NSApp.activate() }
            else { NSApp.activate(ignoringOtherApps: true) }
            desk.showDownload(compact: true)
        case .recent: showRecent()
        case .workspace:
            if tutorial != nil || desk.launching { workspace() } else { quick?.hide(); desk.toggle() }
        case .scan: scan()
        case .editClipboard: editClipboard()
        case .pinClipboard: pinClipboard()
        case .pinText: pinText()
        case .arrangePins: arrangePins()
        case .whiteboard: whiteboard()
        case .recordGIF: recordGIF()
        case .recordAPNG: recordAPNG()
        case .recordScreen: recordScreen()
        case .settings:
            changeKeys()
            configuration?.focusHotkeys()
        case .faves:
            changeKeys()
            configuration?.focusFavorites()
        case .tutorial: showTutorial()
        case .voicePacks: voicePacks()
        case .updates: checkUpdates()
        case .appearance: customize()
        case .restore: restore()
        default: break
        }
    }

    @objc private func shufflePet() { pet.shuffle() }
    @objc private func hidePet() { pet.stopPlayback() }

    private func shortcut(_ id: UInt32) {
        if desk.selection == nil && SimulatedTyping.handleConfirmation(id) { return }
        if id == Self.petID, petKey != nil {
            shufflePet()
            return
        }
        // Editing a binding keeps the original guard. Switching focus back to Home restores its commands.
        let editing = configuration?.window?.isKeyWindow == true
        guard registry.active[id] != nil, let action = shortcuts.globalCommand(id),
              (action == .recordScreen && desk.recordingActive) ||
                MenuBarItem.accepts(action, editingShortcuts: editing, modal: false) else { return }
        desk.cancelLaunch()
        run(action)
    }

    // Carbon receives only registered chords. No global key monitor.
    private func installShortcuts() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        let result = InstallEventHandler(GetApplicationEventTarget(), { _, event, _ in
            var id = EventHotKeyID()
            guard let event = event,
                  GetEventParameter(event, UInt32(kEventParamDirectObject), UInt32(typeEventHotKeyID),
                                    nil, MemoryLayout<EventHotKeyID>.size, nil, &id) == noErr,
                  id.signature == 0x4C756F42 else { return OSStatus(eventNotHandledErr) }
            let key = id.id
            CaptureSession.deliver {
                (NSApp.delegate as? LuobiDelegate)?.shortcut(key)
            }
            return noErr
        }, 1, &spec, nil, &handler)
        guard result == noErr else { return }
        _ = registry.change(shortcuts, startup: true, register: Self.register, release: Self.releaseKey)
        petKey = Self.register(code: UInt32(kVK_Space), mask: UInt32(controlKey), id: Self.petID)
    }

    private static func register(_ key: KeyChord) -> EventHotKeyRef? {
        register(code: key.code, mask: key.mask, id: key.id)
    }

    private static func register(code: UInt32, mask: UInt32, id: UInt32) -> EventHotKeyRef? {
        var reference: EventHotKeyRef?
        let hotkey = EventHotKeyID(signature: 0x4C756F42, id: id)
        guard RegisterEventHotKey(code, mask, hotkey,
                                  GetApplicationEventTarget(), 0, &reference) == noErr else { return nil }
        return reference
    }

    private static func releaseKey(_ key: EventHotKeyRef) { UnregisterEventHotKey(key) }

    @objc private func changeKeys() {
        tutorial?.close()
        desk.simulatedTyping.cancel()
        quick?.simulatedTyping.cancel()
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        var pending: Shortcuts?
        if let prior = configuration, !prior.matchesAppearance(style) {
            pending = prior.read()
            prior.close()
        }
        if configuration == nil {
            configuration = ShortcutEditor(style: style, current: shortcuts) { [weak self] value in
                guard let self = self else { return nil }
                let sameKeys = LeftyCommand.allCases.allSatisfy { value[$0] == self.shortcuts[$0] }
                guard self.handler != nil || value.global.isEmpty || sameKeys else { return self.conflict }
                if self.handler != nil,
                   let failed = self.registry.change(value, startup: sameKeys, register: Self.register, release: Self.releaseKey) {
                    return self.style.l("\(failed.label) 已被占用，已保留原快捷键。",
                                        "\(failed.label) is unavailable. Your previous shortcuts were kept.")
                }
                if value.favoritesOnly {
                    self.desk.selection?.cancel()
                    self.desk.scanGeneration += 1
                    if let note = self.quick, !value.enabled(note.mode == .recent ? .recent : .write) { note.hide() }
                }
                self.shortcuts = value
                self.quick?.shortcuts = value
                self.desk.updateShortcuts(value, registered: Set(self.registry.active.keys))
                value.persist()
                self.updateLanguage()
                return nil
            }
            configuration?.closed = { [weak self] in self?.configuration = nil }
            configuration?.manageVoice = { [weak self] in self?.voicePacks() }
            if let pending { configuration?.display(pending) }
        }
        configuration?.showBeside(desk.panel)
    }

    func applicationWillTerminate(_ notification: Notification) {
        UpdatePanel.stop()
        desk.downloadPanel?.close()
        desk.captureSession.cancel()
        if desk.launching { desk.hide() }
        quick?.voice.cancel()
        quick?.simulatedTyping.cancel()
        desk.voice.cancel()
        desk.simulatedTyping.cancel()
        for key in registry.active.values { UnregisterEventHotKey(key) }
        if let petKey { UnregisterEventHotKey(petKey) }
        if let handler = handler { RemoveEventHandler(handler) }
        // Leave the persistent item to AppKit at exit so its placement survives.
    }
}
