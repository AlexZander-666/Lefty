import AppKit

private enum Lesson: Int, CaseIterable {
    case write, recent, workspace, revise, voice, toolbar, capture, delivery, appearance

    func name(_ style: Appearance, _ shortcuts: Shortcuts) -> String {
        let l = style.l
        switch self {
        case .write: return l("记下第一个想法", "Jot down a thought")
        case .recent: return l("找回刚才的记录", "Find a recent note")
        case .workspace: return l("熟悉工作台布局", "Explore the workspace")
        case .revise: return l("在工作台里修改草稿", "Revise a draft")
        case .voice: return l("下载模型，开始离线听写", "Set up offline dictation")
        case .toolbar:
            return shortcuts.enabled(.scan) && shortcuts.enabled(.recordScreen)
                ? l("框选录屏区域", "Record a screen area") : l("恢复截图与录屏入口", "Restore capture and recording")
        case .capture: return l("截图、取词与彩色标注", "Capture, read and annotate")
        case .delivery: return l("核对目标再输入", "Check the destination first")
        case .appearance: return l("让工作台更合心意", "Make the workspace yours")
        }
    }
}

@MainActor
final class LessonMeter: NSView {
    var style = Appearance.standard
    var completed = 0 { didSet { needsDisplay = true } }

    override func draw(_ dirtyRect: NSRect) {
        let count = Lesson.allCases.count
        let gap: CGFloat = 6
        let width = (bounds.width - gap * CGFloat(count - 1)) / CGFloat(count)
        for index in 0..<count {
            let rect = NSRect(x: CGFloat(index) * (width + gap), y: 0, width: width, height: bounds.height)
            (index < completed ? style.ink : style.edge).setFill()
            NSBezierPath(roundedRect: rect, xRadius: 5, yRadius: 5).fill()
        }
    }
}

