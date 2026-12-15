import AppKit
import Carbon.HIToolbox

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
    private let quick = Quick(style: .load())
    private var style: Appearance { quick.style }
    private var loadedDesk: Desk?
    // Keep the workspace and OCR off the launch path.
    private var desk: Desk {
        if let existing = loadedDesk { return existing }
        let workspace = Desk(style: style)
        workspace.shortcuts = shortcuts
        workspace.openTutorial = { [weak self] in self?.showTutorial() }
        workspace.appearanceChanged = { [weak self] value in
            self?.quick.apply(value)
            self?.updateLanguage()
        }
        loadedDesk = workspace
        return workspace
    }
    private var item: NSStatusItem?
    private var registry = RegisteredKeys<EventHotKeyRef>()
    private var shortcuts = Shortcuts.load()
    private var configuration: ShortcutEditor?
    private var tutorial: Tutorial?
    private let tutorialSeen = "Luobi.tutorialSeen.v1"
    private var handler: EventHandlerRef?
    private var conflict: String {
        style.l("快捷键冲突，请用菜单栏打开。", "Shortcut unavailable. Use the menu bar.")
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        let bar = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item = bar
        if let button = bar.button {
            button.target = self
            button.action = #selector(statusClicked(_:))
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }
        quick.openStudio = { [weak self] in self?.customize() }
        quick.openWorkspace = { [weak self] in self?.workspace() }
        quick.shortcuts = shortcuts
        installShortcuts()
        updateLanguage()
        let firstRun = !UserDefaults.standard.bool(forKey: tutorialSeen)
        let screen = NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
        guard let screen, let logo = LaunchMark.make(on: screen.frame,
                reduceMotion: NSWorkspace.shared.accessibilityDisplayShouldReduceMotion) else {
            showQuick()
            if firstRun { showTutorial() }
            return
        }
        quick.show(.write, logo: logo)
        guard quick.launching else { return }
        logo.play(revealing: quick.panel) { [weak self] in
            guard let self, self.quick.launching else { return }
            guard NSApp.isActive, self.quick.panel.isKeyWindow, self.quick.panel.isVisible else {
                self.quick.hide()
                return
            }
            self.quick.cancelLaunch()
            if firstRun { self.showTutorial() }
        }
    }

    func applicationWillResignActive(_ notification: Notification) {
        if quick.launching { quick.hide() }
    }

    @objc private func showTutorial() {
        loadedDesk?.simulatedTyping.cancel()
        loadedDesk?.selection?.cancel()
        if let workspace = loadedDesk { workspace.scanGeneration += 1 }
        if tutorial == nil {
            tutorial = Tutorial(style: style, shortcuts: shortcuts, active: Set(registry.active.keys)) { [weak self] in
                guard let self else { return }
                UserDefaults.standard.set(true, forKey: self.tutorialSeen)
                self.tutorial = nil
            }
        }
        tutorial?.present()
    }

    private func updateLanguage() {
        tutorial?.close()
        let name = style.l("纸波纹", "Zephyr")
        item?.button?.image = LuobiMark.template(18, label: name)
        item?.button?.setAccessibilityLabel(name)
        item?.button?.toolTip = registry.active.count < 4 ? conflict :
            name + "   " + shortcuts.write.label + "   " + style.l("右键打开菜单", "Right-click for options")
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
        quick.cancelLaunch()
        if NSApp.currentEvent?.type == .rightMouseUp {
            let menu = NSMenu()
            if registry.active.count != 4 {
                menu.addItem(withTitle: conflict, action: nil, keyEquivalent: "")
                menu.addItem(.separator())
            }
            func add(_ title: String, _ action: Selector, _ key: KeyChord) {
                let suffix = registry.active[key.id] == nil ? "    ⚠︎ " + key.label : "    " + key.label
                menu.addItem(withTitle: title + suffix, action: action, keyEquivalent: "").target = self
            }
            add(style.l("快写", "Quick Note"), #selector(showQuick), shortcuts.write)
            add(style.l("最近记录", "Recent Notes"), #selector(showRecent), shortcuts.recent)
            add(style.l("打开工作台", "Open Workspace"), #selector(workspace), shortcuts.workspace)
            add(style.l("屏幕取词", "Capture Text"), #selector(scan), shortcuts.scan)
            let images = NSMenu(title: style.l("截图与录屏", "Capture & Record"))
            menu.addItem(withTitle: images.title, action: nil, keyEquivalent: "").submenu = images
            let imageActions = [
                (style.l("截图与二维码识别", "Capture Text & QR"), #selector(scan)),
                (style.l("编辑剪贴板图片", "Edit Clipboard Image"), #selector(editClipboard)),
                (style.l("置顶剪贴板图片", "Pin Clipboard Image"), #selector(pinClipboard)),
                (style.l("置顶剪贴板文字", "Pin Clipboard Text"), #selector(pinText)),
                (style.l("整理全部贴图", "Arrange Pins"), #selector(arrangePins)),
                (style.l("全屏画板", "Whiteboard"), #selector(whiteboard)),
                (style.l("框选录制 5 秒 GIF", "Record Selection · 5s GIF"), #selector(recordGIF)),
                (style.l("框选录制 5 秒 APNG", "Record Selection · 5s APNG"), #selector(recordAPNG)),
                (style.l("打开系统录屏工具…", "Open macOS Recording Controls…"), #selector(recordScreen))
            ]
            for (title, action) in imageActions {
                images.addItem(withTitle: title, action: action, keyEquivalent: "").target = self
            }
            menu.addItem(.separator())
            menu.addItem(withTitle: style.l("快捷键…", "Keyboard Shortcuts…"), action: #selector(changeKeys), keyEquivalent: "").target = self
            menu.addItem(withTitle: style.l("外观与形状", "Appearance & Shape"), action: #selector(customize), keyEquivalent: "").target = self
            menu.addItem(withTitle: style.l("离线听写…", "Offline Dictation…"), action: #selector(voicePacks), keyEquivalent: "").target = self
            menu.addItem(withTitle: style.l("恢复默认外观", "Reset Appearance"), action: #selector(restore), keyEquivalent: "").target = self
            menu.addItem(withTitle: style.l("新手教程", "Getting Started"), action: #selector(showTutorial), keyEquivalent: "").target = self
            menu.addItem(withTitle: style.l("检查更新…", "Check for Updates…"), action: #selector(checkUpdates), keyEquivalent: "").target = self
            menu.addItem(.separator())
            menu.addItem(withTitle: style.l("退出并清除内容", "Quit and Clear Notes"), action: #selector(NSApplication.terminate(_:)),
                         keyEquivalent: "q").target = NSApp
            menu.popUp(positioning: nil, at: NSPoint(x: 0, y: sender.bounds.minY), in: sender)
        } else {
            showQuick()
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showQuick()
        return true
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        if quick.launching { quick.hide() }
        guard quick.hasDraft || loadedDesk?.editor.string.isEmpty == false else {
            return VoicePacks.finishBeforeQuit() ? .terminateNow : .terminateCancel
        }
        let alert = NSAlert()
        alert.window.appearance = quick.panel.appearance
        alert.messageText = style.l("退出并清除全部内容？", "Quit and clear all notes?")
        alert.informativeText = style.l("未保存的快写、最近记录和工作台草稿只保留在内存中，退出后无法恢复。",
                                        "Unfinished text, recent notes and the workspace draft exist only in memory and will be lost.")
        alert.addButton(withTitle: style.l("继续写", "Keep Writing"))
        alert.addButton(withTitle: style.l("退出并清除", "Quit and Clear"))
        guard alert.runModal() == .alertSecondButtonReturn else { return .terminateCancel }
        return VoicePacks.finishBeforeQuit() ? .terminateNow : .terminateCancel
    }

    private func open(_ mode: Quick.Mode) {
        tutorial?.close()
        loadedDesk?.selection?.cancel()
        loadedDesk?.hide()
        quick.show(mode)
    }
    @objc private func showQuick() { open(.write) }
    @objc private func showRecent() { open(.recent) }
    @objc private func workspace() { tutorial?.close(); quick.hide(); desk.show() }
    @objc private func scan() { tutorial?.close(); quick.hide(); desk.scan() }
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
    @objc private func arrangePins() { loadedDesk?.tools.arrangePins() }
    @objc private func whiteboard() {
        workspace()
        guard let frame = NSScreen.main?.visibleFrame,
              let image = CapturePixels.whiteboard(width: Int(frame.width), height: max(1, Int(frame.height) - 96)) else {
            desk.inform(style.l("无法打开画板。", "Could not open a whiteboard."))
            return
        }
        desk.editImage(image, scale: 1, board: true)
    }
    @objc private func recordGIF() { tutorial?.close(); quick.hide(); desk.chooseCapture(animation: .gif) }
    @objc private func recordAPNG() { tutorial?.close(); quick.hide(); desk.chooseCapture(animation: .apng) }
    @objc private func recordScreen() {
        tutorial?.close()
        quick.hide()
        loadedDesk?.selection?.cancel()
        loadedDesk?.hide()
        let utility = URL(fileURLWithPath: "/System/Applications/Utilities/Screenshot.app")
        NSWorkspace.shared.openApplication(at: utility, configuration: .init()) { [weak self] _, error in
            guard error != nil else { return }
            DispatchQueue.main.async {
                guard let self else { return }
                self.desk.show()
                self.desk.inform(self.style.l("请按 ⇧⌘5 打开系统录屏工具。", "Press ⇧⌘5 to open macOS recording controls."))
            }
        }
    }
    @objc private func customize() { tutorial?.close(); quick.hide(); desk.customize() }
    @objc private func restore() { tutorial?.close(); quick.hide(); desk.restore() }
    @objc private func checkUpdates() {
        loadedDesk?.simulatedTyping.cancel()
        UpdatePanel.present(style)
    }
    @objc private func voicePacks() {
        tutorial?.close()
        loadedDesk?.simulatedTyping.cancel()
        quick.voice.cancel()
        loadedDesk?.voice.cancel()
        VoicePacks.present(style)
    }

    private func shortcut(_ id: UInt32) {
        guard NSApp.modalWindow == nil, configuration?.window?.isVisible != true,
              registry.active[id] != nil else { return }
        if id == shortcuts.write.id { showQuick() }
        else if id == shortcuts.recent.id { showRecent() }
        else if id == shortcuts.workspace.id {
            if tutorial != nil { workspace() } else { quick.hide(); desk.toggle() }
        }
        else if id == shortcuts.scan.id { scan() }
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
            DispatchQueue.main.async {
                (NSApp.delegate as? LuobiDelegate)?.shortcut(key)
            }
            return noErr
        }, 1, &spec, nil, &handler)
        guard result == noErr else { return }
        _ = registry.change(shortcuts, startup: true, register: Self.register, release: Self.releaseKey)
    }

    private static func register(_ key: KeyChord) -> EventHotKeyRef? {
        var reference: EventHotKeyRef?
        let hotkey = EventHotKeyID(signature: 0x4C756F42, id: key.id)
        guard RegisterEventHotKey(key.code, key.mask, hotkey,
                                  GetApplicationEventTarget(), 0, &reference) == noErr else { return nil }
        return reference
    }

    private static func releaseKey(_ key: EventHotKeyRef) { UnregisterEventHotKey(key) }

    @objc private func changeKeys() {
        tutorial?.close()
        loadedDesk?.simulatedTyping.cancel()
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        if configuration?.window?.isVisible != true {
            configuration = ShortcutEditor(style: style, current: shortcuts) { [weak self] value in
                guard let self = self else { return nil }
                guard self.handler != nil else { return self.conflict }
                if let failed = self.registry.change(value, register: Self.register, release: Self.releaseKey) {
                    return self.style.l("\(failed.label) 已被占用，已保留原快捷键。",
                                        "\(failed.label) is unavailable. Your previous shortcuts were kept.")
                }
                self.shortcuts = value
                self.quick.shortcuts = value
                self.loadedDesk?.shortcuts = value
                value.persist()
                self.updateLanguage()
                return nil
            }
        }
        configuration?.showWindow(nil)
    }

    func applicationWillTerminate(_ notification: Notification) {
        UpdatePanel.stop()
        if quick.launching { quick.hide() }
        quick.voice.cancel()
        loadedDesk?.voice.cancel()
        loadedDesk?.simulatedTyping.cancel()
        for key in registry.active.values { UnregisterEventHotKey(key) }
        if let handler = handler { RemoveEventHandler(handler) }
        if let item = item { NSStatusBar.system.removeStatusItem(item) }
    }
}
