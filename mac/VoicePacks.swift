import AppKit
import CryptoKit
import Darwin

enum VoiceError: Error { case invalidFile, unavailable, silent, failed }

struct VoiceFile: Decodable {
    let id: String
    let name: String
    let url: URL
    let size: Int64
    let sha256: String

    var mirrorURL: URL? {
        guard ["qwen", "nano8"].contains(id), url.scheme == "https", url.host == "huggingface.co",
              var parts = URLComponents(url: url, resolvingAgainstBaseURL: false) else { return nil }
        parts.host = "hf-mirror.com"
        return parts.url
    }

    func downloadURL(domestic: Bool) -> URL? {
        guard domestic else { return url }
        if let mirrorURL { return mirrorURL }
        guard ["arm","intel"].contains(id), url.scheme == "https", url.host == "github.com" else { return nil }
        return URL(string: "https://gh-proxy.com/" + url.absoluteString)
    }

    static let catalog: [VoiceFile] = {
        guard let resource = Bundle.main.url(forResource: "voice", withExtension: "json"),
              let data = try? Data(contentsOf: resource),
              let files = try? JSONDecoder().decode([VoiceFile].self, from: data),
              files.allSatisfy({ $0.url.scheme == "https" && !$0.name.contains("/") &&
                  !$0.name.hasPrefix(".") && !$0.name.isEmpty && $0.size > 0 && $0.sha256.count == 64 })
        else { return [] }
        return files
    }()
    static var engine: VoiceFile? {
        #if arch(arm64)
        return catalog.first { $0.id == "arm" }
        #else
        return catalog.first { $0.id == "intel" }
        #endif
    }

    func path(in directory: URL) -> URL { directory.appendingPathComponent(name) }

    func present(in directory: URL) -> Bool {
        guard let info = try? path(in: directory).resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey])
        else { return false }
        return info.isRegularFile == true && info.isSymbolicLink != true && info.fileSize == Int(size)
    }

    // Stream large files in bounded blocks. Never expand or run an unverified engine.
    func verify(_ source: URL, copyingTo destination: URL? = nil) throws {
        let input = try FileHandle(forReadingFrom: source)
        defer { try? input.close() }
        var output: FileHandle?
        if let destination {
            try Data().write(to: destination, options: .withoutOverwriting)
            output = try FileHandle(forWritingTo: destination)
        }
        defer { try? output?.close() }
        var hash = SHA256()
        var count: Int64 = 0
        while let block = try input.read(upToCount: 1024 * 1024), !block.isEmpty {
            try Task.checkCancellation()
            count += Int64(block.count)
            guard count <= size else { throw VoiceError.invalidFile }
            hash.update(data: block)
            try output?.write(contentsOf: block)
        }
        guard count == size, hash.finalize().map({ String(format: "%02x", $0) }).joined() == sha256 else {
            throw VoiceError.invalidFile
        }
        try output?.synchronize()
    }

    func install(_ source: URL, in directory: URL) throws {
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let temporary = directory.appendingPathComponent(".\(UUID().uuidString).part")
        defer { try? FileManager.default.removeItem(at: temporary) }
        try verify(source, copyingTo: temporary)
        try Task.checkCancellation()
        let target = path(in: directory)
        // Replace only an ordinary file in our dedicated folder, never a directory.
        if FileManager.default.fileExists(atPath: target.path) {
            guard try target.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile == true else {
                throw VoiceError.invalidFile
            }
        }
        guard rename(temporary.path, target.path) == 0 else { throw VoiceError.invalidFile }
    }
}

struct VoiceSelection {
    static let durations = [30,60,120,300]
    var seconds = 60
    static let models = ["qwen", "nano8", "dual"]
    static let languages = ["auto", "zh", "en"]
    static let defaultFolder = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        .appendingPathComponent("Luobi/Voice", isDirectory: true)
    static func savedFolder(_ url: URL?) -> URL {
        guard let url, url.isFileURL, ["Lefty Voice", "Zephyr Voice"].contains(url.lastPathComponent)
        else { return defaultFolder }
        return url
    }

