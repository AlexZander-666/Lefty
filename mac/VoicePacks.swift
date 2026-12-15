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
    static let models = ["qwen", "nano8", "dual"]
    static let languages = ["auto", "zh", "en"]
    static let defaultFolder = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        .appendingPathComponent("Luobi/Voice", isDirectory: true)
    private static let folderName = "Lefty Voice"

    private static func isCustomFolder(_ url: URL) -> Bool {
        url.isFileURL && (url.lastPathComponent == folderName || url.lastPathComponent == "Zephyr Voice")
    }

    static func customFolder(in url: URL) -> URL {
        isCustomFolder(url) ? url : url.appendingPathComponent(folderName, isDirectory: true)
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
        let language = prefs.string(forKey: "Luobi.voice.language") ?? ""
        var settings = Self(model: selected, language: language)
        if let folder = prefs.url(forKey: "Luobi.voice.folder"), isCustomFolder(folder) {
            settings.folder = folder
        }
        return settings
    }

    func save() {
        let prefs = UserDefaults.standard
        prefs.set(model, forKey: "Luobi.voice.model")
        prefs.set(language, forKey: "Luobi.voice.language")
        prefs.set(folder == Self.defaultFolder ? nil : folder, forKey: "Luobi.voice.folder")
    }
}

final class VoiceDownloadLink: NSButton {
    let url: URL

    init(file: VoiceFile, model: String, style: Appearance) {
        url = file.url.appending(queryItems: [URLQueryItem(name: "download", value: "true")])
        super.init(frame: .zero)
        isBordered = false
        alignment = .left
        let actionLabel = style.l("浏览器下载", "Browser download")
        attributedTitle = NSAttributedString(string: "\(model)   ·   \(actionLabel) ↗", attributes: [
            .font: NSFont.systemFont(ofSize: 13), .foregroundColor: style.ink,
            .underlineStyle: NSUnderlineStyle.single.rawValue
        ])
        toolTip = url.absoluteString
    }

    required init?(coder: NSCoder) { fatalError() }
}

