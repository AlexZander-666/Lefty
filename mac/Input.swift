import AppKit

@MainActor
final class InputPanel: NSView {
    private enum Mode: Int, CaseIterable { case pinyin, latin, ink, symbols }
    weak var editor: NSTextView?
    private let accept: (String) -> Void
    private let modes = NSSegmentedControl(labels: ["", "", "", ""], trackingMode: .selectOne,
                                            target: nil, action: nil)
    private let prompt = NSTextField(labelWithString: "")
    private let guide = NSTextField(labelWithString: "")
    private let page = NSTextField(labelWithString: "")
    private let previous = NSButton(title: "‹", target: nil, action: nil)
    private let next = NSButton(title: "›", target: nil, action: nil)
    private let canvas = InkCanvas(frame: .zero)
    private let inkActions = (0..<3).map { _ in NSButton(title: "", target: nil, action: nil) }
    private var symbols: [(String, String)] { [
        (style.l("常用标点", "Punctuation"), style.l("，。！？、；：…“”‘’（）《》〈〉【】「」『』—·～￥％＆＠＃",
                                               ",.!?;:…“”‘’()[]{}<>—-~$%&@#*/_")),
        (style.l("数学与单位", "Math and units"), style.l("＋−×÷＝≠≈±＜＞≤≥∞∑√π∫∈∩∪∅Δ℃°‰㎡㎏㎞²³αβ",
                                                "+−×÷=≠≈±<>≤≥∞∑√π∫∈∩∪∅Δ°‰²³αβ")),
        (style.l("方向与图形", "Arrows and shapes"), "←↑→↓↔↕↖↗↘↙⇒⇔○●□■△▲▽▼◇◆☆★♡♥✓✗※◎⊕⊙"),
        (style.l("表情", "Emoji"), "😀😊😂😄😅🥰😍🤔🫡🥳😎😢😭🙃🙏👍👏🤝💪🎉🌹❤️✨🔥💡☕🌙🍀")
    ] }
    private var shifted = false
    private var keyboard: [String] {
        let keys = "qwertyuiopasdfghjkl⇧zxcvbnm⌫"
        return (shifted ? keys.uppercased() : keys).map { String($0) } + [
            ",", style.l("空格", "Space"), ".", style.l("换行", "Return")
        ]
    }
    private var buttons = [NSButton]()
    private var style = Appearance.standard
    private var mode = Mode.pinyin
    private var currentPage = 0
    private var composition = ""
    var hasPendingInput: Bool { !composition.isEmpty || (mode == .ink && !canvas.empty) }
    var selectedMode: Int { mode.rawValue }
    func cycleMode() {
        guard !hasPendingInput else { return }
        showMode((mode.rawValue + 1) % Mode.allCases.count)
    }
    private var choices = [Pinyin.Candidate]()
    private var inkWords = [String]()
    private var inkHint = InkStatus.ready

    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }

    init(accept: @escaping (String) -> Void) {
        self.accept = accept
        super.init(frame: NSRect(x: 0, y: 0, width: 430, height: 250))
        wantsLayer = true
        layer?.cornerRadius = 14
        modes.target = self
        modes.action = #selector(switched)
        modes.segmentDistribution = .fillEqually
        modes.font = .systemFont(ofSize: 12)
        prompt.font = .systemFont(ofSize: 16, weight: .medium)
        prompt.lineBreakMode = .byTruncatingHead
        guide.font = .systemFont(ofSize: 12)
        guide.textColor = .secondaryLabelColor
        guide.alignment = .center
        guide.lineBreakMode = .byTruncatingTail
        page.alignment = .center
        page.font = .monospacedDigitSystemFont(ofSize: 11, weight: .regular)
        for view in [modes, prompt, guide, page, previous, next, canvas] as [NSView] { addSubview(view) }
        for button in [previous, next] {
            button.target = self
            button.action = #selector(turn(_:))
            button.font = .systemFont(ofSize: 22)
            button.isBordered = false
        }
        for (i, button) in inkActions.enumerated() {
            button.tag = i
            button.target = self
            button.action = #selector(inkAction(_:))
            button.isBordered = false
            button.font = .systemFont(ofSize: 12)
            addSubview(button)
        }
        for slot in 0..<32 {
            let button = NSButton(title: "", target: self, action: #selector(chosen(_:)))
            button.tag = slot
            button.isBordered = false
            button.wantsLayer = true
            button.layer?.cornerRadius = 8
            button.cell?.lineBreakMode = .byTruncatingTail
            addSubview(button)
            buttons.append(button)
        }
        canvas.results = { [weak self] words, hint in
            guard let self = self, self.mode == .ink else { return }
            self.inkWords = words
            self.inkHint = hint
            self.refresh()
        }
        configure(style: .standard)
        reset()
    }

    required init?(coder: NSCoder) { fatalError() }

    func configure(style: Appearance) {
        let languageChanged = self.style.english != style.english
        self.style = style
        appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        layer?.backgroundColor = style.layer.cgColor
        canvas.configure(style: style)
        prompt.textColor = style.ink
        guide.textColor = style.secondary
        page.textColor = style.secondary
        let labels = [style.l("拼音", "Pinyin"), style.l("英文", "English"),
                      style.l("手写", "Ink"), style.l("符号", "Symbols")]
        for (i, label) in labels.enumerated() { modes.setLabel(label, forSegment: i) }
        let actions = [style.l("撤一笔", "Undo"), style.l("清空", "Clear"), style.l("识别", "Read")]
        for (i, button) in inkActions.enumerated() {
            button.title = actions[i]
            button.contentTintColor = style.ink
        }
        previous.setAccessibilityLabel(style.l("上一页", "Previous page"))
        next.setAccessibilityLabel(style.l("下一页", "Next page"))
        if languageChanged {
            mode = style.english ? .latin : .pinyin
            modes.selectedSegment = mode.rawValue
            currentPage = 0
            shifted = false
        }
        refresh()
    }

    func begin() { window?.makeFirstResponder(self) }
    override func mouseDown(with event: NSEvent) { begin() }

    func reset() {
        mode = style.english ? .latin : .pinyin
        modes.selectedSegment = mode.rawValue
        shifted = false
        currentPage = 0
        composition = ""
        choices.removeAll()
        inkWords.removeAll()
        canvas.clear()
        refresh()
    }

    func showMode(_ index: Int) {
        guard let selected = Mode(rawValue: index) else { return }
        let pending = selected == .pinyin && mode == .latin ? composition : ""
        reset()
        mode = selected
        modes.selectedSegment = index
        inkHint = .ready
        if pending.isEmpty { refresh() } else { update(pending) }
        begin()
    }

    @objc private func switched() { showMode(modes.selectedSegment) }
    @objc private func chosen(_ sender: NSButton) { select(sender.tag) }
    @objc private func turn(_ sender: NSButton) { movePage(sender === next ? 1 : -1) }
    @objc private func inkAction(_ sender: NSButton) {
        switch sender.tag {
        case 0: canvas.undoStroke()
        case 1: canvas.clear()
        default: canvas.recognize()
        }
        begin()
    }

    private var pages: Int { mode == .symbols ? symbols.count : max(1, (choices.count + 5) / 6) }

    private func movePage(_ delta: Int) {
        currentPage = max(0, min(pages - 1, currentPage + delta))
        refresh()
        begin()
    }

    private func refresh() {
        let ink = mode == .ink
        canvas.isHidden = !ink
        for control in inkActions {
            control.isHidden = !ink
            control.isEnabled = !canvas.empty
        }
        prompt.isHidden = ink || mode == .latin
        page.isHidden = prompt.isHidden || pages == 1
        previous.isHidden = page.isHidden
        next.isHidden = page.isHidden
        previous.isEnabled = currentPage > 0
        next.isEnabled = currentPage + 1 < pages
        page.stringValue = "\(currentPage + 1)/\(pages)"
        var labels: [String]
        switch mode {
        case .ink:
            labels = inkWords
            guide.stringValue = inkHint.text(in: style)
            prompt.stringValue = ""
        case .latin:
            labels = keyboard
            prompt.stringValue = ""
            guide.stringValue = style.l("直接输入草稿，按 ⇧ 切换一次大写。", "Type directly. ⇧ capitalizes one letter.")
        case .symbols:
            labels = symbols[currentPage].1.map { String($0) }
            prompt.stringValue = symbols[currentPage].0
            guide.stringValue = style.l("点选插入　左右方向键翻页", "Click to insert. Use ← and → to turn pages.")
        case .pinyin:
            labels = choices.dropFirst(currentPage * 6).prefix(6).enumerated().map { "\($0.offset + 1)   \($0.element.text)" }
            prompt.stringValue = composition.isEmpty ? style.l("输入全拼或首字母", "Type Pinyin or initials") : composition
            if composition.isEmpty { guide.stringValue = style.l("试试 nihao 或 nh　用 v 输入 ü", "Try nihao or nh. Type v for ü.") }
            else if !Pinyin.available { guide.stringValue = style.l("未找到词库，请使用系统输入法", "Dictionary missing. Use system input.") }
            else if choices.isEmpty { guide.stringValue = style.l("没有候选词，按回车输入原文", "No matches. Return inserts the spelling.") }
            else if choices[currentPage * 6].text.count >= 6 {
                let word = choices[currentPage * 6].text
                guide.stringValue = style.l("空格输入「\(word)」", "Press Space to insert the first candidate.")
            }
            else { guide.stringValue = style.l("空格首选　1–6 选词　− / = 翻页", "Space for first · 1–6 to pick · − / = to page") }
        }
        guide.toolTip = guide.stringValue
        for (slot, button) in buttons.enumerated() {
            button.isHidden = !labels.indices.contains(slot)
            if button.isHidden {
                button.title = ""
                button.toolTip = nil
                button.setAccessibilityLabel("")
                continue
            }
            let primary = (mode == .pinyin && slot == 0) || (mode == .latin && shifted && slot == 19)
            button.layer?.backgroundColor = primary ? style.accent.cgColor : style.paper.cgColor
            button.attributedTitle = NSAttributedString(string: labels[slot], attributes: [
                .font: NSFont.systemFont(ofSize: mode == .symbols ? 17 : 14, weight: primary ? .medium : .regular),
                .foregroundColor: primary ? style.onAccent : style.ink
            ])
            let label = labels[slot] == "⇧" ? style.l("大写", "Shift") :
                labels[slot] == "⌫" ? style.l("退格", "Backspace") : labels[slot]
            button.setAccessibilityLabel(label)
            button.toolTip = label
        }
        needsLayout = true
    }

    override func layout() {
        super.layout()
        let width = bounds.width, inside = max(1, width - 24)
        let tabs = min(inside, style.english ? 328 : 270)
        modes.frame = NSRect(x: (width - tabs) / 2, y: 8, width: tabs, height: 27)
        prompt.frame = NSRect(x: 16, y: 46, width: max(1, inside - (page.isHidden ? 8 : 115)), height: 23)
        previous.frame = NSRect(x: width - 117, y: 38, width: 30, height: 32)
        page.frame = NSRect(x: width - 87, y: 49, width: 45, height: 19)
        next.frame = NSRect(x: width - 42, y: 38, width: 30, height: 32)
        guide.frame = NSRect(x: 10, y: 222, width: width - 20, height: 20)
        let canvasWidth = floor(inside * 0.62)
        canvas.frame = NSRect(x: 12, y: 41, width: canvasWidth, height: 142)
        for (i, action) in inkActions.enumerated() {
            action.frame = NSRect(x: 12 + CGFloat(i) * canvasWidth / 3, y: 186,
                                  width: canvasWidth / 3, height: 28)
        }
        for (i, button) in buttons.enumerated() where !button.isHidden {
            if mode == .ink {
                button.frame = NSRect(x: canvasWidth + 20, y: 41 + CGFloat(i) * 49,
                                      width: inside - canvasWidth - 8, height: 43)
            } else if mode == .latin {
                button.frame = keyFrame(i, unit: (inside + 3) / 10)
            } else {
                let columns = mode == .symbols ? 8 : 2
                let w = (inside + 4) / CGFloat(columns)
                let h: CGFloat = mode == .symbols ? 35 : 46
                button.frame = NSRect(x: 12 + CGFloat(i % columns) * w, y: 76 + CGFloat(i / columns) * h,
                                      width: w - 4, height: h - 5).integral
            }
        }
    }

    private func keyFrame(_ index: Int, unit: CGFloat) -> NSRect {
        // Use ten equal units per row, with wider Shift, Delete and Return keys.
        func rect(_ x: CGFloat, _ row: CGFloat, _ length: CGFloat = 1) -> NSRect {
            NSRect(x: 12 + x * unit, y: 46 + 43 * row, width: length * unit - 3, height: 38).integral
        }
        switch index {
        case 0...9: return rect(CGFloat(index), 0)
        case 10...18: return rect(CGFloat(index - 10) + 0.5, 1)
        case 19: return rect(0, 2, 1.5)
        case 20...26: return rect(CGFloat(index - 20) + 1.5, 2)
        case 27: return rect(8.5, 2, 1.5)
        case 28: return rect(0, 3, 1.5)
        case 29: return rect(1.5, 3, 4.5)
        case 30: return rect(6, 3, 1.5)
        default: return rect(7.5, 3, 2.5)
        }
    }

    private func update(_ keys: String) {
        composition = keys
        choices = Pinyin.find(keys)
        currentPage = 0
        refresh()
    }

    fileprivate func select(_ slot: Int, suffix: String = "") {
        switch mode {
        case .ink:
            guard inkWords.indices.contains(slot) else { return }
            let text = inkWords[slot]
            canvas.clear()
            accept(text)
        case .latin:
            switch slot {
            case 19: shifted.toggle(); refresh()
            case 27: editor?.deleteBackward(nil)
            case 29: accept(" ")
            case 31: accept("\n")
            default:
                guard keyboard.indices.contains(slot) else { return }
                key(keyboard[slot])
            }
        case .symbols:
            let chars = Array(symbols[currentPage].1)
            guard chars.indices.contains(slot) else { return }
            accept(String(chars[slot]))
        case .pinyin:
            let index = currentPage * 6 + slot
            guard choices.indices.contains(index) else { return }
            let choice = choices[index]
            update(String(composition.dropFirst(choice.used)))
            accept(choice.text + suffix)
        }
        begin()
    }

    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        if mode == .latin, window?.firstResponder === self, let editor = editor,
           event.modifierFlags.intersection(.deviceIndependentFlagsMask) == .command {
            switch event.charactersIgnoringModifiers {
            case "z": editor.undoManager?.undo()
            case "a": editor.selectAll(nil)
            case "c": editor.copy(nil)
            case "x": editor.cut(nil)
            case "v": editor.paste(nil)
            default: return super.performKeyEquivalent(with: event)
            }
            return true
        }
        return super.performKeyEquivalent(with: event)
    }

    override func keyDown(with event: NSEvent) {
        guard event.modifierFlags.intersection([.command, .option, .control]).isEmpty else {
            super.keyDown(with: event)
            return
        }
        if mode == .latin {
            switch event.keyCode {
            case 53: window?.cancelOperation(nil)
            case 51: editor?.deleteBackward(nil)
            case 117: editor?.deleteForward(nil)
            case 36, 76: accept("\n")
            case 123: editor?.moveLeft(nil)
            case 124: editor?.moveRight(nil)
            case 125: editor?.moveDown(nil)
            case 126: editor?.moveUp(nil)
            default:
                if let text = event.characters { key(text) }
            }
            return
        }
        switch event.keyCode {
        case 53:
            if !composition.isEmpty { update("") }
            else if mode == .ink && !canvas.empty { canvas.clear() }
            else { window?.cancelOperation(nil) }
        case 51, 117:
            if mode == .ink { canvas.undoStroke() }
            else if !composition.isEmpty { update(String(composition.dropLast())) }
        case 123, 116: movePage(-1)
        case 124, 121: movePage(1)
        case 36, 76:
            if mode == .ink { canvas.recognize() }
            else if !composition.isEmpty {
                let text = composition
                update("")
                accept(text)
                begin()
            }
        default:
            if let text = event.characters { key(text) }
        }
    }

    func key(_ text: String) {
        if mode == .latin {
            guard text.utf8.count == 1, let code = text.utf8.first, (32...126).contains(code) else { return }
            let letter = (65...90).contains(code) || (97...122).contains(code)
            accept(shifted && letter ? text.uppercased() : text)
            if shifted && letter { shifted = false; refresh() }
            begin()
            return
        }
        if text == "-" || text == "=" { movePage(text == "-" ? -1 : 1); return }
        if mode != .symbols, let number = Int(text), (1...6).contains(number), mode == .ink || !composition.isEmpty {
            select(number - 1)
            return
        }
        if text == " " && (mode == .ink || !composition.isEmpty) { select(0); return }
        guard mode == .pinyin else { return }
        if text == " " || Int(text) != nil {
            if composition.isEmpty { accept(text); begin() }
            return
        }
        let punctuation = [",": "，", ".": "。", ";": "；", ":": "：", "?": "？", "!": "！"]
        if let chineseMark = punctuation[text] {
            let mark = style.l(chineseMark, text)
            if composition.isEmpty { accept(mark); begin() }
            else { select(0, suffix: mark) }
            return
        }
        let lower = text.lowercased()
        if lower.count == 1 && ("abcdefghijklmnopqrstuvwxyzü'".contains(lower)) && composition.count < 48 {
            update(composition + lower)
        }
    }
}