    var model: String
    var language: String
    var folder = VoiceSelection.defaultFolder

    init(model: String, language: String) {
        let current = model == "nano5" || model == "full" ? "nano8" : model
        self.model = Self.models.contains(current) ? current : "qwen"
        self.language = Self.languages.contains(language) ? language : "auto"
    }

    var resolved: String { model == "dual" ? (language == "en" ? "nano8" : "qwen") : model }
    var modelsToInstall: [VoiceFile] {
        let ids = model == "dual" ? ["qwen", "nano8"] : [model]
        return VoiceFile.catalog.filter { ids.contains($0.id) }
    }

    static func load() -> Self {
        let prefs = UserDefaults.standard
        let selected = prefs.string(forKey: "Luobi.voice.model") ?? ""
        var settings = Self(model: selected, language: "auto")
        let seconds = prefs.integer(forKey: "Luobi.voice.seconds")
        if durations.contains(seconds) { settings.seconds = seconds }
        settings.folder = savedFolder(prefs.url(forKey: "Luobi.voice.folder"))
        return settings
    }

    func save() {
        let prefs = UserDefaults.standard
        prefs.set(model, forKey: "Luobi.voice.model")
        prefs.set("auto", forKey: "Luobi.voice.language")
        prefs.set(seconds, forKey: "Luobi.voice.seconds")
        prefs.set(folder == Self.defaultFolder ? nil : folder, forKey: "Luobi.voice.folder")
    }
}

final class VoiceModelButton: NSButton {
    let file: VoiceFile
    private let style: Appearance
    private let model: String

    init(file: VoiceFile, model: String, style: Appearance) {
        self.file = file
        self.style = style
        self.model = model
        super.init(frame: .zero)
        isBordered = false
        alignment = .left
        let actionLabel = style.l("下载此模型", "Download model")
        attributedTitle = NSAttributedString(string: "\(model)   ·   \(actionLabel)", attributes: [
            .font: NSFont.systemFont(ofSize: 13), .foregroundColor: style.ink
        ])
        toolTip = actionLabel + " · " + model
        setAccessibilityHelp(style.l("在应用内下载并校验此模型", "Download and verify this model in Lefty"))
        setAccessibilityLabel(actionLabel + " · " + model)
    }

    required init?(coder: NSCoder) { fatalError() }

    override func draw(_ dirtyRect: NSRect) {
        (cell?.isHighlighted == true ? style.edge : style.layer).setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 13, yRadius: 13).fill()
        (model as NSString).draw(at: NSPoint(x: 12, y: 24), withAttributes: [
            .font: NSFont.systemFont(ofSize: 13, weight: .medium),
            .foregroundColor: isEnabled ? style.ink : style.secondary
        ])
        let action = style.l("下载此模型", "Download model") as NSString
        action.draw(at: NSPoint(x: 12, y: 7), withAttributes: [
            .font: NSFont.systemFont(ofSize: 12), .foregroundColor: style.secondary
        ])
        ("↓" as NSString).draw(at: NSPoint(x: bounds.width - 29, y: 13), withAttributes: [
            .font: NSFont.systemFont(ofSize: 17, weight: .medium), .foregroundColor: style.secondary
        ])
    }
}

@MainActor
final class VoicePacks: NSWindowController, NSWindowDelegate {
    private static var openPanel: VoicePacks?
    static func present(_ style: Appearance, beside home: NSWindow? = nil) {
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        if openPanel == nil { openPanel = VoicePacks(style: style, selection: .load()) }
        if let home { openPanel?.window?.placeBeside(home) }
        openPanel?.showWindow(nil)
        openPanel?.window?.makeKeyAndOrderFront(nil)
    }
    static func finishBeforeQuit() -> Bool {
        guard let panel = openPanel, let window = panel.window else { return true }
        guard panel.windowShouldClose(window) else { return false }
        panel.close()
        return true
    }

