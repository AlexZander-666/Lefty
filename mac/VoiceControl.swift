import AppKit
import AVFoundation

@MainActor
struct VoiceTarget {
    private weak var source: NSTextView?
    private weak var window: NSWindow?
    private let draft: String
    let range: NSRange

    init(_ editor: NSTextView) {
        source = editor
        window = editor.window
        draft = editor.string
        range = editor.selectedRange()
    }

    func matches(_ editor: NSTextView) -> Bool {
        source === editor && window != nil && editor.window === window &&
            editor.isEditable && !editor.isFieldEditor && !editor.hasMarkedText() &&
            editor.selectedRanges.count == 1 && range == editor.selectedRange() &&
            draft.utf16.elementsEqual(editor.string.utf16)
    }

    func deliver(_ text: String, into editor: NSTextView) -> Bool {
        matches(editor) && Self.insert(text, into: editor)
    }

    static func insert(_ text: String, into editor: NSTextView) -> Bool {
        let selection = editor.selectedRange()
        let count = editor.string.utf16.count
        guard !text.isEmpty, !text.utf16.contains(0), editor.isEditable, !editor.isFieldEditor,
              !editor.hasMarkedText(), editor.selectedRanges.count == 1,
              selection.location <= count, selection.length <= count - selection.location,
              count - selection.length + text.utf16.count <= 32767,
              Range(selection, in: editor.string) != nil else { return false }
        let expected = (editor.string as NSString).replacingCharacters(in: selection, with: text)
        editor.breakUndoCoalescing()
        editor.insertText(text, replacementRange: selection)
        editor.breakUndoCoalescing()
        if editor.window?.firstResponder === editor { editor.scrollRangeToVisible(editor.selectedRange()) }
        return expected.utf16.elementsEqual(editor.string.utf16)
    }
}

@MainActor
final class RecordingStrip: NSView {
    let stop = StudioButton(frame: .zero)
    let cancel = StudioButton(frame: .zero)
    private var samples = [Int](repeating: 0, count: 64)
    private var elapsed = 0
    override init(frame: NSRect) {
        super.init(frame: frame)
        isHidden = true
        for button in [stop, cancel] { button.isBordered = false; addSubview(button) }
    }
    required init?(coder: NSCoder) { return nil }
    override func setFrameSize(_ newSize: NSSize) {
        super.setFrameSize(newSize)
        needsLayout = true
    }
    override func layout() {
        super.layout()
        stop.frame = NSRect(x: bounds.width - 83, y: 4, width: 38, height: 32)
        cancel.frame = NSRect(x: bounds.width - 39, y: 4, width: 38, height: 32)
    }
    func update(_ seconds: Int, peak: Int) {
        elapsed = seconds
        samples.removeFirst()
        samples.append(peak)
        needsDisplay = true
    }
    func begin() {
        samples = Array(repeating: 0, count: 64)
        isHidden = false
        update(0, peak: 0)
    }
    override func draw(_ dirtyRect: NSRect) {
        let color = stop.style.ink
        let time = String(format: "%02d:%02d", elapsed / 60, elapsed % 60)
        (time as NSString).draw(at: NSPoint(x: 2, y: 10), withAttributes: [
            .font: NSFont.monospacedDigitSystemFont(ofSize: 16, weight: .medium), .foregroundColor: color])
        color.setFill()
        let width = max(0, bounds.width - 156)
        let count = min(samples.count, Int(width / 6))
        guard count > 0 else { return }
        for (i, peak) in samples.suffix(count).enumerated() {
            let h = CGFloat(4 + 4 * peak)
            let box = NSRect(x: 62 + CGFloat(i) * width / CGFloat(count), y: 20 - h / 2, width: 4, height: h)
            NSBezierPath(roundedRect: box, xRadius: 2, yRadius: 2).fill()
        }
    }
}

