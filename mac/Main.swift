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
    let desk = Desk(style: .load())
    private var item: NSStatusItem?
    private var keys: [EventHotKeyRef] = []
    private var handler: EventHandlerRef?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let bar = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item = bar
        if let button = bar.button {
            button.target = self
            button.action = #selector(statusClicked(_:))
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }
        desk.languageChanged = { [weak self] in self?.updateLanguage() }
        updateLanguage()
        desk.show()
        installShortcuts()
    }

    private func updateLanguage() {
        let name = desk.style.l("落笔", "Luobi")
        item?.button?.image = NSImage(systemSymbolName: "pencil.tip", accessibilityDescription: name)
        item?.button?.toolTip = name + "   ⌃⌥L   " + desk.style.l("右键打开菜单", "Right-click for options")
        // Keep standard text editing commands available in an accessory app.
        let main = NSMenu()
        let editing = NSMenu(title: desk.style.l("编辑", "Edit"))
        main.addItem(withTitle: editing.title, action: nil, keyEquivalent: "").submenu = editing
        for (title, action, key) in [(desk.style.l("撤销", "Undo"), "undo:", "z"), (desk.style.l("重做", "Redo"), "redo:", "Z"),
                                     (desk.style.l("剪切", "Cut"), "cut:", "x"), (desk.style.l("复制", "Copy"), "copy:", "c"),
                                     (desk.style.l("粘贴", "Paste"), "paste:", "v"), (desk.style.l("全选", "Select All"), "selectAll:", "a")] {
            editing.addItem(withTitle: title, action: Selector(action), keyEquivalent: key)
        }
        NSApp.mainMenu = main
    }

    @objc private func statusClicked(_ sender: NSStatusBarButton) {
        if NSApp.currentEvent?.type == .rightMouseUp {
            let menu = NSMenu()
            for (title, selector) in [(desk.style.l("打开落笔", "Open Luobi") + "    ⌃⌥L", #selector(Desk.show)),
                                     (desk.style.l("屏幕取词", "Capture Text") + "    ⌃⌥O", #selector(Desk.scan)),
                                     (desk.style.l("外观与形状", "Appearance & Shape"), #selector(Desk.customize)),
                                     (desk.style.l("恢复默认外观", "Reset Appearance"), #selector(Desk.restore))] {
                menu.addItem(withTitle: title, action: selector, keyEquivalent: "").target = desk
            }
            menu.addItem(.separator())
            menu.addItem(withTitle: desk.style.l("退出并清除草稿", "Quit and Clear Draft"), action: #selector(NSApplication.terminate(_:)),
                         keyEquivalent: "q").target = NSApp
            menu.popUp(positioning: nil, at: NSPoint(x: 0, y: sender.bounds.minY), in: sender)
        } else {
            desk.toggle()
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        desk.show()
        return true
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard !desk.editor.string.isEmpty else { return .terminateNow }
        let alert = NSAlert()
        alert.window.appearance = desk.panel.appearance
        alert.messageText = desk.style.l("退出并清除草稿？", "Quit and clear the draft?")
        alert.informativeText = desk.style.l("草稿只保留在内存中。", "Your draft is kept in memory and will be lost when you quit.")
        alert.addButton(withTitle: desk.style.l("继续写", "Keep Writing"))
        alert.addButton(withTitle: desk.style.l("退出并清除", "Quit and Clear"))
        return alert.runModal() == .alertSecondButtonReturn ? .terminateNow : .terminateCancel
    }

    // Register only these two chords. No global input monitor or accessibility permission.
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
                guard let delegate = NSApp.delegate as? LuobiDelegate else { return }
                if key == 1 { delegate.desk.toggle() } else { delegate.desk.scan() }
            }
            return noErr
        }, 1, &spec, nil, &handler)
        if result == noErr {
            for (index, code) in [kVK_ANSI_L, kVK_ANSI_O].enumerated() {
                var reference: EventHotKeyRef?
                let id = EventHotKeyID(signature: 0x4C756F42, id: UInt32(index + 1))
                if RegisterEventHotKey(UInt32(code), UInt32(controlKey | optionKey), id,
                                       GetApplicationEventTarget(), 0, &reference) == noErr, let key = reference {
                    keys.append(key)
                }
            }
        }
        if keys.count != 2 { desk.inform(desk.style.l("快捷键被占用，请使用菜单栏图标。", "Shortcut in use. Open Luobi from the menu bar.")) }
    }

    func applicationWillTerminate(_ notification: Notification) {
        desk.simulatedTyping.cancel()
        for key in keys { UnregisterEventHotKey(key) }
        if let handler = handler { RemoveEventHandler(handler) }
        if let item = item { NSStatusBar.system.removeStatusItem(item) }
    }
}