    private let style: Appearance
    private var selection: VoiceSelection
    private let models = NSPopUpButton(frame: .zero, pullsDown: false)
    private var domestic = false
    private let durations = NSPopUpButton(frame: .zero, pullsDown: false)
    private let installed = NSPopUpButton(frame: .zero, pullsDown: false)
    private let status = NSTextField(wrappingLabelWithString: "")
    private let progress = NSProgressIndicator()
    private var locked: [NSControl] = []
    private var download: NSButton!
    private var pause: NSButton!
    private var stop: NSButton!
    private var remove: NSButton!
    private var activeFiles: [VoiceFile] = []
    private var task: URLSessionDownloadTask?
    private var verification: Task<Void, Error>?
    private var timer: Timer?
    private var request = UUID()
    private let transport: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest = 60
        config.timeoutIntervalForResource = 3600
        return URLSession(configuration: config)
    }()

    init(style: Appearance, selection: VoiceSelection, fixture: Bool = false) {
        self.style = style
        self.selection = selection
        let bounds = NSRect(x: 0, y: 0, width: 552, height: 448)
        let panel = NSPanel(contentRect: bounds,
                            styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.title = LeftyCommand.voicePacks.name(style)
        panel.titleVisibility = .hidden
        panel.delegate = self
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
        panel.level = .floating
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.backgroundColor = style.paper
        panel.center()
        let view = StudioPaper(frame: bounds)
        panel.contentView = view
        func add(_ item: NSView, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat) {
            item.frame = NSRect(x: x, y: y, width: w, height: h)
            view.addSubview(item)
        }
        func button(_ title: String, _ x: CGFloat, _ y: CGFloat, _ width: CGFloat, _ action: Selector, primary: Bool = false) -> NSButton {
            let b = StudioButton(frame: .zero)
            b.setSymbol(action == #selector(deleteFile) ? "trash" : action == #selector(importFile) ? "square.and.arrow.down" : "checkmark", label: title)
            b.style = style
            b.primary = primary
            b.target = self
            b.action = action
            b.isBordered = false
            add(b, x + 5, y, width - 10, 32)
            return b
        }
        func label(_ value: String, _ x: CGFloat, _ y: CGFloat, _ width: CGFloat, title: Bool = false) {
            let field = NSTextField(labelWithString: value)
            field.textColor = title ? style.ink : style.secondary
            field.font = .systemFont(ofSize: title ? 20 : 12, weight: title ? .semibold : .regular)
            add(field, x, y, width, title ? 27 : 18)
        }
        func rule(_ y: CGFloat) {
            let line = NSView(frame: .zero)
            line.wantsLayer = true
            line.layer?.backgroundColor = style.edge.cgColor
            add(line, 24, y, 504, 1)
        }
        let icon = NSImageView()
        icon.image = NSImage(systemSymbolName: "waveform", accessibilityDescription: nil)?
            .withSymbolConfiguration(.init(pointSize: 26, weight: .medium))
        icon.contentTintColor = style.ink
        add(icon, 24, 391, 30, 32)
        icon.toolTip = panel.title
        icon.setAccessibilityLabel(panel.title)
        label(style.l("自动识别语言，音频仅在本机处理。",
                      "Automatic language detection. Audio stays on this Mac."), 65, 397, 463)
        rule(367)
        label(style.l("语音模型", "Speech model"), 24, 335, 300)
        label(style.l("最长录音", "Time limit"), 359, 335, 169)
        label(style.l("单独下载模型", "Individual model downloads"), 24, 192, 504)
        let titles = ["Qwen3-ASR 0.6B Q4", "Transcribe 2 Nano Q8"]
        for (index, title) in titles.enumerated() {
            guard let file = VoiceFile.catalog.first(where: { $0.id == VoiceSelection.models[index] }) else { continue }
            let model = VoiceModelButton(file: file, model: title, style: style)
            model.target = self
            model.action = #selector(downloadModel(_:))
            add(model, 24 + CGFloat(index) * 258, 136, 246, 48)
            locked.append(model)
        }
        models.addItems(withTitles: titles + [style.l("双模型", "Dual models")])
        durations.addItems(withTitles: VoiceSelection.durations.map { style.l("\($0) 秒", "\($0) s") })
        models.selectItem(at: VoiceSelection.models.firstIndex(of: selection.model) ?? 0)
        durations.selectItem(at: VoiceSelection.durations.firstIndex(of: selection.seconds) ?? 1)
        models.setAccessibilityLabel(style.l("语音模型", "Speech model"))
        durations.setAccessibilityLabel(style.l("最长录音", "Time limit"))
        for pop in [models, durations] { pop.target = self; pop.action = #selector(selectPack) }
        add(models, 20, 303, 324, 30)
        add(durations, 355, 303, 177, 30)
        download = button(style.l("下载并校验", "Download & Verify"), 19, 260, 171, #selector(install), primary: true)
        let imported = button(style.l("导入文件…", "Import File…"), 190, 260, 130, #selector(importFile))
        pause = button(style.l("暂停", "Pause"), 337, 260, 98, #selector(togglePause))
        stop = button(style.l("取消", "Cancel"), 435, 260, 98, #selector(cancel))
        progress.isIndeterminate = false
        progress.maxValue = 1
        progress.controlSize = .small
        add(progress, 24, 245, 504, 10)
        status.font = .systemFont(ofSize: 12)
        status.textColor = style.secondary
        add(status, 24, 210, 504, 32)
        label(style.l("已安装文件", "Installed files"), 24, 105, 504)
        installed.setAccessibilityLabel(style.l("已安装文件", "Installed files"))
        add(installed, 20, 69, 394, 32)
        remove = button(style.l("删除…", "Delete…"), 416, 69, 117, #selector(deleteFile))
        rule(56)
        let done = button(style.l("完成", "Done"), 416, 12, 117, #selector(dismiss))
        done.keyEquivalent = "\r"
        label(style.l("模型和录音时长自动保存。", "Model and time limit are saved automatically."), 24, 18, 380)
        locked += [models, durations, installed, imported]
        refresh(fixture: fixture)
    }

    required init?(coder: NSCoder) { fatalError() }

    @objc private func downloadModel(_ sender: VoiceModelButton) {
        guard task == nil, verification == nil, sender.isEnabled else { return }
        progress.doubleValue = 0
        guard let engine = VoiceFile.engine else { return }
        chooseSource(engine.present(in: selection.folder) ? [sender.file] : [engine, sender.file])
    }

    private func refresh(_ feedback: String = "", fixture: Bool = false) {
        let folder = selection.folder
        let available = VoiceFile.engine.map { [$0] } ?? []
        let files = available + selection.modelsToInstall
        let missing = fixture ? files : files.filter { !$0.present(in: folder) }
        let candidates = available + VoiceFile.catalog.filter { VoiceSelection.models.contains($0.id) }
        activeFiles = fixture ? [] : candidates.filter { $0.present(in: folder) }
        installed.removeAllItems()
        installed.addItems(withTitles: activeFiles.map(\.name))
        if activeFiles.isEmpty { installed.addItem(withTitle: style.l("暂无已安装文件", "No files installed")) }
        let idle = verification == nil && task == nil
        progress.isHidden = idle
        pause.isHidden = idle
        stop.isHidden = idle
        locked.forEach { $0.isEnabled = idle }
        installed.isEnabled = idle && !activeFiles.isEmpty
        remove.isEnabled = idle && !activeFiles.isEmpty
        download.isEnabled = idle && !available.isEmpty && !selection.modelsToInstall.isEmpty
        (download as? StudioButton)?.setSymbol(missing.isEmpty ? "arrow.clockwise" : "arrow.down.to.line", label: missing.isEmpty ? style.l("重新下载", "Reinstall") : style.l("下载并校验", "Download & Verify"))
        pause.isEnabled = task != nil
        (pause as? StudioButton)?.setSymbol(task?.state == .suspended ? "play.fill" : "pause.fill", label: task?.state == .suspended ? style.l("继续", "Resume") : style.l("暂停", "Pause"))
        (stop as? StudioButton)?.setSymbol("xmark", label: style.l("取消", "Cancel"))
        stop.isEnabled = !idle
        if available.isEmpty {
            status.stringValue = style.l("此架构尚无可用的本地引擎。", "No verified local engine for this Mac architecture.")
            locked.forEach { $0.isEnabled = false }
        } else if !feedback.isEmpty { status.stringValue = feedback }
        else if missing.isEmpty { status.stringValue = style.l("语音组件已就绪。", "Ready to dictate on this Mac.") }
        else { status.stringValue = style.l("请下载所需组件，或导入本地模型和引擎文件。",
                                            "Download the missing files or import a local model and engine.") }
    }

    @objc private func selectPack() {
        selection.model = VoiceSelection.models[models.indexOfSelectedItem]
        selection.language = "auto"
        selection.seconds = VoiceSelection.durations[durations.indexOfSelectedItem]
        selection.save()
        progress.doubleValue = 0
        refresh()
    }

    @objc private func deleteFile() {
        guard activeFiles.indices.contains(installed.indexOfSelectedItem) else { return }
        let file = activeFiles[installed.indexOfSelectedItem]
        let alert = NSAlert()
        alert.messageText = style.l("删除所选语音文件？", "Delete this speech file?")
        alert.informativeText = file.name
        alert.addButton(withTitle: style.l("取消", "Cancel"))
        alert.addButton(withTitle: style.l("删除", "Delete"))
        guard alert.runModal() == .alertSecondButtonReturn else { return }
        guard !VoiceControl.uses(file, in: selection.folder) else {
            refresh(style.l("听写正在使用此文件，请稍后再删除。", "Dictation is using this file. Try again when it finishes."))
            return
        }
        if file.present(in: selection.folder), unlink(file.path(in: selection.folder).path) == 0 { refresh() }
        else { refresh(style.l("无法删除文件。", "Could not delete this file.")) }
    }

    @objc private func importFile() {
        guard let window, window.attachedSheet == nil else { return }
        let picker = NSOpenPanel()
        picker.message = style.l("选择清单内的 GGUF 模型或本机的 CrispASR 压缩包。", "Choose a listed GGUF model or the CrispASR archive for this Mac.")
        picker.beginSheetModal(for: window) { [weak self] response in
            guard response == .OK, let self, let url = picker.url, self.task == nil, self.verification == nil else { return }
            self.importSelectedFile(url)
        }
    }

    private func importSelectedFile(_ url: URL) {
        guard let size = try? url.resourceValues(forKeys: [.fileSizeKey]).fileSize,
              let file = VoiceFile.catalog.first(where: {
                  ($0.id == VoiceFile.engine?.id || VoiceSelection.models.contains($0.id)) && $0.size == Int64(size)
              }) else { refresh(style.l("文件不在兼容清单中。", "File does not match the catalog.")); return }
        verify(file, url, temporary: false, next: [])
    }

    @objc private func install() {
        guard let engine = VoiceFile.engine else { return }
        let files = [engine] + selection.modelsToInstall
        let missing = files.filter { !$0.present(in: selection.folder) }
        chooseSource(missing.isEmpty ? files : missing)
    }

    private func chooseSource(_ files: [VoiceFile]) {
        guard task == nil, verification == nil, !files.isEmpty, let window, window.attachedSheet == nil else { return }
        let alert = NSAlert()
        alert.messageText = style.l("选择下载来源", "Choose download source")
        alert.informativeText = files.map(\.name).joined(separator: "\n")
        alert.addButton(withTitle: style.l("国内链接", "China mirror"))
        alert.addButton(withTitle: style.l("国外链接", "Original source"))
        alert.addButton(withTitle: style.l("取消", "Cancel"))
        alert.beginSheetModal(for: window) { [weak self] choice in
            guard let self, self.task == nil, self.verification == nil,
                  choice == .alertFirstButtonReturn || choice == .alertSecondButtonReturn else { return }
            self.domestic = choice == .alertFirstButtonReturn
            self.fetch(files)
        }
    }

    private func fetch(_ files: [VoiceFile]) {
        guard let first = files.first else {
            progress.doubleValue = 1
            refresh(style.l("校验通过。", "Verified."))
            return
        }
        let generation = request
        progress.doubleValue = 0
        let saved = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        guard let url = first.downloadURL(domestic: domestic) else {
            refresh(style.l("该来源不可用。", "Source unavailable."))
            return
        }
        let job = transport.downloadTask(with: url) { [weak self] url, response, _ in
            let valid = (response as? HTTPURLResponse)?.statusCode == 200 && response?.url?.scheme == "https"
            var moved = false
            if valid, let url { do { try FileManager.default.moveItem(at: url, to: saved); moved = true } catch {} }
            let ok = moved
            DispatchQueue.main.async {
                guard let self, generation == self.request else { try? FileManager.default.removeItem(at: saved); return }
                self.timer?.invalidate()
                self.task = nil
                guard ok else {
                    self.refresh(self.style.l("下载失败，请重试或导入本地文件。", "Download failed. Retry or import a local file."))
                    return
                }
                self.verify(first, saved, temporary: true, next: Array(files.dropFirst()))
            }
        }
        task = job
        job.resume()
        refresh(first.name)
        let watch = Timer(timeInterval: 0.3, repeats: true) { [weak self] _ in
            DispatchQueue.main.async {
                guard let self, self.request == generation, self.task === job else { return }
                let bytes = job.countOfBytesReceived
                self.progress.doubleValue = Double(bytes) / Double(first.size)
                self.status.stringValue = "\(first.name) · \(Int(min(1, self.progress.doubleValue) * 100))%"
                if bytes > first.size { self.cancel() }
            }
        }
        timer = watch
        RunLoop.main.add(watch, forMode: .common)
    }

    private func verify(_ file: VoiceFile, _ source: URL, temporary: Bool, next: [VoiceFile]) {
        let generation = request
        let folder = selection.folder
        let operation = Task.detached(priority: .utility) {
            defer { if temporary { try? FileManager.default.removeItem(at: source) } }
            try file.install(source, in: folder)
        }
        verification = operation
        refresh(style.l("正在校验 ", "Verifying ") + file.name)
        Task {
            let result = await operation.result
            guard generation == request else { return }
            verification = nil
            switch result {
            case .success: fetch(next)
            case .failure: refresh(style.l("校验或安装失败。请检查文件版本和磁盘空间。", "Could not verify or install. Check the file version and disk space."))
            }
        }
    }

    @objc private func togglePause() {
        guard let task else { return }
        if task.state == .suspended { task.resume() } else { task.suspend() }
        refresh(status.stringValue)
    }

    @objc private func cancel() {
        request = UUID()
        timer?.invalidate()
        task?.cancel()
        verification?.cancel()
        task = nil
        verification = nil
        progress.doubleValue = 0
        refresh(style.l("已取消。", "Cancelled."))
    }
    @objc private func dismiss() { window?.performClose(nil) }
    func windowShouldClose(_ sender: NSWindow) -> Bool {
        guard task != nil || verification != nil else { return true }
        let alert = NSAlert()
        alert.messageText = style.l("取消安装并关闭？", "Cancel installation and close?")
        alert.informativeText = style.l("将丢弃未完成的文件，已安装的文件会保留。", "Incomplete files will be discarded. Installed files will be kept.")
        alert.addButton(withTitle: style.l("继续安装", "Keep Installing"))
        alert.addButton(withTitle: style.l("取消安装", "Cancel Installation"))
        return alert.runModal() == .alertSecondButtonReturn
    }
    func windowWillClose(_ notification: Notification) {
        cancel()
        transport.invalidateAndCancel()
        Self.openPanel = nil
    }
}
