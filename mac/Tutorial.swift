import AppKit

private enum Lesson: Int, CaseIterable {
    case write, recent, workspace, capture, delivery, appearance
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
        demo.saveKey = shortcuts.save.label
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
        title = l("纸波纹 · 新手教程", "Zephyr · Getting Started")
        languageButton.title = l("English", "Chinese")
        skip.title = l("跳过", "Skip")
        replay.title = l("重播动画", "Replay")
        back.title = l("上一步", "Back")
        let count = Lesson.allCases.count
        counter.stringValue = l("第 \(stepIndex + 1) / \(count) 步", "Step \(stepIndex + 1) of \(count)")
        back.isEnabled = stepIndex > 0
        forward.title = stepIndex + 1 == count ? l("完成", "Finish") : l("下一步", "Next")
        func route(_ key: KeyChord, _ name: String) -> String {
            active.contains(key.id) ? "\(name)    \(key.label)" : l("右击菜单栏图标 → ", "Right-click menu bar icon → ") + name
        }
        demo.lesson = Lesson.allCases[stepIndex]
        switch demo.lesson {
        case .write:
            command.stringValue = route(shortcuts.write, l("快写", "Quick Note"))
            heading.stringValue = l("记下第一个想法", "Jot down a thought")
            detail.stringValue = l("打开快写，输入文字后按 \(shortcuts.save.label) 暂存并收起。按 Esc 只收起，未存的文字会留在原处。右击菜单栏图标可以修改快捷键或重看教程。",
                                   "Open Quick Note, type a thought, then press \(shortcuts.save.label) to save and hide it. Esc hides an unfinished note without clearing it. Right-click the menu bar icon to change shortcuts or replay this tour.")
        case .recent:
            command.stringValue = route(shortcuts.recent, l("最近记录", "Recent Notes"))
            heading.stringValue = l("找回刚才的记录", "Find a recent note")
            detail.stringValue = l("用 ↑ ↓ 或滚轮选择一条记录，按回车复制。最多暂存最近 50 条。记录和工作台草稿只保存在内存，退出前请把重要文字另存。",
                                   "Use ↑ ↓ or scroll to select a note. Press Return to copy it. The latest 50 notes and your workspace draft stay in memory only. Save important text elsewhere before quitting.")
        case .workspace:
            command.stringValue = route(shortcuts.workspace, l("打开工作台", "Open Workspace"))
            heading.stringValue = l("在工作台里修改草稿", "Revise a longer draft")
            let cycle = shortcuts.local(.input).map { key in
                l("在快写按 \(key.label) 进工作台，继续按可打开并轮换拼音、英文、手写和符号。",
                  "In Quick Note press \(key.label) for the workspace. Press it again to open and cycle through input tools. ")
            } ?? l("点键盘图标打开输入方式。", "Click the keyboard for input tools. ")
            detail.stringValue = cycle + l("按 Esc 回草稿。选中文字，打开「回改」\(shortcuts.hint(.revise))，输入替换内容，核对预览再点选应用。",
                                   "Esc returns to the draft. Select text and open Revise\(shortcuts.hint(.revise)). Enter a replacement and click its preview.")
        case .capture:
            command.stringValue = route(shortcuts.scan, l("屏幕取词", "Capture Text"))
            heading.stringValue = l("把屏幕上的文字放进草稿", "Capture text from the screen")
            detail.stringValue = l("拖出方框圈住文字，在识别结果里点选要插入的词句。识别在本机完成。首次取词需要屏幕录制权限。这里演示的是示例文字。",
                                   "Drag a box around the text, then choose a result to insert it into your draft. Recognition runs locally. Capture requires Screen Recording access. This demo uses sample text.")
        case .delivery:
            command.stringValue = l("工作台 → 更多 → 模拟键盘输入", "Workspace → More → Simulate Typing")
            heading.stringValue = l("核对目标再输入", "Check the destination first")
            detail.stringValue = l("可以复制或拖出草稿。模拟键盘输入只支持单行，需辅助功能权限。先选中其他应用的普通可编辑文本框，再点「确认输入」。切换焦点可中止，请核对已输入的文字。",
                                   "Copy or drag a draft. For single-line typing, allow Accessibility access. Choose Simulate Typing, click an editable field in another app, then click Confirm typing. Change focus to stop and check the result.")
        case .appearance:
            command.stringValue = l("外观与形状", "Appearance & Shape") + shortcuts.hint(.appearance)
            heading.stringValue = l("让工作台更合心意", "Make the workspace yours")
            detail.stringValue = l("从工作台「更多」打开「外观与形状」，调整语言、主题和强调色。一笔画出轮廓，或导入素描，预览后点「应用」。右击菜单栏图标，选择「新手教程」即可重看。",
                                   "Choose More → Appearance & Shape to set a language, theme and accent. Draw an outline or import a sketch, then click Apply. To replay, right-click the menu bar icon and choose Getting Started.")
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
        return try render(1) != start
    }
}

// The six scenes use sample strings and drawing primitives only. They never
// call the real editor, pasteboard, screen capture or event APIs.
private final class TutorialDemo: NSView {
    var style = Appearance.standard
    var lesson = Lesson.write
    var saveKey = ""
    var reviseHint = ""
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
            if let mark = LuobiMark.template(20, label: "Zephyr") {
                mark.draw(in: CGRect(x: 62, y: 85 + rise, width: 20, height: 20))
            }
            type(note, 96, 95 + rise, phase(0.03, 0.61))
            let label = saved ? l("✓ 已暂存", "✓ Saved") : saveKey
            chip(label, 244, 36, 112, active: true)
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
            let ink = NSColor(srgbRed: 0.23, green: 0.50, blue: 0.47, alpha: 1)
            let outline = DraftShape.bubble.path(in: CGRect(x: 46, y: 16, width: 232, height: 126))
            style.paper.setFill()
            outline.fill()
            text(l("纸波纹", "Zephyr"), 64, 117, 14, style.ink, weight: .semibold)
            text(l("此刻的想法…", "A thought…"), 64, 91, 14, style.secondary)
            box(184, 49, 76, 26, selected ? ink : style.ink, 13)
            text(l("复制", "Copy"), 222, 62, 13, selected ? .white : style.paper, centered: true)
            text(l("强调色", "Accent"), 372, 124, 13, style.secondary, centered: true, weight: .medium)
            for (i, color) in [style.ink, ink, NSColor.systemOrange].enumerated() {
                box(324 + CGFloat(i * 36), 81, 24, 24, color, 12)
            }
            style.ink.setStroke()
            NSBezierPath(ovalIn: CGRect(x: 320 + phase(0.02, 0.28) * 36, y: 77, width: 32, height: 32)).stroke()
            chip(progress > 0.78 ? l("✓ 已应用", "✓ Applied") : l("应用", "Apply"), 372, 45, 106, active: progress > 0.58)
        }
    }
}