@MainActor
final class VoicePacks: NSWindowController, NSWindowDelegate {
    private static var openPanel: VoicePacks?
    static func present(_ style: Appearance) {
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        if openPanel == nil { openPanel = VoicePacks(style: style, selection: .load()) }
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
    private let languages = NSPopUpButton(frame: .zero, pullsDown: false)
    private let installed = NSPopUpButton(frame: .zero, pullsDown: false)
    private let summary = NSTextField(wrappingLabelWithString: "")
    private let path = NSTextField(labelWithString: "")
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
        let bounds = NSRect(x: 0, y: 0, width: 552, height: 504)
        let panel = NSPanel(contentRect: bounds,
                            styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.title = style.l("离线听写", "Offline Dictation")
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
            b.title = title
            b.style = style
            b.primary = primary
            b.target = self
            b.action = action
            b.isBordered = false
            add(b, x + 5, y, width - 10, 32)
            return b
        }
        let heading = NSTextField(labelWithString: panel.title)
        heading.font = .systemFont(ofSize: 21, weight: .semibold)
        add(heading, 24, 454, 490, 30)
        let detail = NSTextField(wrappingLabelWithString: style.l(
            "语音包来自 GitHub 和 Hugging Face。录音只在本机内存中处理。",
            "Downloads use GitHub and Hugging Face. Audio stays in memory on this Mac."))
        add(detail, 24, 416, 504, 36)
        models.toolTip = style.l("双模型仅在指定英语时使用 Nano。", "Dual uses Nano only for English mode.")
        let titles = ["Qwen3-ASR 0.6B Q4 · " + style.l("中文推荐", "Recommended for Chinese"),
                      "Transcribe 2 Nano Q8 · " + style.l("英文推荐", "Recommended for English")]
        for (index, title) in titles.enumerated() {
            guard let file = VoiceFile.catalog.first(where: { $0.id == VoiceSelection.models[index] }) else { continue }
            let link = VoiceDownloadLink(file: file, model: title, style: style)
            link.target = self
            link.action = #selector(openModel(_:))
            add(link, 24, 389 - CGFloat(index) * 27, 504, 24)
            locked.append(link)
        }
        models.addItems(withTitles: titles + [style.l("双模型 · Qwen + Nano Q8", "Dual · Qwen + Nano Q8")])
        languages.addItems(withTitles: [style.l("自动识别", "Automatic"), style.l("中文", "Chinese"), style.l("英语", "English")])
        models.selectItem(at: VoiceSelection.models.firstIndex(of: selection.model) ?? 0)
        languages.selectItem(at: VoiceSelection.languages.firstIndex(of: selection.language) ?? 0)
        models.setAccessibilityLabel(style.l("语音模型", "Speech model"))
        languages.setAccessibilityLabel(style.l("识别语言", "Speech language"))
        for pop in [models, languages] { pop.target = self; pop.action = #selector(selectPack) }
        add(models, 20, 326, 366, 30)
        add(languages, 392, 326, 139, 30)
        add(summary, 24, 277, 504, 43)
        download = button(style.l("下载并校验", "Download & Verify"), 18, 240, 173, #selector(install), primary: true)
        let imported = button(style.l("导入文件…", "Import File…"), 191, 240, 138, #selector(importFile))
        pause = button(style.l("暂停", "Pause"), 330, 240, 104, #selector(togglePause))
        stop = button(style.l("取消", "Cancel"), 432, 240, 101, #selector(cancel))
        progress.isIndeterminate = false
        progress.maxValue = 1
        add(progress, 24, 215, 504, 16)
        add(status, 24, 161, 504, 48)
        path.lineBreakMode = .byTruncatingMiddle
        add(path, 24, 127, 504, 24)
        let choose = button(style.l("更改目录…", "Change Folder…"), 18, 92, 168, #selector(chooseFolder))
        let reset = button(style.l("默认目录", "Default Folder"), 187, 92, 147, #selector(defaultFolder))
        installed.setAccessibilityLabel(style.l("已安装文件", "Installed files"))
        add(installed, 20, 51, 394, 32)
        remove = button(style.l("删除…", "Delete…"), 416, 51, 117, #selector(deleteFile))
        _ = button(style.l("完成", "Done"), 416, 10, 117, #selector(dismiss))
        choose.toolTip = style.l("更改目录不会移动已有文件。", "Changing folders keeps existing files in place.")
        locked += [choose, reset, models, languages, installed, imported]
        for field in [heading, detail, status, summary, path] { field.textColor = style.ink }
        refresh(fixture: fixture)
    }

    required init?(coder: NSCoder) { fatalError() }

    @objc private func openModel(_ sender: VoiceDownloadLink) {
        if NSWorkspace.shared.open(sender.url) {
            refresh(style.l("下载完成后点「导入文件…」校验模型。", "After downloading, choose Import File… to verify the model."))
        } else {
            refresh(style.l("无法打开浏览器，请使用「下载并校验」。", "Could not open a browser. Use Download & Verify."))
        }
    }

    private func refresh(_ feedback: String = "", fixture: Bool = false) {
        let folder = selection.folder
        let available = VoiceFile.engine.map { [$0] } ?? []
        let files = available + selection.modelsToInstall
        let missing = fixture ? files : files.filter { !$0.present(in: folder) }
        let bytes = Int(ceil(Double(files.reduce(Int64(0)) { $0 + $1.size }) / 1_000_000))
        let left = Int(ceil(Double(missing.reduce(Int64(0)) { $0 + $1.size }) / 1_000_000))
        path.stringValue = fixture ? "~/Library/Application Support/Luobi/Voice" : folder.path
        path.toolTip = path.stringValue
        let candidates = available + VoiceFile.catalog.filter { VoiceSelection.models.contains($0.id) }
        activeFiles = fixture ? [] : candidates.filter { $0.present(in: folder) }
        let used = Int(ceil(Double(activeFiles.reduce(Int64(0)) { $0 + $1.size }) / 1_000_000))
        summary.stringValue = style.l("所选含引擎 \(bytes) MB · 待下载 \(left) MB · 全部已用 \(used) MB",
                                      "\(bytes) MB incl. engine · \(left) MB to download · \(used) MB on disk")
        installed.removeAllItems()
        installed.addItems(withTitles: activeFiles.map { "\($0.name) · \($0.size / 1_000_000) MB" })
        if activeFiles.isEmpty { installed.addItem(withTitle: style.l("暂无已安装文件", "No files installed")) }
        let idle = verification == nil && task == nil
        locked.forEach { $0.isEnabled = idle }
        remove.isEnabled = idle && !activeFiles.isEmpty
        download.isEnabled = idle && !available.isEmpty && !selection.modelsToInstall.isEmpty
        download.title = missing.isEmpty ? style.l("重新下载", "Reinstall") : style.l("下载并校验", "Download & Verify")
        pause.isEnabled = task != nil
        pause.title = task?.state == .suspended ? style.l("继续", "Resume") : style.l("暂停", "Pause")
        stop.isEnabled = !idle
        if available.isEmpty {
            status.stringValue = style.l("此架构尚无可用的本地引擎。", "No verified local engine for this Mac architecture.")
            locked.forEach { $0.isEnabled = false }
        } else if !feedback.isEmpty { status.stringValue = feedback }
        else { status.stringValue = "" }
    }

    @objc private func selectPack() {
        selection.model = VoiceSelection.models[models.indexOfSelectedItem]
        selection.language = VoiceSelection.languages[languages.indexOfSelectedItem]
        selection.save()
        progress.doubleValue = 0
        refresh()
    }

    @objc private func chooseFolder() {
        let picker = NSOpenPanel()
        picker.canChooseDirectories = true
        picker.canChooseFiles = false
        if picker.runModal() == .OK, let url = picker.url {
            selection.folder = VoiceSelection.customFolder(in: url)
            selectPack()
        }
    }
    @objc private func defaultFolder() {
        selection.folder = VoiceSelection.defaultFolder
        selectPack()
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
        if file.present(in: selection.folder), unlink(file.path(in: selection.folder).path) == 0 { refresh() }
        else { refresh(style.l("无法删除文件。", "Could not delete this file.")) }
    }

    @objc private func importFile() {
        let picker = NSOpenPanel()
        picker.message = style.l("选择清单内的 GGUF 模型或本机的 CrispASR 压缩包。", "Choose a listed GGUF model or the CrispASR archive for this Mac.")
        guard picker.runModal() == .OK, let url = picker.url else { return }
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
        fetch(missing.isEmpty ? files : missing)
    }

    private func fetch(_ files: [VoiceFile]) {
        guard let first = files.first else {
            progress.doubleValue = 1
            refresh()
            return
        }
        let generation = request
        let saved = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        let job = transport.downloadTask(with: first.url) { [weak self] url, response, _ in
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
                self.status.stringValue = "\(first.name) · \(bytes / 1_000_000) / \(first.size / 1_000_000) MB"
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
