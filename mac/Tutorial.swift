import AppKit

private enum Lesson: Int, CaseIterable {
    case write, recent, workspace, revise, voice, toolbar, capture, delivery, appearance
}

@MainActor
final class Tutorial: NSPanel {
    private var style: Appearance
    private let shortcuts: Shortcuts
    private let active: Set<UInt32>
    private var dismissed: (() -> Void)?
    private weak var previousWindow: NSWindow?
    private let counter = NSTextField(labelWithString: "")
    let command = NSTextField(labelWithString: "")
    private let heading = NSTextField(labelWithString: "")
    let detail = NSTextField(wrappingLabelWithString: "")
    private let demo = TutorialDemo(frame: NSRect(x: 24, y: 164, width: 488, height: 168))
    private let skip = StudioButton(frame: .zero)
    private let languageButton = StudioButton(frame: .zero)
    private let back = StudioButton(frame: .zero)
    private let forward = StudioButton(frame: .zero)
    private let replay = StudioButton(frame: .zero)
    private var animation: Task<Void, Never>?
    private(set) var stepIndex = 0
    override var canBecomeKey: Bool { true }

    init(style: Appearance, shortcuts: Shortcuts, active: Set<UInt32>, dismissed: @escaping () -> Void) {
        self.style = style
        self.shortcuts = shortcuts
        self.active = active
        self.dismissed = dismissed
        super.init(contentRect: NSRect(x: 0, y: 0, width: 536, height: 438),
                   styleMask: [.titled, .closable], backing: .buffered, defer: false)
        contentView = StudioPaper(frame: NSRect(x: 0, y: 0, width: 536, height: 438))
        appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        backgroundColor = style.paper
        level = .floating
        isReleasedWhenClosed = false
        isRestorable = false
        titlebarAppearsTransparent = true
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        func label(_ field: NSTextField, _ frame: NSRect, _ size: CGFloat, _ weight: NSFont.Weight, _ color: NSColor) {
            field.frame = frame
            field.font = .systemFont(ofSize: size, weight: weight)
            field.textColor = color
            contentView?.addSubview(field)
        }
        label(counter, NSRect(x: 24, y: 394, width: 100, height: 20), 13, .semibold, style.secondary)
        label(command, NSRect(x: 124, y: 394, width: 388, height: 20), 13, .medium, style.secondary)
        command.alignment = .right
        label(heading, NSRect(x: 23, y: 348, width: 490, height: 34), 24, .semibold, style.ink)
        demo.style = style
        demo.shortcuts = shortcuts
        demo.reviseHint = shortcuts.hint(.revise)
        contentView?.addSubview(demo)
        label(detail, NSRect(x: 24, y: 70, width: 488, height: 78), 15, .regular, style.ink)
        func button(_ control: StudioButton, _ x: CGFloat, _ width: CGFloat, _ action: Selector) {
            control.frame = NSRect(x: x, y: 18, width: width, height: 34)
            control.style = style
            control.isBordered = false
            control.target = self
            control.action = action
            contentView?.addSubview(control)
        }
        button(skip, 24, 65, #selector(skipTour))
        skip.keyEquivalent = "\u{1b}"
        button(replay, 97, 86, #selector(play))
        button(languageButton, 191, 82, #selector(switchLanguage))
        button(back, 315, 88, #selector(goBack))
        button(forward, 411, 101, #selector(advance))
        forward.primary = true
        forward.keyEquivalent = "\r"
        center()
        refresh()
    }

    required init?(coder: NSCoder) { return nil }

    func present() {
        if !isVisible { previousWindow = NSApp.keyWindow }
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        makeKeyAndOrderFront(nil)
        play()
    }

    override func sendEvent(_ event: NSEvent) {
        if event.type == .keyDown, event.modifierFlags.intersection([.command, .control, .option, .shift]).isEmpty {
            switch event.keyCode {
            case 123: goBack(); return
            case 124: if stepIndex + 1 < Lesson.allCases.count { advance() }; return
            default: break
            }
        }
        super.sendEvent(event)
    }

    override func cancelOperation(_ sender: Any?) { close() }
    @objc private func skipTour() { close() }
    @objc func switchLanguage() {
        style.english.toggle()
        demo.style = style
        refresh()
    }
    override func close() {
        animation?.cancel()
        let restoreFocus = isKeyWindow && NSApp.isActive
        super.close()
        if restoreFocus, let previousWindow, previousWindow.isVisible { previousWindow.makeKey() }
        let notify = dismissed
        dismissed = nil
        notify?()
    }

    @objc func goBack() {
        guard stepIndex > 0 else { return }
        stepIndex -= 1
        refresh()
    }

    @objc func advance() {
        guard stepIndex + 1 < Lesson.allCases.count else { close(); return }
        stepIndex += 1
        refresh()
    }

    private func refresh() {
        let l = style.l
        title = l("左助 · 新手教程", "Lefty · Getting Started")
        languageButton.title = l("English", "Chinese")
        skip.title = l("跳过", "Skip")
        replay.title = l("重播动画", "Replay")
        back.title = l("上一步", "Back")
        let count = Lesson.allCases.count
        counter.stringValue = l("第 \(stepIndex + 1) / \(count) 步", "Step \(stepIndex + 1) of \(count)")
        back.isEnabled = stepIndex > 0
        forward.title = stepIndex + 1 == count ? l("完成", "Finish") : l("下一步", "Next")
        func route(_ action: LeftyCommand, _ name: String) -> String {
            guard shortcuts.enabled(action) else { return LeftyCommand.settings.name(style) + " → " + name }
            if let key = shortcuts[action].first(where: { active.contains($0.id) }) { return "\(name)    \(key.label)" }
            return l("右击菜单栏图标 → ", "Right-click menu bar icon → ") + name
        }
        func tool(_ action: LeftyCommand) -> String {
            let menu = shortcuts.enabled(action) ? l("更多工具", "More Tools") : LeftyCommand.settings.name(style)
            let hint = action.scope == .global ? "" : shortcuts.hint(action)
            return menu + " → " + action.name(style) + hint
        }
        demo.saveKey = shortcuts[.save].first?.label ?? l("保存并复制", "Save & Copy")
        demo.lesson = Lesson.allCases[stepIndex]
        switch demo.lesson {
        case .write:
            command.stringValue = route(.write, l("快写", "Quick Note"))
            heading.stringValue = l("记下第一个想法", "Jot down a thought")
            let save = shortcuts[.save].first.map { l("按 \($0.label)", "press \($0.label)") } ??
                l("点左侧图标", "click the left icon")
            detail.stringValue = l("输入文字后\(save)，原文会存到最近记录并复制到剪贴板。快写收起，工作台保留草稿。在目标框按 ⌘V 粘贴。Esc 只收起快写。",
                                   "In Quick Note, \(save) to save and copy your text. Quick Note closes. The workspace keeps its draft. Press ⌘V to paste. Esc hides an unfinished note.")
            if !shortcuts.enabled(.save) {
                demo.saveKey = ""
                detail.stringValue = l("在「常用功能与快捷键」中勾选「保存并复制」即可恢复保存。按 Esc 收起并保留未存草稿。",
                                       "Enable Save & Copy in Favorites & Shortcuts to save. Esc hides the unfinished draft.")
            }
        case .recent:
            command.stringValue = route(.recent, l("最近记录", "Recent Notes"))
            heading.stringValue = l("找回刚才的记录", "Find a recent note")
            detail.stringValue = l("用 ↑ ↓ 或滚轮选择一条记录，按回车复制。最多暂存最近 50 条。记录和工作台草稿只保存在内存，退出前请把重要文字另存。",
                                   "Use ↑ ↓ or scroll to select a note. Press Return to copy it. The latest 50 notes and your workspace draft stay in memory only. Save important text elsewhere before quitting.")
        case .workspace:
            command.stringValue = shortcuts.enabled(.workspace) ? route(.workspace, l("打开工作台", "Open Workspace"))
                : l("单击菜单栏图标打开工作台", "Click the menu bar icon to open the workspace")
            heading.stringValue = l("熟悉工作台布局", "Explore the workspace")
            let header = shortcuts.enabled(.appearance) && shortcuts.enabled(.pin)
                ? l("标志旁可换主题或置顶。", "Change the theme or pin the window beside the logo. ") : ""
            detail.stringValue = l("启动后直接进入工作台。\(header)点右上角「⋯」→「常用功能与快捷键」调整左下角的工具。拖动右下角箭头调整大小，双击恢复自动调整。",
                                   "Lefty opens here. \(header)Use ⋯ → Favorites & Shortcuts to arrange tools at bottom left. Drag the corner arrow to resize or double-click to reset.")
        case .revise:
            command.stringValue = tool(.revise)
            heading.stringValue = l("在工作台里修改草稿", "Revise a draft")
            detail.stringValue = l("用系统输入法写字。选中想修改的文字，点「回改」，在「改为」中输入新内容。先核对预览，再点选要应用的结果。按 ⌘Z 可撤销。",
                                   "Select the words to change and choose Revise. Type new text in Replace with. Check the preview, then click a result to apply it. Press ⌘Z to undo.")
        case .voice:
            command.stringValue = shortcuts.enabled(.voicePacks) ? tool(.voicePacks)
                : LeftyCommand.settings.name(style) + l(" → 管理语音包…", " → Speech Files…")
            heading.stringValue = l("下载模型，开始离线听写", "Set up offline dictation")
            let mic = shortcuts.localVoice.map { l("点麦克风或按 \($0.label)", "click the mic or press \($0.label)") }
                ?? l("点麦克风", "click the mic")
            detail.stringValue = l("选模型后点「下载并校验」安装引擎和模型。用「浏览器下载」获取的模型需点「导入文件…」校验。\(mic)，允许访问。再点一次结束并在本机转写。Esc 取消。",
                                   "Download & Verify installs the engine and model. Use Import File for browser downloads. Then \(mic) and allow access. Click again to transcribe locally. Esc cancels.")
            if !shortcuts.enabled(.voice) {
                detail.stringValue = l("选模型后点「下载并校验」安装引擎和模型。听写已移除，请在「常用功能与快捷键」选「开始或结束听写」，点「重新添加」后再使用麦克风。",
                                       "Download & Verify installs the engine and model. To restore the mic, open Favorites & Shortcuts, select Toggle Dictation and click Reinstall Tool.")
            }
        case .toolbar:
            demo.restoreCapture = [LeftyCommand.scan, .recordScreen].first { !shortcuts.enabled($0) }
            if let removed = demo.restoreCapture {
                command.stringValue = tool(removed)
                heading.stringValue = l("恢复截图与录屏入口", "Restore capture and recording")
                detail.stringValue = l("打开「常用功能与快捷键」，选中已移除的工具并点「重新添加」。恢复「截图」和「打开系统录屏工具」后，可在截图工具栏点「录屏」。",
                                       "In Favorites & Shortcuts, select the removed tool and click Reinstall Tool. Restore both Capture and macOS Recording to use Record on the capture toolbar.")
                break
            }
            command.stringValue = route(.scan, LeftyCommand.scan.name(style))
            heading.stringValue = l("在截图工具栏切换模式", "Choose a capture mode")
            // Copy labels only. The detached controls never receive a capture or recording callback.
            let controls = CaptureControls(style: style, shortcuts: shortcuts, recording: false)
            demo.captureButtons = controls.buttons.map { ($0.identifier?.rawValue ?? "", $0.title) }
            let formats = [LeftyCommand.recordGIF, .recordAPNG].filter(shortcuts.enabled)
                .map { $0 == .recordGIF ? "GIF" : "APNG" }.joined(separator: l(" 或 ", " or "))
            let tools = formats.isEmpty ? "" : l("「工具」里可录 \(formats)。", "Tools offers \(formats). ")
            detail.stringValue = l("框选前，在右下角切换截图模式。\(tools)点「录屏」或按 R 打开 macOS 录屏控件，在「选项」核对麦克风和存储位置，再点「录制」。",
                                   "Before dragging, choose a mode at bottom right. \(tools)Click Record or press R for macOS controls. Check the microphone and save location in Options before recording.")
        case .capture:
            command.stringValue = route(.scan, l("截图", "Capture"))
            heading.stringValue = l("把屏幕上的文字放进草稿", "Capture text from the screen")
            detail.stringValue = l("首次取词需允许屏幕录制。按 A 框选并拖出范围，在结果面板按 O 搜索，点选词句插入草稿。按 C 复制图片、P 贴图、E 标注。滚轮缩放贴图，Esc 关闭。",
                                   "Allow Screen Recording for local OCR. Press A and drag. In the results, press O to search and click text to insert it. C copies the image, P pins it and E annotates it. Scroll to zoom a pin. Esc closes it.")
            if shortcuts.favoritesOnly {
                detail.stringValue = l("取词需允许屏幕录制。启用截图后，按 A 框选并拖出范围。在结果面板按 O 搜索，点选词句插入草稿。可在「常用功能与快捷键」恢复更多截图工具。",
                                       "Allow Screen Recording for local OCR. With Capture enabled, press A and drag. Press O to search the results and click text to insert it. Restore more tools in Favorites & Shortcuts.")
            }
        case .delivery:
            command.stringValue = tool(.simulate)
            heading.stringValue = l("核对目标再输入", "Check the destination first")
            detail.stringValue = l("可以复制或拖出草稿。模拟键盘输入只支持单行，需辅助功能权限。先选中其他应用的普通可编辑文本框，再点「确认输入」。切换焦点可中止，请核对已输入的文字。",
                                   "Copy or drag a draft. For single-line typing, allow Accessibility access. Choose Simulate Typing, click an editable field in another app, then click Confirm typing. Change focus to stop and check the result.")
        case .appearance:
            command.stringValue = shortcuts.enabled(.appearance)
                ? LeftyCommand.appearance.name(style) + shortcuts.hint(.appearance) : tool(.appearance)
            heading.stringValue = l("让工作台更合心意", "Make the workspace yours")
            detail.stringValue = l("点标志旁的「语言与主题」。画出轮廓或导入素描，拖动圆点调整后点「应用」。按住 Option 拖动轮廓上的图标可调整位置。右击菜单栏图标，选择「新手教程」即可重看。",
                                   "Draw a shape or import a sketch. Drag the dots, then click Apply. Option-drag icons on the outline to move them. To replay, right-click the menu bar icon and choose Getting Started.")
        }
        forward.setAccessibilityHelp(counter.stringValue + "   " + heading.stringValue)
        play()
    }

    // Run one short sequence per step. No timers while hidden or between steps.
    @objc private func play() {
        animation?.cancel()
        replay.isHidden = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        guard isVisible, !replay.isHidden else { demo.progress = 1; return }
        demo.progress = 0
        animation = Task { [weak self] in
            for frame in 1...72 {
                try? await Task.sleep(nanoseconds: 41_666_667)
                guard !Task.isCancelled, let self else { return }
                if NSWorkspace.shared.accessibilityDisplayShouldReduceMotion || !self.isVisible {
                    self.demo.progress = 1
                    return
                }
                self.demo.progress = CGFloat(frame) / 72
            }
        }
    }

    // Deterministic offscreen self-test. Leave the reduced-motion frame visible.
    func hasDistinctDemoFrames() throws -> Bool {
        func render(_ progress: CGFloat) throws -> Data {
            demo.progress = progress
            guard let image = demo.bitmapImageRepForCachingDisplay(in: demo.bounds) else { throw OutlineError.invalid }
            demo.cacheDisplay(in: demo.bounds, to: image)
            guard let data = image.representation(using: .png, properties: [:]) else { throw OutlineError.invalid }
            return data
        }
        let start = try render(0)
        let middle = try render(0.5)
        let end = try render(1)
        return start != middle && middle != end && start != end
    }
}

// Use sample strings and drawing primitives only. A replay never downloads a
// model, starts a recording or touches the editor, pasteboard or screen.
private final class TutorialDemo: NSView {
    var style = Appearance.standard
    var shortcuts = Shortcuts()
    var lesson = Lesson.write
    var saveKey = ""
    var reviseHint = ""
    var restoreCapture: LeftyCommand?
    var captureButtons: [(key: String, title: String)] = []
    var progress: CGFloat = 1 { didSet { needsDisplay = true } }
    private func phase(_ from: CGFloat, _ to: CGFloat) -> CGFloat {
        let t = min(1, max(0, (progress - from) / (to - from)))
        return t * t * (3 - 2 * t)
    }

    private func box(_ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, _ color: NSColor, _ radius: CGFloat = 10) {
        color.setFill()
        NSBezierPath(roundedRect: CGRect(x: x, y: y, width: w, height: h), xRadius: radius, yRadius: radius).fill()
    }

    @discardableResult
    private func text(_ string: String, _ x: CGFloat, _ y: CGFloat, _ size: CGFloat, _ color: NSColor,
                      centered: Bool = false, weight: NSFont.Weight = .regular) -> CGFloat {
        let attributes: [NSAttributedString.Key: Any] = [
            .font: NSFont.systemFont(ofSize: size, weight: weight), .foregroundColor: color
        ]
        let value = string as NSString
        let extent = value.size(withAttributes: attributes)
        let origin = CGPoint(x: x - (centered ? extent.width / 2 : 0), y: y - extent.height / 2)
        value.draw(at: origin, withAttributes: attributes)
        return origin.x + extent.width
    }

    private func chip(_ label: String, _ x: CGFloat, _ y: CGFloat, _ width: CGFloat, active: Bool) {
        box(x - width / 2, y - 14, width, 28, active ? style.accent : style.layer, 14)
        text(label, x, y, 13, active ? style.onAccent : style.ink, centered: true, weight: .medium)
    }

    private func type(_ string: String, _ x: CGFloat, _ y: CGFloat, _ amount: CGFloat) {
        let part = String(string.prefix(Int(CGFloat(string.count) * amount)))
        let end = text(part, x, y, 17, style.ink)
        if amount < 1 { box(end + 2, y - 10, 2, 20, style.ink, 1) }
    }

    private func icon(_ name: String, _ x: CGFloat, _ y: CGFloat, active: Bool = false) {
        if active { box(x - 14, y - 14, 28, 28, style.accent, 8) }
        let config = NSImage.SymbolConfiguration(pointSize: 16, weight: .medium)
            .applying(NSImage.SymbolConfiguration(paletteColors: [active ? style.onAccent : style.ink]))
        guard let image = NSImage(systemSymbolName: name, accessibilityDescription: nil)?.withSymbolConfiguration(config) else { return }
        image.draw(in: NSRect(x: x - image.size.width / 2, y: y - image.size.height / 2,
                              width: image.size.width, height: image.size.height))
    }

    override func draw(_ dirtyRect: NSRect) {
        let l = style.l
        let note = l("周五去看展", "Visit the gallery on Friday")
        let time = l("下午三点", "3 pm")
        box(0, 0, bounds.width, bounds.height, style.layer, 16)
        switch lesson {
        case .write:
            let saved = progress > 0.78
            let rise = phase(0.66, 0.84) * 8
            box(44, 68 + rise, 400, 54, style.paper, 16)
            if let mark = LuobiMark.template(20, label: l("左助", "Lefty")) {
                mark.draw(in: CGRect(x: 62, y: 85 + rise, width: 20, height: 20))
            }
            type(note, 96, 95 + rise, phase(0.03, 0.61))
            let label = saved ? l("✓ 已保存并复制", "✓ Saved & Copied") : saveKey
            chip(saveKey.isEmpty ? l("保存已移除", "Save removed") : label, 244, 36, 148, active: !saveKey.isEmpty)
        case .recent:
            box(74, 18, 340, 132, style.paper, 14)
            text(l("最近", "Recent") + "    3 / 50", 92, 132, 13, style.secondary, weight: .medium)
            let offset = phase(0.16, 0.48)
            box(84, 86 - offset * 30, 320, 28, style.layer, 8)
            for (index, entry) in [note, l("展厅入口", "Gallery entrance"), time].enumerated() {
                text(entry, 96, 100 - CGFloat(index) * 30, 14, style.ink)
            }
            if progress > 0.7 { chip(l("✓ 已复制", "✓ Copied"), 348, 70, 94, active: true) }
        case .workspace:
            let resize = phase(0.58, 0.90)
            let right = 376 + 70 * resize
            let bottom = 36 - 20 * resize
            box(42, bottom, right - 42, 152 - bottom, style.paper, 14)
            LuobiMark.template(18, label: l("左助", "Lefty"))?.draw(in: NSRect(x: 58, y: 120, width: 18, height: 18))
            if shortcuts.enabled(.appearance) { icon(LeftyCommand.appearance.symbol, 102, 129, active: progress < 0.25) }
            if shortcuts.enabled(.pin) { icon("pin", shortcuts.enabled(.appearance) ? 136 : 102, 129) }
            icon("ellipsis", right - 58, 129, active: progress >= 0.25 && progress < 0.58)
            icon("minus", right - 24, 129)
            type(note, 60, 91, phase(0.04, 0.48))
            let favorites = shortcuts.toolbar
            for (index, action) in favorites.prefix(6).enumerated() {
                icon(action.symbol, 67 + CGFloat(index) * 36, bottom + 22)
            }
            if favorites.count > 6 { icon("chevron.down", 283, bottom + 22) }
            if favorites.isEmpty { icon("hand.draw", right - 92, 129) }
            else { icon("hand.draw", right - 58, bottom + 22) }
            icon("arrow.up.left.and.arrow.down.right", right - 24, bottom + 22, active: progress >= 0.58)
        case .revise:
            box(48, 20, 392, 128, style.paper, 14)
            text(l("回改", "Revise") + reviseHint, 68, 126, 13, style.secondary, weight: .medium)
            let changed = progress > 0.80
            let later = l("下午四点", "4 pm")
            let x = text(l("见面时间    ", "Meet at "), 68, 94, 17, style.ink)
            box(x - 2, 81, (style.english ? 48 : 72) * phase(0, 0.24), 26, style.layer, 4)
            text(changed ? later : time, x, 94, 17, style.ink)
            text(time + "   →", 68, 50, 16, style.secondary)
            type(later, 175, 50, phase(0.30, 0.64))
            chip(changed ? l("✓ 已替换", "✓ Replaced") : l("替换", "Replace"), 364, 50, 112, active: progress > 0.64)
        case .voice:
            box(26, 9, 436, 150, style.paper, 14)
            let models = ["Qwen3-ASR 0.6B Q4 · " + l("中文推荐", "Chinese"),
                          "Transcribe 2 Nano Q8 · " + l("英文推荐", "English")]
            for (index, model) in models.enumerated() {
                let y = 141 - CGFloat(index) * 24
                let selected = progress > 0.08 && index == (style.english ? 1 : 0)
                if selected { icon("checkmark", 48, y) }
                text(model, 66, y, 13, style.ink, weight: selected ? .semibold : .regular)
                text(l("浏览器下载", "Browser download") + " ↗", 383, y, 12, style.ink, centered: true)
            }
            chip(l("下载并校验", "Download & Verify"), 130, 85, 156, active: progress >= 0.20)
            chip(l("导入文件…", "Import File…"), 273, 85, 114, active: false)
            chip(l("暂停", "Pause"), 388, 85, 96, active: false)
            box(52, 55, 384, 6, style.layer, 3)
            box(52, 55, 384 * phase(0.24, 0.80), 6, style.accent, 3)
            let verified = progress >= 0.86
            icon("mic", 66, 31, active: verified)
            text(verified ? l("✓ 已校验，离线语音包已就绪", "✓ Verified. Speech files are ready.") :
                    l("语音包来自 GitHub 和 Hugging Face", "Speech files from GitHub and Hugging Face"),
                 90, 31, 13, style.ink)
        case .toolbar:
            if let removed = restoreCapture {
                box(36, 32, 416, 104, style.paper, 14)
                text(LeftyCommand.settings.name(style), 56, 111, 15, style.ink, weight: .medium)
                chip(removed.name(style), 149, 70, 192, active: progress >= 0.25)
                chip(l("重新添加", "Reinstall Tool"), 360, 70, 140, active: progress >= 0.65)
                break
            }
            let record = progress >= 0.62
            let window = progress >= 0.20 && !record
            let delay = window && progress >= 0.40
            let key = record ? "R" : (window ? "W" : "A")
            box(20, 88, 448, 64, style.paper, 12)
            icon(record ? "record.circle" : "macwindow", 52, 120, active: record)
            let mode = record ? l("macOS 录屏", "macOS Recording") : (captureButtons.first { $0.key == key }?.title ?? "")
            text(mode, 82, 120, 16, style.ink, weight: .medium)
            if record || delay {
                text(record ? l("选项 → 录制", "Options → Record") : l("延时 3 秒", "3s delay"),
                     370, 120, 14, style.secondary, centered: true)
            }
            let width = CGFloat(captureButtons.count) * 64 + 8
            let left = bounds.midX - width / 2
            box(left, 10, width, 46, style.paper, 10)
            for (index, button) in captureButtons.enumerated() {
                let x = left + 36 + CGFloat(index) * 64
                let selected = button.key == key || (delay && button.key == "D")
                text(button.key == "tools" ? "" : button.key, x, 71, 12, style.secondary, centered: true, weight: .medium)
                chip(button.title, x, 33, 60, active: selected)
            }
        case .capture:
            let region = l("南门入口", "South entrance")
            box(54, 70, 380, 76, style.paper, 12)
            text(region, 244, 108, 21, style.ink, centered: true, weight: .medium)
            let amount = phase(0.03, 0.53)
            let crop = CGRect(x: 132, y: 132 - 48 * amount, width: 224 * amount, height: 48 * amount)
            style.ink.setStroke()
            let frame = NSBezierPath(rect: crop)
            frame.lineWidth = 1.5
            frame.stroke()
            box(crop.maxX - 3, crop.minY - 3, 6, 6, style.ink, 2)
            if progress > 0.56 {
                chip(region + "    " + l("插入", "Insert"), 244, 29 + phase(0.55, 0.72) * 8, 224, active: progress > 0.75)
            }
        case .delivery:
            box(54, 18, 380, 132, style.paper, 14)
            text(l("普通文本框", "Editable field"), 74, 129, 13, style.secondary, weight: .medium)
            box(72, 76, 344, 36, style.layer, 8)
            if progress > 0.12 { type(note, 84, 94, phase(0.42, 0.95)) }
            let done = progress >= 0.95
            let action = progress < 0.42 ? l("确认输入", "Confirm typing") : l("停止", "Stop")
            chip(done ? l("✓ 请核对", "✓ Check text") : action, 341, 46, 150, active: progress > 0.25)
        case .appearance:
            let selected = progress > 0.28
            let outline = (selected ? DraftShape.bubble : .round).path(in: CGRect(x: 46, y: 16, width: 232, height: 126))
            style.paper.setFill()
            outline.fill()
            LuobiMark.template(16, label: l("左助", "Lefty"))?.draw(in: NSRect(x: 64, y: 109, width: 16, height: 16))
            icon(LeftyCommand.appearance.symbol, 100, 117)
            icon("pin", 129, 117)
            icon("ellipsis", 222, 117)
            icon("minus", 251, 117)
            text(l("此刻的想法…", "A thought…"), 64, 91, 14, style.secondary)
            icon(LeftyCommand.voice.symbol, 72, 62)
            icon(LeftyCommand.scan.symbol, 100, 62)
            icon(LeftyCommand.revise.symbol, 129, 62)
            icon("hand.draw", 222, 62)
            icon("arrow.up.left.and.arrow.down.right", 251, 62)
            text(l("外形", "Shape"), 372, 124, 13, style.secondary, centered: true, weight: .medium)
            chip(selected ? l("对话框", "Bubble") : l("圆角", "Rounded"), 372, 91, 106, active: selected)
            chip(progress > 0.78 ? l("✓ 已应用", "✓ Applied") : l("应用", "Apply"), 372, 45, 106, active: progress > 0.58)
        }
    }
}
