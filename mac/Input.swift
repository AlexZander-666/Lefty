import AppKit

@MainActor
final class InputPanel: NSView {
    private let accept: (String) -> Void
    private let modes = NSSegmentedControl(labels: ["拼音", "手写", "符号"], trackingMode: .selectOne,
                                            target: nil, action: nil)
    private let prompt = NSTextField(labelWithString: "")
    private let guide = NSTextField(labelWithString: "")
    private let page = NSTextField(labelWithString: "")
    private let previous = NSButton(title: "‹", target: nil, action: nil)
    private let next = NSButton(title: "›", target: nil, action: nil)
    private let canvas = InkCanvas(frame: .zero)
    private let inkActions = ["撤一笔", "清空", "识别"].map { NSButton(title: $0, target: nil, action: nil) }
    private let symbols = [
        ("常用标点", "，。！？、；：…“”‘’（）《》〈〉【】「」『』—·～￥％＆＠＃"),
        ("数学与单位", "＋−×÷＝≠≈±＜＞≤≥∞∑√π∫∈∩∪∅Δ℃°‰㎡㎏㎞²³αβ"),
        ("方向与图形", "←↑→↓↔↕↖↗↘↙⇒⇔○●□■△▲▽▼◇◆☆★♡♥✓✗※◎⊕⊙"),
        ("表情", "😀😊😂😄😅🥰😍🤔🫡🥳😎😢😭🙃🙏👍👏🤝💪🎉🌹❤️✨🔥💡☕🌙🍀")
    ]
    private var buttons = [NSButton]()
    private var accent = NSColor.labelColor
    private var onAccent = NSColor.white
    private var tile = NSColor.secondaryLabelColor
    private var mode = 0, currentPage = 0
    private var composition = ""
    private var choices = [Pinyin.Candidate]()
    private var inkWords = [String]()
    private var inkHint = ""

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
        prompt.font = .systemFont(ofSize: 16, weight: .medium)
        prompt.lineBreakMode = .byTruncatingHead
        guide.font = .systemFont(ofSize: 12)
        guide.textColor = .secondaryLabelColor
        guide.alignment = .center
        page.alignment = .center
        page.font = .monospacedDigitSystemFont(ofSize: 11, weight: .regular)
        for view in [modes, prompt, guide, page, previous, next, canvas] as [NSView] { addSubview(view) }
        for button in [previous, next] {
            button.target = self
            button.action = #selector(turn(_:))
            button.font = .systemFont(ofSize: 22)
            button.isBordered = false
            button.setAccessibilityLabel(button === previous ? "上一页" : "下一页")
        }
        for (i, button) in inkActions.enumerated() {
            button.tag = i
            button.target = self
            button.action = #selector(inkAction(_:))
            button.isBordered = false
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
            guard let self = self, self.mode == 1 else { return }
            self.inkWords = words
            self.inkHint = hint
            self.refresh()
        }
        reset()
    }

    required init?(coder: NSCoder) { fatalError() }

    func configure(dark: Bool, accent: NSColor) {
        self.accent = accent
        func linear(_ c: CGFloat) -> CGFloat { c < 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4) }
        let rgb = accent.usingColorSpace(.sRGB) ?? .black
        let luma = 0.2126 * linear(rgb.redComponent) + 0.7152 * linear(rgb.greenComponent) + 0.0722 * linear(rgb.blueComponent)
        onAccent = luma > 0.179 ? .black : .white
        tile = NSColor(white: dark ? 0.21 : 1, alpha: 1)
        appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
        layer?.backgroundColor = NSColor(white: dark ? 0.13 : 0.95, alpha: 1).cgColor
        canvas.needsDisplay = true
        refresh()
    }

    func begin() { window?.makeFirstResponder(self) }
    override func mouseDown(with event: NSEvent) { begin() }

    func reset() {
        mode = 0
        modes.selectedSegment = mode
        currentPage = 0
        composition = ""
        choices.removeAll()
        inkWords.removeAll()
        canvas.clear()
        refresh()
    }

    func showMode(_ index: Int) {
        guard (0...2).contains(index) else { return }
        reset()
        mode = index
        modes.selectedSegment = index
        inkHint = "写一个字或一行短词"
        refresh()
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

    private var pages: Int { mode == 2 ? symbols.count : max(1, (choices.count + 5) / 6) }

    private func movePage(_ delta: Int) {
        currentPage = max(0, min(pages - 1, currentPage + delta))
        refresh()
        begin()
    }

    private func refresh() {
        let ink = mode == 1
        canvas.isHidden = !ink
        for control in inkActions {
            control.isHidden = !ink
            control.isEnabled = !canvas.empty
        }
        prompt.isHidden = ink
        page.isHidden = ink
        previous.isHidden = ink
        next.isHidden = ink
        previous.isEnabled = currentPage > 0
        next.isEnabled = currentPage + 1 < pages
        page.stringValue = "\(currentPage + 1)/\(pages)"
        var labels: [String]
        switch mode {
        case 1:
            labels = inkWords
            guide.stringValue = inkHint
            prompt.stringValue = ""
        case 2:
            labels = symbols[currentPage].1.map { String($0) }
            prompt.stringValue = symbols[currentPage].0
            guide.stringValue = "点选插入　左右方向键翻页"
        default:
            labels = choices.dropFirst(currentPage * 6).prefix(6).enumerated().map { "\($0.offset + 1)   \($0.element.text)" }
            prompt.stringValue = composition.isEmpty ? "输入全拼或首字母" : composition
            if composition.isEmpty { guide.stringValue = "试试 nihao 或 nh　用 v 输入 ü" }
            else if !Pinyin.available { guide.stringValue = "未找到词库，请使用系统输入法" }
            else if choices.isEmpty { guide.stringValue = "没有候选词，按回车输入原文" }
            else if choices[currentPage * 6].text.count >= 6 {
                guide.stringValue = "空格输入「\(choices[currentPage * 6].text)」"
            }
            else { guide.stringValue = "空格首选　1–6 选词　− / = 翻页" }
        }
        for (slot, button) in buttons.enumerated() {
            button.isHidden = !labels.indices.contains(slot)
            if button.isHidden {
                button.title = ""
                button.toolTip = nil
                continue
            }
            let primary = mode == 0 && slot == 0
            button.layer?.backgroundColor = primary ? accent.cgColor : tile.cgColor
            button.attributedTitle = NSAttributedString(string: labels[slot], attributes: [
                .font: NSFont.systemFont(ofSize: mode == 2 ? 17 : 14, weight: primary ? .medium : .regular),
                .foregroundColor: primary ? onAccent : NSColor.labelColor
            ])
            button.toolTip = labels[slot]
        }
        needsLayout = true
    }

    override func layout() {
        super.layout()
        let width = bounds.width, inside = max(1, width - 24)
        let tabs = min(inside, 238)
        modes.frame = NSRect(x: (width - tabs) / 2, y: 8, width: tabs, height: 27)
        prompt.frame = NSRect(x: 16, y: 46, width: max(1, inside - 115), height: 23)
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
            if mode == 1 {
                button.frame = NSRect(x: canvasWidth + 20, y: 41 + CGFloat(i) * 49,
                                      width: inside - canvasWidth - 8, height: 43)
            } else {
                let columns = mode == 2 ? 8 : 2
                let w = (inside + 4) / CGFloat(columns)
                let h: CGFloat = mode == 2 ? 35 : 46
                button.frame = NSRect(x: 12 + CGFloat(i % columns) * w, y: 76 + CGFloat(i / columns) * h,
                                      width: w - 4, height: h - 5).integral
            }
        }
    }

    private func update(_ keys: String) {
        composition = keys
        choices = Pinyin.find(keys)
        currentPage = 0
        refresh()
    }

    private func select(_ slot: Int, suffix: String = "") {
        switch mode {
        case 1:
            guard inkWords.indices.contains(slot) else { return }
            let text = inkWords[slot]
            canvas.clear()
            accept(text)
        case 2:
            let chars = Array(symbols[currentPage].1)
            guard chars.indices.contains(slot) else { return }
            accept(String(chars[slot]))
        default:
            let index = currentPage * 6 + slot
            guard choices.indices.contains(index) else { return }
            let choice = choices[index]
            update(String(composition.dropFirst(choice.used)))
            accept(choice.text + suffix)
        }
        begin()
    }

    override func keyDown(with event: NSEvent) {
        guard event.modifierFlags.intersection([.command, .option, .control]).isEmpty else {
            super.keyDown(with: event)
            return
        }
        switch event.keyCode {
        case 53:
            if !composition.isEmpty { update("") }
            else if mode == 1 && !canvas.empty { canvas.clear() }
            else { window?.cancelOperation(nil) }
        case 51, 117:
            if mode == 1 { canvas.undoStroke() }
            else if !composition.isEmpty { update(String(composition.dropLast())) }
        case 123, 116: movePage(-1)
        case 124, 121: movePage(1)
        case 36, 76:
            if mode == 1 { canvas.recognize() }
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
        if text == "-" || text == "=" { movePage(text == "-" ? -1 : 1); return }
        if mode != 2, let number = Int(text), (1...6).contains(number), mode == 1 || !composition.isEmpty {
            select(number - 1)
            return
        }
        if text == " " && (mode == 1 || !composition.isEmpty) { select(0); return }
        guard mode == 0 else { return }
        if text == " " || Int(text) != nil {
            if composition.isEmpty { accept(text); begin() }
            return
        }
        let punctuation = [",": "，", ".": "。", ";": "；", ":": "：", "?": "？", "!": "！"]
        if let mark = punctuation[text] {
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
    pad.configure(dark: true, accent: .white)
    for c in "nihaoshijie2 ." { pad.key(String(c)) }
    try check(output == "你好世界。", "select a prefix and continue composing")
    let ni = Pinyin.find("ni")
    for c in "ni=2" { pad.key(String(c)) }
    try check(ni.count > 7 && output.hasSuffix(ni[7].text), "second page candidate")
    for width: CGFloat in [300, 470] {
        pad.frame.size.width = width
        for mode in 0...2 {
            pad.showMode(mode)
            if mode == 0 { pad.key("n") }
            pad.layoutSubtreeIfNeeded()
            try check(pad.subviews.filter { !$0.isHidden }.allSatisfy { pad.bounds.contains($0.frame) },
                      "input mode \(mode) fits \(width)")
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