@MainActor
final class Tutorial: NSPanel {
    private var style: Appearance
    private var shortcuts: Shortcuts
    private var active: Set<UInt32>
    private var dismissed: (() -> Void)?
    private weak var previousWindow: NSWindow?
    private let counter = NSTextField(labelWithString: "")
    private let topicIcon = NSImageView(frame: .zero)
    let command = NSTextField(labelWithString: "")
    let heading = NSTextField(labelWithString: "")
    let meter = LessonMeter(frame: NSRect(x: 127, y: 143, width: 282, height: 10))
    private(set) var detail = ""
    private let demo = TutorialDemo(frame: NSRect(x: 24, y: 167, width: 488, height: 168))
    private let contentsButton = StudioButton(frame: .zero)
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
        super.init(contentRect: NSRect(x: 0, y: 0, width: 536, height: 398),
                   styleMask: [.titled, .closable], backing: .buffered, defer: false)
        contentView = StudioPaper(frame: NSRect(x: 0, y: 0, width: 536, height: 398))
        appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        backgroundColor = style.paper
        level = .floating
        isReleasedWhenClosed = false
        isRestorable = false
        titlebarAppearsTransparent = true
        titleVisibility = .hidden
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        func label(_ field: NSTextField, _ frame: NSRect, _ size: CGFloat, _ weight: NSFont.Weight, _ color: NSColor) {
            field.frame = frame
            field.font = .systemFont(ofSize: size, weight: weight)
            field.textColor = color
            contentView?.addSubview(field)
        }
        topicIcon.frame = NSRect(x: 24, y: 354, width: 75, height: 21)
        contentView?.addSubview(topicIcon)
        label(counter, NSRect(x: 198, y: 33, width: 140, height: 22), 15, .semibold, style.secondary)
        label(command, NSRect(x: 20, y: 74, width: 496, height: 22), 14, .medium, style.secondary)
        label(heading, NSRect(x: 20, y: 98, width: 496, height: 36), 25, .bold, style.ink)
        for field in [counter, command, heading] { field.alignment = .center }
        meter.style = style
        contentView?.addSubview(meter)
        demo.style = style
        contentView?.addSubview(demo)
        func button(_ control: StudioButton, _ x: CGFloat, _ width: CGFloat, _ action: Selector) {
            control.frame = NSRect(x: x, y: 26, width: width, height: 36)
            control.style = style
            control.labelScale = 1.1
            control.isBordered = false
            control.target = self
            control.action = action
            contentView?.addSubview(control)
        }
        button(skip, 466, 46, #selector(skipTour))
        skip.frame.origin.y = 347
        skip.keyEquivalent = "\u{1b}"
        button(replay, 78, 46, #selector(play))
        button(contentsButton, 24, 46, #selector(showContents))
        button(languageButton, 412, 46, #selector(switchLanguage))
        languageButton.frame.origin.y = 347
        button(back, 400, 46, #selector(goBack))
        button(forward, 454, 58, #selector(advance))
        forward.primary = true
        forward.keyEquivalent = "\r"
        center()
        refresh()
    }

    required init?(coder: NSCoder) { return nil }

    func configure(shortcuts: Shortcuts, active: Set<UInt32>) {
        self.shortcuts = shortcuts
        self.active = active
        refresh()
    }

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
    func contentsMenu() -> NSMenu {
        let menu = NSMenu()
        menu.font = .systemFont(ofSize: 16)
        menu.minimumWidth = 310
        for lesson in Lesson.allCases {
            let name = "\(lesson.rawValue + 1)    " + lesson.name(style, shortcuts)
            let item = menu.addItem(withTitle: name, action: #selector(selectLesson(_:)), keyEquivalent: "")
            item.tag = lesson.rawValue
            item.target = self
            item.state = item.tag == stepIndex ? .on : .off
        }
        return menu
    }

    @objc private func showContents() {
        contentsMenu().popUp(positioning: nil, at: .zero, in: contentsButton)
    }

    @objc private func selectLesson(_ item: NSMenuItem) {
        guard Lesson.allCases.indices.contains(item.tag) else { return }
        stepIndex = item.tag
        refresh()
    }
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
        title = l("左助 · ", "Lefty · ") + LeftyCommand.tutorial.name(style)
        topicIcon.image = LuobiMark.brand(21, ink: style.ink, label: "Lefty")
        topicIcon.toolTip = title
        topicIcon.setAccessibilityLabel(title)
        contentsButton.setSymbol("list.bullet", label: l("内容目录", "Contents"))
        languageButton.setSymbol("globe", label: l("用英文查看教程", "View tutorial in Chinese"))
        skip.setSymbol("xmark", label: l("跳过教程", "Skip tour"))
        replay.setSymbol("arrow.clockwise", label: l("重播动画", "Replay animation"))
        back.setSymbol("arrow.left", label: l("上一步", "Back"))
        let count = Lesson.allCases.count
        counter.stringValue = l("第 \(stepIndex + 1) / \(count) 步", "Step \(stepIndex + 1) of \(count)")
        meter.completed = stepIndex + 1
        back.isEnabled = stepIndex > 0
        let last = stepIndex + 1 == count
        forward.setSymbol(last ? "checkmark" : "arrow.right", label: last ? l("完成", "Finish") : l("下一步", "Next"))
        func key(_ action: LeftyCommand) -> String? {
            guard shortcuts.enabled(action), let chord = shortcuts[action].first, chord.valid,
                  action.scope != .global || active.contains(chord.id) else { return nil }
            return chord.label
        }
        func route(_ action: LeftyCommand, _ name: String) -> String {
            guard shortcuts.enabled(action) else { return LeftyCommand.settings.name(style) + " → " + name }
            if let chord = key(action) { return "\(name)    \(chord)" }
            return l("右击菜单栏图标 → ", "Right-click menu bar icon → ") + name
        }
        func tool(_ action: LeftyCommand) -> String {
            let name = action.name(style)
            guard shortcuts.enabled(action) else { return LeftyCommand.settings.name(style) + " → " + name }
            let menu = shortcuts.moreTools.contains(action) ? l("还有呢 → ", "More Goodies → ") : ""
            return menu + name + (key(action).map { "  " + $0 } ?? "")
        }
        demo.shortcuts = shortcuts
        demo.reviseHint = shortcuts.hint(.revise)
        demo.saveKey = key(.save) ?? LeftyCommand.save.name(style)
        demo.copyKey = key(.copyRecent) ?? "↩"
        demo.lesson = Lesson.allCases[stepIndex]
        heading.stringValue = demo.lesson.name(style, shortcuts)
        switch demo.lesson {
        case .write:
            command.stringValue = route(.write, LeftyCommand.write.name(style))
            let save = key(.save).map { l("按 \($0)", "press \($0)") } ??
                l("点左侧图标", "click the left icon")
            detail = l("输入文字后\(save)，原文会存到最近记录并复制到剪贴板。快写收起，工作台保留草稿。在目标框按 ⌘V 粘贴。Esc 只收起快写。",
                                   "In Quick Note, \(save) to save and copy your text. Quick Note closes. The workspace keeps its draft. Press ⌘V to paste. Esc hides an unfinished note.")
            if !shortcuts.enabled(.save) {
                demo.saveKey = ""
                detail = l("在「好喜欢 · 一键搞定」中勾选「保存」即可恢复保存。按 Esc 收起并保留未存草稿。",
                                       "Enable Save in My Faves & Hotkeys to save. Esc hides the unfinished draft.")
            }
        case .recent:
            command.stringValue = route(.recent, LeftyCommand.recent.name(style))
            let copy = key(.copyRecent).map { l("回车或 \($0)", "Return or \($0)") } ?? l("回车", "Return")
            detail = l("用 ↑ ↓ 或滚轮选择记录，按\(copy)复制。最多暂存 50 条，退出前请把重要文字另存。",
                                   "Use ↑ ↓ or scroll to select a note. Press \(copy) to copy. The latest 50 notes and your draft stay in memory only. Save important text before quitting.")
            if !shortcuts.enabled(.copyRecent) {
                demo.copyKey = ""
                detail = l("在「好喜欢 · 一键搞定」中恢复「复制所选」。", "Restore Copy Selected in My Faves & Hotkeys.")
            }
        case .workspace:
            command.stringValue = shortcuts.enabled(.workspace) ? route(.workspace, LeftyCommand.workspace.name(style))
                : l("单击菜单栏图标打开工作台", "Click the menu bar icon to open the workspace")
            detail = l("点星形或 ⌘ 图标打开「好喜欢 · 一键搞定」。标星放到首页，拖回 … 取消星标。⌘ 或 Ctrl 跳选，Shift 连选，再拖整组。拖右下角缩放，双击复原。",
                       "Use the star or ⌘ icon for My Faves & Hotkeys. Star tools to pin or drag back to … to unstar. ⌘ or Ctrl toggles items. Shift selects a range. Drag the corner to resize.")
        case .revise:
            command.stringValue = tool(.revise)
            detail = l("用系统输入法写字。选中想修改的文字，点「改个字」，在「改为」中输入新内容。先核对预览，再点选要应用的结果。按 ⌘Z 可撤销。",
                                   "Select the words to change and choose Fix a Typo. Type new text in Replace with. Check the preview, then click a result to apply it. Press ⌘Z to undo.")
        case .voice:
            command.stringValue = shortcuts.enabled(.voicePacks) ? tool(.voicePacks)
                : LeftyCommand.settings.name(style) + l(" → 管理语音包…", " → Speech Files…")
            let mic = shortcuts.localVoice.map { l("点麦克风或按 \($0.label)", "click the mic or press \($0.label)") }
                ?? l("点麦克风", "click the mic")
            detail = l("选模型和下载来源，下载并校验后自动导入。\(mic)，允许访问，再点一次结束并在本机转写。自动识别语言，Esc 取消。",
                                   "Pick a model and source. Download & Verify imports it automatically. Then \(mic) and allow access. Click again for offline transcription. Language is automatic. Esc cancels.")
            if !shortcuts.enabled(.voice) {
                detail = l("在「好喜欢 · 一键搞定」中恢复「听我说」。选模型和来源，下载并校验后自动导入。",
                                       "Restore Talk to Type in My Faves & Hotkeys. Choose a model and source. Download & Verify imports it automatically.")
            }
        case .toolbar:
            demo.restoreCapture = [LeftyCommand.scan, .recordScreen].first { !shortcuts.enabled($0) }
            if let removed = demo.restoreCapture {
                command.stringValue = tool(removed)
                detail = l("打开「好喜欢 · 一键搞定」，选中已移除的工具并点「重新添加」。恢复「截个der」和「开录」后，就能从截图工具栏打开 macOS 录屏。",
                                       "In My Faves & Hotkeys, select the removed tool and click Reinstall Tool. Restore Snap It and Roll Camera to access macOS recording.")
                break
            }
            let recordingKey = key(.recordScreen)
            command.stringValue = route(.scan, LeftyCommand.scan.name(style))
            let controls = CaptureControls(style: style, shortcuts: shortcuts, recording: false)
            demo.captureButtons = controls.buttons.map { ($0.identifier?.rawValue ?? "", $0.title, $0.symbolName) }
            let formats = [LeftyCommand.recordGIF, .recordAPNG].filter(shortcuts.enabled)
                .map { $0 == .recordGIF ? "GIF" : "APNG" }.joined(separator: "/")
            let extra = formats.isEmpty ? "" : l("工具还可录 \(formats)。", "Tools also offers \(formats).")
            let shortcut = recordingKey.map { l("或按 \($0)", " or \($0)") } ?? ""
            let stop = recordingKey.map { l("或再按 \($0)", " or press \($0) again") } ?? ""
            detail = l("截图时按 R\(shortcut)进入录屏。框选后按回车录制无声 MP4，点 … 打开 macOS 设置。点菜单栏\(stop)停止，文件存到「影片/Lefty」。\(extra)",
                                   "Use R\(shortcut) for video. Select an area. Return records a silent MP4 in Movies/Lefty. Click … for macOS settings. Stop in the menu bar\(stop). \(extra)")
        case .capture:
            command.stringValue = route(.scan, LeftyCommand.scan.name(style))
            let edit = shortcuts.enabled(.annotate) ? l("按 E\(shortcuts.hint(.annotate)) 标注，选颜色画箭头、写字。",
                "Use E\(shortcuts.hint(.annotate)) to annotate. Pick a color for arrows and text.") : ""
            let copy = shortcuts.enabled(.copyImage) ? l("C 复制图片。", "C copies. ") : ""
            let pin = shortcuts.enabled(.pinCapture) ? l("P 贴图。", "P pins. ") : ""
            detail = l("取词需允许屏幕录制。按 A 框选，拖动边角缩放，回车确认。按 O 搜索，点词句插入草稿。\(copy)\(pin)\(edit)",
                                   "Allow Screen Recording for OCR. Press A, drag and press Return. O searches. Click a phrase to insert it. \(copy)\(pin)\(edit)")
            if !shortcuts.enabled(.scan) {
                detail = l("在「好喜欢 · 一键搞定」恢复截图和标注。", "Restore capture and annotation in My Faves & Hotkeys.")
            }
        case .delivery:
            command.stringValue = tool(.simulate)
            if !shortcuts.enabled(.simulate) {
                detail = l("在「好喜欢 · 一键搞定」恢复「不让粘贴？」。每次输入都需要核对目标并确认。",
                                       "Restore Type for Me in My Faves & Hotkeys. Check and confirm the destination each time.")
                break
            }
            let confirm = shortcuts.typingConfirmation.map { l("或按 \($0.label)", " or press \($0.label)") } ?? ""
            detail = l("只支持单行，需辅助功能权限。先选中其他应用的普通可编辑文本框，再点「确认输入」\(confirm)。切换焦点可中止，请核对已输入的文字。",
                                   "Allow Accessibility for single-line typing. Select an editable field in another app. Click Confirm typing\(confirm). Change focus to stop and check the result.")
        case .appearance:
            command.stringValue = tool(.appearance)
            detail = l("在「皮肤」选明亮、暗黑或米白。画轮廓或导入素描，拖圆点调整，点 ✓ 应用。按住 Option 拖动轮廓上的图标。右击菜单栏图标可重看教程。",
                       "Choose Light, Dark or Ivory. Draw or import a sketch, drag the dots, then click ✓. Option-drag icons on the outline. Replay from the menu bar.")
        }
        heading.toolTip = detail
        heading.setAccessibilityHelp(detail)
        demo.toolTip = detail
        command.setAccessibilityLabel(command.stringValue)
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
            if demo.lesson == .capture && shortcuts.enabled(.scan) && progress >= 0.5 {
                // Test the rendered ink, not just the palette constants. The
                // Only annotation ink should exceed the three themes' contrast between channels.
                let scale = CGFloat(image.pixelsWide) / demo.bounds.width
                var red = 0, blue = 0
                for y in stride(from: 0, to: image.pixelsHigh, by: 2) {
                    for x in stride(from: 0, to: image.pixelsWide, by: 2) {
                        guard let c = image.colorAt(x: x, y: y)?.usingColorSpace(.sRGB), c.alphaComponent > 0.95 else { continue }
                        let r = c.redComponent, g = c.greenComponent, b = c.blueComponent
                        if max(r,g,b) - min(r,g,b) < 0.12 { continue }
                        let px = CGFloat(x)/scale
                        guard progress == 1, shortcuts.enabled(.annotate), px >= 110, px <= 418 else { throw OutlineError.invalid }
                        if r > g+0.25 && r > b+0.25 { red += 1 }
                        if b > r+0.25 && b > g+0.15 { blue += 1 }
                    }
                }
                if progress == 1 && shortcuts.enabled(.annotate) && (red < 4 || blue < 4) { throw OutlineError.invalid }
            }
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
    var copyKey = ""
    var reviseHint = ""
    var restoreCapture: LeftyCommand?
    var captureButtons: [(key: String, title: String, symbol: String?)] = []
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
            .applying(NSImage.SymbolConfiguration(paletteColors: [name == "heart.fill" ? Appearance.tipRed :
                (active ? style.onAccent : style.ink)]))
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
            if let mark = LuobiMark.brand(20, ink: style.ink, label: "Lefty") {
                mark.draw(in: CGRect(x: 62, y: 85 + rise, width: 72, height: 20))
            }
            type(note, 146, 95 + rise, phase(0.03, 0.61))
            if !saved && shortcuts.enabled(.save) && shortcuts[.save].isEmpty {
                icon(LeftyCommand.save.symbol, 244, 36, active: true)
            } else {
                let label = saved ? l("✓ 已保存并复制", "✓ Saved & Copied") : saveKey
                chip(saveKey.isEmpty ? l("保存已移除", "Save removed") : label, 244, 36, 148, active: !saveKey.isEmpty)
            }
        case .recent:
            box(74, 18, 340, 132, style.paper, 14)
            text(LeftyCommand.recent.name(style), 92, 132, 13, style.secondary, weight: .medium)
            text(progress < 0.32 ? "1 / 3" : "2 / 3", 230, 132, 13, style.secondary, weight: .medium)
            let offset = phase(0.16, 0.48)
            box(84, 86 - offset * 30, 320, 28, style.layer, 8)
            for (index, entry) in [note, l("展厅入口", "Gallery entrance"), time].enumerated() {
                text(entry, 96, 100 - CGFloat(index) * 30, 14, style.ink)
            }
            if !copyKey.isEmpty {
                chip(progress > 0.7 ? l("✓ 已复制", "✓ Copied") : copyKey, 348, 70, 94, active: progress > 0.7)
            }
        case .workspace:
            let resize = phase(0.58, 0.90)
            let right = 376 + 70 * resize
            let bottom = 36 - 20 * resize
            box(42, bottom, right - 42, 152 - bottom, style.paper, 14)
            LuobiMark.brand(18, ink: style.ink, label: "Lefty")?.draw(in: NSRect(x: 58, y: 120, width: 65, height: 18))
            for (index, action) in shortcuts.header.filter(shortcuts.enabled).prefix(4).enumerated() {
                icon(action == .pin ? "pin" : action.symbol, 145 + CGFloat(index) * 34, 129,
                     active: action == .settings && progress < 0.58)
            }
            icon("ellipsis", right - 90, 129)
            icon("minus", right - 58, 129)
            icon("heart.fill", right - 24, 129)
            type(note, 60, 91, phase(0.04, 0.48))
            let favorites = shortcuts.toolbar
            for (index, action) in favorites.prefix(6).enumerated() {
                icon(action.symbol, 67 + CGFloat(index) * 36, bottom + 22, active: action == .settings && progress < 0.58)
            }
            if favorites.count > 6 { icon("chevron.down", 283, bottom + 22) }
            icon("arrow.up.left.and.arrow.down.right", right - 24, bottom + 22, active: progress >= 0.58)
        case .revise:
            box(48, 20, 392, 128, style.paper, 14)
            text(LeftyCommand.revise.name(style) + reviseHint, 68, 126, 13, style.secondary, weight: .medium)
            let changed = progress > 0.80
            let later = l("下午四点", "4 pm")
            let x = text(l("见面时间    ", "Meet at "), 68, 94, 17, style.ink)
            box(x - 2, 81, (style.english ? 48 : 72) * phase(0, 0.24), 26, style.layer, 4)
            text(changed ? later : time, x, 94, 17, style.ink)
            text(time + "   →", 68, 50, 16, style.secondary)
            type(later, 175, 50, phase(0.30, 0.64))
            if changed { chip(l("✓ 已替换", "✓ Replaced"), 364, 50, 112, active: true) }
            else { icon("checkmark", 364, 50, active: progress > 0.64) }
        case .voice:
            box(26, 9, 436, 150, style.paper, 14)
            let models = ["Qwen3-ASR 0.6B Q4", "Transcribe 2 Nano Q8"]
            for (index, model) in models.enumerated() {
                let y = 141 - CGFloat(index) * 24
                let selected = progress > 0.08 && index == (style.english ? 1 : 0)
                if selected { icon("checkmark", 48, y) }
                text(model, 66, y, 13, style.ink, weight: selected ? .semibold : .regular)
                icon("arrow.down.circle", 412, y, active: selected)
            }
            chip(l("国内链接", "China mirror"), 136, 85, 136, active: progress >= 0.20 && !style.english)
            chip(l("国外链接", "Original source"), 282, 85, 138, active: progress >= 0.20 && style.english)
            icon("folder", 382, 85)
            icon("pause", 420, 85)
            box(52, 55, 384, 6, style.layer, 3)
            box(52, 55, 384 * phase(0.24, 0.80), 6, style.accent, 3)
            let verified = progress >= 0.86
            icon("mic", 66, 31, active: verified)
            text(verified ? l("✓ 校验通过", "✓ Verified") :
                    l("自动识别语言", "Automatic language detection"),
                 90, 31, 13, style.ink)
        case .toolbar:
            if let removed = restoreCapture {
                box(36, 32, 416, 104, style.paper, 14)
                text(LeftyCommand.settings.name(style), 56, 111, 15, style.ink, weight: .medium)
                chip(removed.name(style), 149, 70, 192, active: progress >= 0.25)
                icon("arrow.counterclockwise", 360, 70, active: progress >= 0.65)
                break
            }
            let record = progress >= 0.62
            let window = progress >= 0.20 && !record
            let delay = window && progress >= 0.40
            let key = record ? "R" : (window ? "W" : "A")
            box(20, 88, 448, 64, style.paper, 12)
            icon(record ? "record.circle" : "macwindow", 52, 120, active: record)
            let mode = record ? l("录制无声 MP4", "Silent MP4") : (captureButtons.first { $0.key == key }?.title ?? "")
            text(mode, 82, 120, 16, style.ink, weight: .medium)
            if record || delay {
                text(record ? l("…  macOS 设置", "…  macOS settings") : l("延时 3 秒", "3s delay"),
                     370, 120, 14, style.secondary, centered: true)
            }
            if record {
                let selection = NSBezierPath(rect: NSRect(x: 95, y: 20, width: 132 * phase(0.62, 0.77), height: 48))
                style.ink.setStroke()
                selection.lineWidth = 1.5
                selection.stroke()
                icon("ellipsis", 251, 44)
                chip("Return", 331, 44, 102, active: progress >= 0.80)
                if progress >= 0.9 { icon("stop.fill", 414, 44, active: true) }
                break
            }
            let width = CGFloat(captureButtons.count) * 64 + 8
            let left = bounds.midX - width / 2
            box(left, 10, width, 46, style.paper, 10)
            for (index, button) in captureButtons.enumerated() {
                let x = left + 36 + CGFloat(index) * 64
                let selected = button.key == key || (delay && button.key == "D")
                text(button.key == "tools" ? "" : button.key, x, 71, 12, style.secondary, centered: true, weight: .medium)
                icon(button.symbol ?? "ellipsis", x, 33, active: selected)
            }
        case .capture:
            if !shortcuts.enabled(.scan) {
                box(60, 40, 368, 92, style.paper)
                icon(LeftyCommand.settings.symbol, 123, 86, active: progress > 0.25)
                text(LeftyCommand.scan.name(style), 240, 86, 16, style.ink, centered: true)
                icon("star", 354, 86, active: progress > 0.65)
                break
            }
            let region = l("南门入口", "South entrance")
            box(40, 59, 408, 96, .white, 12)
            text(region, 178, 108, 20, .black, centered: true, weight: .medium)
            let amount = phase(0.03, 0.40)
            let crop = CGRect(x: 58, y: 143 - 72 * amount, width: 372 * amount, height: 72 * amount)
            let frame = NSBezierPath(rect: crop)
            NSColor.black.setStroke()
            frame.lineWidth = 3
            frame.stroke()
            NSColor.white.setStroke()
            frame.lineWidth = 1
            frame.stroke()
            for x in [crop.minX, crop.maxX] {
                for y in [crop.minY, crop.maxY] {
                    let grip = NSBezierPath(ovalIn: CGRect(x: x-3.5, y: y-3.5, width: 7, height: 7))
                    NSColor.black.setFill()
                    grip.fill()
                    grip.stroke()
                }
            }
            if progress > 0.42 {
                chip(region + "    " + l("插入", "Insert"), 178, 27 + phase(0.42, 0.56) * 5, 218, active: progress > 0.53)
            }
            if shortcuts.enabled(.annotate) && progress > 0.56 {
                icon(LeftyCommand.annotate.symbol, 336, 32, active: true)
                text("E", 370, 32, 14, style.ink, centered: true)
                // Only marks on the sample document use the editor's ink palette.
                let amount = phase(0.58, 0.77)
                if amount > 0 {
                    let end = CGPoint(x: 310 - 46 * amount, y: 87 + 21 * amount)
                    let arrow = NSBezierPath()
                    arrow.move(to: CGPoint(x: 310, y: 87))
                    arrow.line(to: end)
                    arrow.line(to: CGPoint(x: end.x + 8 * amount, y: end.y - 11 * amount))
                    arrow.move(to: end)
                    arrow.line(to: CGPoint(x: end.x + 13 * amount, y: end.y + 2 * amount))
                    arrow.lineCapStyle = .round
                    arrow.lineJoinStyle = .round
                    arrow.lineWidth = 3
                    MarkupInk.red.color.setStroke()
                    arrow.stroke()
                }
                let label = l("在此见", "Meet here")
                let visible = Int(CGFloat(label.count) * phase(0.75, 0.94))
                text(String(label.prefix(visible)), 363, 109, 17, MarkupInk.blue.color, centered: true, weight: .semibold)
                box(116, 89, 124 * phase(0.82, 0.98), 3, MarkupInk.yellow.color, 1)
            }
        case .delivery:
            box(54, 18, 380, 132, style.paper, 14)
            if !shortcuts.enabled(.simulate) {
                icon(LeftyCommand.settings.symbol, 138, 84, active: progress >= 0.25)
                text(LeftyCommand.simulate.name(style), 244, 84, 16, style.ink, centered: true)
                icon("star", 350, 84, active: progress >= 0.7)
                break
            }
            text(l("普通文本框", "Editable field"), 74, 129, 13, style.secondary, weight: .medium)
            box(72, 76, 344, 36, style.layer, 8)
            if progress > 0.12 { type(note, 84, 94, phase(0.42, 0.95)) }
            let done = progress >= 0.95
            let confirm = shortcuts.typingConfirmation?.label ?? l("确认输入", "Confirm typing")
            let action = progress < 0.42 ? confirm : l("停止", "Stop")
            chip(done ? l("✓ 请核对", "✓ Check text") : action, 341, 46, 150, active: progress > 0.25)
        case .appearance:
            let selected = progress > 0.28
            let outline = (selected ? DraftShape.bubble : .round).path(in: CGRect(x: 36, y: 16, width: 264, height: 126))
            style.paper.setFill()
            outline.fill()
            LuobiMark.brand(16, ink: style.ink, label: "Lefty")?.draw(in: NSRect(x: 64, y: 109, width: 58, height: 16))
            for (index, action) in shortcuts.header.prefix(3).enumerated() {
                icon(action.symbol, 139 + CGFloat(index) * 28, 117)
            }
            icon("ellipsis", 223, 117)
            icon("minus", 251, 117)
            icon("heart.fill", 279, 117)
            text(l("此刻的想法…", "A thought…"), 64, 91, 14, style.secondary)
            for (index, action) in shortcuts.toolbar.prefix(5).enumerated() {
                icon(action.symbol, 72 + CGFloat(index) * 36, 62)
            }
            icon("arrow.up.left.and.arrow.down.right", 279, 62)
            text(l("外形", "Shape"), 372, 124, 13, style.secondary, centered: true, weight: .medium)
            icon(selected ? "bubble.left" : "rectangle", 372, 91, active: selected)
            icon("checkmark", 372, 45, active: progress > 0.58)
        }
    }
}