@MainActor
final class VoiceControl: NSObject {
    private static weak var current: VoiceControl?
    static var transcribing: Bool { current?.active == true }
    static var busy: Bool { transcribing || VoiceResultPanel.hasPending }
    static func uses(_ file: VoiceFile, in folder: URL) -> Bool {
        guard let choice = current?.selected, choice.folder.standardizedFileURL == folder.standardizedFileURL else { return false }
        return file.id == choice.resolved || file.id == VoiceFile.engine?.id
    }
    private(set) var applying = false
    private var detached = false
    let button = FavoriteButton()
    let strip = RecordingStrip(frame: .zero)
    private weak var editor: NSTextView?
    private let feedback: (String) -> Void
    private var style = Appearance.standard
    private var shortcutHint = ""
    private var idleTitle = ""
    private var target: VoiceTarget?
    private var recorder: VoicePCM?
    private var selected: VoiceSelection?
    private var inference: VoiceInference?
    private var operation: Task<String, Error>?
    private var generation = UUID()
    private var timer: Timer?
    var active: Bool { target != nil }

    init(editor: NSTextView, feedback: @escaping (String) -> Void) {
        self.editor = editor
        self.feedback = feedback
        super.init()
        button.isBordered = false
        button.title = ""
    }

    func configure(_ style: Appearance, _ keys: Shortcuts, owner: AnyObject, action: Selector) {
        self.style = style
        strip.stop.style = style
        strip.cancel.style = style
        strip.stop.setSymbol("stop.fill", label: style.l("停止", "Stop"))
        strip.cancel.setSymbol("xmark", label: style.l("取消", "Cancel"))
        strip.stop.target = self
        strip.stop.action = #selector(stopCapture)
        strip.cancel.target = self
        strip.cancel.action = #selector(cancelCapture)
        shortcutHint = keys.hint(.voice, all: true)
        idleTitle = keys.displayName(.voice, style)
        let center = NotificationCenter.default
        center.removeObserver(self, name: NSApplication.didResignActiveNotification, object: nil)
        guard keys.enabled(.voice) else {
            cancel()
            button.target = nil
            button.action = nil
            button.image = nil
            button.toolTip = nil
            button.setAccessibilityHelp(nil)
            return
        }
        center.addObserver(self, selector: #selector(resigned(_:)), name: NSApplication.didResignActiveNotification, object: nil)
        button.target = owner
        button.action = action
        updateIcon()
    }

    @objc private func stopCapture() { transcribe() }
    @objc private func cancelCapture() { cancel() }

    private func updateIcon() {
        let label = active ? (recorder != nil ? style.l("结束录音", "Stop recording") : style.l("取消听写", "Cancel dictation"))
                           : idleTitle
        button.image = NSImage(systemSymbolName: active ? "stop.circle.fill" : "mic", accessibilityDescription: label)?
            .withSymbolConfiguration(.init(pointSize: 17, weight: .medium))
        button.toolTip = label + shortcutHint
        button.setAccessibilityHelp(button.toolTip)
        button.setAccessibilityLabel(label)
        button.contentTintColor = style.ink
    }

    @objc private func resigned(_ note: Notification) {
        // A screenshot or settings panel becoming key inside Lefty is not
        // the same as switching applications. Ignore the permission prompt.
        if recorder != nil || operation != nil { leaveEditor() }
    }

    // Hiding a draft or leaving the app ends capture. Its local transcription
    // continues without activating or reopening the original window.
    func leaveEditor() {
        guard active, !detached else { return }
        if recorder == nil && operation == nil { cancel(); return }
        detached = true
        strip.isHidden = true
        feedback("")
        if recorder != nil { transcribe() }
    }

    @discardableResult
    func cancel() -> Bool {
        guard active else { return false }
        generation = UUID()
        timer?.invalidate()
        timer = nil
        _ = recorder?.stop()
        recorder = nil
        strip.isHidden = true
        selected = nil
        operation?.cancel()
        inference?.cancel()
        operation = nil
        inference = nil
        target = nil
        if Self.current === self { Self.current = nil }
        if !detached { feedback("") }
        updateIcon()
        return true
    }

    private func finish(_ message: String) {
        cancel()
        if !detached { feedback(message) }
    }

    func toggle() {
        guard let editor, let window = editor.window, window.isKeyWindow, window.attachedSheet == nil else { return }
        if active {
            if recorder == nil { cancel() } else { transcribe() }
            return
        }
        guard !Self.transcribing else {
            feedback(style.l("另一份草稿正在听写。", "Dictation is active in another draft."))
            return
        }
        guard !editor.hasMarkedText(), (window.firstResponder as? NSTextView)?.hasMarkedText() != true,
              editor.isEditable, editor.selectedRanges.count == 1 else { return }
        var choice = VoiceSelection.load()
        if choice.model == "dual" {
            let available = choice.modelsToInstall.filter { $0.present(in: choice.folder) }
            if !available.contains(where: { $0.id == "qwen" }) && available.contains(where: { $0.id == "nano8" }) {
                choice.model = "nano8"
            }
        }
        let selection = choice
        guard let engine = VoiceFile.engine, engine.present(in: selection.folder),
              VoiceFile.catalog.contains(where: { $0.id == selection.resolved && $0.present(in: selection.folder) })
        else { VoicePacks.present(style, beside: window); return }
        guard window.makeFirstResponder(editor), !editor.hasMarkedText() else { return }
        detached = false
        target = VoiceTarget(editor)
        Self.current = self
        updateIcon()
        let token = generation
        switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .authorized: start(selection)
        case .notDetermined:
            feedback(style.l("请允许麦克风访问。", "Allow microphone access."))
            AVCaptureDevice.requestAccess(for: .audio) { [weak self] granted in
                DispatchQueue.main.async {
                    guard let self, self.generation == token else { return }
                    if granted { self.start(selection) } else { self.denied() }
                }
            }
        default: denied()
        }
    }