@MainActor
func inputChecks() throws {
    func check(_ condition: Bool, _ name: String) throws {
        guard condition else { throw NSError(domain: "Input", code: 1, userInfo: [NSLocalizedDescriptionKey: name]) }
        print("PASS \(name)")
    }
    try check(Pinyin.available && Pinyin.find("n").first?.text == "你" && Pinyin.find("nh").first?.text == "你好" &&
              Pinyin.find("srf").first?.text == "输入法", "bundled pinyin dictionary and initials")
    try check(Pinyin.find("xi'an").first?.text == "西安" && Pinyin.find("nü").first?.text == "女" &&
              Pinyin.find("n1").isEmpty, "pinyin boundaries and validation")
    try check(Pinyin.find("jintianxiawusandiankaihui").first?.text == "今天下午三点开会", "compose pinyin phrase")
    var output = ""
    let pad = InputPanel { output += $0 }
    var style = Appearance.standard
    pad.configure(style: style)
    for c in "nihaoshijie2 ." { pad.key(String(c)) }
    try check(output == "你好世界。", "select a prefix and continue composing")
    let ni = Pinyin.find("ni")
    for c in "ni=2" { pad.key(String(c)) }
    try check(ni.count > 7 && output.hasSuffix(ni[7].text), "second page candidate")
    for english in [false, true] {
        style.english = english
        pad.configure(style: style)
        output = ""
        if english {
            pad.key("n")
            pad.key("h")
            try check(output == "nh", "switching to English types directly without Pinyin")
            pad.reset()
            pad.key("X")
            try check(output == "nhX", "reopening English input defaults to direct text")
            output = ""
        }
        pad.showMode(1)
        for c in "Draft 42, A+B=OK!" { pad.key(String(c)) }
        try check(output == "Draft 42, A+B=OK!", "direct English input preserves punctuation and case")
        pad.select(19)
        pad.select(0)
        pad.select(29)
        pad.select(1)
        try check(output.hasSuffix("Q w"), "on-screen shift, space and lowercase keys")
        for theme in 0...2 {
            pad.showMode(0)
            pad.key("n")
            style.dark = theme == 1
            style.ivory = theme == 2
            pad.configure(style: style)
            output = ""
            pad.key("h")
            pad.key(" ")
            try check(output == "你好" && pad.layer?.backgroundColor == style.layer.cgColor,
                      "pinyin survives a theme change, English UI = \(english), theme = \(theme)")
        }
        for width: CGFloat in [300, 470] {
            pad.frame.size.width = width
            for mode in 0...3 {
                pad.showMode(mode)
                if mode == 0 { pad.key("n") }
                pad.layoutSubtreeIfNeeded()
                let visible = pad.subviews.filter { !$0.isHidden }
                try check(visible.allSatisfy { pad.bounds.contains($0.frame) && !$0.frame.isEmpty },
                          "input mode \(mode) fits \(width), English UI = \(english)")
                if mode == 1 {
                    let keys = visible.compactMap { $0 as? NSButton }
                    let occupied = keys.enumerated().contains { i, key in
                        keys.dropFirst(i + 1).contains { key.frame.intersects($0.frame) }
                    }
                    try check(keys.count == 32 && !occupied, "English keyboard targets are separate")
                }
            }
        }
    }
    pad.reset()
    let strokes = [[CGPoint(x: 0.2, y: 0.5), CGPoint(x: 0.8, y: 0.5)],
                   [CGPoint(x: 0.5, y: 0.2), CGPoint(x: 0.5, y: 0.8)]]
    let size = CGSize(width: 180, height: 140)
    let image = InkRecognition.image(strokes, size: size)
    try check(image?.width == 636 && InkRecognition.image([], size: size) == nil, "ink renders without screen access")
    try check(InkRecognition.combine([["你", "拟"], ["好", "号"]]) == ["你好", "拟好", "你号"],
              "ink alternatives preserve every glyph")
    if let image = image {
        let result = try InkRecognition.read(image)
        try check(result.count <= 3 && result.allSatisfy { !$0.isEmpty }, "Vision accepts a synthetic ink image")
    }
}
