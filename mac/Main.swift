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
    // Keep the workspace, OCR and input tools off the launch path.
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
        showQuick()
        if !UserDefaults.standard.bool(forKey: tutorialSeen) { showTutorial() }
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
            menu.addItem(.separator())
            menu.addItem(withTitle: style.l("快捷键…", "Keyboard Shortcuts…"), action: #selector(changeKeys), keyEquivalent: "").target = self
            menu.addItem(withTitle: style.l("外观与形状", "Appearance & Shape"), action: #selector(customize), keyEquivalent: "").target = self
            menu.addItem(withTitle: style.l("恢复默认外观", "Reset Appearance"), action: #selector(restore), keyEquivalent: "").target = self
            menu.addItem(withTitle: style.l("新手教程", "Getting Started"), action: #selector(showTutorial), keyEquivalent: "").target = self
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
        guard quick.hasDraft || loadedDesk?.editor.string.isEmpty == false else { return .terminateNow }
        let alert = NSAlert()
        alert.window.appearance = quick.panel.appearance
        alert.messageText = style.l("退出并清除全部内容？", "Quit and clear all notes?")
        alert.informativeText = style.l("未保存的快写、最近记录和工作台草稿只保留在内存中，退出后无法恢复。",
                                        "Unfinished text, recent notes and the workspace draft exist only in memory and will be lost.")
        alert.addButton(withTitle: style.l("继续写", "Keep Writing"))
        alert.addButton(withTitle: style.l("退出并清除", "Quit and Clear"))
        return alert.runModal() == .alertSecondButtonReturn ? .terminateNow : .terminateCancel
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
    @objc private func customize() { tutorial?.close(); quick.hide(); desk.customize() }
    @objc private func restore() { tutorial?.close(); quick.hide(); desk.restore() }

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
        loadedDesk?.simulatedTyping.cancel()
        for key in registry.active.values { UnregisterEventHotKey(key) }
        if let handler = handler { RemoveEventHandler(handler) }
        if let item = item { NSStatusBar.system.removeStatusItem(item) }
    }
}