    private func denied() {
        finish(style.l("请在系统设置的「隐私与安全性 → 麦克风」中允许左助。", "Allow Lefty in System Settings → Privacy & Security → Microphone."))
    }

    private func start(_ selection: VoiceSelection) {
        guard editor?.window?.isKeyWindow == true else { cancel(); return }
        let capture = VoicePCM()
        do { try capture.start(seconds: selection.seconds) }
        catch { finish(style.l("麦克风不可用，请检查输入设备。", "Microphone unavailable. Check the input device.")); return }
        selected = selection
        recorder = capture
        strip.begin()
        feedback("00:00")
        updateIcon()
        let started = ProcessInfo.processInfo.systemUptime
        let token = generation
        let watch = Timer(timeInterval: 0.08, repeats: true) { [weak self] _ in
            DispatchQueue.main.async {
                guard let self, self.generation == token, let capture = self.recorder else { return }
                let elapsed = Int(ProcessInfo.processInfo.systemUptime - started)
                if elapsed >= selection.seconds { self.transcribe(); return }
                self.strip.update(elapsed, peak: capture.level())
            }
        }
        timer = watch
        RunLoop.main.add(watch, forMode: .common)
        watch.fire()
    }

    private func transcribe() {
        guard let recorder, let selected else { return }
        timer?.invalidate()
        let recording = recorder.stop()
        self.recorder = nil
        strip.isHidden = true
        if !detached { feedback(style.l("正在本机转写…", "Transcribing on this Mac…")) }
        updateIcon()
        let token = generation
        let helper = VoiceInference()
        inference = helper
        let job = Task.detached(priority: .userInitiated) {
            try helper.recognize(recording, selection: selected)
        }
        operation = job
        timer = Timer.scheduledTimer(withTimeInterval: 180, repeats: false) { [weak self] _ in
            DispatchQueue.main.async {
                guard let self, self.generation == token else { return }
                self.finish(self.style.l("听写超时，请尝试较短的录音。", "Timed out. Try a shorter recording."))
            }
        }
        Task {
            let result = await job.result
            guard generation == token else { return }
            switch result {
            case .success(let text): deliver(text)
            case .failure(VoiceError.silent): finish(style.l("未听到语音，请重试。", "No speech detected. Try again."))
            case .failure: finish(style.l("本机听写失败，请检查语音包并重新下载。", "Offline dictation failed. Check or reinstall the speech pack."))
            }
        }
    }

    private func deliver(_ text: String) {
        guard let target else { return }
        cancel()
        applying = true
        defer { applying = false }
        if let editor, target.deliver(text, into: editor) { return }
        VoiceResultPanel.retainResult(text, style: style)
    }
}
