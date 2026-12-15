import AppKit
import AVFoundation

@MainActor
struct VoiceTarget {
    private let draft: String
    let range: NSRange

    init(_ editor: NSTextView) {
        draft = editor.string
        range = editor.selectedRange()
    }

    func matches(_ editor: NSTextView) -> Bool {
        range == editor.selectedRange() && draft.utf16.elementsEqual(editor.string.utf16)
    }

    static func insert(_ text: String, into editor: NSTextView) -> Bool {
        let selection = editor.selectedRange()
        let count = editor.string.utf16.count
        guard !text.isEmpty, editor.isEditable, !editor.hasMarkedText(), selection.location != NSNotFound,
              NSMaxRange(selection) <= count, count - selection.length + text.utf16.count <= 32767 else { return false }
        editor.breakUndoCoalescing()
        editor.insertText(text, replacementRange: selection)
        editor.breakUndoCoalescing()
        editor.scrollRangeToVisible(editor.selectedRange())
        return true
    }
}

@MainActor
final class VoiceControl: NSObject {
    let button = FavoriteButton()
    private weak var editor: NSTextView?
    private let feedback: (String) -> Void
    private var style = Appearance.standard
    private var shortcutHint = ""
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
        shortcutHint = keys.hint(.voice, all: true)
        let center = NotificationCenter.default
        center.removeObserver(self, name: NSWindow.didResignKeyNotification, object: nil)
        guard keys.enabled(.voice) else {
            cancel()
            button.target = nil
            button.action = nil
            button.image = nil
            button.toolTip = nil
            button.setAccessibilityHelp(nil)
            return
        }
        center.addObserver(self, selector: #selector(resigned(_:)), name: NSWindow.didResignKeyNotification, object: nil)
        button.target = owner
        button.action = action
        updateIcon()
    }

    private func updateIcon() {
        let label = active ? (recorder != nil ? style.l("结束录音", "Stop recording") : style.l("取消听写", "Cancel dictation"))
                           : style.l("离线听写", "Offline dictation")
        button.image = NSImage(systemSymbolName: active ? "stop.circle.fill" : "mic", accessibilityDescription: label)?
            .withSymbolConfiguration(.init(pointSize: 17, weight: .medium))
        button.toolTip = label + shortcutHint
        button.setAccessibilityHelp(button.toolTip)
        button.setAccessibilityLabel(label)
        button.contentTintColor = active ? .systemRed : style.ink
    }

    @objc private func resigned(_ note: Notification) {
        if let window = note.object as? NSWindow, editor?.window === window { cancel() }
    }

    @discardableResult
    func cancel() -> Bool {
        guard active else { return false }
        generation = UUID()
        timer?.invalidate()
        timer = nil
        _ = recorder?.stop()
        recorder = nil
        selected = nil
        operation?.cancel()
        inference?.cancel()
        operation = nil
        inference = nil
        target = nil
        feedback("")
        updateIcon()
        return true
    }

    private func finish(_ message: String) {
        cancel()
        feedback(message)
    }

    func toggle() {
        guard let editor, let window = editor.window, window.isKeyWindow, window.attachedSheet == nil else { return }
        if active {
            if recorder == nil { cancel() } else { transcribe() }
            return
        }
        guard !editor.hasMarkedText() else { return }
        let selection = VoiceSelection.load()
        guard let engine = VoiceFile.engine, engine.present(in: selection.folder),
              VoiceFile.catalog.contains(where: { $0.id == selection.resolved && $0.present(in: selection.folder) })
        else { VoicePacks.present(style); return }
        window.makeFirstResponder(editor)
        target = VoiceTarget(editor)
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
        do { try capture.start() }
        catch { finish(style.l("麦克风不可用，请检查输入设备。", "Microphone unavailable. Check the input device.")); return }
        selected = selection
        recorder = capture
        updateIcon()
        let started = ProcessInfo.processInfo.systemUptime
        let token = generation
        let watch = Timer(timeInterval: 0.2, repeats: true) { [weak self] _ in
            DispatchQueue.main.async {
                guard let self, self.generation == token, let capture = self.recorder else { return }
                let elapsed = Int(ProcessInfo.processInfo.systemUptime - started)
                if elapsed >= VoicePCM.limit { self.transcribe(); return }
                let meter = String(repeating: "▮", count: capture.level())
                self.feedback(self.style.l("录音中", "Recording") + String(format: "  00:%02d / 01:00   ", elapsed)
                              + meter)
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
        feedback(style.l("正在本机转写…", "Transcribing on this Mac…"))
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
        guard let editor, let window = editor.window, window.isKeyWindow, let target else { cancel(); return }
        cancel()
        if !target.matches(editor) || editor.hasMarkedText() {
            let current = VoiceTarget(editor)
            let alert = NSAlert()
            alert.messageText = style.l("草稿或选区已变。插入到当前选区？", "Draft or selection changed. Insert at the current selection?")
            let preview = NSScrollView(frame: NSRect(x: 0, y: 0, width: 360, height: 112))
            preview.hasVerticalScroller = true
            let contents = NSTextView(frame: preview.bounds)
            contents.isEditable = false
            contents.isVerticallyResizable = true
            contents.textContainer?.widthTracksTextView = true
            contents.font = .systemFont(ofSize: 15)
            contents.string = text
            preview.documentView = contents
            alert.accessoryView = preview
            alert.addButton(withTitle: style.l("取消", "Cancel"))
            alert.addButton(withTitle: style.l("插入", "Insert"))
            guard alert.runModal() == .alertSecondButtonReturn, window.isVisible, current.matches(editor) else { return }
        }
        window.makeFirstResponder(editor)
        if !VoiceTarget.insert(text, into: editor) {
            feedback(style.l("无法插入，请先完成输入或缩短草稿。", "Cannot insert. Finish composing or shorten your draft."))
        }
    }
}
