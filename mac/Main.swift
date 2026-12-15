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
            button.image = NSImage(systemSymbolName: "pencil.tip", accessibilityDescription: "落笔")
            button.toolTip = "落笔   ⌃⌥L   右键打开菜单"
            button.target = self
            button.action = #selector(statusClicked(_:))
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }

        // Keep standard text editing commands available in an accessory app.
        let main = NSMenu()
        let editing = NSMenu(title: "编辑")
        main.addItem(withTitle: "编辑", action: nil, keyEquivalent: "").submenu = editing
        for (title, action, key) in [("撤销", "undo:", "z"), ("重做", "redo:", "Z"),
                                     ("剪切", "cut:", "x"), ("复制", "copy:", "c"),
                                     ("粘贴", "paste:", "v"), ("全选", "selectAll:", "a")] {
            editing.addItem(withTitle: title, action: Selector(action), keyEquivalent: key)
        }
        NSApp.mainMenu = main
        desk.show()
        installShortcuts()
    }

    @objc private func statusClicked(_ sender: NSStatusBarButton) {
        if NSApp.currentEvent?.type == .rightMouseUp {
            let menu = NSMenu()
            for (title, selector) in [("打开落笔    ⌃⌥L", #selector(Desk.show)),
                                     ("屏幕取词    ⌃⌥O", #selector(Desk.scan)),
                                     ("外观与形状", #selector(Desk.customize)),
                                     ("恢复默认外观", #selector(Desk.restore))] {
                menu.addItem(withTitle: title, action: selector, keyEquivalent: "").target = desk
            }
            menu.addItem(.separator())
            menu.addItem(withTitle: "退出并清除草稿", action: #selector(NSApplication.terminate(_:)),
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
        alert.messageText = "退出并清除草稿？"
        alert.informativeText = "草稿只保留在内存中。"
        alert.addButton(withTitle: "继续写")
        alert.addButton(withTitle: "退出并清除")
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
        if keys.count != 2 { desk.inform("快捷键被占用，请使用菜单栏图标。") }
    }

    func applicationWillTerminate(_ notification: Notification) {
        desk.simulatedTyping.cancel()
        for key in keys { UnregisterEventHotKey(key) }
        if let handler = handler { RemoveEventHandler(handler) }
        if let item = item { NSStatusBar.system.removeStatusItem(item) }
    }
}
